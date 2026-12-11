using RulesCore.Content;

namespace RulesCore.Mechanics;

// Selected-native rule.jumping. The ordinary movement owner still verifies
// actual geometry and expenditure; distance is not an extra movement grant.
public enum NativeJumpKind { Long, High }
public sealed record NativeJumpDistanceResult(string Status, decimal? AutomaticDistanceFeet = null,
    decimal? ExceptionalCheckDc = null, string? Reason = null);
public static class NativeJumpResolution
{
    public static NativeJumpDistanceResult Distance(NativeJumpKind kind, int strengthScore,
        decimal actualRunningStartFeet, decimal attemptedFeet)
    {
        if (!Enum.IsDefined(kind) || strengthScore is < 0 or > 1000000 ||
            actualRunningStartFeet is < 0 or > 1000000 || attemptedFeet is <= 0 or > 1000000)
            return new("invalid-input", Reason: "Valid Strength, running start and attempted distance required.");
        bool running = actualRunningStartFeet >= 10;
        decimal automatic = kind == NativeJumpKind.Long ? strengthScore :
            Math.Max(0, 3 + (int)Math.Floor((strengthScore - 10) / 2m));
        if (!running) automatic /= 2;
        decimal dc = attemptedFeet * (kind == NativeJumpKind.High ? 4 : 1) * (running ? 1 : 2);
        return new("resolved", automatic, attemptedFeet > automatic ? dc : null);
    }

    /// <summary>Achievable intended distance, before actual clearance, terrain,
    /// movement capacity and landing/fall receiving. No extra movement grant.</summary>
    public static decimal? AchievableDistance(NativeJumpKind kind, decimal actualRunningStartFeet,
        decimal attemptedFeet, decimal automaticDistanceFeet, int? exceptionalCheckTotal)
    {
        if (!Enum.IsDefined(kind) || actualRunningStartFeet < 0 || attemptedFeet <= 0 ||
            automaticDistanceFeet < 0) return null;
        if (attemptedFeet <= automaticDistanceFeet) return attemptedFeet;
        if (exceptionalCheckTotal is not int total) return null;
        decimal factor = (kind == NativeJumpKind.High ? 4 : 1) * (actualRunningStartFeet >= 10 ? 1 : 2);
        return Math.Min(attemptedFeet, Math.Max(automaticDistanceFeet, total / factor));
    }
}

internal sealed record NativeJumpPoleSource(NativeEquipmentQualificationProjection Projection,
    NativeVerifiedEquipmentItem Item, NativeStandardEquipmentAttackRequest Source,
    NativeEquipmentOperationalContext Context, NativeGrappleEquipmentUse Occupation);
internal sealed record NativeJumpRunUp(string ReceiptId, decimal DistanceFeet);
internal sealed record NativeJumpGeometry(string PositionOwnerId, long ExpectedPositionRevision,
    bool ClearanceVerified, bool StableLandingVerified, NativeJumpRunUp? RunUp = null,
    bool AdditionalConsequencesRequired = false, decimal? ActualJumpFeet = null,
    NativeJumpConsequenceEvidence? Consequence = null);
// These identities are verified by the current jump/position authority,
// not selected from a universal falling or damage formula.
internal sealed record NativeJumpConsequenceEvidence(string ProcedureId, string SourceOccurrenceId,
    string PathEvidenceId);
internal sealed record NativeJumpConsequenceHandoff(string EncounterId, string ActorId, string JumpEventId,
    string SourceId, string PositionOwnerId, long ExpectedPositionRevision, long ExpectedActivityRevision,
    long ExpectedEventRevision, long ExpectedGrappleRevision, long ExpectedEffectRevision,
    string ProcedureId, string SourceOccurrenceId, string PathEvidenceId,
    decimal ActualJumpFeet, decimal MovementCost, bool StableLandingVerified);
// The ordinary check request is retained as well as its result so the
// skill identity and actual verified modifier are bound to the jump.
internal sealed record NativeJumpCheckHistory(NativeCombatTimedAbilityCheckRequest Request,
    NativeCombatTimedAbilityCheckPlan Plan);
internal sealed record NativeJumpExecutionRequest(NativeJumpKind Kind, int StrengthScore,
    decimal AttemptedFeet, NativeJumpGeometry Geometry, NativeCombatTimedMovementRequest Movement,
    long ExpectedGrappleRevision, string? HistoricalCheckReceiptId = null, NativeJumpPoleSource? Pole = null);
internal sealed record NativeJumpExecutionPlan(string Status, NativeCombatExecutionEnvelope? Envelope = null,
    NativeCombatTimedActivityPlan? Movement = null, decimal? AutomaticDistanceFeet = null,
    decimal? ExceptionalCheckDc = null, string? Reason = null, decimal? AchievableDistanceFeet = null,
    NativeJumpConsequenceHandoff? Consequence = null);
internal interface INativeJumpExecutionAuthority : INativeCombatTimedActivityAuthority, INativeGrappleEquipmentAuthority
{
    // Verify actual committed contiguous run-up (already spent movement),
    // current Strength, position, physical jump and landing, all required
    // limbs/holds, prerequisites, existing source exceptions and complete
    // departure/interruptions/consequences. Do not infer a path from distance.
    // For a consequence handoff, verify the actual achieved segment, cost,
    // hazard/fall source and applicable external procedure; never authorize
    // a handoff using only a declaration or unverified clearance.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState mover,
        NativeCombatEventState events, NativeGrappleState grapples, long positionRevision,
        long effectRevision, NativeJumpExecutionRequest request);
    NativeJumpCheckHistory? LoadCheck(NativeCatalogSnapshot catalog, NativeCombatActivityState mover,
        NativeCombatEventState events, NativeJumpExecutionRequest request);
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState mover,
        NativeCombatEventState events, NativeGrappleState grapples, long positionRevision,
        long effectRevision, NativeJumpExecutionRequest request, NativeJumpExecutionPlan candidate);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativeJumpExecutionPlan PlanJumpExecution(NativeCombatActivityState mover,
        NativeCombatEventState events, NativeGrappleState grapples, long positionRevision, long effectRevision,
        NativeJumpExecutionRequest request, INativeJumpExecutionAuthority authority)
    {
        static NativeJumpExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        const string rule = "rule.jumping";
        const string trait = "trait.equipment.pole-vaulter";
        var r = request;
        if (!NativeCombatActivityResolution.Valid(mover) || !NativeGrappleResolution.Valid(grapples) ||
            mover.EncounterId != events.EncounterId || grapples.EncounterId != events.EncounterId ||
            r.Geometry is not { } geometry || !ValidId(geometry.PositionOwnerId) ||
            positionRevision is < 0 or long.MaxValue ||
            r.Movement is not { Movement: { } move, Checkpoint: { EvidenceId: { } operation } cp,
                Departure: { } departure, Scope: { } scope } ||
            move.Kind != NativeCombatActivityKind.Move || move.Payment != NativeCombatPayment.None ||
            move.SourceId != rule || move.ActorId != mover.ActorId ||
            departure.Cause != NativeCombatMovementCause.OwnMovementOrAction ||
            !ValidId(operation) || !ValidId(cp.CommandId) || !ValidId(move.EventId) ||
            geometry.RunUp is { } run && (!ValidId(run.ReceiptId) || run.DistanceFeet is <= 0 or > 1000000 ||
                run.DistanceFeet > mover.MovementSpent || run.ReceiptId == move.EventId))
            return Fail("invalid-input", "Exact completed ordinary jump, current position and actual prior run-up required.");
        if (geometry.ExpectedPositionRevision != positionRevision || r.ExpectedGrappleRevision != grapples.Revision ||
            move.ExpectedRevision != mover.Revision || cp.ExpectedRevision != events.Revision ||
            scope.ExpectedEffectRevision != effectRevision)
            return Fail("stale-revision", "Current jump, activity, relationship, position or effects changed.");
        if (events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != move.EventId ||
            frame.Opening.ActorId != mover.ActorId || frame.Opening.SourceId != rule ||
            frame.Opening.Kind != NativeCombatEventKind.Activity || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "Exact unresolved jump movement activity required.");
        if (frame.NeedsReevaluation) return Fail("reevaluation-required", "Reevaluate interrupted jump first.");
        var baseline = NativeJumpResolution.Distance(r.Kind, r.StrengthScore,
            geometry.RunUp?.DistanceFeet ?? 0, r.AttemptedFeet);
        if (baseline.Status != "resolved" || baseline.AutomaticDistanceFeet is not decimal automatic)
            return Fail(baseline.Status, baseline.Reason ?? "Ordinary jump distance unresolved.");
        if (!authority.Authorizes(catalog, mover, events, grapples, positionRevision, effectRevision, r))
            return Fail("unauthorized", "Actual physical jump prerequisites and complete consequences not verified.");
        if (r.Pole is { } pole)
        {
            if (pole.Context is not { Window: NativeEquipmentOperationalWindow.Jump,
                    OrdinaryJumpPrerequisitesVerified: true } context ||
                context.ActorId != mover.ActorId || context.EventId != move.EventId ||
                context.AttackEventId is not null || context.TargetId is not null ||
                pole.Source.Strength != r.StrengthScore ||
                pole.Occupation is not { } occupation || occupation.EncounterId != mover.EncounterId ||
                occupation.ActorId != mover.ActorId || occupation.EventId != move.EventId ||
                occupation.HoldingIds?.Contains(pole.Item.HoldingId, StringComparer.Ordinal) != true ||
                occupation.LimbIds is null || occupation.LimbIds.Count < pole.Source.HandsUsed)
                return Fail("invalid-input", "Exact eligible held pole and actual jump use required.");
            var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, occupation, authority);
            if (available.Status != "resolved") return Fail(available.Status, available.Reason ?? "Pole occupation rejected.");
            var staged = StageOperationalMastery(pole.Projection, pole.Item, pole.Source, trait, context);
            if (staged.Status != "staged" || staged.Effect != NativeEquipmentOperationalEffect.JumpDistanceExtension ||
                staged.Amount != 5 || staged.Use is not null || staged.RequiredActivity is not null)
                return Fail(staged.Status == "staged" ? "invalid-input" : staged.Status, "Exact authored passive extension required.");
            // The extension applies to automatic long-jump distance only.
            if (r.Kind == NativeJumpKind.High)
                return Fail("ineligible", "Pole Vaulter applies only to long jumps.");
            automatic += 5;
        }

        decimal? dc = r.AttemptedFeet > automatic ? baseline.ExceptionalCheckDc : null;
        var historical = new HashSet<string>(StringComparer.Ordinal) { move.EventId, frame.Opening.EvidenceId };
        if (geometry.RunUp is { } prior) historical.Add(prior.ReceiptId);
        foreach (var id in new[] { frame.ProvisionalEvidenceId, frame.ReevaluationEvidenceId,
            frame.Opening.ResourceAuthorizationId, frame.Opening.TriggerEvidenceId })
            if (id is not null) historical.Add(id);
        int? checkTotal = null;
        if (dc is not null)
        {
            if (!ValidId(r.HistoricalCheckReceiptId) || frame.Phase != NativeCombatEventPhase.During ||
                frame.ProvisionalEvidenceId != r.HistoricalCheckReceiptId)
                return Fail("check-required", "An actual historical exceptional Strength (Jump) check is required.");
            var history = authority.LoadCheck(catalog, mover, events, r);
            if (history is null) return Fail("unauthorized", "Actual committed Jump check unavailable.");
            if (history.Request is not { SkillId: "skill.jump", Tumble: null, Check: { } check,
                    Checkpoint: { } rolledCheckpoint } checkRequest ||
                checkRequest.SourceId != rule || checkRequest.RollReceiptId != r.HistoricalCheckReceiptId ||
                check.ActorId != mover.ActorId || check.Ability != "strength" ||
                rolledCheckpoint.ActivityId != move.EventId || rolledCheckpoint.EvidenceId != r.HistoricalCheckReceiptId ||
                history.Plan is not { Status: "ready-for-owner-commit", Envelope: { } h,
                    Events: { } old, Check: { } actual, Total: int total, Tumble: null, PassageCheck: null } ||
                actual.Check != check || (long)actual.NaturalFace + checkRequest.VerifiedModifier != total ||
                old.EncounterId != events.EncounterId || old.Revision > events.Revision ||
                old.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } oldFrame ||
                oldFrame.Opening != frame.Opening || oldFrame.ProvisionalEvidenceId != r.HistoricalCheckReceiptId ||
                h.RulesetId != catalog.RulesetId || h.Fingerprint != catalog.Fingerprint ||
                h.EncounterId != events.EncounterId || h.ActorId != mover.ActorId || h.TargetId != mover.ActorId ||
                h.SourceId != rule || h.ActivityId != move.EventId || h.OperationId != r.HistoricalCheckReceiptId ||
                h.CheckpointId != rolledCheckpoint.CommandId || h.NewReceiptIds is not { Count: 2 } ||
                !h.NewReceiptIds.ToHashSet(StringComparer.Ordinal).SetEquals(new[] { h.OperationId, h.CheckpointId }) ||
                h.OperationId == h.CheckpointId || h.NewReceiptIds.Any(id => !ValidId(id) || id == move.EventId))
                return Fail("invalid-input", "Exact historical exceptional Jump check and receipt required.");
            historical.UnionWith(h.NewReceiptIds);
            checkTotal = total;
        }
        else
        {
            if (r.HistoricalCheckReceiptId is not null)
                return Fail("invalid-input", "An automatic jump does not consume an exceptional check.");
            // One completed leap per jump activity; a new ordinary movement
            // segment requires its own activity and actual run-up/geometry.
            // Exceptional jumps use the actual check checkpoint above.
            if (frame.Phase != NativeCombatEventPhase.Before)
                return Fail("invalid-timing", "An automatic jump requires its unresolved pre-movement window.");
        }
        if (NativeJumpResolution.AchievableDistance(r.Kind, geometry.RunUp?.DistanceFeet ?? 0,
                r.AttemptedFeet, automatic, checkTotal) is not decimal achieved)
            return Fail("invalid-input", "Actual jump distance requires the applicable check evidence.");
        if (geometry.Consequence is { } consequence)
        {
            if (!geometry.AdditionalConsequencesRequired && geometry.StableLandingVerified ||
                !geometry.ClearanceVerified || geometry.ActualJumpFeet is not decimal actualDistance ||
                actualDistance < 0 || actualDistance > achieved || move.MovementCost < actualDistance ||
                !ValidId(consequence.ProcedureId) || !ValidId(consequence.SourceOccurrenceId) ||
                consequence.PathEvidenceId != operation || departure.EvidenceId != operation)
                return Fail("invalid-input", "Exact actual segment, authorized consequence source and movement expenditure required.");
            if (historical.Contains(operation) || historical.Contains(cp.CommandId) || operation == cp.CommandId)
                return Fail("duplicate-event", "Consequence path must not reuse a historical receipt.");
            return new("receiver-required", AutomaticDistanceFeet: automatic, ExceptionalCheckDc: dc,
                Reason: "Receive the actual jump segment and authorized environmental consequence atomically.",
                AchievableDistanceFeet: achieved, Consequence: new(events.EncounterId, mover.ActorId, move.EventId,
                    rule, geometry.PositionOwnerId, positionRevision, mover.Revision, events.Revision,
                    grapples.Revision, effectRevision, consequence.ProcedureId, consequence.SourceOccurrenceId,
                    consequence.PathEvidenceId, actualDistance, move.MovementCost, geometry.StableLandingVerified));
        }
        if (!geometry.ClearanceVerified || !geometry.StableLandingVerified || geometry.AdditionalConsequencesRequired)
            return new("adjudication-required", AutomaticDistanceFeet: automatic, ExceptionalCheckDc: dc,
                Reason: "Unresolved clearance, landing or additional consequences require their actual receiving procedure.",
                AchievableDistanceFeet: achieved);
        if (geometry.ActualJumpFeet is { } actualFeet && actualFeet != achieved ||
            achieved < r.AttemptedFeet && geometry.ActualJumpFeet is null)
            return new("evidence-required", AutomaticDistanceFeet: automatic, ExceptionalCheckDc: dc,
                Reason: "Verify the actual shorter jump path and its movement expenditure.",
                AchievableDistanceFeet: achieved);
        if (move.MovementCost < achieved)
            return Fail("invalid-input", "Movement expenditure must cover the achieved jump distance.");
        if (r.Pole is { } usedPole) historical.Add(usedPole.Item.HoldingId);
        historical.UnionWith(grapples.Holds.Select(x => x.Id));
        if (historical.Contains(operation) || historical.Contains(cp.CommandId) || operation == cp.CommandId)
            return Fail("duplicate-event", "Jump movement receipts must be new and distinct from historical evidence.");
        var movement = NativeCombatTimedActivity.PlanMovement(catalog, mover, events, effectRevision, r.Movement, authority);
        if (movement.Status != "ready-for-owner-commit" || movement.Envelope is not { } envelope)
            return Fail(movement.Status, movement.Reason ?? "Ordinary jump movement receiving rejected.");
        var revisions = new NativeCombatExecutionRevision[] {
            new("position", geometry.PositionOwnerId, positionRevision, positionRevision + 1),
            new("grapples", grapples.EncounterId, grapples.Revision, grapples.Revision)
        }.ToList();
        if (r.Pole is { } held)
            revisions.Add(new("equipment-holding", held.Item.HoldingId, held.Item.Revision, held.Item.Revision));
        var baseKeys = revisions.Select(v => (v.Domain, v.OwnerId)).ToHashSet();
        var combined = NativeCombatTimedActivity.MergeMovementReads(
            envelope.Revisions.Where(v => !baseKeys.Contains((v.Domain, v.OwnerId))).Concat(revisions),
            envelope.Revisions.Where(v => baseKeys.Contains((v.Domain, v.OwnerId))));
        if (combined is null)
            return Fail("stale-revision", "Movement dependency conflicts with the jump receiving read set.");
        envelope = envelope with { Revisions = combined };
        var candidate = new NativeJumpExecutionPlan("ready-for-owner-commit", envelope, movement, automatic, dc,
            AchievableDistanceFeet: achieved);
        return authority.CanReceiveAtomically(catalog, mover, events, grapples, positionRevision,
            effectRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Jump position, movement debit and timed effects require atomic receiving.");
    }
}
