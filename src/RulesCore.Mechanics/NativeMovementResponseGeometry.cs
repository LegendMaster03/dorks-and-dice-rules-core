namespace RulesCore.Mechanics;

// Measurement from actual occupied spaces at the owner's checkpoint.
// Scope identifies the applicable melee reach, not an enlarged temporary
// contact reach (e.g. Long Tether) or an assumed radius from creature size.
internal sealed record NativeMovementReachMeasurement(string ReachScopeId, decimal DistanceFeet,
    decimal ReachFeet, string EvidenceId);
internal sealed record NativeMovementEntryHistory(string EncounterId, string MoverId, string ReactorId,
    string MovementSequenceId, string CheckpointId, string? TurnId, long SequenceOrdinal,
    NativeMovementReachMeasurement Before, NativeMovementReachMeasurement After,
    NativeCombatMovementCause Cause, bool ContinuousPassage);
internal sealed record NativeMovementEndpointEvidence(string EncounterId, string MoverId, string ReactorId,
    string TurnId, string MovementSequenceId, NativeMovementReachMeasurement Reach,
    bool ActualOrAdjudicated);
internal sealed record NativeMovementResponseGeometry(string EncounterId, string MovementEventId,
    string MoverId, string ReactorId, string CheckpointId, string EvidenceId,
    string PositionOwnerId, long PositionRevision, string MovementSequenceId,
    long SequenceOrdinal, NativeCombatMovementCause Cause,
    NativeMovementReachMeasurement Before, NativeMovementReachMeasurement AttemptedAfter,
    bool Hostile, bool IntendsPassage, bool PerceivesMover, bool ResponseEligible,
    bool OpportunityAttackProhibited, NativeMovementEntryHistory? Entry = null,
    string? OverrunBypassReceiptId = null, NativeMovementEndpointEvidence? TurnStart = null,
    NativeMovementEndpointEvidence? Endpoint = null, bool MaterialChangeOrInterruption = false);
internal sealed record NativeMovementResponseGeometryRequest(string PositionOwnerId,
    long ExpectedPositionRevision, long ExpectedEventRevision, long ExpectedMoverRevision,
    long ExpectedReactorRevision, NativeCombatMovementResponseRequest Response);
internal sealed record NativeMovementResponseGeometryPlan(string Status,
    NativeCombatMovementResponseRequest? Response = null,
    NativeCombatMovementResponseResult? Eligibility = null,
    NativeCombatExecutionRevision? PositionRead = null, string? Reason = null);

internal interface INativeMovementResponseGeometryAuthority : INativeCombatMovementResponseAuthority
{
    // Load actual reach geometry and the retained latest applicable entry
    // in the same continuous passage. Verify event order, actual mover
    // intent and hostility, path changes, reach continuity, current
    // perception/restrictions, source eligibility and explicit exceptions.
    // For live Disengage, verify the original turn-start measurement and
    // the actual intended endpoint of this sequence; a material change
    // or interruption requires owner-adjudicated endpoint evidence.
    // The request's bool flags are not proof of these facts.
    NativeMovementResponseGeometry? LoadGeometry(NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatEventState events,
        NativeMovementResponseGeometryRequest request);
}

internal static class NativeMovementResponseGeometryReceiving
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static bool Valid(NativeMovementReachMeasurement? m) =>
        m is not null && Id(m.ReachScopeId) && Id(m.EvidenceId) &&
        m.DistanceFeet is >= 0 and <= 1000000 && m.ReachFeet is >= 0 and <= 1000000;
    private static bool Inside(NativeMovementReachMeasurement m) => m.DistanceFeet <= m.ReachFeet;
    private static NativeMovementResponseGeometryPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativeMovementResponseGeometryPlan Plan(NativeCombatActivityState mover,
        NativeCombatActivityState reactor, NativeCombatEventState events,
        NativeMovementResponseGeometryRequest request, INativeMovementResponseGeometryAuthority authority)
    {
        var r = request.Response;
        if (!NativeCombatActivityResolution.Valid(mover) || !NativeCombatActivityResolution.Valid(reactor) ||
            mover.EncounterId != events.EncounterId || reactor.EncounterId != events.EncounterId ||
            mover.ActorId == reactor.ActorId || mover.Budget.PolicyId != reactor.Budget.PolicyId ||
            r is null || r.EncounterId != events.EncounterId || !Id(r.MovementEventId) ||
            !Id(r.CheckpointId) || !Id(r.EvidenceId) || !Id(request.PositionOwnerId) ||
            request.ExpectedPositionRevision is < 0 or long.MaxValue || !Enum.IsDefined(r.Kind))
            return Fail("invalid-input", "Exact current movement and position read dependency required.");
        if (request.ExpectedEventRevision != events.Revision || request.ExpectedMoverRevision != mover.Revision ||
            request.ExpectedReactorRevision != reactor.Revision)
            return Fail("stale-revision", "Current movement event or participant revision changed.");
        if (events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != r.MovementEventId ||
            frame.Opening.ActorId != mover.ActorId || frame.Opening.Kind != NativeCombatEventKind.Activity ||
            frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "The actual unresolved movement activity is required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted movement and its geometry first.");
        var g = authority.LoadGeometry(mover, reactor, events, request);
        if (g is null)
            return Fail("evidence-required", "Owner-loaded reach geometry and actual passage history required.");
        if (g.PositionRevision != request.ExpectedPositionRevision)
            return Fail("stale-revision", "Position revision changed.");
        if (g.EncounterId != events.EncounterId || g.MovementEventId != r.MovementEventId ||
            g.MoverId != mover.ActorId || g.ReactorId != reactor.ActorId ||
            g.CheckpointId != r.CheckpointId || g.EvidenceId != r.EvidenceId ||
            g.PositionOwnerId != request.PositionOwnerId || !Id(g.MovementSequenceId) ||
            g.SequenceOrdinal < 0 || !Enum.IsDefined(g.Cause) || !Valid(g.Before) || !Valid(g.AttemptedAfter) ||
            g.Before.ReachScopeId != g.AttemptedAfter.ReachScopeId)
            return Fail("invalid-input", "Geometry must match the exact movement, participants and applicable reach scope.");

        NativeTripPassageEvidence? passage = null;
        if (r.Kind == NativeCombatMovementResponseKind.OrdinaryTrip)
        {
            // An approach, mere retreat, or interruption followed by a
            // different passage cannot create the ordinary Trip trigger.
            if (!g.Hostile || !g.IntendsPassage || !Inside(g.Before) || Inside(g.AttemptedAfter) ||
                g.Cause is not (NativeCombatMovementCause.OwnMovementOrAction or
                    NativeCombatMovementCause.CompelledUsingOwnMovementOrAction) ||
                g.Entry is null)
                return Fail("not-triggered", "Actual hostile intended passage into and out of the same reach is required.");
            var e = g.Entry;
            if (e.EncounterId != g.EncounterId || e.MoverId != g.MoverId || e.ReactorId != g.ReactorId ||
                e.MovementSequenceId != g.MovementSequenceId || e.TurnId != mover.TurnId ||
                e.TurnId is not null && !Id(e.TurnId) || !Id(e.CheckpointId) || e.CheckpointId == g.CheckpointId ||
                e.SequenceOrdinal < 0 || e.SequenceOrdinal >= g.SequenceOrdinal ||
                !Valid(e.Before) || !Valid(e.After) || e.Before.ReachScopeId != g.Before.ReachScopeId ||
                e.After.ReachScopeId != g.Before.ReachScopeId || !Enum.IsDefined(e.Cause))
                return Fail("invalid-input", "Historical entry does not match this reactor, turn, sequence and reach.");
            if (!e.ContinuousPassage || Inside(e.Before) || !Inside(e.After) ||
                e.Cause is not (NativeCombatMovementCause.OwnMovementOrAction or
                    NativeCombatMovementCause.CompelledUsingOwnMovementOrAction))
                return Fail("not-triggered", "No actual continuous entry from outside this same reach.");
            if (g.OverrunBypassReceiptId is not null && !Id(g.OverrunBypassReceiptId))
                return Fail("invalid-input", "Invalid scoped Overrun receipt identity.");
            passage = new(g.MovementSequenceId, e.CheckpointId, reactor.ActorId, g.Hostile, g.IntendsPassage,
                g.OverrunBypassReceiptId);
        }
        // Entry history and bypass belong only to Trip. Opportunity attacks
        // retain their independent trigger even when the same path has a
        // successful Overrun receipt.
        bool? startInside = null;
        var end = NativeCombatReachEndEvidence.Unknown;
        bool ValidEndpoint(NativeMovementEndpointEvidence? e) => e is not null &&
            e.EncounterId == g.EncounterId && e.MoverId == g.MoverId && e.ReactorId == g.ReactorId &&
            e.TurnId == mover.TurnId && Id(e.TurnId) && Valid(e.Reach) &&
            e.Reach.ReachScopeId == g.Before.ReachScopeId;
        if (mover.Budget.OnTurn && mover.Disengaged &&
            r.Kind != NativeCombatMovementResponseKind.OrdinaryOpportunityAttack && !r.SpecificDisengageException)
        {
            if (!ValidEndpoint(g.TurnStart) || !g.TurnStart!.ActualOrAdjudicated)
                return Fail("adjudication-required", "Verified original turn-start reach required.");
            startInside = Inside(g.TurnStart.Reach);
            if (startInside == true)
            {
                if (!ValidEndpoint(g.Endpoint) || g.Endpoint!.MovementSequenceId != g.MovementSequenceId ||
                    (g.MaterialChangeOrInterruption || frame.ReevaluationEvidenceId is not null) &&
                        !g.Endpoint.ActualOrAdjudicated)
                    return Fail("adjudication-required", "Actual or adjudicated endpoint required after material path changes or interruption.");
                end = (Inside(g.Endpoint.Reach), g.Endpoint.ActualOrAdjudicated) switch {
                    (true, true) => NativeCombatReachEndEvidence.WithinReach,
                    (false, true) => NativeCombatReachEndEvidence.OutsideReach,
                    (true, false) => NativeCombatReachEndEvidence.IntendedWithinReach,
                    _ => NativeCombatReachEndEvidence.IntendedOutsideReach
                };
            }
        }

        var projected = r with {
            Cause = g.Cause, WithinReachBefore = Inside(g.Before), WithinReachAfter = Inside(g.AttemptedAfter),
            PerceivesMover = g.PerceivesMover, ResponseEligible = g.ResponseEligible,
            OpportunityAttackProhibited = g.OpportunityAttackProhibited,
            TripPassage = passage, WithinReachAtMoverTurnStart = startInside, ReachAtMoverTurnEnd = end
        };
        // The actual response must retain this projected evidence. The
        // shared evaluator still owns source restrictions, Overrun lookup,
        // Disengage suppression, timing and the Reaction resource gate.
        var eligibility = NativeCombatMovementResponses.Evaluate(mover, reactor, projected, authority);
        if (eligibility.Status != "eligible")
            return Fail(eligibility.Status, eligibility.Reason ?? "Movement response is not eligible.");
        if (eligibility.Timing != frame.Phase)
            return Fail("invalid-timing", "The response must use its actual eligible event window.");
        return new("eligible", projected, eligibility,
            new("position", g.PositionOwnerId, g.PositionRevision, g.PositionRevision));
    }
}
