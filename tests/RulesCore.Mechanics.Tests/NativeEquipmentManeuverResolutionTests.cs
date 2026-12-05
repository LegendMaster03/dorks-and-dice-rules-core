using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeEquipmentManeuverResolutionTests
{
    private sealed class Authority(bool allow = true) : INativeEquipmentManeuverAuthority
    {
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => allow;
        public bool Authorizes(NativeCombatActivityState a, NativeEquipmentManeuverRequest c) => allow;
    }
    private static NativeCombatActivityState Activity()
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", NativeActionBudgetExperiment.Independent).State!;
        a = NativeCombatActivityResolution.Plan(a, new("start", a.Revision, a.EncounterId, a.ActorId,
            "turn", "initiative", NativeCombatActivityKind.StartTurn), new Authority()).State!;
        return NativeCombatActivityResolution.Plan(a, new("sequence", a.Revision, a.EncounterId, a.ActorId,
            a.TurnId, "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), new Authority()).State!;
    }
    private static NativeEquipmentManeuverRoll Weapon(string id, int first, int? second = null) =>
        new(id, first, second, Training: new(NativeProficiencyPlaytest.PolicyId, [new("class", 12)],
            NativeCombatAttackSourceKind.Weapon, 2, 0, NativeCombatWeaponQualification.Proficient));
    private static NativeEquipmentManeuverRequest Disarm(NativeCombatActivityState a) =>
        new("attempt", a.Revision, a.EncounterId, a.ActorId, "target", "item", "source", "sequence",
            NativeEquipmentManeuverKind.Disarm, Weapon("attacker-roll", 15), Weapon("defender-roll", 10),
            Disposition: NativeDisarmDisposition.Drop);
    private static NativeEquipmentManeuverPlan Plan(NativeCombatActivityState a, NativeEquipmentManeuverRequest c) =>
        NativeEquipmentManeuverResolution.Plan(a, c, new Authority());

    [Fact]
    public void DisarmUsesWeaponTrainingAndChangesOnlyExactPossession()
    {
        var a = Activity(); var c = Disarm(a);
        var r = Plan(a, c);
        Assert.Equal("resolved", r.Status);
        Assert.Equal(20, r.AttackTotal);
        Assert.Equal(15, r.DefenseTotal);
        Assert.Equal("item", r.Possession!.ItemOccurrenceId);
        Assert.Null(r.Possession.NewHolderId);
        Assert.Null(r.Damage);
        Assert.Equal(0, r.ActivityState!.AttackSequences[0].Remaining);
        var take = Plan(a, c with { AttackerUnarmed = true, CanTakePossession = true,
            Attack = new("unarmed", 15, null, VerifiedOtherAttackBonus: 5), Disposition = NativeDisarmDisposition.Take });
        Assert.Equal("actor", take.Possession!.NewHolderId);
        Assert.Equal("invalid-input", Plan(a, c with { Disposition = NativeDisarmDisposition.Take }).Status);
    }

    [Fact]
    public void GripGrantsCombineWithIndependentRollModeGrants()
    {
        var a = Activity(); var c = Disarm(a);
        var r = Plan(a, c with { Grip = NativeHeldItemGrip.TwoHanded, Defense = Weapon("defender-roll", 10, 18),
            Disposition = null });
        Assert.False(r.Succeeded);
        Assert.Null(r.Possession);
        Assert.Equal(0, r.ActivityState!.AttackSequences[0].Remaining);
        r = Plan(a, c with { Grip = NativeHeldItemGrip.Loose, Defense = Weapon("defender-roll", 10, 18) });
        Assert.True(r.Succeeded);
        r = Plan(a, c with { Grip = NativeHeldItemGrip.TwoHanded,
            Defense = Weapon("defender-roll", 10) with { DisadvantageGranted = true } });
        Assert.True(r.Succeeded);
    }

    [Fact]
    public void DisarmPendingCasesDoNotInventAResult()
    {
        var a = Activity(); var c = Disarm(a);
        Assert.Equal("adjudication-required", Plan(a, c with { Defense = Weapon("defender-roll", 15) }).Status);
        Assert.Equal("adjudication-required", Plan(a, c with { Attack = Weapon("attacker-roll", 20) }).Status);
        Assert.Equal("adjudication-required", Plan(a, c with { Secured = true }).Status);
        Assert.Equal("ineligible", Plan(a, c with { TargetIsNaturalOrIntegrated = true }).Status);
        Assert.Equal("unauthorized", NativeEquipmentManeuverResolution.Plan(a, c, new Authority(false)).Status);
    }

    [Fact]
    public void SunderUsesItemAcAndSharedMitigationWithoutCreatureHp()
    {
        var a = Activity();
        var c = Disarm(a) with { Kind = NativeEquipmentManeuverKind.Sunder, Defense = null,
            Disposition = null, ObjectArmorClass = 18, ObjectDamage = new("damage", "item", 7, 20, 50, [3]) };
        var r = Plan(a, c);
        Assert.Equal("resolved", r.Status);
        Assert.Equal(7, r.Damage!.FinalDamage);
        Assert.Equal(7L, r.Damage.ExpectedObjectRevision);
        Assert.Equal("item", r.Damage.ItemOccurrenceId);
        Assert.Null(r.Possession);
        var miss = Plan(a, c with { ObjectArmorClass = 25, ObjectDamage = null });
        Assert.False(miss.Succeeded);
        Assert.Null(miss.Damage);
        Assert.Equal("invalid-input", Plan(a, c with { ObjectDamage = c.ObjectDamage! with { ObjectOccurrenceId = "other" } }).Status);
        Assert.Equal("rounding-unresolved", Plan(a, c with { ObjectDamage = c.ObjectDamage! with { IncomingDamage = 3 } }).Status);
        Assert.Equal("critical-resolution-required", Plan(a, c with { Attack = Weapon("attacker-roll", 20) }).Status);
        Assert.Equal("resolved", Plan(a, c with { Attack = Weapon("attacker-roll", 20),
            ObjectDamage = c.ObjectDamage! with { CriticalEvidenceId = "critical" } }).Status);
    }
}
