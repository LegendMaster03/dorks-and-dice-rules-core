namespace RulesCore.Mechanics;

public enum NativeEquipmentManeuverKind { Disarm, Sunder }
public enum NativeHeldItemGrip { Ordinary, TwoHanded, Loose }
public enum NativeDisarmDisposition { Drop, Take }

/// <summary>Exact selected source and roll facts. The shared weapon training
/// formula is used for ordinary weapons. Other attacks (e.g. unarmed) require
/// a separately verified resolved attack bonus, never inferred weapon training.
/// </summary>
public sealed record NativeEquipmentManeuverRoll(string EventId,
    int FirstDie, int? SecondDie, bool AdvantageGranted = false,
    bool DisadvantageGranted = false, bool Emphasis = false,
    NativeCombatAttackTraining? Training = null, int? VerifiedOtherAttackBonus = null,
    int CriticalThreatMinimum = 20);

public sealed record NativeEquipmentManeuverRequest(string EventId, long ExpectedActivityRevision,
    string EncounterId, string ActorId, string TargetId, string ItemOccurrenceId,
    string SourceId, string AttackSequenceId, NativeEquipmentManeuverKind Kind,
    NativeEquipmentManeuverRoll Attack, NativeEquipmentManeuverRoll? Defense = null,
    NativeHeldItemGrip Grip = NativeHeldItemGrip.Ordinary,
    bool TargetIsNaturalOrIntegrated = false, bool Secured = false,
    bool AttackerUnarmed = false, bool CanTakePossession = false,
    NativeDisarmDisposition? Disposition = null, int? ObjectArmorClass = null,
    NativeObjectDamageInput? ObjectDamage = null);

/// <summary>Receiver-owned object or component occurrence and revision.
/// The object's owner supplies AC, applicable durability/material mitigation,
/// exact damage grouping and any critical settlement evidence. This is not
/// a creature HP record, a durability model, or permission to damage an item.</summary>
public sealed record NativeObjectDamageInput(string EventId, string ObjectOccurrenceId,
    long ExpectedObjectRevision, int IncomingDamage, int DamageModificationPercent = 0,
    IReadOnlyList<int>? ApplicableDamageReduction = null, string? CriticalEvidenceId = null);
public sealed record NativeObjectDamageHandoff(string EncounterId, string AttackEventId,
    string DamageEventId, string SourceId, string ItemOccurrenceId, long ExpectedObjectRevision,
    int FinalDamage, string? CriticalEvidenceId);
public sealed record NativeItemPossessionHandoff(string ItemOccurrenceId, string PreviousHolderId,
    string? NewHolderId, NativeDisarmDisposition Disposition);

public interface INativeEquipmentManeuverAuthority : INativeCombatActivityAuthority
{
    /// <summary>Verify actual source and entitlement, exact reachable item,
    /// current equipment/grip/security/anatomy, attack training or separately
    /// resolved other-source modifier, condition/posture/roll-mode grants,
    /// actual dice and critical settlement, object AC and mitigation,
    /// item receiver and revision, physical possession, event ordering
    /// and non-replay. Commit item changes through the actual equipment/object
    /// owner, with resources and event receipts; no creature HP spillover.</summary>
    bool Authorizes(NativeCombatActivityState activity, NativeEquipmentManeuverRequest request);
}

public sealed record NativeEquipmentManeuverPlan(string Status,
    NativeCombatActivityState? ActivityState = null, bool? Succeeded = null,
    int? AttackTotal = null, int? DefenseTotal = null,
    NativeItemPossessionHandoff? Possession = null, NativeObjectDamageHandoff? Damage = null,
    string? Reason = null);

public static class NativeEquipmentManeuverResolution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativeEquipmentManeuverPlan Fail(string status, string reason) => new(status, Reason: reason);
    internal static bool ValidRoll(NativeEquipmentManeuverRoll? roll) =>
        roll is not null && Id(roll.EventId) &&
        (roll.Training is null) != (roll.VerifiedOtherAttackBonus is null) &&
        roll.CriticalThreatMinimum is >= 2 and <= 20;
    internal static (string Status, int? Total, int? Face) Roll(NativeEquipmentManeuverRoll roll,
        bool gripAdvantage = false, bool gripDisadvantage = false)
    {
        bool advantage = roll.AdvantageGranted || gripAdvantage;
        bool disadvantage = roll.DisadvantageGranted || gripDisadvantage;
        if (roll.Emphasis && (advantage || disadvantage)) return ("adjudication-required", null, null);
        var mode = roll.Emphasis ? NativeRollMode.Emphasis : advantage == disadvantage ? NativeRollMode.Normal :
            advantage ? NativeRollMode.Advantage : NativeRollMode.Disadvantage;
        var selected = NativeRolls.Resolve(mode, roll.FirstDie, roll.SecondDie);
        if (selected.Status != "resolved" || selected.Selected is not int face)
            return (selected.Status, null, null);
        int bonus;
        if (roll.Training is not null)
        {
            var training = NativeCombatAttackModifiers.Resolve(roll.Training);
            if (training.Status != "resolved" || training.AttackBonus is not int b)
                return (training.Status, null, null);
            bonus = b;
        }
        else bonus = roll.VerifiedOtherAttackBonus!.Value;
        long total = (long)face + bonus;
        return total is < int.MinValue or > int.MaxValue
            ? ("invalid-input", null, null) : ("resolved", (int)total, face);
    }

    public static NativeEquipmentManeuverPlan Plan(NativeCombatActivityState activity,
        NativeEquipmentManeuverRequest r, INativeEquipmentManeuverAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(authority);
        bool disarm = r.Kind == NativeEquipmentManeuverKind.Disarm;
        if (!Enum.IsDefined(r.Kind) || !Id(r.EventId) || !Id(r.EncounterId) || !Id(r.ActorId) ||
            !Id(r.TargetId) || r.ActorId == r.TargetId || !Id(r.ItemOccurrenceId) ||
            !Id(r.SourceId) || !Id(r.AttackSequenceId) || !Enum.IsDefined(r.Grip) ||
            activity.EncounterId != r.EncounterId || activity.ActorId != r.ActorId ||
            !ValidRoll(r.Attack) || r.Attack.EventId == r.EventId ||
            (disarm ? !ValidRoll(r.Defense) || r.Defense!.EventId == r.EventId ||
                r.Defense.EventId == r.Attack.EventId || r.ObjectArmorClass is not null || r.ObjectDamage is not null
                : r.Defense is not null || r.Grip != NativeHeldItemGrip.Ordinary ||
                r.Disposition is not null || r.AttackerUnarmed || r.CanTakePossession ||
                r.ObjectArmorClass is null))
            return Fail("invalid-input", "Exact item and maneuver evidence required.");
        if (activity.Revision != r.ExpectedActivityRevision)
            return Fail("stale-revision", "Activity state changed.");
        if (!authority.Authorizes(activity, r))
            return Fail("unauthorized", "Exact item, attack and current evidence were not verified.");
        if (disarm && r.TargetIsNaturalOrIntegrated)
            return Fail("ineligible", "Ordinary Disarm does not release natural weapons or integrated components.");
        if (r.Secured || !disarm && r.TargetIsNaturalOrIntegrated)
            return Fail("adjudication-required", "Resolve securing or component-specific procedure first.");
        var a = Roll(r.Attack);
        if (a.Status != "resolved") return Fail(a.Status, "Attacking roll unresolved.");
        // Partial Defense applies even to an attack replacement; the source
        // input excludes this separately tracked activity penalty.
        long attackLong = (long)a.Total!.Value + (activity.DefensePosture?.Mode == NativeDefensePostureMode.Partial ? -4 : 0);
        if (attackLong is < int.MinValue or > int.MaxValue) return Fail("invalid-input", "Attack total out of range.");
        int attack = (int)attackLong;
        int? defense = null;
        bool success;
        NativeItemPossessionHandoff? possession = null;
        NativeObjectDamageHandoff? damage = null;
        if (disarm)
        {
            var opposed = ResolveDisarmComparison(r.ActorId, r.TargetId, r.ItemOccurrenceId,
                attack, a.Face!.Value, r.Attack.CriticalThreatMinimum, r.Defense!, r.Grip,
                r.AttackerUnarmed, r.CanTakePossession, r.Disposition);
            if (opposed.Status != "resolved" || opposed.Succeeded is not bool won)
                return opposed;
            success = won;
            defense = opposed.DefenseTotal;
            possession = opposed.Possession;
        }
        else
        {
            defense = r.ObjectArmorClass;
            bool critical = a.Face == 20 || a.Face >= r.Attack.CriticalThreatMinimum && attack >= defense;
            if (a.Face == 1)
                return Fail("adjudication-required", "Resolve the critical failure before item damage.");
            success = a.Face == 20 || attack >= defense;
            if (success)
            {
                var input = r.ObjectDamage;
                if (input is null || !Id(input.EventId) || input.EventId == r.EventId ||
                    input.EventId == r.Attack.EventId || input.ObjectOccurrenceId != r.ItemOccurrenceId ||
                    input.ExpectedObjectRevision < 0 || (critical ? !Id(input.CriticalEvidenceId) : input.CriticalEvidenceId is not null))
                    return Fail(critical ? "critical-resolution-required" : "invalid-input", "Exact object damage and applicable critical settlement required.");
                var mitigated = NativeCombatDamageResolver.Resolve(new("verified-object", "verified-object",
                    input.IncomingDamage, input.DamageModificationPercent, input.ApplicableDamageReduction));
                if (mitigated.Status != "resolved" || mitigated.FinalDamage is not int final)
                    return Fail(mitigated.Status, mitigated.Reason ?? "Object mitigation unresolved.");
                damage = new(r.EncounterId, r.Attack.EventId, input.EventId, r.SourceId,
                    r.ItemOccurrenceId, input.ExpectedObjectRevision, final, input.CriticalEvidenceId);
            }
            else if (r.ObjectDamage is not null)
                return Fail("invalid-input", "A missed item attack does not authorize damage.");
        }
        var paid = NativeCombatActivityResolution.Plan(activity,
            new(r.EventId, activity.Revision, r.EncounterId, r.ActorId, activity.TurnId, r.SourceId,
                NativeCombatActivityKind.ReplaceAttack, NativeCombatPayment.AttackSlot,
                AttackSequenceId: r.AttackSequenceId), authority);
        if (paid.Status != "resolved" || paid.State is not { } next)
            return Fail(paid.Status, paid.Reason ?? "Attack replacement payment rejected.");
        return new("resolved", next, success, attack, defense, possession, damage);
    }

    // The ordinary replacement and the verified damaging-hit rider share
    // this comparison. The latter supplies the actual settled attack total
    // and natural face, not a new roll or a second posture adjustment.
    internal static NativeEquipmentManeuverPlan ResolveDisarmComparison(string actorId,
        string targetId, string itemId, int attackTotal, int naturalFace, int threatMinimum,
        NativeEquipmentManeuverRoll defenseRoll, NativeHeldItemGrip grip, bool unarmed,
        bool canTake, NativeDisarmDisposition? disposition)
    {
        if (!Id(actorId) || !Id(targetId) || actorId == targetId || !Id(itemId) ||
            naturalFace is < 1 or > 20 || threatMinimum is < 2 or > 20 ||
            !Enum.IsDefined(grip) || !ValidRoll(defenseRoll))
            return Fail("invalid-input", "Exact opposed Disarm roll and held item required.");
        var b = Roll(defenseRoll, grip == NativeHeldItemGrip.TwoHanded, grip == NativeHeldItemGrip.Loose);
        if (b.Status != "resolved") return Fail(b.Status, "Defending roll unresolved.");
        if (naturalFace == 1 || b.Face == 1 || naturalFace >= threatMinimum ||
            b.Face >= defenseRoll.CriticalThreatMinimum || attackTotal == b.Total)
            return Fail("adjudication-required", "Disarm tie and critical handling remain unresolved.");
        bool success = attackTotal > b.Total;
        NativeItemPossessionHandoff? possession = null;
        if (success)
        {
            if (disposition is not { } selected || !Enum.IsDefined(selected) ||
                selected == NativeDisarmDisposition.Take && (!unarmed || !canTake))
                return Fail("invalid-input", "Exact permitted possession disposition required.");
            possession = new(itemId, targetId, selected == NativeDisarmDisposition.Take ? actorId : null, selected);
        }
        else if (disposition is not null)
            return Fail("invalid-input", "Failed Disarm retains the held item.");
        return new("resolved", Succeeded: success, AttackTotal: attackTotal,
            DefenseTotal: b.Total, Possession: possession);
    }
}
