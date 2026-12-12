using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Explicit, bounded authoring opt-in for a whole spell that delivers
/// one fixed self-recipient defense trait. Uses the existing spell reference,
/// duration and direct trait grant, not an inferred rule from SRD text.
/// A reviewed source and actual owner authorization are still required.</summary>
internal static class NativeMagicTraitSpellDefinition
{
    internal static NativeMagicDefinition? Read(NativeCatalogSnapshot catalog, string spellId, string definitionId)
    {
        if (!catalog.TryGetById(spellId, out var spell) || spell.Category != "spell" ||
            NativeSpellCompatibility.Read(catalog, spellId).Facts is not { Level: > 0 } facts ||
            !spell.Definition.TryGetProperty("nativeTraitDelivery", out var authored) ||
            authored.ValueKind != JsonValueKind.Object || authored.EnumerateObject().Count() != 1 ||
            !authored.TryGetProperty("definitionId", out var id) || id.ValueKind != JsonValueKind.String ||
            id.GetString() != definitionId || !NativeCreatureAdvancement.Id(definitionId) ||
            !NativeTraitGrantCatalog.TryReadGrants(spell.Definition, out var grants) || grants.Count != 1 ||
            NativeMagicTraitDamageReceiving.ReadDefense(catalog, spellId, grants[0].TraitId) is null ||
            !spell.Definition.TryGetProperty("range", out var range) || range.ValueKind != JsonValueKind.Object ||
            !range.TryGetProperty("type", out var rangeType) || rangeType.ValueKind != JsonValueKind.String ||
            rangeType.GetString() != "point" ||
            !range.TryGetProperty("distance", out var distance) || distance.ValueKind != JsonValueKind.Object ||
            distance.EnumerateObject().Count() != 1 ||
            !distance.TryGetProperty("type", out var distanceType) || distanceType.ValueKind != JsonValueKind.String ||
            distanceType.GetString() != "self" ||
            !spell.Definition.TryGetProperty("duration", out var durations) ||
            durations.ValueKind != JsonValueKind.Array || durations.GetArrayLength() != 1)
            return null;
        var duration = durations[0];
        if (duration.ValueKind != JsonValueKind.Object ||
            duration.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != duration.EnumerateObject().Count() ||
            duration.EnumerateObject().Any(p => p.Name is not ("type" or "duration" or "concentration")) ||
            !duration.TryGetProperty("type", out var kind) || kind.ValueKind != JsonValueKind.String ||
            kind.GetString() != "timed" ||
            !duration.TryGetProperty("duration", out var time) || time.ValueKind != JsonValueKind.Object ||
            time.EnumerateObject().Count() != 2 ||
            !time.TryGetProperty("type", out var unit) || unit.ValueKind != JsonValueKind.String ||
            !time.TryGetProperty("amount", out var count) || count.ValueKind != JsonValueKind.Number ||
            !count.TryGetInt32(out var amount) || amount <= 0)
            return null;
        bool concentration = false;
        if (duration.TryGetProperty("concentration", out var flag))
        {
            if (flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return null;
            concentration = flag.GetBoolean();
        }
        long seconds = (long)amount * (unit.GetString() switch { "second" => 1, "minute" => 60, "hour" => 3600, _ => 0 });
        if (seconds is < 1 or > 1_000_000 ||
            !spell.Definition.TryGetProperty("source", out var source) || source.ValueKind != JsonValueKind.Object ||
            !source.TryGetProperty("release", out var release) || release.ValueKind != JsonValueKind.String ||
            !NativeCreatureAdvancement.Id(release.GetString()) ||
            !source.TryGetProperty("pages", out var pages) || pages.ValueKind != JsonValueKind.Array ||
            pages.GetArrayLength() != 1 || pages[0].ValueKind != JsonValueKind.Number ||
            !pages[0].TryGetInt32(out var page) || page <= 0)
            return null;
        return new(definitionId, spellId, "base", release.GetString()!, page,
            facts.Level, facts.Level, 9, NativeMagicDelivery.Automatic, NativeMagicTargetKind.Self,
            new(1), [new("grant-trait", NativeMagicOutcomeKind.GrantTrait, NativeMagicTiming.Persistent,
                NativeMagicTrigger.Full, PropertyId: grants[0].TraitId)],
            Duration: new(new((int)seconds), concentration));
    }
}

public sealed record NativeLocalMagicTraitDeliveryBasis(NativeMagicLifecycleSnapshot Magic,
    NativeMagicLifecycleEvent Establishment, int TicksPerSecond,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);

/// <summary>Extension of the actual local casting/effect owner, not a new
/// grant store or authentication protocol. Verify complete current magic
/// snapshot, clock conversion, coexistence, concentration, source review,
/// existing action/payment receipts and exact atomic completion.</summary>
public interface INativeLocalMagicTraitDeliveryAuthority : INativeMagicEffectAuthority, INativeMagicalLifecycleAuthority
{
    NativeLocalMagicTraitDeliveryBasis? LoadLocalTraitDelivery(NativeCatalogSnapshot catalog,
        NativeSpellAcquisitionContext acquisition, NativeCastingRequest request, NativeMagicPersistentPlan effect);
    bool CanReceiveLocalTraitDeliveryAtomically(NativeCatalogSnapshot catalog,
        NativeSpellAcquisitionContext acquisition, NativeCastingRequest request,
        NativeLocalMagicTraitDeliveryBasis basis, NativeLocalMagicCastPlan candidate);
}

internal static class NativeLocalMagicTraitDelivery
{
    internal static NativeLocalMagicCastPlan Plan(NativeCatalogSnapshot catalog,
        NativeSpellAcquisitionContext acquisition, NativeCastingRequest request,
        NativeCompletedMagicCast cast, NativeMagicDefinition definition, NativeLocalMagicCastPlan candidate,
        INativeMagicEffectAuthority authority)
    {
        NativeLocalMagicCastPlan Fail(string reason, string status = "receiver-required") => new(status, Reason: reason);
        if (authority is not INativeLocalMagicTraitDeliveryAuthority owner ||
            candidate.Casting is not { NextEvent: { State: NativeCastingEventState.Completed, SettlementPending: false } completed } ||
            candidate.Effect is not { Persistent: { Count: 1 } plans, Targets: { Count: 1 } results } ||
            results[0] is not { DeliveryOutcome: "full", Outcomes.Count: 0 } ||
            plans[0] is not { Components: { Count: 1 } components } plan ||
            components[0] is not { Kind: NativeMagicOutcomeKind.GrantTrait, PropertyId: { } traitId } ||
            definition.TargetKind != NativeMagicTargetKind.Self ||
            NativeMagicTraitDamageReceiving.ReadDefense(catalog, cast.SpellId, traitId) is null ||
            owner.LoadLocalTraitDelivery(catalog, acquisition, request, plan) is not { } basis ||
            basis.Magic is not { } magic || !NativeMagicalPersistence.Valid(magic) ||
            magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint ||
            magic.ScopeId != cast.CasterId || basis.TicksPerSecond <= 0 ||
            basis.ReadRevisions is not { Count: > 0 and <= 100 } reads ||
            reads.Any(r => r is null || !NativeCreatureAdvancement.Id(r.Domain) ||
                !NativeCreatureAdvancement.Id(r.OwnerId) || r.ExpectedRevision < 0 ||
                r.ExpectedRevision != r.CandidateRevision) ||
            reads.Select(r => (r.Domain, r.OwnerId)).Distinct().Count() != reads.Count ||
            !reads.Any(r => r.Domain == "magic" && r.OwnerId == magic.ScopeId &&
                r.ExpectedRevision == magic.Revision))
            return Fail("Exact authorized local persistent trait receiving required.");
        long duration = (long)plan.DurationSeconds * basis.TicksPerSecond;
        if (duration <= 0 || magic.Tick > long.MaxValue - duration ||
            basis.Establishment is not { Kind: NativeMagicLifecycleEventKind.Establish,
                Establishment: { Phase: NativeMagicEffectPhase.Active } active } establish ||
            establish.ExpectedRevision != magic.Revision || establish.Tick != magic.Tick ||
            establish.ActorId != cast.CasterId || establish.EvidenceId != cast.CastId ||
            establish.ActionReceiptId is not null || establish.ActionType is not null ||
            active.CreationEventId != establish.EventId || active.EffectId != traitId ||
            active.SourceId != cast.SpellId || active.SourceOccurrenceId != cast.SourceOccurrenceId ||
            active.CasterId != cast.CasterId || active.RecipientIds is not { Count: 1 } ||
            active.RecipientIds[0] != cast.CasterId || active.PaidTier != cast.ActualTier ||
            active.EffectiveMagicalLevel != cast.EffectiveTier || active.CreatedAt != magic.Tick ||
            active.ExpiresAt != magic.Tick + duration || active.Trigger is not null ||
            active.CarrierId is not null || active.Reservation is not null ||
            active.Maintenance is null || active.Maintenance.Count != (plan.Concentration ? 1 : 0) ||
            active.Maintenance.Any(m => m is null || m.Kind != NativeMagicMaintenanceKind.Concentration ||
                m.ResponsibleActorId != cast.CasterId) ||
            new[] { establish.EventId, active.Id }.Distinct(StringComparer.Ordinal).Count() != 2 ||
            new[] { establish.EventId, active.Id }.Any(id =>
                id == cast.CastId || id == cast.GrantId || id == cast.SourceOccurrenceId ||
                id == completed.ActionClaimId || id == completed.PaymentClaimId ||
                magic.Receipts.Any(r => r.EventId == id)))
            return Fail("Exact fresh occurrence, source, recipient, duration and maintenance required.");
        var staged = NativeMagicalPersistence.Plan(magic, establish, owner);
        if (staged.Status != "resolved" || staged.Snapshot is not { } next || staged.Activation is not null)
            return Fail(staged.Reason ?? "Local effect establishment rejected.", staged.Status);
        var resolved = candidate with { Magic = next, ReadRevisions = reads.ToArray() };
        return owner.CanReceiveLocalTraitDeliveryAtomically(catalog, acquisition, request, basis, resolved)
            ? resolved : Fail("Casting payment, lifecycle and receipt require the existing atomic owner.", "owner-transaction-unavailable");
    }
}
