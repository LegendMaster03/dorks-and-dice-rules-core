using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeDefensiveResponseResolutionTests
{
    private sealed class Authority(bool allowed = true) : INativeDefensiveResponseAuthority
    {
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => allowed;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => allowed;
        public bool Authorizes(NativeCombatEventState s, NativeCombatActivityState a, NativeDefensiveResponseRequest r) => allowed;
        public bool Authorizes(NativeCombatEventState s, NativePendingDefensiveResponse p, NativeDefensiveResponseSettlement c) => allowed;
    }
    private static NativeCombatActivityState Actor(string policy) =>
        NativeCombatActivityResolution.Initialize("encounter", "reactor", policy).State!;
    private static NativeCombatEventState Attack(bool hit = false)
    {
        var e = NativeCombatEventResolution.Initialize("encounter").State!;
        e = NativeCombatEventResolution.Plan(e, new("open-attack", e.Revision, e.EncounterId,
            NativeCombatEventOperation.Open, "attack", Opening: new("attack", "attacker", "weapon",
                NativeCombatEventKind.Activity, "attack-evidence")), new Authority()).State!;
        if (hit)
            e = NativeCombatEventResolution.Plan(e, new("hit", e.Revision, e.EncounterId,
                NativeCombatEventOperation.Provisional, "attack", EvidenceId: "hit-evidence"), new Authority()).State!;
        return e;
    }
    private static NativeDefensiveResponseRequest Request(NativeCombatEventState e,
        NativeCombatActivityState a, bool damage = false) => new("encounter", "response", "open-response",
            e.Revision, a.Revision, a.ActorId, "attacker", damage ? "ally" : a.ActorId,
            "attack", "source", "grant", damage ? "hit-evidence" : "attack-evidence",
            damage ? NativeDefensiveEffectKind.FlatDamageReduction : NativeDefensiveEffectKind.AttackArmorClass,
            damage ? "damage" : null, "item");

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void ResponseSpendsReactionAndProducesEffectOnlyWhenSettled(string policy)
    {
        var e = Attack(); var a = Actor(policy); var r = Request(e, a);
        var started = NativeDefensiveResponseResolution.Begin(e, a, r, new Authority());
        Assert.Equal("resolved", started.Status);
        Assert.Null(started.Grant);
        Assert.False(started.Activity!.Budget.ReactionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, started.Activity.Budget.BonusActionAvailable);
        Assert.Equal(2, started.Events!.Stack.Count);
        Assert.Equal("reaction", started.Events.Stack[^1].Opening.Kind.ToString().ToLowerInvariant());
        var settled = NativeDefensiveResponseResolution.Settle(started.Events, started.Pending!,
            new("settle", started.Events.Revision, "resolved-defense", 4), new Authority());
        Assert.Equal("resolved", settled.Status);
        Assert.Equal(4, settled.Grant!.Amount);
        Assert.Equal("attack", settled.Grant.AttackEventId);
        Assert.Equal("reactor", settled.Grant.ProtectedTargetId);
        Assert.Null(settled.Activity);
        var closeCommand = new NativeCombatEventCommand("close", settled.Events!.Revision,
            "encounter", NativeCombatEventOperation.Close, "response");
        var rejectedClose = NativeCombatEventResolution.Plan(settled.Events, closeCommand, new Authority());
        Assert.Equal("invalid-input", rejectedClose.Status);
        Assert.Null(rejectedClose.State);
        var closed = NativeCombatEventResolution.Plan(settled.Events,
            closeCommand with { EvidenceId = "close-evidence" }, new Authority());
        Assert.Equal("resolved", closed.Status);
        Assert.NotNull(closed.ClosedEvent);
        Assert.Equal("response", closed.ClosedEvent!.Opening.ActivityId);
        Assert.Equal("resolved-defense", closed.ClosedEvent.ResolutionEvidenceId);
        Assert.True(closed.State!.Stack[^1].NeedsReevaluation);
        Assert.Equal("attack", closed.State.Stack[^1].Opening.ActivityId);
        Assert.Equal("invalid-timing", NativeDefensiveResponseResolution.Settle(settled.Events!,
            started.Pending!, new("again", settled.Events!.Revision, "repeat", 4), new Authority()).Status);
        Assert.False(started.Activity.Budget.ReactionAvailable);
    }

    [Fact]
    public void MitigationRequiresExactProvisionalHitAndGroupAndCanProtectAlly()
    {
        var a = Actor(NativeActionBudgetExperiment.Independent); var e = Attack();
        Assert.Equal("invalid-timing", NativeDefensiveResponseResolution.Begin(e, a, Request(e, a, true), new Authority()).Status);
        e = Attack(true);
        var r = Request(e, a, true);
        Assert.Equal("invalid-timing", NativeDefensiveResponseResolution.Begin(e, a, r with { TriggerEvidenceId = "wrong" }, new Authority()).Status);
        Assert.Equal("unauthorized", NativeDefensiveResponseResolution.Begin(e, a, r, new Authority(false)).Status);
        var start = NativeDefensiveResponseResolution.Begin(e, a, r, new Authority());
        Assert.Equal("resolved", start.Status);
        var alias = NativeDefensiveResponseResolution.Settle(start.Events!, start.Pending!,
            new(r.DamageEventId!, start.Events!.Revision, "rolled-dr", 9), new Authority());
        Assert.Equal("invalid-input", alias.Status);
        Assert.Null(alias.Events);
        Assert.Null(alias.Activity);
        Assert.Null(alias.Grant);
        Assert.False(start.Activity!.Budget.ReactionAvailable);
        var settled = NativeDefensiveResponseResolution.Settle(start.Events!, start.Pending!,
            new("settle", start.Events!.Revision, "rolled-dr", 9), new Authority());
        Assert.Equal("resolved", settled.Status);
        Assert.Equal("ally", settled.Grant!.ProtectedTargetId);
        Assert.Equal("reactor", settled.Grant.ReactorId);
        Assert.Equal("damage", settled.Grant.DamageEventId);
        Assert.Equal(9, settled.Grant.Amount);
    }

    [Fact]
    public void NestedEventAndInvalidEvidenceCannotSettleResponse()
    {
        var a = Actor(NativeActionBudgetExperiment.Independent); var e = Attack();
        var start = NativeDefensiveResponseResolution.Begin(e, a, Request(e, a), new Authority());
        e = start.Events!;
        var s = new NativeDefensiveResponseSettlement("settle", e.Revision, "effect", 2);
        Assert.Equal("unauthorized", NativeDefensiveResponseResolution.Settle(e, start.Pending!, s, new Authority(false)).Status);
        Assert.Equal("invalid-input", NativeDefensiveResponseResolution.Settle(e, start.Pending!, s with { Amount = -1 }, new Authority()).Status);
        Assert.Equal("stale-revision", NativeDefensiveResponseResolution.Settle(e, start.Pending!, s with { ExpectedEventRevision = 0 }, new Authority()).Status);
        var nested = NativeCombatEventResolution.Plan(e,
            new("open-nested", e.Revision, "encounter", NativeCombatEventOperation.Open, "nested",
                Opening: new("nested", "other", "source", NativeCombatEventKind.Reaction,
                    "evidence", NativeCombatTriggerKind.Event, "response", NativeCombatEventPhase.Before,
                    "trigger", "extra-grant")), new Authority()).State!;
        Assert.Equal("invalid-timing", NativeDefensiveResponseResolution.Settle(nested, start.Pending!,
            s with { ExpectedEventRevision = nested.Revision }, new Authority()).Status);
    }
}
