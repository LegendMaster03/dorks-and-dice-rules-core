using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeGrappleResolutionTests
{
    private sealed class Authority(bool allowed = true, bool hasThrowGrant = true) : INativeGrappleAuthority
    {
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand c) => allowed;
        public NativeGrappleCapabilityGrant? LoadCapability(NativeGrappleState s, NativeCombatActivityState a,
            NativeGrappleCommand c) => hasThrowGrant ? ThrowGrant(s, a, c) : null;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => allowed;
        public bool Authorizes(NativePhysicalContestRequest c) => allowed;
    }
    private static NativeGrappleCapabilityGrant ThrowGrant(NativeGrappleState s, NativeCombatActivityState a,
        NativeGrappleCommand c) => new("fixture-throw", s.EncounterId, c.ActorId, c.TargetId,
            c.SourceId, c.EventId, c.HoldId, c.Operation, s.Revision, a.Revision);

    private static NativeCombatActivityState Activity(string actor, bool attack = true,
        string policy = NativeActionBudgetExperiment.Independent)
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", actor, policy).State!;
        a = NativeCombatActivityResolution.Plan(a, new("start", a.Revision, a.EncounterId, actor,
            "turn", "initiative", NativeCombatActivityKind.StartTurn), new Authority()).State!;
        if (attack)
            a = NativeCombatActivityResolution.Plan(a, new("sequence", a.Revision, a.EncounterId, actor,
                a.TurnId, "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction,
                AttackCapacityGrants: [new("extra", 6)]), new Authority()).State!;
        return a;
    }
    private static NativePhysicalContestRequest Contest(string actor, string target, bool win = true,
        bool skill = false, string actorSize = "size.medium", string targetSize = "size.medium") =>
        new("encounter", "contest", "grapple", skill ? NativePhysicalContestKind.EscapeArtist : NativePhysicalContestKind.Grapple,
            new(actor, actorSize, win ? 18 : 10, 0, 0, 0, skill ? null : 0, skill ? 0 : null),
            new(target, targetSize, 10, 0, 0, 0, 0));
    private static NativeGrappleCommand Command(NativeGrappleState s, NativeCombatActivityState a,
        NativeGrappleOperation op, string target, string hold = "hold", bool win = true)
    {
        bool start = op == NativeGrappleOperation.Initiate;
        bool skill = op is NativeGrappleOperation.EscapeArtist or NativeGrappleOperation.EscapePinArtist;
        bool check = start || skill || op is NativeGrappleOperation.Pin or NativeGrappleOperation.Throw or
            NativeGrappleOperation.EscapeForce or NativeGrappleOperation.EscapePinForce;
        return new("event-" + s.Revision, s.Revision, a.Revision, a.ActorId, target, "grapple", op, hold,
            LimbId: start ? "hand" : null, AttackSequenceId: check && !skill ? "sequence" : null,
            Contest: check ? Contest(a.ActorId, target, win, skill) : null,
            Contact: start ? new("touch", true) : null, ThrowDistance: op == NativeGrappleOperation.Throw ? 5 : null,
            PinActivatedAtSeconds: op == NativeGrappleOperation.Pin ? 12 : null);
    }
    private static NativeGrapplePlan Apply(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand c)
    {
        var r = NativeGrappleResolution.Plan(s, a, c, new Authority());
        Assert.Equal("resolved", r.Status);
        return r;
    }

    [Fact]
    public void TouchMissAndContestTieSpendOneAttackWithoutEstablishingHold()
    {
        var s = NativeGrappleResolution.Initialize("encounter"); var a = Activity("a");
        var c = Command(s, a, NativeGrappleOperation.Initiate, "b");
        var miss = Apply(s, a, c with { Contact = new("touch", false), Contest = null });
        Assert.False(miss.Succeeded);
        Assert.Empty(miss.State!.Holds);
        Assert.Equal(5, miss.ActivityState!.AttackSequences[0].Remaining);
        var tie = Apply(s, a, c with { Contest = Contest("a", "b", false) });
        Assert.False(tie.Succeeded);
        Assert.Empty(tie.Conditions!);
        Assert.Equal(5, tie.ActivityState!.AttackSequences[0].Remaining);
    }

    [Fact]
    public void IndependentReciprocalHoldsOccupyOnlyTheirOwnLimbsAndReleaseExactSource()
    {
        var s = NativeGrappleResolution.Initialize("encounter"); var a = Activity("a"); var b = Activity("b");
        var r = Apply(s, a, Command(s, a, NativeGrappleOperation.Initiate, "b"));
        Assert.Equal(new NativeGrappleConditionChange("b", "condition.grappled", "hold", true), Assert.Single(r.Conditions!));
        s = r.State!; a = r.ActivityState!;
        var duplicate = NativeGrappleResolution.Plan(s, a, Command(s, a, NativeGrappleOperation.Initiate, "c", "other"), new Authority());
        Assert.Equal("unavailable", duplicate.Status);
        r = Apply(s, b, Command(s, b, NativeGrappleOperation.Initiate, "a", "reciprocal"));
        s = r.State!;
        Assert.Equal(2, s.Holds.Count);
        r = Apply(s, a, Command(s, a, NativeGrappleOperation.Release, "b"));
        Assert.Equal("reciprocal", Assert.Single(r.State!.Holds).Id);
        Assert.Equal(new NativeGrappleConditionChange("b", "condition.grappled", "hold", false), Assert.Single(r.Conditions!));
    }

    [Fact]
    public void PinAndEscapePinPreserveUnderlyingHoldAndOtherSources()
    {
        var s = new NativeGrappleState("encounter", 0, [new("hold", "a", "b", "hand"), new("other", "c", "b", "hand")]);
        var a = Activity("a"); var b = Activity("b", false);
        var r = Apply(s, a, Command(s, a, NativeGrappleOperation.Pin, "b"));
        Assert.True(r.State!.Holds[0].Pinned);
        Assert.Equal(new NativePinActivation("event-0", "grapple", 12), r.State.Holds[0].Pin);
        Assert.Equal("condition.pinned", Assert.Single(r.Conditions!).ConditionId);
        s = r.State!;
        Assert.Equal("ineligible", NativeGrappleResolution.Plan(s, b,
            Command(s, b, NativeGrappleOperation.EscapeArtist, "a"), new Authority()).Status);
        var forceActor = Activity("b");
        Assert.Equal("ineligible", NativeGrappleResolution.Plan(s, forceActor,
            Command(s, forceActor, NativeGrappleOperation.EscapeForce, "a"), new Authority()).Status);
        r = Apply(s, b, Command(s, b, NativeGrappleOperation.EscapePinArtist, "a"));
        Assert.False(r.State!.Holds[0].Pinned);
        Assert.Equal(2, r.State.Holds.Count);
        Assert.False(r.ActivityState!.PrimaryActionAvailable);
        Assert.Equal(new NativeGrappleConditionChange("b", "condition.pinned", "hold", false), Assert.Single(r.Conditions!));
    }

    [Fact]
    public void ForceEscapeAndThrowSettleOnlyTheSelectedHold()
    {
        var s = new NativeGrappleState("encounter", 0, [new("hold", "a", "b", "hand"), new("other", "c", "b", "hand")]);
        var a = Activity("a"); var b = Activity("b");
        var escaped = Apply(s, b, Command(s, b, NativeGrappleOperation.EscapeForce, "a"));
        Assert.Equal("other", Assert.Single(escaped.State!.Holds).Id);
        var denied = NativeGrappleResolution.Plan(s, a, Command(s, a, NativeGrappleOperation.Throw, "b"),
            new Authority(hasThrowGrant: false));
        Assert.Equal("ineligible", denied.Status);
        Assert.Null(denied.ActivityState);
        Assert.Null(denied.State);
        var r = Apply(s, a, Command(s, a, NativeGrappleOperation.Throw, "b"));
        Assert.Equal("other", Assert.Single(r.State!.Holds).Id);
        Assert.Equal(5m, r.Position!.Distance);
        Assert.False(r.Position.MoveTogether);
        Assert.Contains(r.Conditions!, x => x.ConditionId == "condition.prone" && x.Add);
        var failed = Apply(s, a, Command(s, a, NativeGrappleOperation.Throw, "b", win: false));
        Assert.False(failed.Succeeded);
        Assert.Equal(2, failed.State!.Holds.Count);
        Assert.Null(failed.Position);
    }

    [Fact]
    public void HeldMovementUsesSharedBudgetAndAutomaticBreakDoesNotSpendActivity()
    {
        var s = new NativeGrappleState("encounter", 0, [new("hold", "a", "b", "hand", true)]);
        var a = Activity("a");
        var move = Command(s, a, NativeGrappleOperation.MoveHeld, "b") with
            { Movement = new("size.medium", "size.small", 5, 5, 30) };
        var r = Apply(s, a, move);
        Assert.Equal(10m, r.ActivityState!.MovementSpent);
        Assert.True(r.Position!.MoveTogether);
        var multiple = s with { Holds = [s.Holds[0], new("other", "c", "b", "hand")] };
        Assert.Equal("adjudication-required", NativeGrappleResolution.Plan(multiple, a, move, new Authority()).Status);
        var broken = Apply(s, a, Command(s, a, NativeGrappleOperation.Break, "b") with
            { BreakCause = NativeGrappleBreakCause.BeyondReach });
        Assert.Empty(broken.State!.Holds);
        Assert.Equal(a, broken.ActivityState);
        Assert.Equal(2, broken.Conditions!.Count);
    }

    [Fact]
    public void InitiationSizeAndExactAuthorityAreRequired()
    {
        var s = NativeGrappleResolution.Initialize("encounter"); var a = Activity("a");
        var c = Command(s, a, NativeGrappleOperation.Initiate, "b");
        Assert.Equal("unauthorized", NativeGrappleResolution.Plan(s, a, c, new Authority(false)).Status);
        Assert.Equal("stale-revision", NativeGrappleResolution.Plan(s, a, c with { ExpectedRevision = 1 }, new Authority()).Status);
        Assert.Equal("ineligible", NativeGrappleResolution.Plan(s, a, c with
            { Contest = Contest("a", "b", actorSize: "size.medium", targetSize: "size.huge") }, new Authority()).Status);
        Assert.Equal("invalid-input", NativeGrappleResolution.Plan(s, a, c with
            { Contest = Contest("a", "other") }, new Authority()).Status);
    }

    private sealed class ExecutionAuthority : INativeGrapplePositionExecutionAuthority,
        INativeCombatTimedRollAuthority, INativeCombatTimedContestAuthority, INativeContactReplacementAuthority,
        INativePinCastingAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleBoundaryState s, NativePinSpeechRequest r) => Receive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleBoundaryState s, NativePinCastingRequest r) => Receive;
        public bool AuthorizesContactReplacement(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeGrappleState g, NativeCombatEventState e, NativeContactReplacementRequest r) => true;
        public bool CanReceiveContactReplacementAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeGrappleState g, NativeCombatEventState e, NativeContactReplacementRequest r,
            NativeContactReplacementPlan p) => Receive;
        public bool AuthorizesHistoricalContactReplacement(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativeContactReplacementCommitment p) => true;
        internal NativeManeuverHistoricalEvidence? History { get; set; }
        internal bool Receive { get; set; } = true;
        internal bool AllowPosition { get; set; } = true;
        public bool AuthorizesPosition(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeGrappleState g, NativeConditionOccurrenceSnapshot s, NativeCombatEventState e,
            NativeGrappleExecutionRequest r, NativeGrapplePlan p) => AllowPosition;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand c) => true;
        public NativeGrappleCapabilityGrant? LoadCapability(NativeGrappleState s, NativeCombatActivityState a,
            NativeGrappleCommand c) => ThrowGrant(s, a, c);
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => true;
        public bool Authorizes(NativePhysicalContestRequest c) => true;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext context, NativeCombatActivityState a,
            NativeCombatActivityState b, long revision, NativeCombatEventState e) => true;
        public NativeManeuverHistoricalEvidence? Load(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            NativeCombatEventState e, IReadOnlyList<NativeCombatActivityState> activities, long revision,
            NativeGrappleExecutionRequest r) => History;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeGrappleState g, NativeConditionOccurrenceSnapshot s, NativeCombatEventState e,
            IReadOnlyList<NativeCombatActivityState> activities, long revision,
            NativeGrappleExecutionRequest r, NativeGrappleExecutionPlan p) => Receive;
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => true;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedRollRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedRollRequest r, NativeCombatTimedRollPlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, long ar, long br, NativeCombatTimedContestRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, long ar, long br, NativeCombatTimedContestRequest r, NativeCombatTimedContestPlan p) => true;
    }

    private static NativeCatalogSnapshot Catalog()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var root = Path.Combine(dir.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "conditions.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        throw new InvalidOperationException("Native catalog unavailable.");
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeGrappleOperation.Initiate, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeGrappleOperation.Initiate, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeGrappleOperation.Pin, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeGrappleOperation.Pin, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeGrappleOperation.EscapeForce, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeGrappleOperation.EscapeForce, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeGrappleOperation.EscapeArtist, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeGrappleOperation.EscapeArtist, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeGrappleOperation.EscapePinForce, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeGrappleOperation.EscapePinForce, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeGrappleOperation.EscapePinArtist, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeGrappleOperation.EscapePinArtist, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeGrappleOperation.Release, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeGrappleOperation.Throw, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeGrappleOperation.Throw, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeGrappleOperation.Initiate, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeGrappleOperation.Initiate, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeGrappleOperation.Pin, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeGrappleOperation.Pin, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeGrappleOperation.EscapeForce, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeGrappleOperation.EscapeForce, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeGrappleOperation.EscapeArtist, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeGrappleOperation.EscapeArtist, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeGrappleOperation.EscapePinForce, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeGrappleOperation.EscapePinForce, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeGrappleOperation.EscapePinArtist, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeGrappleOperation.EscapePinArtist, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeGrappleOperation.Release, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeGrappleOperation.Throw, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeGrappleOperation.Throw, true)]
    public void ReceiveActualGrappleAttemptAndExactDirectionalConditions(string policy, NativeGrappleOperation op, bool win)
    {
        var c = Catalog();
        bool initiate = op == NativeGrappleOperation.Initiate;
        bool release = op == NativeGrappleOperation.Release;
        bool skill = op is NativeGrappleOperation.EscapeArtist or NativeGrappleOperation.EscapePinArtist;
        bool escape = skill || op is NativeGrappleOperation.EscapeForce or NativeGrappleOperation.EscapePinForce;
        bool pinned = op is NativeGrappleOperation.EscapePinForce or NativeGrappleOperation.EscapePinArtist ||
            release;
        var a = Activity(escape ? "b" : "a", !skill && !release, policy);
        var b = Activity(escape ? "a" : "b", false, policy);
        var third = Activity("c", false, policy);
        var g = new NativeGrappleState("encounter", 0, initiate ?
            [new("other", "c", "b", "hand")] :
            [new("hold", "a", "b", "hand", pinned), new("other", "c", "b", "hand")]);
        var roots = g.Holds.SelectMany(h => h.Pinned ?
            new[] { new NativeConditionOccurrence(h.HeldId, "condition.grappled", h.Id),
                new NativeConditionOccurrence(h.HeldId, "condition.pinned", h.Id) } :
            new[] { new NativeConditionOccurrence(h.HeldId, "condition.grappled", h.Id) }).ToArray();
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0, roots);
        var command = Command(g, a, op, b.ActorId, win: win);
        if (initiate && !win) command = command with { Contact = new("touch", false), Contest = null };
        var e = new NativeCombatEventState("encounter", 1,
            [new(new(command.EventId, a.ActorId, command.SourceId, NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.Before)]);
        var authority = new ExecutionAuthority();
        NativeCombatEventCommand Provisional(string receipt) => new(receipt + "-checkpoint", e.Revision,
            "encounter", NativeCombatEventOperation.Provisional, command.EventId, EvidenceId: receipt);
        NativeCombatTimedActivityScope Scope(string actor) => new(c.RulesetId, c.Fingerprint, actor + "-effects", 0, []);
        NativeCombatTimedRollPlan? contact = null;
        NativeCombatTimedContestPlan? contest = null;
        string? receipt = null;
        if (initiate)
        {
            receipt = "touch";
            var attack = new NativeVerifiedCombatAttackRequest("encounter", command.EventId, a.ActorId, b.ActorId,
                command.SourceId, c.RulesetId, c.Fingerprint, "melee", "size.medium", "size.medium",
                new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon, 6, 0,
                    NativeCombatWeaponQualification.Proficient), win ? 15 : 2, null, NativeDefenseProfile.Touch,
                new Dictionary<string, int>());
            contact = NativeCombatTimedRoll.Plan(c, a, e, 0, new(a.ActorId + "-effects", 0, receipt,
                new("encounter", receipt, a.ActorId, NativeEquipmentTimedUseKind.Attack, [], AttackTargetId: b.ActorId),
                Provisional(receipt), a.Revision, Attack: attack), authority);
            Assert.Equal("ready-for-owner-commit", contact.Status);
            Assert.Equal(win, contact.Attack!.Attack!.Hit);
            e = contact.Events!;
        }
        if (command.Contest is { } check)
        {
            receipt = "contest-roll";
            contest = NativeCombatTimedContest.Plan(c, a, b, e, 0, 0,
                new(check, Scope(a.ActorId), Scope(b.ActorId),
                    new(a.ActorId, skill ? "dexterity" : "strength", check.Initiator.NaturalFace, null, []),
                    new(b.ActorId, "strength", check.Opponent.NaturalFace, null, []),
                    a.Revision, b.Revision, receipt, Provisional(receipt)), authority);
            Assert.Equal("ready-for-owner-commit", contest.Status);
            Assert.Equal(win, contest.Contest!.Succeeded);
            e = contest.Events!;
        }
        authority.History = new(contact, contest);
        var cp = new NativeCombatEventCommand("complete", e.Revision, "encounter",
            NativeCombatEventOperation.Resolve, command.EventId, EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed);
        var mapping = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "mapping", 4,
            new(a.ActorId, "combatant-model.standard", "size.medium"),
            new(b.ActorId, "combatant-model.complex", "size.medium"),
            new(b.ActorId, b.ActorId, NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth, b.ActorId, 0));
        var r = new NativeGrappleExecutionRequest(mapping, command, cp, conditions.Revision, receipt,
            win ? "condition-change" : null);
        NativeGrappleExecutionPlan Plan(NativeGrappleExecutionRequest request, NativeCombatEventState? state = null) =>
            NativeGrappleExecution.Plan(c, a, b, g, conditions, state ?? e, [a, b, third], 4, request, authority);
        var result = Plan(r);
        if (op == NativeGrappleOperation.Throw && win)
        {
            Assert.Equal("receiver-required", result.Status);
            Assert.Null(result.Grapple);
            Assert.Null(result.Envelope);
            var path = new NativeGrapplePositionEvidence("position-owner", 7, "settled", 5, null,
                [new("other", 5, 5, 10, 5, "other-reach", "break-other")], "reach-condition");
            var moving = r with { Position = path };
            var thrown = Plan(moving);
            Assert.Equal("ready-for-owner-commit", thrown.Status);
            Assert.Empty(thrown.Grapple!.State!.Holds);
            Assert.Equal(new NativeConditionOccurrence("b", "condition.prone", command.EventId),
                Assert.Single(thrown.Conditions!.Snapshot!.Roots));
            Assert.Contains(new NativeConditionOccurrence("b", "condition.grappled", "other"),
                thrown.PrimaryConditions!.Snapshot!.Roots);
            Assert.Equal(2, thrown.Conditions.Snapshot.Revision);
            Assert.Equal(2, thrown.Grapple.State.Revision);
            Assert.Equal(5m, thrown.Position!.Movement.Distance);
            Assert.Equal(NativeCombatMovementCause.ForcedDisplacement, thrown.Position.TargetCause);
            Assert.Null(thrown.Position.ActorCause);
            Assert.Equal(5, thrown.Grapple.ActivityState!.AttackSequences[0].Remaining);
            Assert.Equal(0m, thrown.Grapple.ActivityState.MovementSpent);
            Assert.Equal("break-other", Assert.Single(thrown.BreakReceiptIds!));
            Assert.Contains("reach-condition", thrown.Envelope!.NewReceiptIds);
            Assert.Contains("condition-change", thrown.Envelope.NewReceiptIds);
            Assert.DoesNotContain("contest-roll", thrown.Envelope.NewReceiptIds);
            Assert.Contains(thrown.Envelope.Revisions, x => x == new NativeCombatExecutionRevision("position", "position-owner", 7, 8));
            Assert.Contains(thrown.Envelope.Revisions, x => x.Domain == "activity" && x.OwnerId == "c" &&
                x.ExpectedRevision == x.CandidateRevision);
            Assert.Equal("adjudication-required", Plan(moving with { Position = path with { HoldReach = [] } }).Status);
            Assert.Equal("invalid-input", Plan(moving with { Position = path with { ActualDistance = 4 } }).Status);
            Assert.Equal("invalid-input", Plan(moving with { Position = path with { ActorPathEvidenceId = "actor-path" } }).Status);
            Assert.Equal("invalid-input", Plan(moving with { Position = path with {
                HoldReach = [path.HoldReach[0] with { BreakEventId = "contest-roll" }] } }).Status);
            authority.AllowPosition = false;
            Assert.Equal("unauthorized", Plan(moving).Status);
            authority.AllowPosition = true;
            authority.Receive = false;
            var rejected = Plan(moving);
            Assert.Equal("owner-transaction-unavailable", rejected.Status);
            Assert.Null(rejected.Position);
            Assert.Null(rejected.PrimaryConditions);
            Assert.Null(rejected.Conditions);
            Assert.Null(rejected.Grapple);
            Assert.Null(rejected.Envelope);
            return;
        }
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(win, result.Grapple!.Succeeded);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Contains("other", result.Grapple.State!.Holds.Select(h => h.Id));
        Assert.Null(result.Grapple.Position);
        Assert.Contains(command.EventId, result.Envelope!.NewReceiptIds);
        Assert.DoesNotContain("touch", result.Envelope.NewReceiptIds);
        Assert.DoesNotContain("contest", result.Envelope.NewReceiptIds);
        Assert.DoesNotContain("contest-roll", result.Envelope.NewReceiptIds);
        Assert.DoesNotContain("hold", result.Envelope.NewReceiptIds);
        Assert.DoesNotContain(result.Envelope.Revisions, x => x.Domain == "timed-effects");
        if (skill) Assert.False(result.Grapple.ActivityState!.PrimaryActionAvailable);
        else if (release) Assert.True(result.Grapple.ActivityState!.PrimaryActionAvailable);
        else Assert.Equal(5, result.Grapple.ActivityState!.AttackSequences[0].Remaining);
        if (!win)
        {
            Assert.Null(result.Conditions);
            Assert.Equal(g.Holds.ToArray(), result.Grapple.State.Holds.ToArray());
        }
        else
        {
            Assert.Contains(new NativeConditionOccurrence("b", "condition.grappled", "other"), result.Conditions!.Snapshot!.Roots);
            bool retained = initiate || op == NativeGrappleOperation.Pin ||
                op is NativeGrappleOperation.EscapePinForce or NativeGrappleOperation.EscapePinArtist;
            Assert.Equal(retained, result.Grapple.State.Holds.Any(h => h.Id == "hold"));
            Assert.Equal(retained, result.Conditions.Snapshot.Roots.Contains(
                new NativeConditionOccurrence("b", "condition.grappled", "hold")));
            Assert.Equal(op == NativeGrappleOperation.Pin, result.Conditions.Snapshot.Roots.Contains(
                new NativeConditionOccurrence("b", "condition.pinned", "hold")));
            Assert.Equal("invalid-input", Plan(r with { ConditionEventId = null }).Status);
        }
        Assert.Equal("stale-revision", Plan(r with { ExpectedConditionRevision = 1 }).Status);
        Assert.Equal("duplicate-event", Plan(r with { Checkpoint = cp with {
            CommandId = release ? "opening" : receipt + "-checkpoint" } }).Status);
        authority.Receive = false;
        var denied = Plan(r);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Envelope);
        Assert.Null(denied.Grapple);
        Assert.Null(denied.Conditions);
        Assert.Null(denied.Events);
        authority.Receive = true;
        Assert.Equal("invalid-timing", Plan(r with {
            Checkpoint = cp with { ExpectedRevision = result.Events.Revision } }, result.Events).Status);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true)]
    public void ActualHoldLifecycleRetainsIndependentSourcesAndClaimsEachAttemptOnce(string policy, bool prepay)
    {
        var c = Catalog();
        var a = Activity("a", true, policy);
        var b = Activity("b", false, policy);
        var third = NativeCombatActivityResolution.Initialize("encounter", "c", policy).State!;
        var g = new NativeGrappleState("encounter", 0, [new("other", "c", "b", "hand")]);
        var otherRoot = new NativeConditionOccurrence("b", "condition.grappled", "other");
        var heldRoot = new NativeConditionOccurrence("b", "condition.grappled", "hold");
        var pinnedRoot = new NativeConditionOccurrence("b", "condition.pinned", "hold");
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0, [otherRoot]);
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        var authority = new ExecutionAuthority();
        var claims = new HashSet<string>(StringComparer.Ordinal);
        void Claim(NativeCombatExecutionEnvelope envelope) =>
            Assert.All(envelope.NewReceiptIds, id => Assert.True(claims.Add(id)));
        void Advance(NativeCombatEventCommand command)
        {
            var planned = NativeCombatEventResolution.Plan(events, command, authority);
            Assert.Equal("resolved", planned.Status);
            Assert.True(claims.Add(command.CommandId));
            events = planned.State!;
        }
        NativeCombatTimedActivityScope Scope(string actor) =>
            new(c.RulesetId, c.Fingerprint, actor + "-effects", 0, []);
        void Attempt(NativeGrappleOperation operation, bool escape = false)
        {
            var actor = escape ? b : a;
            var target = escape ? a : b;
            bool moveHeld = operation == NativeGrappleOperation.MoveHeld;
            var command = Command(g, actor, operation, target.ActorId);
            if (moveHeld) command = command with { Movement = new("size.medium", "size.medium", 5, 5, 30) };
            string id = command.EventId;
            if (command.Contact is { } touch) command = command with { Contact = touch with { EventId = id + "-touch" } };
            if (command.Contest is { } contest) command = command with { Contest = contest with { EventId = id + "-contest" } };
            Advance(new("open-" + id, events.Revision, "encounter", NativeCombatEventOperation.Open,
                id, new(id, actor.ActorId, command.SourceId, NativeCombatEventKind.Activity, "opening-" + id)));
            NativeCombatEventCommand Provisional(string receipt) => new(receipt + "-checkpoint",
                events.Revision, "encounter", NativeCombatEventOperation.Provisional, id, EvidenceId: receipt);
            var mapping = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "mapping", 4,
                new(actor.ActorId, "combatant-model.standard", "size.medium"),
                new(target.ActorId, "combatant-model.complex", "size.medium"),
                new(target.ActorId, target.ActorId, NativeCombatTargetKind.Creature,
                    NativeCombatDamageReceiverKind.OrdinaryHealth, target.ActorId, 0));
            NativeContactReplacementCommitment? paidReplacement = null;
            if (prepay && operation == NativeGrappleOperation.Initiate)
            {
                var declaration = new NativeContactReplacementRequest(NativeContactReplacementKind.Grapple,
                    mapping, new(id, actor.Revision, "encounter", actor.ActorId, actor.TurnId,
                        command.SourceId, NativeCombatActivityKind.ReplaceAttack, NativeCombatPayment.AttackSlot,
                        AttackSequenceId: command.AttackSequenceId), Provisional(id + "-paid"),
                    g.Revision, command.HoldId, command.LimbId);
                var paid = NativeContactReplacement.Plan(c, actor, target, g, events, 4, declaration, authority);
                Assert.Equal("ready-for-owner-commit", paid.Status);
                Claim(paid.Commitment!.Envelope);
                paidReplacement = paid.Commitment;
                actor = paid.Activity!;
                a = actor;
                command = command with { ExpectedActivityRevision = actor.Revision };
                events = paid.Events!;
                Assert.Equal(5, Assert.Single(actor.AttackSequences).Remaining);
            }
            NativeCombatTimedRollPlan? contact = null;
            NativeCombatTimedContestPlan? contested = null;
            string? historical = null;
            if (command.Contact is { } contactRequest)
            {
                historical = contactRequest.EventId;
                var attack = new NativeVerifiedCombatAttackRequest("encounter", id, actor.ActorId, target.ActorId,
                    command.SourceId, c.RulesetId, c.Fingerprint, "melee", "size.medium", "size.medium",
                    new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon, 6, 0,
                        NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Touch,
                    new Dictionary<string, int>());
                contact = NativeCombatTimedRoll.Plan(c, actor, events, 0, new(actor.ActorId + "-effects", 0, historical,
                    new("encounter", historical, actor.ActorId, NativeEquipmentTimedUseKind.Attack, [], AttackTargetId: target.ActorId),
                    Provisional(historical), actor.Revision, Attack: attack, PaidReplacement: paidReplacement), authority);
                Assert.Equal("ready-for-owner-commit", contact.Status);
                Assert.True(contact.Attack!.Attack!.Hit);
                Claim(contact.Envelope!);
                events = contact.Events!;
            }
            if (command.Contest is { } check)
            {
                historical = id + "-contest-roll";
                contested = NativeCombatTimedContest.Plan(c, actor, target, events, 0, 0,
                    new(check, Scope(actor.ActorId), Scope(target.ActorId),
                        new(actor.ActorId, escape ? "dexterity" : "strength", check.Initiator.NaturalFace, null, []),
                        new(target.ActorId, "strength", check.Opponent.NaturalFace, null, []),
                        actor.Revision, target.Revision, historical, Provisional(historical)), authority);
                Assert.Equal("ready-for-owner-commit", contested.Status);
                Assert.True(contested.Contest!.Succeeded);
                Claim(contested.Envelope!);
                events = contested.Events!;
            }
            authority.History = new(contact, contested, PaidReplacement: paidReplacement);

            var request = new NativeGrappleExecutionRequest(mapping, command,
                new("complete-" + id, events.Revision, "encounter", NativeCombatEventOperation.Resolve,
                    id, EvidenceId: "settled-" + id, Outcome: NativeCombatEventOutcome.Completed),
                conditions.Revision, historical, moveHeld ? null : "conditions-" + id,
                Position: moveHeld ? new("position-owner", 4, "settled-" + id, 5, "actor-path-" + id,
                    [new("hold", 5, 5, 5, 5, "hold-reach"), new("other", 5, 5, 5, 5, "other-reach")]) : null);
            NativeGrappleExecutionPlan Plan(NativeGrappleExecutionRequest r) =>
                NativeGrappleExecution.Plan(c, escape ? b : a, escape ? a : b, g, conditions,
                    events, [a, b, third], 4, r, authority);
            void Reject(string status, NativeGrappleExecutionPlan candidate)
            {
                Assert.Equal(status, candidate.Status);
                Assert.Null(candidate.Envelope);
                Assert.Null(candidate.Grapple);
                Assert.Null(candidate.Conditions);
                Assert.Null(candidate.Events);
            }
            if (paidReplacement is not null)
            {
                var saved = authority.History!;
                authority.History = saved with { PaidReplacement = null };
                Reject("invalid-input", Plan(request));
                authority.History = saved;
            }
            if (moveHeld)
            {
                Reject("receiver-required", Plan(request with { Position = null }));
                Reject("adjudication-required", Plan(request with { Position = request.Position! with {
                    HoldReach = [request.Position.HoldReach[0]] } }));
                Reject("reevaluation-required", Plan(request with { Position = request.Position! with {
                    HoldReach = [request.Position.HoldReach[0],
                        new("other", 5, 5, 10, 5, "other-exit", "other-break")],
                    ReachConditionEventId = "remove-other" } }));
            }
            else Reject("duplicate-event", Plan(request with { ConditionEventId = "other" }));
            Reject("duplicate-event", Plan(request with
                { Checkpoint = request.Checkpoint with { CommandId = "other" } }));
            authority.Receive = false;
            Reject("owner-transaction-unavailable", Plan(request));
            authority.Receive = true;
            var accepted = Plan(request);
            Assert.Equal("ready-for-owner-commit", accepted.Status);
            Assert.True(accepted.Grapple!.Succeeded);
            Claim(accepted.Envelope!);
            if (escape) b = accepted.Grapple.ActivityState!;
            else a = accepted.Grapple.ActivityState!;
            g = accepted.Grapple.State!;
            conditions = accepted.Conditions?.Snapshot ?? conditions;
            if (moveHeld)
            {
                Assert.Null(accepted.Conditions);
                Assert.True(accepted.Position!.Movement.MoveTogether);
                Assert.Equal(NativeCombatMovementCause.ForcedDisplacement, accepted.Position.TargetCause);
                Assert.Equal(10m, a.MovementSpent);
                Assert.Equal(0m, b.MovementSpent);
                Assert.Contains(new NativeCombatExecutionRevision("position", "position-owner", 4, 5),
                    accepted.Envelope!.Revisions);
            }
            events = accepted.Events!;
            Reject("stale-revision", Plan(request));
            Advance(new("close-" + id, events.Revision, "encounter", NativeCombatEventOperation.Close,
                id, EvidenceId: "closed-" + id));
            Assert.Empty(events.Stack);
            Assert.Contains(otherRoot, conditions.Roots);
            Assert.Contains(g.Holds, h => h.Id == "other");
        }
        Attempt(NativeGrappleOperation.Initiate);
        Assert.Contains(heldRoot, conditions.Roots);
        Assert.Equal(5, Assert.Single(a.AttackSequences).Remaining);
        Attempt(NativeGrappleOperation.Pin);
        Assert.Contains(pinnedRoot, conditions.Roots);
        Assert.Equal(4, Assert.Single(a.AttackSequences).Remaining);
        var pin = g.Holds.Single(h => h.Id == "hold").Pin!;
        var speech = new NativePinSpeechRequest("encounter", "b", "cast", g.Revision, conditions.Revision,
            [new("hold", pin.EventId, "a", "b", false, "election")]);
        var cast = new NativePinCastingRequest(speech, "spell.bless", 1, true, false, false, null);
        NativePinCastingPlan CheckCast(NativePinCastingRequest r) =>
            NativeGrapplePinCasting.Plan(c, new(g, conditions), r, authority);
        Assert.Equal("evidence-required", CheckCast(cast with { Speech = speech with { Elections = [] } }).Status);
        Assert.Equal("ineligible", CheckCast(cast with { RequiresSomatic = true }).Status);
        Assert.Equal("ineligible", CheckCast(cast with { Speech = speech with {
            Elections = [speech.Elections[0] with { ElectsSilence = true }] } }).Status);
        var requirement = CheckCast(cast);
        Assert.Equal("check-required", requirement.Status);
        Assert.Equal(21, requirement.Check!.Dc);
        Assert.Equal(new NativePinCastingActivation("hold", pin.EventId), Assert.Single(requirement.Check.Activations!));
        Attempt(NativeGrappleOperation.MoveHeld);
        Assert.Equal("stale-revision", CheckCast(cast).Status);
        cast = cast with { Speech = speech with { ExpectedGrappleRevision = g.Revision,
            ExpectedConditionRevision = conditions.Revision } };
        Assert.Equal("check-required", CheckCast(cast).Status);
        Assert.Contains(pinnedRoot, conditions.Roots);
        Attempt(NativeGrappleOperation.EscapePinArtist, escape: true);
        Assert.Equal("stale-revision", CheckCast(cast).Status);
        cast = cast with { Speech = cast.Speech with { ExpectedGrappleRevision = g.Revision,
            ExpectedConditionRevision = conditions.Revision, Elections = [] } };
        Assert.Equal("resolved", CheckCast(cast).Status);
        Assert.Null(CheckCast(cast).Check);
        Assert.Contains(heldRoot, conditions.Roots);
        Assert.DoesNotContain(pinnedRoot, conditions.Roots);
        Assert.False(b.PrimaryActionAvailable);
        Attempt(NativeGrappleOperation.Release);
        Assert.Equal("other", Assert.Single(g.Holds).Id);
        Assert.Equal(otherRoot, Assert.Single(conditions.Roots));
        Assert.Equal(4, Assert.Single(a.AttackSequences).Remaining);
        Assert.Equal(10m, a.MovementSpent);
        Assert.Equal(0m, b.MovementSpent);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, "size.medium", 10)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "size.medium", 10)]
    [InlineData(NativeActionBudgetExperiment.Independent, "size.tiny", 5)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "size.tiny", 5)]
    public void HeldMovementReceivesJointPathWithoutSpendingHeldCreatureMovement(string policy, string targetSize, int cost)
    {
        var c = Catalog();
        var a = Activity("a", false, policy);
        var b = Activity("b", false, policy);
        var g = new NativeGrappleState("encounter", 0, [new("hold", "a", "b", "hand", true)]);
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 0,
            [new("b", "condition.grappled", "hold"), new("b", "condition.pinned", "hold")]);
        var command = Command(g, a, NativeGrappleOperation.MoveHeld, "b") with {
            Movement = new("size.medium", targetSize, 5, 5, 30)
        };
        var e = new NativeCombatEventState("encounter", 1,
            [new(new(command.EventId, a.ActorId, command.SourceId, NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.Before)]);
        var cp = new NativeCombatEventCommand("complete", e.Revision, "encounter",
            NativeCombatEventOperation.Resolve, command.EventId, EvidenceId: "target-path", Outcome: NativeCombatEventOutcome.Completed);
        var mapping = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "mapping", 4,
            new(a.ActorId, "combatant-model.standard", "size.medium"),
            new(b.ActorId, "combatant-model.complex", targetSize),
            new(b.ActorId, b.ActorId, NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth, b.ActorId, 0));
        var path = new NativeGrapplePositionEvidence("position-owner", 4, "target-path", 5, "actor-path",
            [new("hold", 5, 5, 5, 5, "joint-reach")]);
        var r = new NativeGrappleExecutionRequest(mapping, command, cp, conditions.Revision, Position: path);
        var authority = new ExecutionAuthority { History = new() };
        NativeGrappleExecutionPlan Plan(NativeGrappleExecutionRequest request, NativeGrappleState? state = null,
            NativeCombatEventState? events = null) =>
            NativeGrappleExecution.Plan(c, a, b, state ?? g, conditions, events ?? e, [a, b], 4, request, authority);
        var result = Plan(r);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal((decimal)cost, result.Grapple!.ActivityState!.MovementSpent);
        Assert.True(result.Grapple.ActivityState.PrimaryActionAvailable);
        Assert.True(result.Position!.Movement.MoveTogether);
        Assert.Equal(NativeCombatMovementCause.OwnMovementOrAction, result.Position.ActorCause);
        Assert.Equal(NativeCombatMovementCause.ForcedDisplacement, result.Position.TargetCause);
        Assert.Equal("hold", Assert.Single(result.Grapple.State!.Holds).Id);
        Assert.True(result.Grapple.State.Holds[0].Pinned);
        Assert.Null(result.Conditions);
        Assert.Empty(result.BreakReceiptIds!);
        Assert.Equal(0m, b.MovementSpent);
        Assert.Contains(result.Envelope!.Revisions, x => x == new NativeCombatExecutionRevision("position", "position-owner", 4, 5));
        Assert.Contains("actor-path", result.Envelope.NewReceiptIds);
        Assert.Contains("target-path", result.Envelope.NewReceiptIds);
        var third = Activity("c", false, policy);
        var multi = g with { Holds = [g.Holds[0], new("other", "c", "b", "hand")] };
        var multiConditions = conditions with { Roots = [.. conditions.Roots, new("b", "condition.grappled", "other")] };
        NativeGrappleExecutionPlan Multi(NativeGrapplePositionEvidence evidence) =>
            NativeGrappleExecution.Plan(c, a, b, multi, multiConditions, e, [a, b, third], 4,
                r with { Position = evidence }, authority);
        var compatible = path with { HoldReach = [path.HoldReach[0], new("other", 5, 5, 5, 5, "other-reach")] };
        var moved = Multi(compatible);
        Assert.Equal("ready-for-owner-commit", moved.Status);
        Assert.Equal(2, moved.Grapple!.State!.Holds.Count);
        Assert.Equal((decimal)cost, moved.Grapple.ActivityState!.MovementSpent);
        Assert.Empty(moved.BreakReceiptIds!);
        Assert.Equal("adjudication-required", Multi(path).Status);
        var conflict = Multi(compatible with {
            HoldReach = [path.HoldReach[0], new("other", 5, 5, 10, 5, "other-exit", "other-break")],
            ReachConditionEventId = "remove-other" });
        Assert.Equal("reevaluation-required", conflict.Status);
        Assert.Null(conflict.Envelope);
        Assert.Null(conflict.Grapple);
        Assert.Equal("receiver-required", Plan(r with { Position = null }).Status);
        Assert.Equal("invalid-input", Plan(r with { Position = path with { ActorPathEvidenceId = "target-path" } }).Status);
        Assert.Equal("invalid-input", Plan(r with { Command = command with {
            Movement = command.Movement! with { HeldSizeId = "size.large" } } }).Status);
        Assert.Equal("adjudication-required", Plan(r with { Position = path with { HoldReach = [] } }).Status);
        Assert.Equal("reevaluation-required", Plan(r with { Position = path with {
            HoldReach = [new("hold", 5, 5, 10, 5, "reach-exit", "break")], ReachConditionEventId = "remove" } }).Status);
        Assert.Equal("reevaluation-required", Plan(r, events: e with {
            Stack = [e.Stack[0] with { NeedsReevaluation = true }] }).Status);
        authority.Receive = false;
        var denied = Plan(r);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Grapple);
        Assert.Null(denied.Position);
        Assert.Null(denied.Events);
    }
}
