using RulesCore.Content;

namespace RulesCore.Mechanics;

// These are verified runtime identity projections, not per-statblock schema
// decisions, roster persistence or automatic classification of legacy imports.
public sealed record NativeCombatantBinding(string CombatantId, string ModelId, string SizeId);
public enum NativeCombatTargetKind { Creature, Component }
public enum NativeCombatDamageReceiverKind { OrdinaryHealth, SourceSpecific }

// A component is an actual target of an existing participant, not another
// initiative entry. The receiving owner and its procedure are explicit.
public sealed record NativeCombatTargetBinding(string TargetId, string CombatantId,
    NativeCombatTargetKind Kind, NativeCombatDamageReceiverKind ReceiverKind,
    string ReceiverOwnerId, long ExpectedReceiverRevision, string? ProcedureId = null);

public sealed record NativeCombatTargetContext(string RulesetId, string Fingerprint, string EncounterId,
    string MappingOwnerId, long ExpectedMappingRevision, NativeCombatantBinding Actor,
    NativeCombatantBinding TargetCombatant, NativeCombatTargetBinding Target);

// Separate from a health command: no fabricated ordinary health snapshot.
public sealed record NativeCombatSpecializedDamageRequest(string EventId, string SourceId,
    string TargetId, NativeCombatDamageRequest Damage, NativeCombatEventCommand Checkpoint,
    NativeVerifiedCombatAttackRequest? Attack = null,
    IReadOnlyList<NativeCombatDamageGroup>? DamageGroups = null,
    NativeDamageAttackDisposition? AttackDisposition = null, string? CriticalEvidenceId = null,
    NativeTypedCriticalDamage? TypedCritical = null, NativeDefensiveEffectGrant? DefensiveDamageGrant = null,
    string? DefensiveGroupId = null, IReadOnlyList<IReadOnlyList<int>>? ContextualProfileRolls = null,
    NativeCriticalChainRequest? CriticalChain = null, NativeOffensiveAttackGrant? AutomaticCriticalGrant = null);

// A verified handoff is NOT a committed receipt, a state replacement,
// a universal vitality rule or permission to advance the event. The actual
// authored procedure must receive it (including any condition, behavior,
// component and defeat consequences) with the original transaction.
public sealed record NativeCombatSpecializedDamageHandoff(NativeCombatTargetContext Context,
    string EventId, string SourceId, string ActivityId, string CheckpointId,
    long ExpectedEventRevision, NativeCombatDamageResult Mitigation,
    NativeVerifiedCombatAttackRequest? Attack, NativeVerifiedCombatAttackResult? AttackResult,
    IReadOnlyList<NativeCombatExecutionRevision> ReadDependencies,
    NativeGroupedCombatDamageResult? GroupedMitigation = null,
    NativeCombatSpecializedDamageRequest? ExactEvidence = null);

public sealed record NativeCombatTargetExecutionPlan(string Status,
    NativeCombatHealthExecutionPlan? Ordinary = null,
    NativeCombatSpecializedDamageHandoff? Specialized = null, string? Reason = null,
    NativeCombatSpecializedZeroHandoff? SpecializedZero = null);

/// <summary>Exact non-damage consequence for a specialized receiver. No
/// ordinary HP snapshot, damage amount or inferred component destruction.</summary>
public sealed record NativeCombatSpecializedZeroRequest(string EventId, string SourceId, string TargetId,
    NativeCombatEventCommand Checkpoint, NativeDirectZeroEvidence Evidence);

public sealed record NativeCombatSpecializedZeroHandoff(NativeCombatTargetContext Context,
    NativeCombatSpecializedZeroRequest ExactEvidence, NativeVerifiedCriticalAttackPlan? Critical,
    IReadOnlyList<NativeCombatExecutionRevision> ReadDependencies);

public interface INativeSpecializedZeroAuthority : INativeCombatTargetMappingAuthority
{
    // Verify actual source, target-specific procedure, source/critical
    // history, all applicable defenses and consequences, and non-replay.
    bool AuthorizesSpecializedZero(NativeCatalogSnapshot catalog, NativeCombatTargetContext context,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        long receiverRevision, NativeCombatSpecializedZeroRequest request);
}

public interface INativeCombatTargetMappingAuthority
{
    // Verify actual participant identity and classification, encounter and
    // exact target mapping, effective geometry/anatomy and scoped size,
    // current mapping revision, live receiver/entitlement and complete
    // source-specific prerequisites. Classification alone supplies no grant.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatTargetContext context,
        NativeCombatActivityState actor, NativeCombatActivityState target,
        long mappingRevision, NativeCombatEventState events);
}

public interface INativeCombatTargetExecutionAuthority : INativeCombatHealthExecutionAuthority,
    INativeCombatTargetMappingAuthority
{
    // Verify exact ordinary health applicability, including absence of
    // applicable exceptional vitality, behavior, special defeat or other
    // consequences that this transaction cannot receive.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatTargetContext context,
        NativeCombatHealthExecutionState state, NativeCombatHealthExecutionRequest request,
        NativeCombatHealthExecutionPlan candidate);

    // Verify exact source and authorized damage grouping/mitigation, actual
    // current specialized target/receiver revision, complete applicable
    // consequences and non-replay. No receiver may redirect to ordinary HP
    // or invent a procedure. This predicate does not apply damage.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatTargetContext context,
        NativeCombatActivityState actor, NativeCombatActivityState target,
        NativeCombatEventState events, long receiverRevision, NativeCombatSpecializedDamageRequest request);
}

/// <summary>Exact grouped/critical receiving is distinct from the legacy
/// ordinary single-group handoff. The source-specific receiver still owns
/// all vitality, component and defeat semantics.</summary>
public interface INativeSpecializedGroupedDamageAuthority
{
    bool AuthorizesSpecializedGroupedDamage(NativeCatalogSnapshot catalog, NativeCombatTargetContext context,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        long receiverRevision, NativeCombatSpecializedDamageRequest request,
        NativeGroupedCombatDamageResult mitigation, NativeTypedCriticalResult? critical);
}

public static class NativeCombatTargetExecution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeCombatTargetExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
    private static bool Valid(NativeCombatantBinding? b) =>
        b is not null && Id(b.CombatantId) &&
        b.ModelId is "combatant-model.standard" or "combatant-model.complex" &&
        NativeCombatSize.Index(b.SizeId) is not null;

    internal static string? Validate(NativeCatalogSnapshot catalog, NativeCombatTargetContext context,
        NativeCombatActivityState actor, NativeCombatActivityState target, NativeCombatEventState events,
        long mappingRevision, INativeCombatTargetMappingAuthority authority)
    {
        if (context.RulesetId != catalog.RulesetId || context.Fingerprint != catalog.Fingerprint)
            return "ruleset-version-mismatch";
        if (!Id(context.EncounterId) || !Id(context.MappingOwnerId) ||
            mappingRevision is < 0 or long.MaxValue || !Valid(context.Actor) || !Valid(context.TargetCombatant) ||
            context.Target is not { } binding || !Id(binding.TargetId) || !Id(binding.ReceiverOwnerId) ||
            binding.ExpectedReceiverRevision is < 0 or long.MaxValue ||
            !Enum.IsDefined(binding.Kind) || !Enum.IsDefined(binding.ReceiverKind) ||
            binding.CombatantId != context.TargetCombatant.CombatantId ||
            (binding.Kind == NativeCombatTargetKind.Creature
                ? binding.TargetId != binding.CombatantId
                : binding.TargetId == binding.CombatantId ||
                    binding.ReceiverKind != NativeCombatDamageReceiverKind.SourceSpecific) ||
            (binding.ReceiverKind == NativeCombatDamageReceiverKind.OrdinaryHealth
                ? binding.ProcedureId is not null : !Id(binding.ProcedureId)) ||
            !NativeCombatActivityResolution.Valid(actor) || !NativeCombatActivityResolution.Valid(target) ||
            actor.EncounterId != context.EncounterId || target.EncounterId != context.EncounterId ||
            events.EncounterId != context.EncounterId ||
            actor.ActorId != context.Actor.CombatantId || target.ActorId != context.TargetCombatant.CombatantId ||
            actor.Budget.PolicyId != target.Budget.PolicyId ||
            actor.ActorId == target.ActorId && (actor != target || context.Actor != context.TargetCombatant))
            return "invalid-input";
        if (mappingRevision != context.ExpectedMappingRevision)
            return "stale-revision";
        return authority.Authorizes(catalog, context, actor, target, mappingRevision, events)
            ? null : "unauthorized";
    }

    // Both models use the exact same ordinary health, condition, relationship,
    // magic and event pipeline. The mapping remains a read dependency.
    public static NativeCombatTargetExecutionPlan PlanOrdinary(NativeCatalogSnapshot catalog,
        NativeCombatTargetContext context, long mappingRevision, NativeCombatHealthExecutionState state,
        NativeCombatHealthExecutionRequest request, INativeCombatTargetExecutionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        if (state is not { Health: { } health, Events: { } events, Activities: { } activities } ||
            context.Actor is null || context.TargetCombatant is null ||
            activities.Any(x => x is null) ||
            activities.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            activities.SingleOrDefault(x => x.ActorId == context.Actor.CombatantId) is not { } actor ||
            activities.SingleOrDefault(x => x.ActorId == context.TargetCombatant.CombatantId) is not { } target)
            return Fail("invalid-input", "Actual participant snapshots required in the shared encounter.");
        var validation = Validate(catalog, context, actor, target, events, mappingRevision, authority);
        if (validation is not null)
            return Fail(validation, "Exact current combatant and target mapping required.");
        if (context.Target.ReceiverKind != NativeCombatDamageReceiverKind.OrdinaryHealth)
            return Fail("receiver-required", "The actual target requires its explicit source-specific receiver.");
        if (health.OwnerId != context.Target.ReceiverOwnerId ||
            (request.Damage?.Damage.TargetId ?? request.Recovery?.TargetId) != context.Target.TargetId ||
            events.Stack?.LastOrDefault()?.Opening.ActorId != actor.ActorId)
            return Fail("invalid-input", "Health, actor and operation must match the exact bound target.");
        if (health.Revision != context.Target.ExpectedReceiverRevision)
            return Fail("stale-revision", "Current health receiver changed.");
        var candidate = NativeCombatHealthExecution.Plan(catalog, state, request, authority);
        if (candidate.Status != "ready-for-owner-commit" || candidate.Envelope is not { } envelope)
            return Fail(candidate.Status, candidate.Reason ?? "Ordinary health execution rejected.");
        var next = candidate with { Envelope = envelope with { Revisions =
            Array.AsReadOnly(envelope.Revisions.Append(new NativeCombatExecutionRevision(
                "target-mapping", context.MappingOwnerId, mappingRevision, mappingRevision)).ToArray()) } };
        return authority.CanReceiveAtomically(catalog, context, state, request, next)
            ? new("ready-for-owner-commit", next)
            : Fail("owner-transaction-unavailable", "Exact target routing and all consequences require atomic receiving.");
    }

    // Specialized damage receives the same grouped/typed calculation without
    // inferring component HP, alternative vitality, phase ordering or spillover.
    // Source-specific receiving must still settle the complete handoff.
    public static NativeCombatTargetExecutionPlan PrepareSpecializedDamage(NativeCatalogSnapshot catalog,
        NativeCombatTargetContext context, long mappingRevision, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, long receiverRevision,
        NativeCombatSpecializedDamageRequest request, INativeCombatTargetExecutionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var validation = Validate(catalog, context, actor, target, events, mappingRevision, authority);
        if (validation is not null)
            return Fail(validation, "Exact current combatant and target mapping required.");
        if (context.Target.ReceiverKind != NativeCombatDamageReceiverKind.SourceSpecific)
            return Fail("invalid-input", "Ordinary health requires the ordinary health execution path.");
        if (receiverRevision != context.Target.ExpectedReceiverRevision)
            return Fail("stale-revision", "Current source-specific receiver changed.");
        var r = request;
        if (!Id(r.EventId) || !Id(r.SourceId) || r.TargetId != context.Target.TargetId ||
            r.Damage is not { } damage || damage.CurrentHitPoints is not null || damage.MaximumHitPoints is not null ||
            r.Checkpoint is not { } checkpoint || checkpoint.EncounterId != context.EncounterId ||
            checkpoint.Operation != NativeCombatEventOperation.Provisional &&
                !(checkpoint.Operation == NativeCombatEventOperation.Resolve && checkpoint.Outcome == NativeCombatEventOutcome.Completed) ||
            !Id(checkpoint.ActivityId) || !Id(checkpoint.CommandId) || !Id(checkpoint.EvidenceId) ||
            new[] { r.EventId, checkpoint.ActivityId, checkpoint.CommandId }.Distinct(StringComparer.Ordinal).Count() != 3 ||
            r.Attack is { } a && (a.EventId != checkpoint.ActivityId || a.AttackerId != actor.ActorId ||
                a.DefenderId != r.TargetId || a.EncounterId != context.EncounterId || a.SourceId != r.SourceId))
            return Fail("invalid-input", "Exact actual specialized target, grouped damage and distinct checkpoint required.");
        bool automaticCritical = r.AutomaticCriticalGrant is not null;
        if (automaticCritical && (r.Attack is not null || r.DamageGroups is null ||
                r.AttackDisposition != NativeDamageAttackDisposition.ResolvedCriticalHit ||
                r.CriticalChain is not null || !NativeOffensiveFullTurn.ValidGrant(r.AutomaticCriticalGrant!) ||
                r.AutomaticCriticalGrant!.Kind != NativeOffensiveFullTurnKind.CoupDeGrace ||
                r.AutomaticCriticalGrant.ActorId != actor.ActorId || r.AutomaticCriticalGrant.TargetId != r.TargetId ||
                r.AutomaticCriticalGrant.EventId != checkpoint.ActivityId ||
                r.AutomaticCriticalGrant.EncounterId != context.EncounterId ||
                r.AutomaticCriticalGrant.SourceId != r.SourceId ||
                r.CriticalEvidenceId == r.AutomaticCriticalGrant.ProcedureId))
            return Fail("invalid-input", "Exact paid automatic critical constituent required.");
        if (r.DamageGroups is null
            ? r.AttackDisposition is not null || r.CriticalEvidenceId is not null ||
                r.TypedCritical is not null || r.DefensiveDamageGrant is not null ||
                r.DefensiveGroupId is not null || r.ContextualProfileRolls is not null || r.CriticalChain is not null
            : damage.DamageModificationPercent != 0 ||
                (r.DefensiveDamageGrant is null) != (r.DefensiveGroupId is null) ||
                (r.Attack is null && !automaticCritical) != (r.AttackDisposition is null) ||
                (r.AttackDisposition == NativeDamageAttackDisposition.ResolvedCriticalHit) != (r.TypedCritical is not null) ||
                (!automaticCritical && r.TypedCritical is not null) != (r.CriticalChain is not null) ||
                (r.AttackDisposition is NativeDamageAttackDisposition.ResolvedCriticalHit or NativeDamageAttackDisposition.ResolvedCriticalMiss
                    ? !Id(r.CriticalEvidenceId) : r.CriticalEvidenceId is not null) ||
                r.CriticalEvidenceId == r.EventId || r.CriticalEvidenceId == checkpoint.CommandId ||
                r.CriticalEvidenceId == checkpoint.ActivityId)
            return Fail("invalid-input", "Exact grouped damage, disposition and critical evidence required.");
        if (r.DefensiveDamageGrant is { } defense &&
            (!NativeDefensiveResponseResolution.ValidGrant(defense) ||
             defense.Kind != NativeDefensiveEffectKind.FlatDamageReduction ||
             (r.Attack is null && r.AutomaticCriticalGrant is null) || defense.EncounterId != context.EncounterId ||
             defense.AttackEventId != (r.Attack?.EventId ?? r.AutomaticCriticalGrant?.EventId) || defense.AttackerId != actor.ActorId ||
             defense.ProtectedTargetId != r.TargetId || defense.DamageEventId != r.EventId))
            return Fail("invalid-input", "Exact scoped defensive reduction required.");
        if (damage.RulesetId != catalog.RulesetId || damage.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (checkpoint.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Current event checkpoint changed.");
        if (events.Stack?.LastOrDefault() is not { } frame ||
            frame.Opening.ActivityId != checkpoint.ActivityId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != r.SourceId || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact unresolved source event required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted source eligibility first.");
        if (r.AutomaticCriticalGrant is { } automatic &&
            (frame.Phase != NativeCombatEventPhase.During || frame.Opening.ParentId != automatic.ProcedureId ||
                events.Stack.Count < 2 || events.Stack[^2].Opening.ActivityId != automatic.ProcedureId ||
                events.Stack[^2].Opening.ActorId != actor.ActorId ||
                events.Stack[^2].Phase != NativeCombatEventPhase.During ||
                actor.OffensiveFullTurn is not { } paid || paid.Id != automatic.ProcedureId ||
                paid.SourceId != automatic.SourceId || paid.Declaration.Kind != automatic.Kind ||
                !paid.AttemptedTargetIds.Contains(r.TargetId, StringComparer.Ordinal)))
            return Fail("invalid-timing", "Actual paid parent and automatic constituent required.");
        if (!authority.Authorizes(catalog, context, actor, target, events, receiverRevision, r))
            return Fail("unauthorized", "Actual specialized damage, receiver and consequences not verified.");
        NativeVerifiedCombatAttackResult? rolled = null;
        if (r.Attack is { } attack)
        {
            rolled = NativeVerifiedCombatAttack.Resolve(catalog, attack, authority);
            if (rolled.Status == "resolved" && rolled.Attack?.Hit is bool hit)
            {
                if (r.AttackDisposition is { } disposition &&
                    disposition != (hit ? NativeDamageAttackDisposition.OrdinaryHit : NativeDamageAttackDisposition.OrdinaryMiss))
                    return Fail("invalid-input", "Exact historical attack disposition required.");
                if (!hit) return Fail("miss", "An ordinary miss does not authorize specialized damage.");
            }
            else if (rolled.Status == "critical-resolution-required" &&
                r.AttackDisposition == NativeDamageAttackDisposition.ResolvedCriticalMiss && rolled.Attack?.Hit == false)
                return Fail("miss", "A settled critical miss does not authorize specialized damage.");
            else if (rolled.Status != "critical-resolution-required" ||
                r.AttackDisposition != NativeDamageAttackDisposition.ResolvedCriticalHit || rolled.Attack?.Hit != true)
                return Fail(rolled.Status, rolled.Reason ?? "Specialized attack requires settled hit evidence.");
        }
        var profile = r.Attack?.ContextualProfile;
        if (profile is null && r.Attack?.Training.Kind is NativeCombatAttackSourceKind.Unarmed or NativeCombatAttackSourceKind.Natural)
            return Fail("profile-required", "Exact damaging anatomical profile required.");
        if (profile is null && r.ContextualProfileRolls is not null ||
            profile is not null && (r.DamageGroups is null ||
                (r.TypedCritical is null) != (r.ContextualProfileRolls is not null)))
            return Fail("invalid-input", "Contextual damage needs exact typed profile rolls or critical dice.");
        if (profile is not null && profile.DamageDice.Count == 0)
            return Fail("no-damage", "Non-damaging contact does not authorize a damage event.");
        NativeGroupedCombatDamageResult? grouped = null;
        NativeCombatDamageResult mitigation;
        if (r.DamageGroups is { } groups)
        {
            NativeTypedCriticalResult? critical = null;
            if (r.TypedCritical is { } composition)
            {
                if (!automaticCritical && (r.Attack is not { } originating || rolled is null ||
                    !NativeTypedCriticalResolution.MatchesAttackCritical(originating, rolled, r.CriticalChain, composition, authority)))
                    return Fail("invalid-input", "Critical tier must match the verified originating attack and actual escalation dice.");
                critical = NativeTypedCriticalResolution.Resolve(composition);
                if (!NativeTypedCriticalResolution.MatchesDamageGroups(critical, groups))
                    return Fail("invalid-input", "Critical components must match actual typed damage groups.");
            }
            grouped = NativeGroupedCombatDamage.Resolve(groups, damage.ApplicableDamageReduction,
                r.DefensiveGroupId, r.DefensiveDamageGrant?.Amount ?? 0);
            if (grouped.Status != "resolved" || grouped.IncomingDamage != damage.IncomingDamage ||
                grouped.ModifiedDamage is not int modified || grouped.FinalDamage is not int final)
                return Fail("invalid-input", grouped.Reason ?? "Incoming damage must match grouped totals.");
            if (profile is not null && (r.TypedCritical is { } criticalProfile
                ? !NativeContextualAttackProfiles.MatchesCriticalDamage(profile, criticalProfile)
                : !NativeContextualAttackProfiles.MatchesOrdinaryDamage(profile, r.ContextualProfileRolls, groups)))
                return Fail("invalid-input", "Damage components do not match the verified contextual profile.");
            if (authority is not INativeSpecializedGroupedDamageAuthority groupedAuthority ||
                !groupedAuthority.AuthorizesSpecializedGroupedDamage(catalog, context, actor, target, events,
                    receiverRevision, r, grouped, critical))
                return Fail("unauthorized", "Exact specialized grouped damage and critical evidence not verified.");
            mitigation = new("resolved", ModifiedDamage: modified, AppliedDamageReduction: modified - final, FinalDamage: final);
        }
        else mitigation = NativeCombatDamageResolver.Resolve(damage);
        if (mitigation.Status != "resolved" || mitigation.FinalDamage is null)
            return Fail(mitigation.Status, mitigation.Reason ?? "Specialized damage arithmetic unresolved.");
        var reads = new List<NativeCombatExecutionRevision> {
            new("target-mapping", context.MappingOwnerId, mappingRevision, mappingRevision),
            new("activity", actor.ActorId, actor.Revision, actor.Revision),
            new("events", events.EncounterId, events.Revision, events.Revision),
            new("specialized-receiver", context.Target.ReceiverOwnerId, receiverRevision, receiverRevision)
        };
        if (actor.ActorId != target.ActorId)
            reads.Add(new("activity", target.ActorId, target.Revision, target.Revision));
        var handoff = new NativeCombatSpecializedDamageHandoff(context, r.EventId, r.SourceId,
            checkpoint.ActivityId, checkpoint.CommandId, events.Revision, mitigation, r.Attack, rolled,
            Array.AsReadOnly(reads.ToArray()), grouped, r);
        return new("receiver-required", Specialized: handoff,
            Reason: "Explicit authored receiver must settle damage and all consequences before event commitment.");
    }

    public static NativeCombatTargetExecutionPlan PrepareSpecializedDirectZero(NativeCatalogSnapshot catalog,
        NativeCombatTargetContext context, long mappingRevision, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, long receiverRevision,
        NativeCombatSpecializedZeroRequest request, INativeSpecializedZeroAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var validation = Validate(catalog, context, actor, target, events, mappingRevision, authority);
        if (validation is not null) return Fail(validation, "Exact current target mapping required.");
        if (context.Target.ReceiverKind != NativeCombatDamageReceiverKind.SourceSpecific)
            return Fail("invalid-input", "Ordinary health requires its ordinary direct-zero receiver.");
        if (receiverRevision != context.Target.ExpectedReceiverRevision)
            return Fail("stale-revision", "Current specialized receiver changed.");
        if (!Id(request.EventId) || !Id(request.SourceId) || request.TargetId != context.Target.TargetId ||
            request.Evidence is not { } evidence || !Id(evidence.SourceActivityId) || !Id(evidence.EvidenceId) ||
            evidence.Defeat is not null ||
            request.Checkpoint is not { } checkpoint || checkpoint.EncounterId != context.EncounterId ||
            checkpoint.ActivityId != evidence.SourceActivityId || !Id(checkpoint.CommandId) || !Id(checkpoint.EvidenceId) ||
            new[] { request.EventId, evidence.SourceActivityId, evidence.EvidenceId, checkpoint.CommandId }
                .Distinct(StringComparer.Ordinal).Count() != 4 ||
            checkpoint.Operation != NativeCombatEventOperation.Provisional &&
                !(checkpoint.Operation == NativeCombatEventOperation.Resolve && checkpoint.Outcome == NativeCombatEventOutcome.Completed))
            return Fail("invalid-input", "Exact specialized non-damage consequence and distinct receipts required.");
        if (checkpoint.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Current event checkpoint changed.");
        if (events.Stack?.LastOrDefault() is not { } frame ||
            frame.Opening.ActivityId != checkpoint.ActivityId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != request.SourceId || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact unresolved source event required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted source eligibility first.");

        NativeVerifiedCriticalAttackPlan? critical = null;
        if (evidence.Attack is not null || evidence.CriticalChain is not null)
        {
            if (evidence.Attack is not { } attack || evidence.CriticalChain is not { } chain ||
                attack.EncounterId != context.EncounterId || attack.AttackerId != actor.ActorId ||
                attack.SourceId != request.SourceId || attack.EventId != evidence.SourceActivityId ||
                authority is not INativeCriticalAttackEvidenceAuthority criticalAuthority)
                return Fail("invalid-input", "Exact historical triple-critical source required.");
            critical = NativeVerifiedCriticalAttack.Resolve(catalog,
                new(attack, chain, evidence.EvidenceId), criticalAuthority);
            if (critical.Status != "resolved" || critical.Consequence is not { Tier: 3 } consequence ||
                consequence.Outcome is not (NativeCriticalOutcome.ReduceActorToZero or NativeCriticalOutcome.ReduceTargetToZero) ||
                consequence.ZeroHpOwnerId != request.TargetId)
                return Fail("invalid-input", "The actual critical consequence must identify the exact specialized target.");
        }
        if (!authority.AuthorizesSpecializedZero(catalog, context, actor, target, events, receiverRevision, request))
            return Fail("unauthorized", "Exact specialized source and consequences not verified.");
        var reads = new List<NativeCombatExecutionRevision>
        {
            new("target-mapping", context.MappingOwnerId, mappingRevision, mappingRevision),
            new("activity", actor.ActorId, actor.Revision, actor.Revision),
            new("events", events.EncounterId, events.Revision, events.Revision),
            new("specialized-receiver", context.Target.ReceiverOwnerId, receiverRevision, receiverRevision)
        };
        if (actor.ActorId != target.ActorId)
            reads.Add(new("activity", target.ActorId, target.Revision, target.Revision));
        return new("receiver-required", Reason: "The explicit source-specific owner must receive the non-damage consequence.",
            SpecializedZero: new(context, request, critical, Array.AsReadOnly(reads.ToArray())));
    }

}
