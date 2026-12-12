using RulesCore.Content;

namespace RulesCore.Mechanics;

// Historical owner-verified ordinary Block evidence; the response and
// damage have already been committed and are never executed again here.
internal sealed record NativeCommittedBlockEvidence(NativePendingDefensiveResponse Pending,
    NativeEquipmentDefenseCandidate Block, NativeDefensiveEffectGrant Grant,
    NativeCombatEventFrame ClosedResponse, int DieFace);
internal sealed record NativeEquipmentRedirectStrikeRequest(NativeCommittedBlockEvidence Block,
    NativeVerifiedDamageRequest OriginatingDamage, NativeCombatHealthSettlementPlan SettledDamage,
    NativeEquipmentDefenseContext Context, NativeStandardEquipmentAttackRequest Source,
    long ExpectedActivityRevision, long ExpectedGrappleRevision, long ExpectedConditionRevision,
    NativeCombatEventCommand Resolution, NativePhysicalContestRequest Contest,
    bool VerifiedSizeException = false, NativeForcedDisplacementRequest? Displacement = null);
internal interface INativeEquipmentRedirectStrikeAuthority : INativeForcedDisplacementAuthority
{
    // Independently verify the historical own Block entitlement, actual
    // shield occurrence/revision and AC, die and paid response receipt,
    // exact committed grouped physical damage and mitigation, actual
    // melee source, current reach, contest, geometry, effects and history.
    // Commit the one-use follow-up, event and dependent movement/hold
    // candidates together; no extra Reaction, attack, or damage.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        NativeEquipmentRedirectStrikeRequest request);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentRiderContestPlan PlanRedirectStrike(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
        NativeEquipmentRedirectStrikeRequest request, INativeEquipmentRedirectStrikeAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(activities);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentRiderContestPlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.redirect-strike";
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || !NativeGrappleResolution.Valid(grapples) ||
            actor.EncounterId != events.EncounterId || actor.EncounterId != grapples.EncounterId ||
            conditions.ScopeId != actor.EncounterId || conditions.Roots is null ||
            activities.Count > 10000 || activities.Any(x => x is null || !NativeCombatActivityResolution.Valid(x) ||
                x.EncounterId != actor.EncounterId || x.Budget.PolicyId != actor.Budget.PolicyId ||
                x.ActorId == actor.ActorId && x != actor) ||
            activities.Select(x => x.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count ||
            r.Context is not { Window: NativeEquipmentDefenseWindow.OwnBlockSettled,
                MeleeWeaponAttack: true, PhysicalWeaponAttack: true, OwnBlockReducedMeleeDamageToZeroVerified: true,
                AttackerWithinRepositionReachVerified: true } context ||
            context.ActorId != actor.ActorId || context.ProtectedTargetId != actor.ActorId ||
            r.Source is null || CategoryOf(r.Source.EquipmentTypeId) != "shield" ||
            r.Block is not { Pending: { ParentPhase: NativeCombatEventPhase.During, Request: { } response },
                Block: { Status: "staged", Effect: NativeEquipmentDefenseEffect.ReactionFlatReduction,
                    RequiredActivity: "reaction", Amount: int ac, DieSides: int sides } block,
                Grant: { } grant, ClosedResponse: { Phase: NativeCombatEventPhase.After,
                    Outcome: NativeCombatEventOutcome.Completed } closed } evidence ||
            !NativeDefensiveResponseResolution.ValidGrant(grant) ||
            grant.Kind != NativeDefensiveEffectKind.FlatDamageReduction || grant.EncounterId != actor.EncounterId ||
            grant.ReactorId != actor.ActorId || grant.ProtectedTargetId != actor.ActorId ||
            grant.AttackerId != context.AttackerId || grant.AttackEventId != context.AttackEventId ||
            grant.EquipmentOccurrenceId != item.HoldingId ||
            response.EncounterId != grant.EncounterId || response.ResponseEventId != grant.ResponseEventId ||
            response.ReactorId != grant.ReactorId || response.ProtectedTargetId != grant.ProtectedTargetId ||
            response.AttackerId != grant.AttackerId || response.AttackEventId != grant.AttackEventId ||
            response.SourceId != grant.SourceId || response.GrantOccurrenceId != grant.GrantOccurrenceId ||
            response.Kind != grant.Kind || response.DamageEventId != grant.DamageEventId ||
            response.EquipmentOccurrenceId != grant.EquipmentOccurrenceId ||
            block.TargetId != actor.ActorId || block.AttackEventId != grant.AttackEventId ||
            block.HoldingId != item.HoldingId || block.HoldingRevision != item.Revision ||
            block.Use is { TraitId: not "trait.equipment.bulwark" } ||
            sides != NativeTraitActivityDefenseEffects.BlockDieSides(catalog, block.Use is not null) ||
            NativeTraitActivityDefenseEffects.BlockReduction(ac, sides, evidence.DieFace) != grant.Amount ||
            block.Use is { } improvement && (improvement.ActorId != actor.ActorId ||
                improvement.EventId != grant.ResponseEventId || improvement.OriginatingAttackId != grant.AttackEventId ||
                improvement.HoldingId != item.HoldingId || improvement.HoldingRevision != item.Revision) ||
            closed.Opening is not { Kind: NativeCombatEventKind.Reaction, Timing: NativeCombatEventPhase.During } opening ||
            opening.ActivityId != grant.ResponseEventId || opening.ActorId != actor.ActorId ||
            opening.SourceId != grant.SourceId || opening.ParentId != grant.AttackEventId ||
            opening.ResourceAuthorizationId != grant.GrantOccurrenceId || opening.TriggerEvidenceId != response.TriggerEvidenceId ||
            closed.ResolutionEvidenceId != grant.SettlementEvidenceId ||
            r.OriginatingDamage is not { Origin: NativeDamageOriginKind.Attack, Attack: { } attack,
                DefensiveDamageGrant: { } usedGrant } damage || usedGrant != grant ||
            damage.AttackDisposition is not (NativeDamageAttackDisposition.OrdinaryHit or NativeDamageAttackDisposition.ResolvedCriticalHit) ||
            damage.EventId != grant.DamageEventId || damage.EncounterId != actor.EncounterId ||
            damage.TargetId != actor.ActorId || damage.SourceId != attack.SourceId ||
            attack.EncounterId != actor.EncounterId || attack.EventId != grant.AttackEventId ||
            attack.AttackerId != grant.AttackerId || attack.DefenderId != actor.ActorId ||
            attack.AttackKind != "melee" || attack.Training?.Kind != NativeCombatAttackSourceKind.Weapon ||
            r.SettledDamage is not { Status: "resolved", Health: { },
                Damage: { Status: "resolved", Attack: { Attack: { Hit: true } },
                    Health: { State: { } }, Mitigation: { Status: "resolved", FinalDamage: 0 } mitigation } } ||
            r.Resolution is not { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.ActivityId != context.EventId ||
            r.Contest is not { Kind: NativePhysicalContestKind.Reposition } contest ||
            contest.EncounterId != actor.EncounterId || contest.SourceId != trait ||
            contest.Initiator?.ActorId != actor.ActorId || contest.Opponent?.ActorId != grant.AttackerId)
            return Fail("invalid-input", "Exact settled own Block, melee damage, and Reposition evidence required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint ||
            damage.RulesetId != catalog.RulesetId || damage.Fingerprint != catalog.Fingerprint ||
            attack.RulesetId != catalog.RulesetId || attack.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != checkpoint.ExpectedRevision ||
            grapples.Revision != r.ExpectedGrappleRevision || conditions.Revision != r.ExpectedConditionRevision)
            return Fail("stale-revision", "Current combat state changed.");
        if (events.Stack is not { Count: >= 2 } ||
            events.Stack[^2] is not { Phase: NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed } parent ||
            parent.Opening.ActivityId != attack.EventId || parent.Opening.ActorId != attack.AttackerId ||
            parent.Opening.SourceId != attack.SourceId ||
            events.Stack[^1] is not { } frame || frame.Opening.ActivityId != context.EventId ||
            frame.Opening.ActorId != actor.ActorId || frame.Opening.SourceId != trait ||
            frame.Opening.Kind != NativeCombatEventKind.TriggeredEffect || frame.Opening.ParentId != attack.EventId ||
            frame.Opening.Timing != NativeCombatEventPhase.After || frame.Opening.TriggerEvidenceId != damage.EventId ||
            frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact post-damage follow-up window required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted follow-up first.");
        var receipts = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { attack.EventId, grant.ResponseEventId, damage.EventId, context.EventId,
                checkpoint.CommandId, contest.EventId }.Any(x => !ValidId(x) || !receipts.Add(x)))
            return Fail("invalid-input", "Distinct attack, Block, damage, outcome and contest receipts required.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, grapples, conditions, activities, r))
            return Fail("unauthorized", "Actual historical Block and complete consequences not verified.");
        // Counterfactual arithmetic only: check that this actual Block was
        // necessary for zero damage. Do not mutate HP or re-settle damage.
        var without = NativeCombatDamageResolver.Resolve(new(damage.RulesetId, damage.Fingerprint,
            damage.IncomingDamage, damage.DamageModificationPercent, damage.ApplicableDamageReduction));
        if (without.Status != "resolved")
            return Fail(without.Status, without.Reason ?? "Original mitigation unresolved.");
        if (without.FinalDamage is not > 0 || without.FinalDamage > grant.Amount ||
            without.ModifiedDamage != mitigation.ModifiedDamage ||
            mitigation.AppliedDamageReduction != mitigation.ModifiedDamage)
            return Fail("mastery-defense-trigger-inapplicable", "Own Block must be necessary for reducing the grouped damage to zero.");
        var staged = StageDefensiveMastery(projection, item, r.Source, trait, context);
        if (staged.Status != "staged" || staged.Use is not { } use)
            return Fail(staged.Status, "Redirect Strike activation rejected.");
        // The freshly staged source already resolved its authored distance.
        if (use.TraitId != trait || staged.Effect != NativeEquipmentDefenseEffect.RepositionContest ||
            staged.TargetId != grant.AttackerId || staged.Amount is not int maximum ||
            maximum <= 0 || staged.RequiredActivity is not null)
            return Fail("invalid-input", "Exact free Reposition outcome required.");
        var size = NativeSpatialResolution.ManeuverSize(NativeSpatialManeuver.Reposition,
            contest.Initiator.SizeId, contest.Opponent.SizeId, r.VerifiedSizeException);
        if (size.Status != "resolved" || size.Eligible != true)
            return Fail(size.Status == "resolved" ? "ineligible" : size.Status, size.Reason ?? "Reposition eligibility unresolved.");
        var rolled = NativePhysicalContests.Resolve(contest, authority);
        if (rolled.Status != "resolved" || rolled.Succeeded is not bool success)
            return Fail(rolled.Status, rolled.Reason ?? "Reposition contest unresolved.");
        if (success != (r.Displacement is not null))
            return Fail("invalid-input", "Receive displacement only on successful contest.");
        if (r.Displacement is { } d)
        {
            if (d.EncounterId != actor.EncounterId || d.EventId != context.EventId ||
                d.SourceActorId != actor.ActorId || d.SourceId != trait || d.TargetId != grant.AttackerId ||
                d.Resolution != checkpoint || d.ExpectedGrappleRevision != grapples.Revision ||
                d.ExpectedConditionRevision != conditions.Revision || d.RequestedDistance <= 0 ||
                d.RequestedDistance > maximum || d.ConditionEventId is not null && !receipts.Add(d.ConditionEventId) ||
                d.HoldReach is null || d.HoldReach.Any(x => x is null ||
                    x.BreakEventId is not null && !receipts.Add(x.BreakEventId)))
                return Fail("invalid-input", "Exact Reposition path within five feet required.");
            var current = activities.Where(x => x.ActorId != actor.ActorId).Append(actor).ToArray();
            var moved = NativeForcedDisplacementSettlement.Plan(catalog, grapples, conditions, events, current, d, authority);
            if (moved.Status != "resolved" || moved.Events is null || moved.Position is null || moved.Grapples is null)
                return Fail(moved.Status, moved.Reason ?? "Reposition receiving rejected.");
            return new("resolved", use, moved.Events, rolled, moved.Grapples, moved.Conditions,
                moved.Position, moved.BreakReceiptIds);
        }
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Outcome completion rejected.");
        return new("resolved", use, advanced.State, rolled, grapples, BreakReceiptIds: []);
    }
}
