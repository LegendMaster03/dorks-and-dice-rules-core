using RulesCore.Content;

namespace RulesCore.Mechanics;

internal sealed record NativeCompanionCooperativeMagicRequest(NativeCompanionCommandExecutionScope Scope,
    NativeCompanionCommandDefinition Definition, string AuthorizationId, string CapabilityId,
    string CommitmentEvidenceId, long ExpectedCharacterRevision, long ExpectedCreatureStateRevision,
    NativeCastingRequest Casting, NativeCompletedMagicCast EffectCast,
    IReadOnlyList<NativeMagicTarget> Targets, NativeCombatEventCommand Checkpoint,
    string EffectReceiptId, string? RelationshipCapabilityOccurrenceKey = null);

internal sealed record NativeCompanionCooperativeMagicPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCastingTransition? Casting = null,
    NativeMagicEffectResult? Effects = null, NativeCombatEventState? Events = null, string? Reason = null);

internal interface INativeCompanionCooperativeMagicAuthority : INativeCastingAuthority,
    INativeMagicEffectAuthority, INativeHealthAuthority, INativeCombatEventAuthority
{
    // Verify exact source-specific magical procedure, actual caster/target,
    // the retained paid owner/individual activities, all material and other
    // costs, the initiated casting event, and explicit scaling basis. No
    // implicit use of owner level, Hit Dice, or free ordinary spell slots.
    bool AuthorizesMagicalCooperation(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState current,
        NativeCompanionCooperativeMagicRequest request, NativeCompanionAuthorization authorization,
        NativeApplicableRecipientGrant? capability);
    // Receive casting, actual effect delivery/mitigation/health, inventory,
    // maintenance, checkpoint and all historical/read dependencies together.
    // This gate is not a commit and must refuse unsupported consequences.
    bool CanReceiveMagicalCooperationAtomically(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState current,
        NativeCompanionCooperativeMagicRequest request, NativeCompanionCooperativeMagicPlan candidate,
        NativeApplicableRecipientGrant? capability);
}

/// <summary>Bounded at-will magical cooperation completion. The existing
/// casting owner owns initiation and any interrupt procedure; the actual
/// magic/health owners resolve the source-pinned effect and receive it.
/// No companion-specific spell scaling, magic resource pool or effect engine.</summary>
internal static class NativeCompanionCooperativeMagicExecution
{
    private sealed class ExactCastingEvidence(NativeCastingEvidence evidence) : INativeCastingAuthority
    {
        public NativeCastingEvidence? Load(NativeCastingRequest request) => request == evidence.Request ? evidence : null;
    }

    internal static NativeCompanionCooperativeMagicPlan Plan(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState s,
        NativeCompanionCooperativeMagicRequest r, INativeCompanionCooperativeMagicAuthority authority)
    {
        NativeCompanionCooperativeMagicPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (r.Scope.RulesetId != catalog.RulesetId || r.Scope.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (s.CharacterRevision != r.ExpectedCharacterRevision || s.CreatureStateRevision != r.ExpectedCreatureStateRevision ||
            r.Casting.ExpectedRevision != s.CreatureStateRevision)
            return Fail("stale-revision", "Character or individual state changed.");
        var id = r.Casting.Identity;
        var cast = r.EffectCast;
        var cp = r.Checkpoint;
        if (s.CharacterId.ToString("D") != s.Command.Relationships.CharacterId ||
            r.Casting.Phase != NativeCastingPhase.Complete || id.PaymentRoute != NativeCastingPaymentRoute.AtWill ||
            id.ActualTier != 0 || id.CasterId != s.Command.CompanionActivity.ActorId ||
            id.EncounterId != s.Command.Events.EncounterId ||
            cp.EncounterId != id.EncounterId || cp.ActivityId != id.EventId ||
            cp.Operation != NativeCombatEventOperation.Provisional || cp.EvidenceId != r.EffectReceiptId ||
            cast.RulesetId != id.RulesetId || cast.Fingerprint != id.Fingerprint || cast.CastId != id.EventId ||
            cast.CasterId != id.CasterId || cast.GrantId != id.GrantId || cast.SourceOccurrenceId != id.OccurrenceId ||
            cast.SpellId != id.SpellId || cast.ActualTier != id.ActualTier || cast.EffectiveTier != id.ActualTier ||
            cast.TargetAdjustment != NativeMagicTargetAdjustment.None || cast.InitialAdjustment is not null ||
            r.Targets.Count != 1 || r.Targets[0].TargetId != id.TargetRef)
            return Fail("invalid-input", "Exact paid ordinary at-will casting completion and one target required.");
        var bound = NativeCompanionCooperativeBinding.Resolve(catalog, s, r.Scope, r.Definition,
            r.AuthorizationId, r.CapabilityId, r.RelationshipCapabilityOccurrenceKey, NativeCompanionCooperationKind.Magic,
            r.CommitmentEvidenceId, id.EventId, r.Definition.ActivitySourceId, r.EffectReceiptId, cp.CommandId);
        if (bound.Status != "resolved" || bound.Creature is not { } effective ||
            bound.Relationship is not { } relationship || bound.Authorization is not { } auth)
            return Fail(bound.Status, bound.Reason ?? "Current paid cooperative scope unresolved.");
        if (auth.RestrictedTargetId is { } restricted && restricted != id.TargetRef)
            return Fail("unauthorized", "Target is outside the actual command.");
        var access = (effective.RecipientSpellAccess ?? []).Where(g => g.Scope.GrantId == id.GrantId &&
            g.Scope.OccurrenceId == id.OccurrenceId && g.Access.SpellId == id.SpellId &&
            g.Access.Status == "eligible" && g.Access.CompatibleMethods.Contains(id.Method)).ToArray();
        if (access.Length != 1 || effective.OccurrenceId != id.OccurrenceId ||
            effective.Values.GetValueOrDefault("ability." + access[0].Scope.CastingAbility + ".modifier") is not
                { Status: "resolved", Value: int ability } || ability != cast.CastingAbilityModifier)
            return Fail("unresolved-spell-access", "Exact earned spell access and actual casting ability required.");
        if (!NativeCombatEventResolution.FreshCheckpointReceipts(s.Command.Events, r.EffectReceiptId, cp.CommandId) ||
            !authority.AuthorizesMagicalCooperation(catalog, s, r, auth, bound.RelationshipCapability))
            return Fail("unauthorized", "Actual paid casting, scaling and delivery evidence not verified.");
        var evidence = authority.Load(r.Casting);
        if (evidence is null || evidence.ActionClaimId != id.EventId || evidence.PaymentClaimId is not null ||
            evidence.Adjustment is not null || evidence.Grant is not { } grant ||
            grant.GrantId != access[0].Scope.GrantId || grant.SourceId != access[0].Scope.SourceId ||
            grant.OccurrenceId != id.OccurrenceId ||
            evidence.ConditionIds is null || !s.Creature.ConditionIds.ToHashSet(StringComparer.Ordinal)
                .SetEquals(evidence.ConditionIds))
            return Fail("unauthorized", "Existing casting owner must supply the retained paid activity and exact scope.");
        var casting = NativeCastingLifecycle.Resolve(catalog, r.Casting,
            new ExactCastingEvidence(evidence with { Grant = access[0].Scope }));
        if (casting.Status != "resolved" || casting.CompletionHandoff is null || casting.CompletionPayment is not null)
            return Fail(casting.Status == "resolved" ? "unresolved-casting" : casting.Status, casting.Reason ?? "Casting completion rejected.");
        var effects = NativeMagicEffectResolution.Resolve(catalog, cast, r.Targets, authority, authority);
        if (effects.Status != "resolved")
            return Fail(effects.Status, effects.Reason ?? "Existing magic delivery rejected.");
        var events = NativeCombatEventResolution.Plan(s.Command.Events, cp, authority);
        if (events.Status != "resolved" || events.State is null)
            return Fail(events.Status, events.Reason ?? "Effect checkpoint rejected.");
        var dependencies = NativeCompanionCooperativeBinding.Dependencies(s, relationship, effective)
            .Select(d => d.Domain == "creature-state" ? d with { CandidateRevision = d.ExpectedRevision + 1 } : d)
            .Concat(new NativeCombatExecutionRevision[] {
                new("activity", s.Command.CompanionActivity.ActorId, s.Command.CompanionActivity.Revision, s.Command.CompanionActivity.Revision),
                new("events", s.Command.Events.EncounterId, s.Command.Events.Revision, events.State.Revision)
            }).ToArray();
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint, id.EncounterId!,
            id.CasterId, id.TargetRef, r.Definition.ActivitySourceId, id.EventId, r.EffectReceiptId, cp.CommandId,
            Array.AsReadOnly(new[] { r.EffectReceiptId, cp.CommandId }), Array.AsReadOnly(dependencies));
        var candidate = new NativeCompanionCooperativeMagicPlan("ready-for-owner-commit", envelope, casting, effects, events.State);
        return authority.CanReceiveMagicalCooperationAtomically(catalog, s, r, candidate, bound.RelationshipCapability)
            ? candidate : Fail("owner-transaction-unavailable", "Casting, effect, checkpoint and all owner dependencies require atomic receiving.");
    }
}
