using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Exact incoming-attack-scoped passive contributions. These are
/// not persistent AC, reaction grants, or an independent posture. The attack
/// authority must verify actual resolved sources and complete applicability,
/// and exclude these amounts from DefenderContributions.</summary>
public sealed record NativePassiveEquipmentDefenseGrant(string EncounterId, string AttackEventId,
    string AttackerId, string DefenderId, int ShieldBonus, int DodgeBonus, int BraceBonus,
    string? PartialDefenseOccurrenceId = null, string? BraceOccurrenceId = null);

internal sealed record NativePassiveDefenseSource(string TraitId, NativeVerifiedEquipmentItem Item,
    NativeStandardEquipmentAttackRequest Source, NativeEquipmentDefenseContext Context,
    NativeGrappleEquipmentUse Occupation);
internal sealed record NativePassiveEquipmentDefenseRequest(NativeVerifiedCombatAttackRequest Attack,
    long ExpectedActivityRevision, long ExpectedEventRevision, long ExpectedBraceRevision,
    IReadOnlyList<NativePassiveDefenseSource> Sources);
internal interface INativePassiveEquipmentDefenseAuthority : INativeGrappleEquipmentAuthority
{
    // Verify complete current passive sources (including absence), actual
    // equipped items and grip, willing matching Shield Wall ally/adjacency
    // and selected applicable shield, absence of shield for Nimble Duelist,
    // current Brace support/expiration, exact incoming attack and current
    // posture, applicable AC components, and nonduplicated contributions.
    // No mutation, use receipt, additional posture, or reaction is created.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState defender,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeGrappleState grapples, NativeBraceState brace, NativePassiveEquipmentDefenseRequest request);
}
internal sealed record NativePassiveEquipmentDefensePlan(string Status,
    NativePassiveEquipmentDefenseGrant? Grant = null, string? Reason = null);

public sealed partial class NativeEquipmentQualifications
{
    internal NativePassiveEquipmentDefensePlan PlanPassiveEquipmentDefense(
        NativeCombatActivityState defender, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeGrappleState grapples,
        NativeBraceState brace, NativePassiveEquipmentDefenseRequest request,
        INativePassiveEquipmentDefenseAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(defender);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(brace);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativePassiveEquipmentDefensePlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(defender) || !NativeBraceResolution.Valid(brace) ||
            !NativeGrappleResolution.Valid(grapples) || events.EncounterId != defender.EncounterId ||
            grapples.EncounterId != defender.EncounterId || brace.EncounterId != defender.EncounterId ||
            brace.ActorId != defender.ActorId ||
            r.Attack is not { } attack || attack.EncounterId != defender.EncounterId ||
            attack.DefenderId != defender.ActorId || attack.DefenderPosture != defender.DefensePosture ||
            attack.PassiveEquipmentDefense is not null || attack.DefenderContributions is null ||
            attack.Training is null || attack.AttackKind is not ("melee" or "ranged") ||
            r.Sources is null || r.Sources.Count > 100 ||
            r.Sources.Any(x => x is null || x.Item is null || x.Source is null || x.Context is null ||
                x.Occupation is null || x.TraitId is not ("trait.equipment.shield-wall" or
                    "trait.equipment.nimble-duelist" or "trait.equipment.fortified-position")) ||
            r.Sources.Select(x => (x.TraitId, x.Item.HoldingId)).Distinct().Count() != r.Sources.Count)
            return Fail("invalid-input", "Exact current attack, posture and distinct passive sources required.");
        if (attack.RulesetId != catalog.RulesetId || attack.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (defender.Revision != r.ExpectedActivityRevision || events.Revision != r.ExpectedEventRevision ||
            brace.Revision != r.ExpectedBraceRevision)
            return Fail("stale-revision", "Activity, event or Brace state changed.");
        if (events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != attack.EventId ||
            frame.Opening.ActorId != attack.AttackerId || frame.Opening.SourceId != attack.SourceId ||
            frame.Opening.Kind != NativeCombatEventKind.Activity || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact unresolved incoming attack required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted attack first.");
        if (!authority.Authorizes(catalog, defender, events, projection, grapples, brace, r))
            return Fail("unauthorized", "Actual complete current passive entitlement and applicability not verified.");
        int shield = 0, dodge = 0, fortified = 0;
        foreach (var entry in r.Sources)
        {
            var context = entry.Context;
            var occupation = entry.Occupation;
            if (context.ActorId != defender.ActorId || context.ProtectedTargetId != defender.ActorId ||
                context.AttackerId != attack.AttackerId || context.AttackEventId != attack.EventId ||
                context.EventId != attack.EventId || context.Window != NativeEquipmentDefenseWindow.IncomingAttackBeforeOutcome ||
                context.MeleeAttackVerified != (attack.AttackKind == "melee") ||
                context.MeleeWeaponAttack != (attack.AttackKind == "melee" &&
                    attack.Training.Kind == NativeCombatAttackSourceKind.Weapon) ||
                occupation.ActorId != defender.ActorId || occupation.EventId != attack.EventId ||
                occupation.EncounterId != defender.EncounterId ||
                occupation.HoldingIds is not { Count: 1 } || occupation.HoldingIds[0] != entry.Item.HoldingId ||
                occupation.LimbIds is null || occupation.LimbIds.Count != entry.Source.HandsUsed)
                return Fail("invalid-input", "Passive source must bind the exact current attack and equipment use.");
            var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, occupation, authority);
            if (available.Status != "resolved")
                return Fail(available.Status, available.Reason ?? "Required equipment or limbs unavailable.");
            var staged = StageDefensiveMastery(projection, entry.Item, entry.Source, entry.TraitId, context);
            if (staged.Status != "staged")
                return Fail(staged.Status, "Passive source not eligible.");
            if (staged.RequiredActivity is not null || staged.Use is not null || staged.TargetId != defender.ActorId ||
                staged.AttackEventId != attack.EventId || staged.HoldingId != entry.Item.HoldingId ||
                staged.HoldingRevision != entry.Item.Revision)
                return Fail("invalid-input", "Only exact passive contributions may enter this receiver.");
            // Staging just resolved the component from this immutable catalog.
            // Bind its source and effect here, rather than decode its amount twice.
            switch (entry.TraitId, staged.Effect)
            {
                case ("trait.equipment.shield-wall", NativeEquipmentDefenseEffect.ShieldArmorClass)
                    when staged.Amount is int shieldAmount && shieldAmount > 0:
                    // The owner identifies the actual applicable equipped
                    // shield and verifies any number of qualifying allies.
                    if (shield != 0)
                        return Fail("adjudication-required", "Select the applicable shield rather than combining shields.");
                    shield = shieldAmount;
                    break;
                case ("trait.equipment.nimble-duelist", NativeEquipmentDefenseEffect.DodgeArmorClass)
                    when staged.Amount is int dodgeAmount && dodgeAmount > 0 &&
                    defender.DefensePosture?.Mode == NativeDefensePostureMode.Partial:
                    if (dodge != 0)
                        return Fail("adjudication-required", "Multiple eligible weapon contributions require composition.");
                    dodge = dodgeAmount;
                    break;
                case ("trait.equipment.fortified-position", NativeEquipmentDefenseEffect.BraceArmorClass)
                    when staged.Amount is int fortifiedAmount && fortifiedAmount > 0 &&
                    brace.Occurrence is not null && attack.AttackKind == "melee":
                    if (fortified != 0)
                        return Fail("adjudication-required", "Multiple eligible Brace contributions require composition.");
                    fortified = fortifiedAmount;
                    break;
                default:
                    return Fail("ineligible", "Exact live posture and authored passive effect required.");
            }
        }
        if (shield != 0 && dodge != 0)
            return Fail("invalid-input", "Nimble Duelist requires absence of a shield.");
        return new("resolved", new(attack.EncounterId, attack.EventId, attack.AttackerId, attack.DefenderId,
            shield, dodge, fortified, dodge == 0 ? null : defender.DefensePosture!.Id,
            fortified == 0 ? null : brace.Occurrence!.Id));
    }
}
