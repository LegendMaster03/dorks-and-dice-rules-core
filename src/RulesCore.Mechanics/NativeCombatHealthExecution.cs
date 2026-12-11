using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Native state revisions in the complete read/write set. The owner
/// binds these to actual persistent aggregate revisions and before-values.
/// Equal revisions mean a read dependency, not permission to rewrite it.</summary>
public sealed record NativeCombatExecutionRevision(string Domain, string OwnerId,
    long ExpectedRevision, long CandidateRevision);

/// <summary>Exact operation correlation for a trusted owner receiver. New
/// receipts are claimed only when the entire transaction commits; the activity
/// is a reference to its existing event, not a second action entitlement.
/// This envelope is not authentication, a durable receipt, or a public command.</summary>
public sealed record NativeCombatExecutionEnvelope(string RulesetId, string Fingerprint,
    string EncounterId, string ActorId, string TargetId, string SourceId,
    string ActivityId, string OperationId, string CheckpointId,
    IReadOnlyList<string> NewReceiptIds, IReadOnlyList<NativeCombatExecutionRevision> Revisions);

/// <summary>Existing owner snapshots, not an aggregate or a new state store.</summary>
public sealed record NativeCombatHealthExecutionState(NativeHealthState Health,
    NativeMagicLifecycleSnapshot Magic, NativeConditionOccurrenceSnapshot Conditions,
    NativeGrappleState Grapples, NativeCombatEventState Events,
    IReadOnlyList<NativeCombatActivityState> Activities);

/// <summary>Exactly one ordinary health procedure at its current event
/// checkpoint. Consequences bind to the original owner revisions; the
/// coordinator alone advances the intermediate magical revision after damage.
/// No resource payment, source entitlement or exceptional vitality is inferred.</summary>
public sealed record NativeCombatHealthExecutionRequest(
    NativeCombatEventCommand Checkpoint, string MagicScopeId, long ExpectedMagicRevision,
    long ExpectedConditionRevision, long ExpectedGrappleRevision,
    NativeCombatHealthSettlementRequest? Damage = null, NativeCombatRecoveryRequest? Recovery = null,
    NativeConditionRelationshipRequest? Consequences = null,
    NativeCoupDeGraceRequest? CoupDeGrace = null,
    NativeCreatureConditionRiderRequest? CreatureRiders = null);

// Exact health owner snapshots and ordinary roll evidence for a single
// resolved spell delivery, shared by the held and cooperative receivers.
public sealed record NativeSpellHealthReceiving(NativeCombatHealthExecutionState State,
    NativeCombatHealthExecutionRequest Request, NativeVerifiedSavingThrowRequest? Save = null);

public sealed record NativeCombatHealthExecutionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null,
    NativeHealthState? Health = null, NativeMagicLifecycleSnapshot? Magic = null,
    NativeConditionOccurrencePlan? Conditions = null, NativeGrappleState? Grapples = null,
    NativeCombatEventState? Events = null, NativeCombatDamageResult? Mitigation = null,
    NativeHealthConditionChange? HealthCondition = null, string? Reason = null,
    NativeCoupDeGracePlan? CoupDeGrace = null,
    NativeCombatDefeatEvidence? Defeat = null, NativeCombatDamageTriggers? DamageTriggers = null,
    NativeGroupedCombatDamageResult? GroupedMitigation = null, NativeCombatSurvivalSpend? SurvivalSpend = null,
    IReadOnlyList<NativeCreatureConditionRiderOutcome>? CreatureRiderOutcomes = null);

public interface INativeCombatHealthExecutionAuthority : INativeCombatHealthSettlementAuthority,
    INativeCombatRecoveryAuthority, INativeConditionRelationshipAuthority, INativeCombatEventAuthority
{
    /// <summary>Verify the authenticated actor/campaign/target and exact source
    /// entitlement; complete current snapshots, original event and policy,
    /// all global receipt claims and persistent root revisions. Verify that
    /// all required state replacements and remaining on-apply/inventory,
    /// position, payload and source-specific consequences can be received
    /// atomically by their actual owners. If any owner cannot participate,
    /// return false. This method authorizes a candidate only; it writes
    /// nothing. The receiver must recheck the complete read set, atomically
    /// apply all changes and claim new receipts, or reject without mutation.</summary>
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
        NativeCombatHealthExecutionRequest request, NativeCombatHealthExecutionPlan candidate);
}

public interface INativeCoupDeGraceHealthExecutionAuthority : INativeCombatHealthExecutionAuthority,
    INativeCoupDeGraceAuthority
{
    // Verify the actually issued and unconsumed constituent grant, exact
    // current eligible target and critical damage, actual Fortitude roll,
    // applicable condition and magic consequences, and receipt non-replay.
    // Final CanReceiveAtomically must consume that grant together with
    // the complete composed plan, not just its ordinary health changes.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
        NativeCombatHealthExecutionRequest request);
}

/// <summary>Reference composition of the existing health, condition, magic,
/// relationship and event planners. No partial candidate survives rejection.
/// Only a successful owning transaction may report committed execution.</summary>
public static class NativeCombatHealthExecution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeCombatHealthExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeCombatHealthExecutionPlan Plan(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState current, NativeCombatHealthExecutionRequest request,
        INativeCombatHealthExecutionAuthority authority) =>
        PlanCore(catalog, current, request, authority, null);

    // Only a typed, internally resolved spell outcome may link a distinct
    // health operation to its already-paid spell delivery activity. Public
    // ordinary health commands retain the original activity identity check.
    internal static NativeCombatHealthExecutionPlan PlanSpellOutcome(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState current, NativeCombatHealthExecutionRequest request,
        NativeMagicOutcome outcome, INativeCombatHealthExecutionAuthority authority)
    {
        if (outcome is null || request is null || request.Checkpoint is not { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } checkpoint || !Id(checkpoint.ActivityId) ||
            request.CoupDeGrace is not null ||
            !(outcome.Kind switch
            {
                NativeMagicOutcomeKind.Damage => request.Recovery is null &&
                    request.Damage?.Damage is { } damage && damage.TargetId == outcome.TargetId &&
                    outcome.Amount == damage.IncomingDamage &&
                    (damage.Origin == NativeDamageOriginKind.Other ||
                        damage.Origin == NativeDamageOriginKind.Attack &&
                        damage.Attack?.EventId == checkpoint.ActivityId &&
                        damage.AttackDisposition == NativeDamageAttackDisposition.OrdinaryHit),
                NativeMagicOutcomeKind.Heal => request.Damage is null &&
                    request.Recovery is { } recovery && recovery.TargetId == outcome.TargetId &&
                    outcome.HealthCommand is { Operation: NativeHealthOperation.Heal } command &&
                    recovery.Health == command,
                _ => false
            }))
            return Fail("invalid-input", "Exact resolved ordinary spell health outcome required.");
        return PlanCore(catalog, current, request, authority, checkpoint.ActivityId);
    }

    // Common source-pinned delivery receiving. Calling source owners
    // establish the paid activity and current target mapping before entering.
    internal static NativeCombatHealthExecutionPlan ReceiveSpellHealth(NativeCatalogSnapshot catalog,
        NativeMagicDefinition definition, NativeMagicTarget delivery, NativeMagicTargetResult outcome,
        NativeMagicOutcome resolved, NativeCombatTargetContext mapping, NativeCombatActivityState actor,
        NativeCombatActivityState target, string sourceId, NativeSpellHealthReceiving receiving,
        INativeCombatHealthExecutionAuthority authority)
    {
        var hs = receiving.State;
        var hr = receiving.Request;
        var health = hs.Health;
        var cp = hr.Checkpoint;
        if (resolved.Kind == NativeMagicOutcomeKind.Damage)
        {
            if (hr.Damage?.Damage is not { } dr || hr.Recovery is not null ||
                dr.TargetId != delivery.TargetId || dr.HealthOwnerId != health.OwnerId ||
                dr.SourceId != sourceId || dr.IncomingDamage != resolved.Amount)
                return Fail("invalid-input", "Exact resolved spell damage grouping and source required.");
            // Attack-origin damage retains all applicable attack/defense
            // and mitigation rules. A save-based spell is not an attack.
            if (definition.Delivery == NativeMagicDelivery.Attack)
            {
                if (dr.Origin != NativeDamageOriginKind.Attack ||
                    dr.AttackDisposition != NativeDamageAttackDisposition.OrdinaryHit ||
                    dr.Attack is not { Training.Kind: NativeCombatAttackSourceKind.Spell } attack ||
                    receiving.Save is not null || attack.EventId != cp.ActivityId ||
                    attack.AttackerId != actor.ActorId || attack.DefenderId != target.ActorId ||
                    attack.AttackerSizeId != mapping.Actor.SizeId ||
                    attack.DefenderSizeId != mapping.TargetCombatant.SizeId ||
                    attack.FirstDie != delivery.DefenseRoll?.First ||
                    attack.SecondDie != delivery.DefenseRoll?.Second)
                    return Fail("invalid-input", "Exact historical native spell attack required.");
                var actual = NativeVerifiedCombatAttack.Resolve(catalog, attack, authority);
                if (actual.Status != "resolved" || actual.Attack is not { Hit: true } hit ||
                    hit.NaturalDie != outcome.SelectedRoll || hit.AttackTotal != outcome.Total ||
                    hit.ArmorClass != outcome.Defense || hit.RollMode != delivery.DefenseRoll?.Mode)
                    return Fail("receiver-required", "Actual ordinary native attack must agree with the spell delivery; critical or conflicting outcomes need adjudication.");
            }
            else if (definition.Delivery == NativeMagicDelivery.Save)
            {
                if (dr.Origin != NativeDamageOriginKind.Other || dr.Attack is not null ||
                    receiving.Save is not { } save || save.EventId != cp.ActivityId ||
                    save.EncounterId != actor.EncounterId || save.ActorId != target.ActorId ||
                    save.SourceId != sourceId || save.Dc != outcome.Defense ||
                    save.SaveId != definition.Save?.ToString().ToLowerInvariant() ||
                    save.FirstDie != delivery.DefenseRoll?.First || save.SecondDie != delivery.DefenseRoll?.Second)
                    return Fail("invalid-input", "Exact historical native saving throw required.");
                var actual = NativeVerifiedSavingThrow.Resolve(catalog, save, authority);
                if (actual.Status != "resolved" || actual.Succeeded is not bool succeeded ||
                    actual.NaturalFace != outcome.SelectedRoll || actual.Total != outcome.Total ||
                    actual.Mode != delivery.DefenseRoll?.Mode ||
                    (outcome.DeliveryOutcome == "partial" && !succeeded) ||
                    (outcome.DeliveryOutcome == "full" && succeeded &&
                        definition.SaveSuccess != NativeMagicSuccessEffect.Full))
                    return Fail("receiver-required", "Actual ordinary native save must agree with the spell delivery.");
            }
            else return Fail("receiver-required", "Unsupported spell damage delivery.");
        }
        else if (hr.Recovery is not { } recovery || hr.Damage is not null || receiving.Save is not null ||
            definition.Delivery != NativeMagicDelivery.Automatic ||
            recovery.Health != resolved.HealthCommand || recovery.SourceId != sourceId ||
            recovery.TargetId != delivery.TargetId || recovery.HealthOwnerId != health.OwnerId)
            return Fail("invalid-input", "Exact resolved healing and ordinary zero-HP source required.");

        var settled = PlanSpellOutcome(catalog, hs, hr, resolved, authority);
        if (settled.Status != "ready-for-owner-commit" || settled.Envelope is null ||
            settled.Health is not { } afterHealth || settled.Events is null)
            return Fail(settled.Status, settled.Reason ?? "Complete spell health consequences rejected.");
        // Health Apply copies the read-only Hit Dice collection on
        // each pure evaluation. Compare its contents, not its identity.
        if (resolved.Kind == NativeMagicOutcomeKind.Heal &&
            (resolved.HealthResult?.State is not { } expected ||
                afterHealth with { HitDice = expected.HitDice } != expected ||
                !afterHealth.HitDice.SequenceEqual(expected.HitDice)))
            return Fail("invalid-input", "Shared recovery must match the resolved spell healing candidate.");

        return settled;
    }

    private static NativeCombatHealthExecutionPlan PlanCore(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState current, NativeCombatHealthExecutionRequest request,
        INativeCombatHealthExecutionAuthority authority, string? linkedSpellActivity)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (current is not { Health: { } health, Magic: { } magic, Conditions: { } conditions,
                Grapples: { } grapples, Events: { } events, Activities: { } activities } ||
            !NativeHealthResolution.Valid(health) || !NativeMagicalPersistence.Valid(magic) ||
            !NativeGrappleResolution.Valid(grapples) || !Id(conditions.ScopeId) ||
            conditions.ScopeId != grapples.EncounterId || conditions.ScopeId != events.EncounterId ||
            !Id(r.MagicScopeId) || magic.ScopeId != r.MagicScopeId ||
            conditions.Revision is < 0 or long.MaxValue || conditions.Roots is null ||
            activities.Count > 10000 || activities.Any(a => a is null ||
                !NativeCombatActivityResolution.Valid(a) || a.EncounterId != events.EncounterId) ||
            activities.Select(a => a.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            (r.Damage is null) == (r.Recovery is null) ||
            r.Checkpoint is not { } checkpoint || checkpoint.EncounterId != events.EncounterId ||
            (checkpoint.Operation != NativeCombatEventOperation.Provisional &&
                !(checkpoint.Operation == NativeCombatEventOperation.Resolve &&
                    checkpoint.Outcome == NativeCombatEventOutcome.Completed)))
            return Fail("invalid-input", "Exact current owner snapshots and one ordinary health procedure required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint ||
            magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "One current native catalog required.");
        if (r.ExpectedMagicRevision != magic.Revision || r.ExpectedConditionRevision != conditions.Revision ||
            r.ExpectedGrappleRevision != grapples.Revision || checkpoint.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "A participating owner snapshot changed.");

        var damage = r.Damage?.Damage;
        var recovery = r.Recovery;
        if (r.Damage is not null && damage is null || recovery is not null && recovery.Health is null)
            return Fail("invalid-input", "Exact health command required.");
        string encounter = damage?.EncounterId ?? recovery!.EncounterId;
        string target = damage?.TargetId ?? recovery!.TargetId;
        string source = damage?.SourceId ?? recovery!.SourceId;
        string operation = damage?.EventId ?? recovery!.Health.EventId;
        var automatic = damage?.AutomaticCriticalGrant;
        if ((automatic is not null) != (r.CoupDeGrace is not null))
            return Fail("adjudication-required", "Automatic critical damage requires its exact specialized consequence procedure.");
        string activity = damage?.Attack?.EventId ?? automatic?.EventId ?? linkedSpellActivity ??
            recovery?.DirectZero?.SourceActivityId ?? operation;
        if (encounter != events.EncounterId || !Id(target) || !Id(source) || !Id(operation) ||
            checkpoint.ActivityId != activity ||
            events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != activity ||
            frame.Opening.SourceId != source || frame.Phase == NativeCombatEventPhase.After ||
            damage?.Attack is { } attack && frame.Opening.ActorId != attack.AttackerId ||
            recovery?.DirectZero?.Attack is { } criticalAttack && frame.Opening.ActorId != criticalAttack.AttackerId)
            return Fail("invalid-timing", "Exact current source activity and health operation required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the current activity before settlement.");
        if (recovery?.Health.Operation == NativeHealthOperation.DeathSave && frame.Opening.ActorId != target)
            return Fail("invalid-input", "The death save must belong to its exact dying actor.");
        if (recovery is not null && health.CurrentHitPoints == 0 && !health.Dead &&
            (!Id(recovery.ZeroConditionOccurrenceId) ||
                !conditions.Roots.Contains(new NativeConditionOccurrence(target, "condition.unconscious",
                    recovery.ZeroConditionOccurrenceId!))))
            return Fail("invalid-input", "Exact live ordinary zero-HP condition root required.");

        if (r.CoupDeGrace is { } coupRequest)
        {
            if (automatic is not { Kind: NativeOffensiveFullTurnKind.CoupDeGrace } grant ||
                !NativeOffensiveFullTurn.ValidGrant(grant) || coupRequest.Damage != damage ||
                coupRequest.Save is not null ||
                grant.ActorId != frame.Opening.ActorId || grant.TargetId != target ||
                frame.Opening.Kind != NativeCombatEventKind.Activity || frame.Phase != NativeCombatEventPhase.During ||
                checkpoint.Operation != NativeCombatEventOperation.Resolve ||
                events.Stack.Count < 2 || frame.Opening.ParentId != grant.ProcedureId ||
                events.Stack[^2].Opening.ActivityId != grant.ProcedureId ||
                events.Stack[^2].Opening.ActorId != grant.ActorId ||
                events.Stack[^2].Phase != NativeCombatEventPhase.During ||
                activities.SingleOrDefault(a => a.ActorId == grant.ActorId)?.OffensiveFullTurn is not { } paid ||
                paid.Id != grant.ProcedureId || paid.SourceId != grant.SourceId ||
                paid.Declaration.Kind != grant.Kind || !paid.AttemptedTargetIds.Contains(target, StringComparer.Ordinal))
                return Fail("invalid-input", "Exact paid automatic critical constituent and actual Fortitude save required.");
            if (authority is not INativeCoupDeGraceHealthExecutionAuthority specialized ||
                !specialized.Authorizes(catalog, current, r))
                return Fail("unauthorized", "Actual unconsumed Coup de Grace grant and consequences not verified.");
        }

        // Cross-planner receipt namespace. A prior attack or death-save
        // boundary is a reference, not a newly consumed receipt here.
        var receipts = new List<string> { operation, checkpoint.CommandId };
        var references = new List<string>();
        if (activity != operation) references.Add(activity);
        if (recovery?.BoundaryReceiptId is { } boundary) references.Add(boundary);
        if (recovery?.DmDefeat is { } dm) references.Add(dm.AuthorizationId);
        if (damage?.CriticalEvidenceId is { } critical) references.Add(critical);
        if (recovery?.DirectZero is { } direct)
        {
            references.Add(direct.EvidenceId);
            if (direct.Defeat is { } defeat)
            {
                receipts.Add(defeat.EventId);
                if (defeat.SourceOccurrenceId is { } survival) references.Add(survival);
            }
        }
        if (r.CoupDeGrace is { } c)
        {
            references.Add(automatic!.ProcedureId);
            if (c.VerifiedSave is { } save) receipts.Add(save.EventId);
            if (c.ZeroConsequenceEventId is { } directZero) receipts.Add(directZero);
            if (c.DirectZeroDefeat is { } defeat)
            {
                receipts.Add(defeat.EventId);
                if (defeat.SourceOccurrenceId is { } survival) references.Add(survival);
            }
        }
        if (r.Damage is { } damageRequest)
        {
            if (damageRequest.MagicScopeId != magic.ScopeId ||
                damageRequest.ExpectedMagicRevision != magic.Revision || damageRequest.Concentration is null ||
                damageRequest.Concentration.Any(x => x?.Evidence is null))
                return Fail("invalid-input", "Damage and execution must use the same original magic snapshot.");
            if (damageRequest.AtZero is { } atZero) receipts.Add(atZero.EventId);
            if (damageRequest.Defeat is { } defeat)
            {
                receipts.Add(defeat.EventId);
                if (defeat.SourceOccurrenceId is { } survival) references.Add(survival);
            }
            foreach (var check in damageRequest.Concentration)
            {
                receipts.Add(check.Evidence.EventId);
                receipts.Add(check.Evidence.SaveEventId);
            }
        }
        if (r.Consequences is { } dependent)
        {
            if (dependent.ConditionMagic is not { Conditions: { } conditionCommand,
                    Terminations: { } terminations } || dependent.Breaks is null ||
                terminations.Any(x => x is null) || dependent.Breaks.Any(x => x is null) ||
                conditionCommand.ScopeId != conditions.ScopeId ||
                conditionCommand.ExpectedRevision != conditions.Revision ||
                dependent.ConditionMagic.MagicScopeId != magic.ScopeId ||
                dependent.ConditionMagic.ExpectedMagicRevision != magic.Revision ||
                dependent.ExpectedGrappleRevision != grapples.Revision)
                return Fail("invalid-input", "Consequences must bind to the same original snapshots.");
            receipts.Add(conditionCommand.EventId);
            receipts.AddRange(terminations.Select(x => x.EventId));
            receipts.AddRange(dependent.Breaks.Select(x => x.EventId));
        }
        if (receipts.Any(x => !Id(x)) || receipts.Distinct(StringComparer.Ordinal).Count() != receipts.Count ||
            references.Any(x => !Id(x) || receipts.Contains(x, StringComparer.Ordinal)))
            return Fail("invalid-input", "New receipt identities must be distinct from each other and prior references.");
        if (magic.Receipts.Any(x => receipts.Contains(x.EventId, StringComparer.Ordinal)))
            return Fail("duplicate-event", "A claimed receipt already exists in the magical scope.");

        NativeHealthState nextHealth;
        var nextMagic = magic;
        NativeHealthConditionChange? change;
        NativeCombatDamageResult? mitigation = null;
        NativeCombatDamageTriggers? triggers = null;
        NativeGroupedCombatDamageResult? groupedMitigation = null;
        NativeCombatDefeatEvidence? defeatEvidence = null;
        NativeCoupDeGracePlan? coup = null;
        NativeCombatSurvivalSpend? survivalSpend = null;
        IReadOnlyList<NativeCombatExecutionRevision>? defenseReads = null;
        if (r.Damage is { } dr)
        {
            var staged = NativeCombatHealthSettlement.PlanCore(catalog, health, magic, dr, authority, r.CoupDeGrace);
            if (staged.Status != "resolved" || staged.Health is null || staged.Magic is null)
                return Fail(staged.Status, staged.Reason ?? "Damage settlement rejected.");
            nextHealth = staged.Health;
            nextMagic = staged.Magic;
            change = staged.Condition;
            mitigation = staged.Damage?.Mitigation;
            triggers = staged.Damage?.Triggers;
            groupedMitigation = staged.Damage?.GroupedMitigation;
            defenseReads = staged.Damage?.DefenseReadRevisions;
            defeatEvidence = staged.Defeat;
            coup = staged.CoupDeGrace;
            survivalSpend = staged.SurvivalSpend;
        }
        else
        {
            var staged = NativeCombatRecoverySettlement.Plan(catalog, health, recovery!, authority);
            if (staged.Status != "resolved" || staged.Health?.State is not { } after)
                return Fail(staged.Status, staged.Reason ?? "Recovery settlement rejected.");
            nextHealth = after;
            change = staged.Condition;
            defeatEvidence = staged.Defeat;
            survivalSpend = staged.SurvivalSpend;
        }

        var riders = NativeCreatureConditionRiderReceiving.Receive(catalog, current, r, triggers, authority);
        if (riders.Status != "resolved") return Fail(riders.Status, riders.Reason ?? "Condition rider receiving rejected.");
        receipts.AddRange(riders.ReceiptIds ?? []);
        if (receipts.Any(x => !Id(x)) || receipts.Distinct(StringComparer.Ordinal).Count() != receipts.Count ||
            references.Any(x => receipts.Contains(x, StringComparer.Ordinal)))
            return Fail("invalid-input", "Rider receipts must be distinct from all existing operation receipts and references.");
        if (magic.Receipts.Any(x => receipts.Contains(x.EventId, StringComparer.Ordinal)))
            return Fail("duplicate-event", "A claimed rider receipt already exists in the magical scope.");

        NativeConditionOccurrencePlan? nextConditions = null;
        var nextGrapples = grapples;
        var rootChanges = new HashSet<NativeConditionOccurrenceChange>(riders.Changes ?? []);
        if (change is not null && !rootChanges.Add(NativeConditionOccurrenceChange.From(change)))
            return Fail("invalid-input", "Rider and health roots cannot overlap.");
        if ((rootChanges.Count == 0) != (r.Consequences is null))
            return Fail("adjudication-required", "Receive exact health and rider conditions and all linked consequences, or none.");
        if (r.Consequences is { } consequences)
        {
            var cm = consequences.ConditionMagic;
            var expected = new HashSet<NativeConditionOccurrenceChange>(rootChanges);
            foreach (var br in consequences.Breaks)
            {
                var hold = grapples.Holds.SingleOrDefault(x => x.Id == br.HoldId);
                if (hold is null || !rootChanges.Any(c => c.Add && c.Occurrence.TargetId == hold.HolderId))
                    return Fail("invalid-input", "Only an exact health- or rider-derived automatic hold break is eligible.");
                expected.Add(new(new(hold.HeldId, "condition.grappled", hold.Id), false));
                if (hold.Pinned) expected.Add(new(new(hold.HeldId, "condition.pinned", hold.Id), false));
            }
            if (cm.Conditions.Changes is not { } changes || changes.Count != expected.Count || !expected.SetEquals(changes))
                return Fail("invalid-input", "Receive only the exact HP- and rider-derived conditions and linked hold roots.");
            // Evaluate condition-driven termination against the result of
            // damage-driven maintenance, never the original magic twice.
            var settled = NativeConditionRelationshipSettlement.Plan(catalog, conditions, nextMagic, grapples,
                activities, consequences with { ConditionMagic = cm with { ExpectedMagicRevision = nextMagic.Revision } },
                authority);
            if (settled.Status != "resolved" || settled.Conditions?.Snapshot is null ||
                settled.Magic is null || settled.Grapples is null)
                return Fail(settled.Status, settled.Reason ?? "Dependent condition/relationship settlement rejected.");
            nextConditions = settled.Conditions;
            nextMagic = settled.Magic;
            nextGrapples = settled.Grapples;
        }

        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Event checkpoint rejected.");
        var revisions = new List<NativeCombatExecutionRevision>
        {
            new("health", health.OwnerId, health.Revision, nextHealth.Revision),
            new("magic", magic.ScopeId, magic.Revision, nextMagic.Revision),
            new("conditions", conditions.ScopeId, conditions.Revision, nextConditions?.Snapshot?.Revision ?? conditions.Revision),
            new("grapples", grapples.EncounterId, grapples.Revision, nextGrapples.Revision),
            new("events", events.EncounterId, events.Revision, advanced.State.Revision)
        };
        if (survivalSpend is { } spend)
            revisions.Add(new("survival-resource", spend.Before.ResourceOwnerId,
                spend.Before.ExpectedRevision, spend.Before.ExpectedRevision + 1));
        revisions.AddRange(activities.Select(a => new NativeCombatExecutionRevision("activity", a.ActorId,
            a.Revision, a.Revision)));
        foreach (var dependency in (defenseReads ?? []).Concat(riders.Revisions ?? []))
        {
            var existing = revisions.SingleOrDefault(v => v.Domain == dependency.Domain && v.OwnerId == dependency.OwnerId);
            if (existing is null) revisions.Add(dependency);
            else if (existing.ExpectedRevision != dependency.ExpectedRevision ||
                dependency.CandidateRevision != dependency.ExpectedRevision)
                return Fail("stale-revision", "Damage defense dependency conflicts with the receiving read set.");
        }
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint, encounter,
            frame.Opening.ActorId, target, source, activity, operation, checkpoint.CommandId,
            Array.AsReadOnly(receipts.ToArray()), Array.AsReadOnly(revisions.ToArray()));
        var candidate = new NativeCombatHealthExecutionPlan("ready-for-owner-commit", envelope, nextHealth, nextMagic,
            nextConditions, nextGrapples, advanced.State, mitigation, change, CoupDeGrace: coup,
            Defeat: defeatEvidence, DamageTriggers: triggers, GroupedMitigation: groupedMitigation, SurvivalSpend: survivalSpend,
            CreatureRiderOutcomes: riders.Outcomes);
        return authority.CanReceiveAtomically(catalog, current, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Complete owner authorization and atomic receiving are required.");
    }
}
