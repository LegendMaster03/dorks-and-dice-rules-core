using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCombatActivityResolutionTests
{
    private sealed class Authority(bool allowed = true) : INativeCombatActivityAuthority
    {
        public bool Authorizes(NativeCombatActivityState state, NativeCombatActivityCommand command) => allowed;
    }
    private sealed class TraitCostAuthority(NativeCatalogSnapshot catalog,
        string traitId = "trait.npc-escape-artist", string targetId = "activity.disengage") :
        INativeActivityCostTraitAuthority
    {
        public bool Authorizes(NativeCombatActivityState state, NativeCombatActivityCommand command) => true;
        public NativeActivityCostTraitEvidence? ResolveActivityCostTrait(
            NativeCombatActivityState state, NativeCombatActivityCommand command) =>
            state.ActorId == "actor" && command.SourceId == "disengage-occurrence" ?
                new(catalog, traitId, targetId) : null;
    }

    private static readonly Lazy<NativeCatalogSnapshot> Catalog = new(() =>
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "RulesCore.slnx")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
                    Path.Combine(directory.FullName, "data", "rulesets"), "first-party-001"));
        throw new InvalidOperationException("Rules Core checkout not found.");
    });

    private static NativeCombatActivityState Initial(string policy = NativeActionBudgetExperiment.Independent) =>
        Assert.IsType<NativeCombatActivityState>(NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State);
    private static NativeCombatActivityCommand Command(NativeCombatActivityState s, NativeCombatActivityKind kind,
        NativeCombatPayment payment = NativeCombatPayment.None) =>
        new("event-" + s.Revision, s.Revision, s.EncounterId, s.ActorId, s.TurnId, "verified-source", kind, payment);
    private static NativeCombatActivityState Apply(NativeCombatActivityState s, NativeCombatActivityCommand c)
    {
        var result = NativeCombatActivityResolution.Plan(s, c, new Authority());
        Assert.Equal("resolved", result.Status);
        return Assert.IsType<NativeCombatActivityState>(result.State);
    }
    private static NativeCombatActivityState Start(NativeCombatActivityState s, string turn = "turn-1") =>
        Apply(s, Command(s, NativeCombatActivityKind.StartTurn) with { TurnId = turn });
    private static NativeCombatActivityState End(NativeCombatActivityState s) =>
        Apply(s, Command(s, NativeCombatActivityKind.EndTurn));
    private static void Reject(NativeCombatActivityState s, NativeCombatActivityCommand c, string status, bool authorized = true)
    {
        var result = NativeCombatActivityResolution.Plan(s, c, new Authority(authorized));
        Assert.Equal(status, result.Status);
        Assert.Null(result.State);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void PrimaryActionSubstitutesWithoutSpendingBonusOrReaction(string policy)
    {
        var s = Start(Initial(policy));
        s = Apply(s, Command(s, NativeCombatActivityKind.BonusActivity, NativeCombatPayment.PrimaryAction));
        Assert.False(s.PrimaryActionAvailable);
        Assert.True(s.Budget.BonusActionAvailable);
        Assert.True(s.Budget.ReactionAvailable);
        Reject(s, Command(s, NativeCombatActivityKind.Action, NativeCombatPayment.BonusAction), "invalid-payment");
        s = Apply(s, Command(s, NativeCombatActivityKind.BonusActivity, NativeCombatPayment.BonusAction));
        Assert.False(s.Budget.BonusActionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, s.Budget.ReactionAvailable);
        Reject(s, Command(s, NativeCombatActivityKind.Action, NativeCombatPayment.PrimaryAction), "unavailable");
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void VerifiedBonusDisengageUsesTheExistingPaymentAndOrdinaryDisengageState(string policy)
    {
        var s = Start(Initial(policy));
        var c = Command(s, NativeCombatActivityKind.Disengage, NativeCombatPayment.BonusAction)
            with { SourceId = "disengage-occurrence" };
        var authority = new TraitCostAuthority(Catalog.Value);
        Reject(s, c, "invalid-payment"); // Ordinary activity verification alone does not prove the exception.
        Assert.Equal("invalid-payment",
            NativeCombatActivityResolution.Plan(s, c with { SourceId = "other-source" }, authority).Status);
        Assert.Equal("invalid-payment", NativeCombatActivityResolution.Plan(s, c,
            new TraitCostAuthority(Catalog.Value, traitId: "trait.npc-ambush")).Status);
        Assert.Equal("invalid-payment", NativeCombatActivityResolution.Plan(s, c,
            new TraitCostAuthority(Catalog.Value, targetId: "activity.dash")).Status);

        var result = NativeCombatActivityResolution.Plan(s, c, authority);
        Assert.Equal("resolved", result.Status);
        var next = Assert.IsType<NativeCombatActivityState>(result.State);
        Assert.True(next.Disengaged);
        Assert.True(next.PrimaryActionAvailable);
        Assert.False(next.Budget.BonusActionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, next.Budget.ReactionAvailable);
        Assert.Equal(NativeCombatTurnActivity.BonusAction, next.Activities);
        Assert.Equal(s.MovementSpent, next.MovementSpent);
        Assert.Equal(s.DashCount, next.DashCount);
        Assert.Equal("stale-revision", NativeCombatActivityResolution.Plan(next, c, authority).Status);
        Assert.Null(NativeCombatActivityResolution.Plan(next,
            Command(next, NativeCombatActivityKind.Disengage, NativeCombatPayment.BonusAction)
                with { SourceId = c.SourceId }, authority).State);
        var offTurn = End(next);
        Assert.False(offTurn.Disengaged);
        Assert.Equal("invalid-timing", NativeCombatActivityResolution.Plan(offTurn,
            Command(offTurn, NativeCombatActivityKind.Disengage, NativeCombatPayment.BonusAction)
                with { SourceId = c.SourceId }, authority).Status);

        var ordinary = Apply(s, Command(s, NativeCombatActivityKind.Disengage, NativeCombatPayment.PrimaryAction));
        Assert.True(ordinary.Disengaged);
        Assert.False(ordinary.PrimaryActionAvailable);
        Assert.True(ordinary.Budget.BonusActionAvailable);
    }

    [Fact]
    public void ActionCostOverrideCanTargetAnotherAbilityWithoutChangingTimingOrChaining()
    {
        using var authored = JsonDocument.Parse("""
            {"actionCostOverride":{"targetId":"trait.sample-ability","from":"action","to":"bonus-action"}}
            """);
        using var duplicated = JsonDocument.Parse("""
            {"actionCostOverride":{"targetId":"trait.sample-ability","from":"action","to":"bonus-action","to":"bonus-action"}}
            """);
        Assert.True(NativeActivityCostTraits.Matches(authored.RootElement, "trait.sample-ability",
            NativeCombatPayment.PrimaryAction, NativeCombatPayment.BonusAction));
        Assert.False(NativeActivityCostTraits.Matches(authored.RootElement, "trait.other-ability",
            NativeCombatPayment.PrimaryAction, NativeCombatPayment.BonusAction));
        Assert.False(NativeActivityCostTraits.Matches(authored.RootElement, "trait.sample-ability",
            NativeCombatPayment.BonusAction, NativeCombatPayment.BonusAction));
        Assert.False(NativeActivityCostTraits.Matches(authored.RootElement, "trait.sample-ability",
            NativeCombatPayment.PrimaryAction, NativeCombatPayment.Reaction));
        Assert.False(NativeActivityCostTraits.Matches(duplicated.RootElement, "trait.sample-ability",
            NativeCombatPayment.PrimaryAction, NativeCombatPayment.BonusAction));
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void AttackActionCapacityIsConsumedIndividuallyAndNotInheritedByOtherAttacks(string policy)
    {
        var s = Start(Initial(policy));
        var begin = Command(s, NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction) with { AttackCapacityGrants = [new("extra-attack", 2)] };
        s = Apply(s, begin);
        s = Apply(s, Command(s, NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot)
            with { AttackSequenceId = begin.EventId });
        s = Apply(s, Command(s, NativeCombatActivityKind.Move) with { MovementCost = 5, MovementLimit = 30 });
        s = Apply(s, Command(s, NativeCombatActivityKind.ReplaceAttack, NativeCombatPayment.AttackSlot)
            with { AttackSequenceId = begin.EventId });
        Assert.Equal(0, Assert.Single(s.AttackSequences).Remaining);
        Reject(s, Command(s, NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot)
            with { AttackSequenceId = begin.EventId }, "unavailable");
        s = Apply(s, Command(s, NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.BonusAction));
        Assert.Equal(0, Assert.Single(s.AttackSequences).Remaining);
        s = End(s);
        Assert.Empty(s.AttackSequences);
        Assert.Equal(0m, s.MovementSpent);
    }

    [Fact]
    public void CapacityUsesHighestOrdinaryGrantPlusExplicitCumulativeIncrements()
    {
        Assert.Equal(1, NativeCombatActivityResolution.ResolveAttackCapacity(null).Capacity);
        var result = NativeCombatActivityResolution.ResolveAttackCapacity(
            [new("extra-attack-a", 2), new("extra-attack-b", 3), new("extra-attack-c", 2),
             new("cumulative-a", 1, true), new("cumulative-b", 2, true)]);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(6, result.Capacity);
        Assert.Equal("invalid-input", NativeCombatActivityResolution.ResolveAttackCapacity(
            [new("same", 2), new("same", 2, true)]).Status);
        Assert.Equal("invalid-input", NativeCombatActivityResolution.ResolveAttackCapacity(
            [new("too-large", 1_000_000), new("additional", 1, true)]).Status);
    }

    [Fact]
    public void InvalidCapacityDoesNotSpendActionAndNoGrantDefaultsToOneAttack()
    {
        var s = Start(Initial());
        var begin = Command(s, NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction);
        Reject(s, begin with { AttackCapacityGrants = [new("invalid", 0)] }, "invalid-input");
        Assert.True(s.PrimaryActionAvailable);
        s = Apply(s, begin);
        Assert.Equal(1, Assert.Single(s.AttackSequences).Remaining);
    }

    [Fact]
    public void AdditionalUnrestrictedAttackActionHasItsOwnCapacityAndRequiresGrant()
    {
        var s = Start(Initial());
        var first = Command(s, NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction)
            with { AttackCapacityGrants = [new("extra-attack", 2)] };
        s = Apply(s, first);
        var second = Command(s, NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.GrantedAction)
            with { AttackCapacityGrants = [new("extra-attack", 2)], GrantedActionId = "verified-extra-action" };
        Reject(s, second with { GrantedActionId = null }, "invalid-input");
        Reject(s, second, "unauthorized", false);
        s = Apply(s, second);
        s = Apply(s, Command(s, NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot)
            with { AttackSequenceId = first.EventId });
        Assert.Equal(new[] { 1, 2 }, s.AttackSequences.Select(x => x.Remaining));
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void FullTurnRestrictionsApplyBeforeAndAfterCommitmentButNotAfterTurn(string policy)
    {
        var s = Start(Initial(policy));
        var moved = Apply(s, Command(s, NativeCombatActivityKind.Move) with { MovementCost = 1, MovementLimit = 30 });
        Reject(moved, Command(moved, NativeCombatActivityKind.FullTurnAction, NativeCombatPayment.PrimaryAction), "incompatible-activity");
        var bonus = Apply(s, Command(s, NativeCombatActivityKind.BonusActivity, NativeCombatPayment.BonusAction));
        Reject(bonus, Command(bonus, NativeCombatActivityKind.FullTurnAction, NativeCombatPayment.PrimaryAction), "incompatible-activity");
        s = Apply(s, Command(s, NativeCombatActivityKind.FullTurnAction, NativeCombatPayment.PrimaryAction));
        Assert.False(s.PrimaryActionAvailable);
        Assert.True(s.Budget.ReactionAvailable);
        Reject(s, Command(s, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction), "incompatible-activity");
        Reject(s, Command(s, NativeCombatActivityKind.Move) with { MovementCost = 1, MovementLimit = 30 }, "incompatible-activity");
        s = Apply(s, Command(s, NativeCombatActivityKind.ObjectInteraction, NativeCombatPayment.ObjectInteraction));
        s = End(s);
        Assert.Null(s.FullTurnAllowed);
        s = Apply(s, Command(s, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction));
        Assert.False(s.Budget.ReactionAvailable);
        s = Start(s, "turn-2");
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, s.Budget.BonusActionAvailable);
        Assert.True(s.PrimaryActionAvailable);
    }

    [Fact]
    public void AuthoredFullTurnMovementExceptionDoesNotGrantOrdinaryAttackCapacity()
    {
        var s = Start(Initial());
        var full = Command(s, NativeCombatActivityKind.FullTurnAction, NativeCombatPayment.PrimaryAction)
            with { FullTurnAllowed = NativeCombatTurnActivity.Movement };
        s = Apply(s, full);
        s = Apply(s, Command(s, NativeCombatActivityKind.Move) with { MovementCost = 40, MovementLimit = 60 });
        Assert.Empty(s.AttackSequences);
        var attack = Command(s, NativeCombatActivityKind.IndividualAttack);
        Reject(s, attack, "unauthorized", false);
        s = Apply(s, attack); // exact constituent attack authorized by host
        Assert.Empty(s.AttackSequences);
        Reject(s, Command(s, NativeCombatActivityKind.ObjectInteraction, NativeCombatPayment.ObjectInteraction), "incompatible-activity");
    }

    [Fact]
    public void MovementAndObjectInteractionAreSeparateFromDashAndAction()
    {
        var s = Start(Initial());
        s = Apply(s, Command(s, NativeCombatActivityKind.Move) with { MovementCost = 12.5m, MovementLimit = 30 });
        s = Apply(s, Command(s, NativeCombatActivityKind.ObjectInteraction, NativeCombatPayment.ObjectInteraction));
        Reject(s, Command(s, NativeCombatActivityKind.ObjectInteraction, NativeCombatPayment.ObjectInteraction), "unavailable");
        Reject(s, Command(s, NativeCombatActivityKind.Move) with { MovementCost = 18, MovementLimit = 30 }, "unavailable");
        s = Apply(s, Command(s, NativeCombatActivityKind.Dash, NativeCombatPayment.PrimaryAction));
        Assert.Equal(1, s.DashCount);
        s = Apply(s, Command(s, NativeCombatActivityKind.Move) with { MovementCost = 47.5m, MovementLimit = 60 });
        Assert.Equal(60m, s.MovementSpent);
        Reject(s, Command(s, NativeCombatActivityKind.ObjectInteraction, NativeCombatPayment.PrimaryAction), "unavailable");
        s = Start(End(s), "turn-2");
        Assert.Equal(0, s.DashCount);
        Assert.True(s.ObjectInteractionAvailable);
    }

    [Fact]
    public void ExactIdentityRevisionTimingAndAuthorityRequired()
    {
        var s = Start(Initial());
        var action = Command(s, NativeCombatActivityKind.Action, NativeCombatPayment.PrimaryAction);
        Reject(s, action, "unauthorized", false);
        Reject(s, action with { ActorId = "other" }, "invalid-input");
        Reject(s, action with { ExpectedRevision = 0 }, "stale-revision");
        Reject(s, action with { TurnId = "wrong" }, "invalid-timing");
        Reject(s, Command(s, NativeCombatActivityKind.StartTurn) with { TurnId = "another" }, "invalid-timing");
        Assert.True(s.PrimaryActionAvailable);
        var ended = End(s);
        Reject(ended, Command(ended, NativeCombatActivityKind.Move) with { MovementCost = 5, MovementLimit = 30 }, "invalid-timing");
        Reject(ended, Command(ended, NativeCombatActivityKind.FreeActivity), "unauthorized", false);
        Assert.False(ended.PrimaryActionAvailable);
    }

    private static NativeEffectBoundary DefenseDeadline => new("actor", "turn-2", NativeEffectBoundaryPhase.Start);

    [Fact]
    public void PartialDefenseModifiesAnExistingUnspentAttackSequenceWithoutExtraPayment()
    {
        var s = Start(Initial());
        var begin = Command(s, NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction)
            with { AttackCapacityGrants = [new("extra", 2)] };
        s = Apply(s, begin);
        var declare = Command(s, NativeCombatActivityKind.PartialDefense) with
        { DefenseAttackSequenceId = begin.EventId, DefenseDeadline = DefenseDeadline };
        s = Apply(s, declare);
        Assert.Equal(NativeDefensePostureMode.Partial, s.DefensePosture!.Mode);
        Assert.Equal(2, Assert.Single(s.AttackSequences).Remaining);
        Assert.False(s.PrimaryActionAvailable);
        s = Apply(s, Command(s, NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot)
            with { AttackSequenceId = begin.EventId });
        Assert.True(s.AttackAttemptedThisTurn);
        Assert.True(Assert.Single(s.AttackSequences).Attempted);
        s = End(s);
        Assert.Equal(NativeDefensePostureMode.Partial, s.DefensePosture!.Mode);
        s = Apply(s, Command(s, NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.Reaction));
        Assert.Equal(NativeDefensePostureMode.Partial, s.DefensePosture!.Mode);
        Reject(s, Command(s, NativeCombatActivityKind.StartTurn) with { TurnId = "turn-2" }, "expiration-required");
        s = Apply(s, Command(s, NativeCombatActivityKind.ExpireDefense) with { DefenseDeadline = DefenseDeadline });
        Assert.Null(s.DefensePosture);
        Assert.True(Start(s, "turn-2").Budget.OnTurn);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void TotalDefenseBlocksAttacksButNotMovementOrNonoffensiveReactions(string policy)
    {
        var s = Start(Initial(policy));
        s = Apply(s, Command(s, NativeCombatActivityKind.TotalDefense, NativeCombatPayment.PrimaryAction)
            with { DefenseDeadline = DefenseDeadline });
        Assert.Equal(NativeDefensePostureMode.Total, s.DefensePosture!.Mode);
        Reject(s, Command(s, NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.BonusAction), "incompatible-activity");
        Reject(s, Command(s, NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.GrantedAction)
            with { GrantedActionId = "extra" }, "incompatible-activity");
        s = Apply(s, Command(s, NativeCombatActivityKind.Move) with { MovementCost = 5, MovementLimit = 30 });
        s = End(s);
        Reject(s, Command(s, NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.Reaction), "incompatible-activity");
        s = Apply(s, Command(s, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction));
        Reject(s, Command(s, NativeCombatActivityKind.ExpireDefense)
            with { DefenseDeadline = new("actor", "wrong", NativeEffectBoundaryPhase.Start) }, "invalid-timing");
        s = Apply(s, Command(s, NativeCombatActivityKind.ExpireDefense) with { DefenseDeadline = DefenseDeadline });
        Assert.Null(s.DefensePosture);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void DefensivePosturesCannotStartAfterAnEarlierAttack(string policy)
    {
        var s = Start(Initial(policy));
        var begin = Command(s, NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction)
            with { AttackCapacityGrants = [new("extra", 2)] };
        s = Apply(s, begin);
        s = Apply(s, Command(s, NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot)
            with { AttackSequenceId = begin.EventId });
        Reject(s, Command(s, NativeCombatActivityKind.PartialDefense)
            with { DefenseAttackSequenceId = begin.EventId, DefenseDeadline = DefenseDeadline }, "invalid-timing");
        Reject(s, Command(s, NativeCombatActivityKind.TotalDefense, NativeCombatPayment.GrantedAction)
            with { GrantedActionId = "extra", DefenseDeadline = DefenseDeadline }, "incompatible-activity");
        var later = Command(s, NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.GrantedAction)
            with { GrantedActionId = "later-action" };
        s = Apply(s, later);
        Reject(s, Command(s, NativeCombatActivityKind.PartialDefense)
            with { DefenseAttackSequenceId = later.EventId, DefenseDeadline = DefenseDeadline }, "incompatible-activity");
    }
}
