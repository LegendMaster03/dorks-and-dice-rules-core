using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeOffensiveFullTurnTests
{
    private sealed class Authority(bool allow = true) : INativeCombatActivityAuthority
    {
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => allow;
    }
    private static NativeCombatActivityState Start()
    {
        var s = NativeCombatActivityResolution.Initialize("encounter", "actor", NativeActionBudgetExperiment.Independent).State!;
        return Apply(s, Command(s, "start", NativeCombatActivityKind.StartTurn) with { TurnId = "turn" }).State!;
    }
    private static NativeCombatActivityCommand Command(NativeCombatActivityState s, string id,
        NativeCombatActivityKind kind, NativeCombatPayment payment = NativeCombatPayment.None) =>
        new(id, s.Revision, s.EncounterId, s.ActorId, s.TurnId, "procedure-source", kind, payment);
    private static NativeCombatActivityPlan Apply(NativeCombatActivityState s, NativeCombatActivityCommand c)
    {
        var r = NativeCombatActivityResolution.Plan(s, c, new Authority());
        Assert.Equal("resolved", r.Status);
        return r;
    }
    private static void Reject(NativeCombatActivityState s, NativeCombatActivityCommand c, string status, bool allow = true)
    {
        var r = NativeCombatActivityResolution.Plan(s, c, new Authority(allow));
        Assert.Equal(status, r.Status);
        Assert.Null(r.State);
        Assert.Null(r.OffensiveAttack);
    }
    private static NativeEffectBoundary Deadline => new("actor", "next", NativeEffectBoundaryPhase.Start);
    private static NativeCombatActivityCommand Charge(NativeCombatActivityState s) =>
        Command(s, "charge", NativeCombatActivityKind.FullTurnAction, NativeCombatPayment.PrimaryAction) with
        { OffensiveDeclaration = new(NativeOffensiveFullTurnKind.Charge, ["target"], 30, Deadline) };
    private static NativeCombatActivityCommand Attack(NativeCombatActivityState s, string id, string target, string procedure) =>
        Command(s, id, NativeCombatActivityKind.IndividualAttack) with
        { OffensiveProcedureId = procedure, OffensiveTargetId = target };

    [Fact]
    public void ChargeRequiresExactApproachAndSingleAttackAndPersistsExposure()
    {
        var s = Start();
        s = Apply(s, Charge(s)).State!;
        Assert.False(s.PrimaryActionAvailable);
        Assert.Empty(s.AttackSequences);
        Reject(s, Attack(s, "attack", "target", "charge"), "ineligible");
        var move = Command(s, "approach", NativeCombatActivityKind.Move) with
        { OffensiveProcedureId = "charge", ChargeApproach = new(40, true, true),
            MovementCost = 40, MovementLimit = 60 };
        Reject(s, move with { OffensiveProcedureId = null, ChargeApproach = null }, "incompatible-activity");
        Reject(s, move with { ChargeApproach = new(5, true, true) }, "ineligible");
        Reject(s, move with { ChargeApproach = new(40, true, false) }, "ineligible");
        Reject(s, move with { ChargeApproach = new(40, true, true, true) }, "ineligible");
        s = Apply(s, move).State!;
        Assert.Equal(40m, s.MovementSpent);
        Assert.NotNull(s.ChargeExposure);
        Reject(s, Attack(s, "wrong", "other", "charge"), "ineligible");
        var attack = Apply(s, Attack(s, "attack", "target", "charge"));
        Assert.Equal(NativeOffensiveFullTurnKind.Charge, attack.OffensiveAttack!.Kind);
        s = attack.State!;
        Reject(s, Attack(s, "second", "target", "charge"), "ineligible");
        Reject(s, move with { ExpectedRevision = s.Revision, EventId = "second-move" }, "ineligible");
        s = Apply(s, Command(s, "end", NativeCombatActivityKind.EndTurn)).State!;
        Assert.Null(s.OffensiveFullTurn);
        Assert.NotNull(s.ChargeExposure);
        Reject(s, Command(s, "start-next", NativeCombatActivityKind.StartTurn) with { TurnId = "next" }, "expiration-required");
        s = Apply(s, Command(s, "expire", NativeCombatActivityKind.ExpireChargeExposure) with
            { ChargeExposureDeadline = Deadline }).State!;
        Assert.Null(s.ChargeExposure);
    }

    [Fact]
    public void WhirlwindAttackUsesUniqueSelectedTargetsAndNoAttackActionCapacity()
    {
        var s = Start();
        var begin = Command(s, "whirlwind", NativeCombatActivityKind.FullTurnAction, NativeCombatPayment.PrimaryAction) with
        { OffensiveDeclaration = new(NativeOffensiveFullTurnKind.WhirlwindAttack, ["a", "b", "c"]) };
        Reject(s, begin with { OffensiveDeclaration = new(NativeOffensiveFullTurnKind.WhirlwindAttack, ["a", "a"]) }, "invalid-input");
        Reject(s, begin, "unauthorized", false);
        s = Apply(s, begin).State!;
        Assert.Empty(s.AttackSequences);
        var result = Apply(s, Attack(s, "attack-a", "a", "whirlwind"));
        Assert.Equal("a", result.OffensiveAttack!.TargetId);
        s = result.State!;
        Reject(s, Attack(s, "again", "a", "whirlwind"), "ineligible");
        Reject(s, Attack(s, "other", "d", "whirlwind"), "ineligible");
        Reject(s, Command(s, "unrelated", NativeCombatActivityKind.IndividualAttack), "incompatible-activity");
        s = Apply(s, Attack(s, "attack-b", "b", "whirlwind")).State!;
        s = Apply(s, Attack(s, "attack-c", "c", "whirlwind")).State!;
        Assert.Equal(3, s.OffensiveFullTurn!.AttemptedTargetIds.Count);
    }

    [Fact]
    public void CoupDeGraceProvidesOneExactConstituentAndTotalDefenseBlocksOffensiveCommitment()
    {
        var s = Start();
        var c = Command(s, "coup", NativeCombatActivityKind.FullTurnAction, NativeCombatPayment.PrimaryAction) with
        { OffensiveDeclaration = new(NativeOffensiveFullTurnKind.CoupDeGrace, ["target"]) };
        var total = s with { DefensePosture = new("defense", "other-source", NativeDefensePostureMode.Total, Deadline) };
        Reject(total, c, "incompatible-activity");
        var moved = Apply(s, Command(s, "move", NativeCombatActivityKind.Move) with { MovementCost = 5, MovementLimit = 30 }).State!;
        Reject(moved, Charge(moved), "incompatible-activity");
        s = Apply(s, c).State!;
        var result = Apply(s, Attack(s, "coup-attack", "target", "coup"));
        Assert.Equal(NativeOffensiveFullTurnKind.CoupDeGrace, result.OffensiveAttack!.Kind);
        Reject(result.State!, Attack(result.State!, "second", "target", "coup"), "ineligible");
    }
}
