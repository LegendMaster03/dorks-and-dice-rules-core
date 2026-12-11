using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>One source-qualified light emission, not personal perception,
/// vision range, scene geometry or a separate persistent light object.</summary>
public sealed record NativeTraitLightEmission(string OccurrenceId, string EmitterId,
    int BrightRadiusFeet, int AdditionalDimFeet);

public sealed record NativeProtectiveFlamesOccurrence(Guid CharacterId, string GrantId,
    string CastId, NativeEffectTimingOccurrence Timing);

public sealed record NativeProtectiveFlamesBasis(Guid CharacterId, long CharacterRevision,
    NativeOriginConstructionResult Origin, NativeCastingEvent Cast,
    NativeCompletedMagicCast EffectCast, NativeEffectBoundary NextEnd,
    string ScheduleOwnerId, long ScheduleRevision, string EffectOwnerId, long EffectRevision,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);

public sealed record NativeProtectiveFlamesRequest(string CastId, string OccurrenceId,
    decimal ActivatedAtSeconds, NativeCombatEventCommand Checkpoint);

public sealed record NativeProtectiveFlamesPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCombatEventState? Events = null,
    NativeProtectiveFlamesOccurrence? Occurrence = null, NativeTraitLightEmission? Light = null,
    string? Reason = null);

public interface INativeProtectiveFlamesAuthority : INativeCombatEventAuthority,
    INativeCharacterOriginBaselineAuthority
{
    // Verify actual committed cast and paid completion, applicable trait,
    // optional election, actual next logical end boundary (including Delay),
    // game-world clock, complete existing flame coverage and non-replay.
    // Repeated casts may need an existing occurrence replacement ruling;
    // do not create duplicate live retaliation entitlements.
    NativeProtectiveFlamesBasis? LoadProtectiveFlames(NativeCatalogSnapshot catalog,
        NativeCombatEventState events, NativeProtectiveFlamesRequest request);
    bool AuthorizesProtectiveFlames(NativeCatalogSnapshot catalog, NativeCombatEventState events,
        NativeProtectiveFlamesRequest request, NativeProtectiveFlamesBasis basis);
    // Receive event and effect occurrence through the existing lifecycle.
    // Verify all live occurrence replacements and claim receipts atomically.
    bool CanReceiveProtectiveFlamesAtomically(NativeCatalogSnapshot catalog, NativeCombatEventState events,
        NativeProtectiveFlamesRequest request, NativeProtectiveFlamesPlan candidate);
}

public sealed record NativeProtectiveFlamesRead(NativeProtectiveFlamesOccurrence Occurrence,
    NativeOriginConstructionResult Origin, long CharacterRevision, string EffectOwnerId,
    long EffectRevision, NativeEffectTimingObservation Observation,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);

public interface INativeProtectiveFlamesReadAuthority : INativeEffectTimingAuthority,
    INativeCharacterOriginBaselineAuthority
{
    // Actual current retained occurrence, original completed-cast receipt,
    // current applicability, canonical source and all observation dependencies.
    NativeProtectiveFlamesRead? LoadProtectiveFlames(string encounterId, string occurrenceId, string observationId);
}

public sealed record NativeProtectiveFlamesLightResult(string Status, NativeTraitLightEmission? Light = null,
    IReadOnlyList<NativeCombatExecutionRevision>? ReadRevisions = null, string? Reason = null);

public static class NativeProtectiveFlames
{
    internal const string TraitId = "trait.flames-of-phlegethos";
    internal const string Deadline = "next-turn-end";
    private const string Mechanics = """
      {"trigger":"cast-spell-that-deals-fire-damage","optional":true,"endsAt":"end-of-your-next-turn",
       "brightLightFeet":30,"dimLightAdditionalFeet":30,"harmsSelfOrPossessions":false,
       "retaliation":{"trigger":"creature-within-5-feet-hits-you-with-melee-attack-while-flames-active",
        "rangeFeet":5,"damageDice":"1d4","damageType":"fire","actionCost":"none"}}
      """;
    private static bool Id(string? id) => NativeCreatureAdvancement.Id(id);

    private static NativeOriginEffectiveGrant? ReadGrant(NativeCatalogSnapshot catalog, Guid character,
        NativeOriginConstructionResult origin, INativeCharacterOriginBaselineAuthority authority)
    {
        if (character == Guid.Empty ||
            !NativeConfiguredOriginTrait.TryReadCommitted(catalog, origin, TraitId, [],
                character.ToString("D"), authority, out var grant) ||
            grant?.EffectiveValue is not { ValueKind: JsonValueKind.Object } payload ||
            !payload.TryGetProperty("protectiveFlames", out var terms)) return null;
        using var expected = JsonDocument.Parse(Mechanics);
        return JsonElement.DeepEquals(terms, expected.RootElement) ? grant : null;
    }

    private static NativeTraitLightEmission Light(NativeProtectiveFlamesOccurrence occurrence) =>
        new(occurrence.Timing.Id, occurrence.Timing.TargetId, 30, 30);

    public static NativeProtectiveFlamesPlan Plan(NativeCatalogSnapshot catalog, NativeCombatEventState events,
        NativeProtectiveFlamesRequest request, INativeProtectiveFlamesAuthority authority)
    {
        NativeProtectiveFlamesPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (request is not { Checkpoint: { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } cp } ||
            !Id(request.CastId) || !Id(request.OccurrenceId) || request.ActivatedAtSeconds < 0 ||
            events.Stack is not { Count: >= 2 } stack ||
            stack[^1] is not { Phase: NativeCombatEventPhase.Before, NeedsReevaluation: false,
                Opening: { Kind: NativeCombatEventKind.TriggeredEffect, Trigger: NativeCombatTriggerKind.Event } child } ||
            stack[^2] is not { Phase: NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed } parent ||
            child.ParentId != parent.Opening.ActivityId || child.Timing != NativeCombatEventPhase.After ||
            child.TriggerEvidenceId != request.CastId || child.ActorId != parent.Opening.ActorId ||
            child.ActivityId != cp.ActivityId || child.ActivityId == request.CastId ||
            !NativeCombatEventResolution.FreshCheckpointReceipts(events, request.OccurrenceId, cp.CommandId, cp.EvidenceId!))
            return Fail("invalid-timing", "Exact optional triggered child of a completed cast required.");
        if (authority.LoadProtectiveFlames(catalog, events, request) is not { } basis ||
            ReadGrant(catalog, basis.CharacterId, basis.Origin, authority) is not { } grant ||
            grant.Id != child.SourceId ||
            basis.Cast is not { State: NativeCastingEventState.Completed, SettlementPending: false, Context: { } context } ||
            context.Identity is not { } cast || cast.EventId != request.CastId ||
            cast.CasterId != child.ActorId || cast.EncounterId != events.EncounterId ||
            cast.RulesetId != catalog.RulesetId || cast.Fingerprint != catalog.Fingerprint ||
            basis.EffectCast is not { } effect || effect.CastId != cast.EventId || effect.CasterId != cast.CasterId ||
            effect.RulesetId != cast.RulesetId || effect.Fingerprint != cast.Fingerprint ||
            effect.SpellId != cast.SpellId || effect.GrantId != cast.GrantId ||
            effect.SourceOccurrenceId != cast.OccurrenceId || effect.ActualTier != cast.ActualTier ||
            effect.EffectiveTier != context.EffectiveTier ||
            NativeMagicEffectCandidates.Find(effect.DefinitionId) is not { } definition ||
            definition.SpellId != cast.SpellId || !NativeMagicEffectResolution.MatchesSource(catalog, definition) ||
            !definition.Components.Any(c => c.Kind == NativeMagicOutcomeKind.Damage && c.PropertyId == "fire") ||
            basis.NextEnd is not { Phase: NativeEffectBoundaryPhase.End } end ||
            end.ActorId != child.ActorId || !Id(end.OccurrenceId) ||
            !Id(basis.ScheduleOwnerId) || !Id(basis.EffectOwnerId) ||
            basis.EffectRevision is < 0 or long.MaxValue ||
            !NativeAcquiredPassiveTraits.ValidPersonalReadRevisions(basis.CharacterId, basis.CharacterRevision, basis.ReadRevisions) ||
            !basis.ReadRevisions.Any(r => r.Domain == "schedule" && r.OwnerId == basis.ScheduleOwnerId &&
                r.ExpectedRevision == basis.ScheduleRevision) ||
            !authority.AuthorizesProtectiveFlames(catalog, events, request, basis))
            return Fail("unauthorized", "Actual committed Fire spell, applicable trait and next logical end required.");
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } next)
            return Fail(advanced.Status, advanced.Reason ?? "Triggered event rejected.");
        var revisions = new List<NativeCombatExecutionRevision> {
            new("events", events.EncounterId, events.Revision, next.Revision),
            new("timed-effects", basis.EffectOwnerId, basis.EffectRevision, basis.EffectRevision + 1)
        };
        foreach (var read in basis.ReadRevisions)
        {
            var prior = revisions.SingleOrDefault(r => r.Domain == read.Domain && r.OwnerId == read.OwnerId);
            if (prior is null) revisions.Add(read);
            else if (prior.ExpectedRevision != read.ExpectedRevision)
                return Fail("stale-revision", "Source and effect read dependencies conflict.");
        }
        var timing = new NativeEffectTimingOccurrence(request.OccurrenceId, events.EncounterId, TraitId,
            grant.Id, child.ActorId, child.ActivityId, request.ActivatedAtSeconds,
            [new(Deadline, NativeEffectCriterionKind.TurnBoundary, Boundary: end)]);
        var occurrence = new NativeProtectiveFlamesOccurrence(basis.CharacterId, grant.Id, cast.EventId, timing);
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint, events.EncounterId,
            child.ActorId, child.ActorId, grant.Id, child.ActivityId, child.ActivityId, cp.CommandId,
            Array.AsReadOnly(new[] { child.ActivityId, cp.CommandId, cp.EvidenceId!, timing.Id }), revisions.AsReadOnly());
        var candidate = new NativeProtectiveFlamesPlan("ready-for-owner-commit", envelope, next, occurrence, Light(occurrence));
        return authority.CanReceiveProtectiveFlamesAtomically(catalog, events, request, candidate)
            ? candidate : Fail("owner-transaction-unavailable", "Exact effect and event transaction required.");
    }

    // This is a source emission contribution for the scene owner. No claim
    // about actual light through walls, competing light or magical darkness.
    public static NativeProtectiveFlamesLightResult ReadLight(NativeCatalogSnapshot catalog,
        string encounterId, string occurrenceId, string observationId, INativeProtectiveFlamesReadAuthority authority)
    {
        var read = authority.LoadProtectiveFlames(encounterId, occurrenceId, observationId);
        var result = EvaluateOccurrence(catalog, encounterId, occurrenceId, observationId, read, authority);
        return result.Status switch {
            "retain" => new("resolved", Light(read!.Occurrence), read.ReadRevisions),
            "terminate" => new("expired", ReadRevisions: read!.ReadRevisions),
            _ => new("unresolved", Reason: result.Reason ?? "Actual deadline evidence unresolved.")
        };
    }

    // Both emitted light and retaliation use the same verified retained
    // occurrence and timing. Neither consumes nor prolongs the effect.
    internal static NativeEffectTimingResult EvaluateOccurrence(NativeCatalogSnapshot catalog,
        string encounterId, string occurrenceId, string observationId, NativeProtectiveFlamesRead? read,
        INativeProtectiveFlamesReadAuthority authority)
    {
        if (!Id(encounterId) || !Id(occurrenceId) || !Id(observationId) ||
            read is not { Occurrence: { Timing: { } timing } occurrence, Observation: { } observation } ||
            timing.Id != occurrenceId || timing.ScopeId != encounterId || observation.ScopeId != encounterId ||
            observation.EventId != observationId || timing.SourceId != TraitId ||
            timing.SourceOccurrenceId != occurrence.GrantId || !Id(occurrence.CastId) ||
            ReadGrant(catalog, occurrence.CharacterId, read.Origin, authority)?.Id != occurrence.GrantId ||
            timing.Combination != NativeEffectTerminationCombination.Any ||
            timing.Criteria is not { Count: 1 } criteria ||
            criteria[0] is not { Id: Deadline, Kind: NativeEffectCriterionKind.TurnBoundary,
                Duration: null, RequirementId: null, Boundary: { Phase: NativeEffectBoundaryPhase.End } end } ||
            end.ActorId != timing.TargetId ||
            !NativeAcquiredPassiveTraits.ValidPersonalReadRevisions(occurrence.CharacterId,
                read.CharacterRevision, read.ReadRevisions) ||
            !read.ReadRevisions.Any(r => r.Domain == "timed-effects" && r.OwnerId == read.EffectOwnerId &&
                r.ExpectedRevision == read.EffectRevision))
            return new("unresolved", Reason: "Exact retained source, timing and dependencies required.");
        return NativeEffectTiming.Evaluate(timing, observation, authority);
    }
}
