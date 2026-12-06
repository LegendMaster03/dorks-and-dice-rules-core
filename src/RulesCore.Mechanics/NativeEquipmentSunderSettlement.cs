using RulesCore.Content;

namespace RulesCore.Mechanics;

// Owner-verified grouped ordinary damage excludes the separately supplied
// Shattered Steel die and Impact doubling. Object AC, mitigation and
// durability belong to the actual object owner, not creature health.
internal sealed record NativeSunderDamageComposition(int OrdinaryDamage,
    bool ImpactApplicable, NativeEquipmentOperationalContext? ShatteredSteel = null,
    int? AdditionalDieFace = null);
internal sealed record NativeEquipmentSunderRequest(NativeStandardEquipmentAttackRequest Source,
    NativeEquipmentManeuverRequest Maneuver, NativeCombatEventCommand Resolution,
    NativeGrappleEquipmentUse Occupation, NativeSunderDamageComposition? Composition = null);
internal sealed record NativeEquipmentSunderPlan(string Status,
    NativeCombatActivityState? Activity = null, NativeCombatEventState? Events = null,
    NativeEquipmentManeuverPlan? Maneuver = null, string? Reason = null);
internal interface INativeEquipmentSunderAuthority : INativeEquipmentManeuverAuthority,
    INativeCombatEventAuthority, INativeGrappleEquipmentAuthority
{
    // Verify exact source/profile, unlocked Shattered Steel entitlement, reachable
    // actual target item and current revision, object AC, target eligibility
    // for Impact (not inferred from creature classification), grouped damage
    // and die evidence without duplicate modifiers, applicable mitigation,
    // exact equipment/limb availability and non-replay. Atomically receive
    // the object handoff with the resource and event, or none.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeEquipmentSunderRequest request);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentSunderPlan PlanEquipmentSunder(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeEquipmentSunderRequest request, INativeEquipmentSunderAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentSunderPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            actor.EncounterId != grapples.EncounterId ||
            r.Source is not { DistanceFeet: >= 0 } source || CategoryOf(source.EquipmentTypeId) != "weapon" ||
            r.Maneuver is not { Kind: NativeEquipmentManeuverKind.Sunder, Attack: { Training:
                { Kind: NativeCombatAttackSourceKind.Weapon } training } roll } maneuver ||
            maneuver.EncounterId != actor.EncounterId || maneuver.ActorId != actor.ActorId ||
            maneuver.ItemOccurrenceId == item.HoldingId ||
            r.Resolution is not { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.ActivityId != maneuver.EventId ||
            !MeleeOccupationMatches(r.Occupation, actor, maneuver.EventId, item, source))
            return Fail("invalid-input", "Exact ordinary Sunder, actual melee weapon and event required.");
        if (actor.Revision != maneuver.ExpectedActivityRevision || events.Revision != checkpoint.ExpectedRevision ||
            grapples.Revision != r.Occupation.ExpectedGrappleRevision)
            return Fail("stale-revision", "Current activity, event or relationship state changed.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.Before } frame ||
            frame.Opening.ActivityId != maneuver.EventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != maneuver.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity)
            return Fail("invalid-timing", "Exact unresolved Sunder activity required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted Sunder first.");
        var receipts = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { maneuver.EventId, roll.EventId, checkpoint.CommandId }.Any(x => !ValidId(x) || !receipts.Add(x)) ||
            maneuver.ObjectDamage is { } damage && (!ValidId(damage.EventId) || !receipts.Add(damage.EventId)))
            return Fail("invalid-input", "Distinct maneuver, roll, completion and object damage receipts required.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, grapples, r))
            return Fail("unauthorized", "Actual Sunder, object and damage composition not verified.");
        var selected = ResolveVerifiedItemAttackProfile(projection, item, source);
        if (selected.Status != "resolved" || selected.Profile is not { } profile)
            return Fail(selected.Status, "Current attack profile unavailable.");
        if (!SupportedOrdinaryMeleeSource(source, profile) || profile.Training is not { } qualification ||
            qualification.Coverage.Proficient is not bool proficient ||
            training.WeaponQualification != (proficient
                ? NativeCombatWeaponQualification.Proficient : NativeCombatWeaponQualification.Nonproficient))
            return Fail("qualification-required", "Exact eligible melee profile and qualification required.");
        // Sunder against an opponent's equipment is a mastery capability, not
        // an ordinary attack replacement. Verify the actual current weapon's
        // unlocked trait even on a miss, when no damage context is present.
        if (!qualification.Traits.Traits.Any(x =>
                x.TraitId == "trait.equipment.shattered-steel" && x.Status == "available"))
            return Fail("mastery-trait-unavailable", "Sunder requires unlocked Shattered Steel on the eligible weapon.");
        var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, r.Occupation, authority);
        if (available.Status != "resolved")
            return Fail(available.Status, available.Reason ?? "Required weapon or limbs unavailable.");
        if ((maneuver.ObjectDamage is null) != (r.Composition is null))
            return Fail("invalid-input", "Exact damage composition required only with object damage.");
        if (maneuver.ObjectDamage is { } input && r.Composition is { } composition)
        {
            if (composition.OrdinaryDamage < 0 ||
                composition.ImpactApplicable && !qualification.Traits.Traits.Any(x =>
                    x.TraitId == "trait.equipment.impact" && x.Status == "available") ||
                composition.ShatteredSteel is null || composition.AdditionalDieFace is null)
                return Fail("invalid-input", "Exact eligible modifiers and grouped damage required.");
            long total = composition.OrdinaryDamage;
            if (composition.ShatteredSteel is { } context)
            {
                if (context.ActorId != actor.ActorId || context.EventId != input.EventId ||
                    context.AttackEventId != roll.EventId || context.ObjectOccurrenceId != maneuver.ItemOccurrenceId ||
                    context.ExpectedObjectRevision != input.ExpectedObjectRevision)
                    return Fail("invalid-input", "Exact Shattered Steel object and attack receipt required.");
                var staged = StageOperationalMastery(projection, item, source, "trait.equipment.shattered-steel", context);
                if (staged.Status != "staged")
                    return Fail(staged.Status, "Shattered Steel entitlement unavailable.");
                if (staged.Effect != NativeEquipmentOperationalEffect.AdditionalObjectDamageDie || staged.Amount != 1 ||
                    staged.DieSides is not int sides || composition.AdditionalDieFace is not int face ||
                    face < 1 || face > sides || staged.ProfileId != profile.ProfileId)
                    return Fail("invalid-input", "Exactly one ordinary base weapon die of the applicable size required.");
                total += face;
            }
            // Critical composition of the additional die remains unresolved.
            if (input.CriticalEvidenceId is not null && composition.ShatteredSteel is not null)
                return Fail("adjudication-required", "Critical Shattered Steel die composition is unresolved.");
            if (composition.ImpactApplicable) total *= 2;
            if (total > int.MaxValue || input.IncomingDamage != total)
                return Fail("invalid-input", "Apply eligible additional die and Impact exactly once before mitigation.");
        }
        var planned = NativeEquipmentManeuverResolution.Plan(actor, maneuver, authority);
        if (planned.Status != "resolved" || planned.ActivityState is null)
            return Fail(planned.Status, planned.Reason ?? "Sunder receiving rejected.");
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Sunder completion rejected.");
        return new("resolved", planned.ActivityState, advanced.State, planned);
    }
}
