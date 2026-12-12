using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeCompanionCooperativeMagicRequest(NativeCompanionCommandExecutionScope Scope,
    NativeCompanionCommandDefinition Definition, string AuthorizationId, string CapabilityId,
    string CommitmentEvidenceId, long ExpectedCharacterRevision, long ExpectedCreatureStateRevision,
    NativeCastingRequest Casting, NativeCompletedMagicCast EffectCast,
    IReadOnlyList<NativeMagicTarget> Targets, NativeCombatEventCommand Checkpoint,
    string EffectReceiptId, string? RelationshipCapabilityOccurrenceKey = null,
    NativeCombatTargetContext? TargetMapping = null, NativeSpellHealthReceiving? HealthReceiving = null);

public sealed record NativeCompanionCooperativeMagicPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCastingTransition? Casting = null,
    NativeMagicEffectResult? Effects = null, NativeCombatEventState? Events = null, string? Reason = null,
    NativeCombatHealthExecutionPlan? HealthExecution = null,
    NativeMagicLifecycleSnapshot? Magic = null, NativeMagicPersistentBinding? PersistentBinding = null);

public interface INativeCompanionCooperativeMagicAuthority : INativeCastingAuthority,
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

public interface INativeCompanionCooperativeMagicHealthAuthority : INativeCompanionCooperativeMagicAuthority,
    INativeCombatTargetExecutionAuthority
{
    // Exact target mapping and shared health receiving must both be verified.
    // The outer magical gate still receives the casting and health changes together.
}

/// <summary>Actual recipient-local effect scope, loaded by the existing
/// cooperative receiver. All extra dependencies are current read-only
/// revisions; the outer cooperative gate receives the lifecycle mutation.
/// No independent grant or persistence authority is introduced.</summary>
public sealed record NativeCooperativeMagicTraitDeliveryBasis(NativeMagicLifecycleSnapshot Magic,
    NativeMagicLifecycleEvent Establishment, int TicksPerSecond,
    NativeCombatActivityState TargetActivity, long MappingRevision,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);

public interface INativeCompanionCooperativeMagicTraitAuthority : INativeCompanionCooperativeMagicAuthority,
    INativeCombatTargetMappingAuthority, INativeMagicalLifecycleAuthority
{
    // Restore exact current recipient, mapping, scope clock, spell range,
    // coexistence and all actual source/recipient dependencies. The outer
    // existing cooperation gate must receive payment and effect together.
    NativeCooperativeMagicTraitDeliveryBasis? LoadCooperativeTraitDelivery(NativeCatalogSnapshot catalog,
        NativeCompanionCooperativeSkillState current, NativeCompanionCooperativeMagicRequest request,
        NativeMagicPersistentPlan effect);
}

/// <summary>Bounded ordinary and at-will magical cooperation completion. The existing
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
            r.Casting.ExpectedRevision != s.CreatureStateRevision || s.CreatureStateRevision == long.MaxValue)
            return Fail("stale-revision", "Character or individual state changed.");
        var id = r.Casting.Identity;
        var cast = r.EffectCast;
        var cp = r.Checkpoint;
        if (s.CharacterId.ToString("D") != s.Command.Relationships.CharacterId ||
            r.Casting.Phase != NativeCastingPhase.Complete ||
            (id.ActualTier == 0 ? id.PaymentRoute != NativeCastingPaymentRoute.AtWill :
                id.ActualTier is < 1 or > 9 || id.PaymentRoute != NativeCastingPaymentRoute.Ordinary) || id.CasterId != s.Command.CompanionActivity.ActorId ||
            id.EncounterId != s.Command.Events.EncounterId ||
            cp.EncounterId != id.EncounterId || cp.ActivityId != id.EventId ||
            cp.Operation != NativeCombatEventOperation.Resolve || cp.Outcome != NativeCombatEventOutcome.Completed ||
            cp.EvidenceId != r.EffectReceiptId ||
            cast.RulesetId != id.RulesetId || cast.Fingerprint != id.Fingerprint || cast.CastId != id.EventId ||
            cast.CasterId != id.CasterId || cast.GrantId != id.GrantId || cast.SourceOccurrenceId != id.OccurrenceId ||
            cast.SpellId != id.SpellId || cast.ActualTier != id.ActualTier || cast.EffectiveTier != id.ActualTier ||
            cast.TargetAdjustment != NativeMagicTargetAdjustment.None || cast.InitialAdjustment is not null ||
            r.Targets.Count != 1 || r.Targets[0].TargetId != id.TargetRef)
            return Fail("invalid-input", "Exact paid ordinary or at-will casting completion and one target required.");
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
        if (evidence is null || evidence.ActionClaimId != id.EventId ||
            evidence.Adjustment is not null || evidence.Grant is not { } grant ||
            grant.GrantId != access[0].Scope.GrantId || grant.SourceId != access[0].Scope.SourceId ||
            grant.OccurrenceId != id.OccurrenceId ||
            evidence.ConditionIds is null || !s.Creature.ConditionIds.ToHashSet(StringComparer.Ordinal)
                .SetEquals(evidence.ConditionIds))
            return Fail("unauthorized", "Existing casting owner must supply the retained paid activity and exact scope.");
        bool paid = id.PaymentRoute == NativeCastingPaymentRoute.Ordinary;
        if (paid)
        {
            // The existing casting owner must independently establish this individual's
            // ordinary progression, profile and saved balances. Spell access alone
            // grants neither a casting level nor a resource.
            if (evidence.PaymentClaimId is not { Length: > 0 } payment ||
                new[] { id.EventId, r.AuthorizationId, r.CommitmentEvidenceId, r.EffectReceiptId, cp.CommandId }
                    .Contains(payment, StringComparer.Ordinal) ||
                evidence.Ordinary is not { Status: "resolved" } ordinary ||
                ordinary.Resources is null || ordinary.Resources.Any(x => x is null || x.Current is null) ||
                ordinary.Resources.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != ordinary.Resources.Count)
                return Fail("unresolved-casting-payment", "Exact retained ordinary payment claim and current individual casting resources required.");
            var canonical = NativeOrdinaryCastingResourceProjection.Project(ordinary.EffectiveLevel, ordinary.Profile,
                ordinary.Resources.ToDictionary(x => x.Id, x => x.Current!.Value, StringComparer.Ordinal), ordinary.HighTierMask);
            var entitlements = effective.Resources.Where(x => x.Id == NativeOrdinaryCastingResourceProjection.PointsId ||
                x.Id.StartsWith("resource.spell-slot.", StringComparison.Ordinal)).ToArray();
            if (canonical.Status != "resolved" || canonical.MaximumTier != ordinary.MaximumTier ||
                !canonical.Resources.ToHashSet().SetEquals(ordinary.Resources) ||
                !entitlements.ToHashSet().SetEquals(canonical.Resources.Select(x => x with { Current = null })))
                return Fail("unresolved-casting-payment", "Existing individual's verified ordinary resource entitlements and balances must agree.");
        }
        else if (evidence.PaymentClaimId is not null)
            return Fail("unauthorized", "At-will completion must not carry a payment claim.");
        var casting = NativeCastingLifecycle.Resolve(catalog, r.Casting,
            new ExactCastingEvidence(evidence with
            {
                Grant = access[0].Scope,
                CreatureSpellBasis = access[0].InnateCapabilityId is null ? evidence.CreatureSpellBasis :
                    new NativeCreatureCastingBasis(s.CreatureStateRevision, effective)
            }));
        if (casting.Status != "resolved" || casting.CompletionHandoff is null || (paid ? casting.CompletionPayment is not { Status: "resolved" } : casting.CompletionPayment is not null))
            return Fail(casting.Status == "resolved" ? "unresolved-casting" : casting.Status, casting.Reason ?? "Casting completion rejected.");
        var effects = NativeMagicEffectResolution.Resolve(catalog, cast, r.Targets, authority, authority);
        if (effects.Status != "resolved" || effects.Targets is not { Count: 1 } targets ||
            effects.Persistent is null)
            return Fail(effects.Status == "resolved" ? "invalid-input" : effects.Status,
                effects.Reason ?? "Existing magic delivery rejected.");
        var outcome = targets[0];
        var delivery = r.Targets[0];
        var definition = NativeMagicEffectCandidates.Find(catalog, cast.SpellId, cast.DefinitionId);
        if (definition is null || definition.SpellId != cast.SpellId)
            return Fail("receiver-required", "Exact source-pinned spell definition required.");
        if (delivery.ExtremeAttackHit is not null || delivery.CriticalExtraDice is not null)
            return Fail("receiver-required", "Critical delivery requires its exact existing specialized receiver.");

        var dependencies = NativeCompanionCooperativeBinding.Dependencies(catalog, s, relationship, effective)
            .Select(d => d.Domain == "creature-state" && d.OwnerId == effective.OccurrenceId
                ? d with { CandidateRevision = d.ExpectedRevision + 1 } : d).ToList();
        dependencies.Add(new("activity", s.Command.CompanionActivity.ActorId,
            s.Command.CompanionActivity.Revision, s.Command.CompanionActivity.Revision));
        var receipts = new List<string> { r.EffectReceiptId, cp.CommandId };
        var references = new[] { r.AuthorizationId, r.CommitmentEvidenceId, id.EventId, evidence.PaymentClaimId };
        NativeCombatHealthExecutionPlan? health = null;
        NativeMagicLifecycleSnapshot? nextMagic = null;
        NativeMagicPersistentBinding? persistentBinding = null;
        NativeCombatEventState nextEvents;
        if (effects.Persistent.Count != 0)
        {
            if (!paid || effects.Persistent is not { Count: 1 } ||
                outcome.DeliveryOutcome != "full" || outcome.Outcomes.Count != 0 ||
                definition.Delivery != NativeMagicDelivery.Automatic || r.HealthReceiving is not null ||
                effects.Persistent[0] is not { Components: { Count: 1 } components } plan ||
                components[0].Kind != NativeMagicOutcomeKind.GrantTrait ||
                r.TargetMapping is not { Actor: { } actorBinding, Target: { } targetBinding } mapping ||
                delivery.Health is not { } hp || !NativeHealthResolution.Valid(hp) ||
                actorBinding.CombatantId != id.CasterId || actorBinding.SizeId != effective.SizeId ||
                targetBinding.TargetId != id.TargetRef || targetBinding.Kind != NativeCombatTargetKind.Creature ||
                targetBinding.ReceiverKind != NativeCombatDamageReceiverKind.OrdinaryHealth ||
                targetBinding.ReceiverOwnerId != hp.OwnerId ||
                targetBinding.ExpectedReceiverRevision != hp.Revision ||
                authority is not INativeCompanionCooperativeMagicTraitAuthority traitOwner ||
                traitOwner.LoadCooperativeTraitDelivery(catalog, s, r, plan) is not { } basis ||
                basis.Magic is not { } magic || basis.TargetActivity is not { } target ||
                basis.ReadRevisions is not { Count: > 0 and <= 100 } reads ||
                reads.Any(x => x is null || !NativeCreatureAdvancement.Id(x.Domain) ||
                    !NativeCreatureAdvancement.Id(x.OwnerId) || x.ExpectedRevision < 0 ||
                    x.ExpectedRevision != x.CandidateRevision) ||
                reads.Select(x => (x.Domain, x.OwnerId)).Distinct().Count() != reads.Count ||
                !reads.Any(x => x.Domain == "magic" && x.OwnerId == magic.ScopeId &&
                    x.ExpectedRevision == magic.Revision))
                return Fail("receiver-required", "Exact mapped fixed trait recipient and lifecycle owner required.");
            if (target.ActorId == s.Command.OwnerActivity.ActorId && target != s.Command.OwnerActivity)
                return Fail("stale-revision", "Recipient activity conflicts with the paid owner activity.");
            var invalid = NativeCombatTargetExecution.Validate(catalog, mapping, s.Command.CompanionActivity,
                target, s.Command.Events, basis.MappingRevision, traitOwner);
            if (invalid is not null) return Fail(invalid, "Exact current trait recipient mapping required.");
            var staged = NativeFixedMagicTraitEstablishment.Plan(catalog, cast, plan, magic,
                basis.Establishment, basis.TicksPerSecond, r.EffectReceiptId,
                references.Concat(receipts).ToArray(), traitOwner);
            if (staged.Status != "resolved" || staged.Snapshot is not { } afterMagic ||
                basis.Establishment.Establishment is not { } active)
                return Fail(staged.Status, staged.Reason ?? "Exact trait establishment rejected.");
            // Merge owner-loaded reads with the existing paid cooperative
            // transaction. The effect scope advances once; no other
            // supplied read may overwrite an actual mutation.
            foreach (var revision in reads.Concat(new NativeCombatExecutionRevision[] {
                new("activity", target.ActorId, target.Revision, target.Revision),
                new("target-mapping", mapping.MappingOwnerId, basis.MappingRevision, basis.MappingRevision),
                new("health", hp.OwnerId, hp.Revision, hp.Revision)
            }))
            {
                var next = revision.Domain == "magic" && revision.OwnerId == magic.ScopeId
                    ? revision with { CandidateRevision = afterMagic.Revision } : revision;
                var existing = dependencies.SingleOrDefault(x => x.Domain == next.Domain && x.OwnerId == next.OwnerId);
                if (existing is null) dependencies.Add(next);
                else if (existing.ExpectedRevision != next.ExpectedRevision ||
                    (next.CandidateRevision != next.ExpectedRevision && existing != next))
                    return Fail("stale-revision", "Trait receiving conflicts with a cooperative dependency.");
                // A matching read of an already advancing owner retains
                // the original mutation, rather than replacing or rejecting it.
            }
            var events = NativeCombatEventResolution.Plan(s.Command.Events, cp, authority);
            if (events.Status != "resolved" || events.State is null)
                return Fail(events.Status, events.Reason ?? "Effect checkpoint rejected.");
            nextEvents = events.State;
            var eventIndex = dependencies.FindIndex(x => x.Domain == "events" && x.OwnerId == s.Command.Events.EncounterId);
            var eventRevision = new NativeCombatExecutionRevision("events", s.Command.Events.EncounterId,
                s.Command.Events.Revision, nextEvents.Revision);
            if (eventIndex < 0) dependencies.Add(eventRevision);
            else if (dependencies[eventIndex].ExpectedRevision != eventRevision.ExpectedRevision ||
                dependencies[eventIndex].CandidateRevision != eventRevision.ExpectedRevision)
                return Fail("stale-revision", "Effect receiving conflicts with the actual event checkpoint.");
            else dependencies[eventIndex] = eventRevision;
            receipts.Add(basis.Establishment.EventId);
            nextMagic = afterMagic;
            persistentBinding = new(active.Id, cast.GrantId, cast.SpellId, definition.SourceRelease,
                definition.SourcePage, definition.FormId, plan);
        }
        else if (outcome.Outcomes is { Count: 1 } && outcome.Outcomes[0] is { } resolved &&
            resolved.Kind is NativeMagicOutcomeKind.Damage or NativeMagicOutcomeKind.Heal)
        {
            if (r.HealthReceiving is not { State: { } hs, Request: { } hr } receiving ||
                r.TargetMapping is not { } mapping ||
                authority is not INativeCompanionCooperativeMagicHealthAuthority shared)
                return Fail("receiver-required", "Actual mapped ordinary health and consequence receiver required.");
            if (hs.Events != s.Command.Events || hr.Checkpoint != cp || hr.CoupDeGrace is not null ||
                hs.Activities is null || hs.Activities.Any(x => x is null) ||
                hs.Activities.Count(x => x == s.Command.CompanionActivity) != 1 ||
                hs.Activities.Count(x => x == s.Command.OwnerActivity) != 1 ||
                hs.Activities.SingleOrDefault(x => x.ActorId == mapping.TargetCombatant.CombatantId) is not { } target ||
                mapping.Actor.CombatantId != id.CasterId || mapping.Target.TargetId != id.TargetRef ||
                mapping.Actor.SizeId != effective.SizeId ||
                mapping.Target.ReceiverOwnerId != hs.Health.OwnerId ||
                mapping.Target.ReceiverKind != NativeCombatDamageReceiverKind.OrdinaryHealth ||
                delivery.Health is not null && delivery.Health != hs.Health)
                return Fail("invalid-input", "Exact paid participants, current health and ordinary target mapping required.");
            if (mapping.Target.ExpectedReceiverRevision != hs.Health.Revision)
                return Fail("stale-revision", "Target health revision changed.");
            var invalid = NativeCombatTargetExecution.Validate(catalog, mapping, s.Command.CompanionActivity,
                target, hs.Events, mapping.ExpectedMappingRevision, shared);
            if (invalid is not null) return Fail(invalid, "Exact current target mapping required.");
            if (resolved.Kind == NativeMagicOutcomeKind.Damage &&
                (hr.Damage?.Damage is not { DamageGroups: { Count: 1 } groups } ||
                 groups[0].DamageTypeId != resolved.PropertyId))
                return Fail("invalid-input", "Exact typed source-pinned spell damage group required.");
            var settled = NativeCombatHealthExecution.ReceiveSpellHealth(catalog, definition, delivery, outcome,
                resolved, mapping, s.Command.CompanionActivity, target, r.Definition.ActivitySourceId, receiving, shared);
            if (settled.Status != "ready-for-owner-commit" || settled.Envelope is not { } envelope ||
                settled.Events is not { } events)
                return Fail(settled.Status, settled.Reason ?? "Complete spell health consequences rejected.");
            if (envelope.NewReceiptIds.Count(x => x == cp.CommandId) != 1 ||
                envelope.NewReceiptIds.Any(x => x != cp.CommandId &&
                    (receipts.Contains(x, StringComparer.Ordinal) || references.Contains(x, StringComparer.Ordinal))))
                return Fail("duplicate-event", "Health receipts must not alias prior payment or delivery evidence.");
            receipts.AddRange(envelope.NewReceiptIds.Where(x => x != cp.CommandId));
            foreach (var revision in envelope.Revisions.Append(new NativeCombatExecutionRevision("target-mapping",
                mapping.MappingOwnerId, mapping.ExpectedMappingRevision, mapping.ExpectedMappingRevision)))
            {
                var existing = dependencies.SingleOrDefault(x => x.Domain == revision.Domain && x.OwnerId == revision.OwnerId);
                if (existing is null) dependencies.Add(revision);
                else if (existing != revision)
                    return Fail("stale-revision", "Health receiving conflicts with a cooperative dependency.");
            }
            var mapped = settled with { Envelope = envelope with {
                Revisions = dependencies.AsReadOnly(), NewReceiptIds = receipts.AsReadOnly()
            }};
            if (!shared.CanReceiveAtomically(catalog, mapping, hs, hr, mapped))
                return Fail("owner-transaction-unavailable", "Exact mapped spell health receiving required.");
            health = mapped;
            nextEvents = events;
        }
        else
        {
            if (r.HealthReceiving is not null || r.TargetMapping is not null ||
                outcome.DeliveryOutcome != "negated" || outcome.Outcomes.Count != 0)
                return Fail("receiver-required", "Other delivered effects require their exact receiving owner.");
            var events = NativeCombatEventResolution.Plan(s.Command.Events, cp, authority);
            if (events.Status != "resolved" || events.State is null)
                return Fail(events.Status, events.Reason ?? "Effect checkpoint rejected.");
            nextEvents = events.State;
            dependencies.Add(new("events", s.Command.Events.EncounterId, s.Command.Events.Revision, nextEvents.Revision));
        }
        if (!NativeSpellTraitRerolls.Merge(effects.DamageRerollEvidence, dependencies, receipts,
            references.Append(cp.EvidenceId)))
            return Fail("invalid-input", "Spell trait roll claims or read dependencies conflict.");
        var combined = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint, id.EncounterId!,
            id.CasterId, id.TargetRef, r.Definition.ActivitySourceId, id.EventId, r.EffectReceiptId, cp.CommandId,
            receipts.AsReadOnly(), dependencies.AsReadOnly());
        var candidate = new NativeCompanionCooperativeMagicPlan("ready-for-owner-commit", combined, casting, effects, nextEvents,
            HealthExecution: health is null ? null : health with { Envelope = combined },
            Magic: nextMagic, PersistentBinding: persistentBinding);
        return authority.CanReceiveMagicalCooperationAtomically(catalog, s, r, candidate, bound.RelationshipCapability)
            ? candidate : Fail("owner-transaction-unavailable", "Casting, effect, checkpoint and all owner dependencies require atomic receiving.");
    }
}
