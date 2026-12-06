using RulesCore.Content;

namespace RulesCore.Mechanics;

// All distances are measured between actual occupied spaces (or to the
// selected guessed location), not inferred from size or grid adjacency.
internal sealed record NativePositionThreat(string ActorId, string TargetId,
    decimal DistanceFeet, decimal ApplicableReachFeet, bool MeaningfullyThreatens, string EvidenceId);
internal sealed record NativePositionFlank(NativePositionThreat AllyThreat, bool OppositeSides,
    string FootprintEvidenceId);
internal sealed record NativePositionRange(decimal DistanceFeet, decimal NormalRangeFeet,
    decimal MaximumRangeFeet, IReadOnlyList<NativePositionThreat> HostileThreats,
    string? CloseRangeSuppressionGrantId = null);
internal sealed record NativePositionAttackGeometry(string EncounterId, string AttackEventId,
    string AttackerId, string DefenderId, string SourceId, string PositionOwnerId,
    long PositionRevision, string EvidenceId, string SelectedLocationId,
    bool TargetLocationKnown, bool TargetOccupiesSelectedLocation,
    NativeCoverDegree EffectiveCover, bool AttackerPerceivesTarget, bool DefenderPerceivesAttacker,
    bool AttackerSqueezing, bool DefenderSqueezing,
    decimal? MeleeDistanceFeet = null, decimal? ApplicableMeleeReachFeet = null,
    bool? AttackerMeaningfullyThreatens = null, IReadOnlyList<NativePositionFlank>? Flanks = null,
    NativePositionRange? Range = null, NativeMountedRelationship? DefenderMountedRelationship = null,
    bool? MountAttackCanReachRider = null);
internal sealed record NativePositionAttackRequest(NativeVerifiedCombatAttackRequest Attack,
    string PositionOwnerId, long ExpectedPositionRevision, string SelectedLocationId);
internal sealed record NativePositionAttackPlan(string Status, NativeAttackPositionFacts? PositionFacts = null,
    NativePositionAttackGeometry? Geometry = null, string? Reason = null);

internal interface INativePositionAttackAuthority
{
    // Independently load exact current occupied spaces, selected location,
    // source reach/range, effective cover after explicit source exceptions,
    // both perception directions, complete threatening/flanking candidates
    // (including absence), actual mounted access and any scoped grants.
    // The selected location is intent; the owner determines occupancy.
    NativePositionAttackGeometry? Load(NativeCatalogSnapshot catalog, NativePositionAttackRequest request);
}

internal static class NativePositionAttackReceiving
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static bool Distance(decimal d) => d is >= 0 and <= 1000000;
    private static bool ValidThreat(NativePositionThreat? t, string target, string excluded) =>
        t is not null && Id(t.ActorId) && t.ActorId != target && t.ActorId != excluded &&
        t.TargetId == target && Id(t.EvidenceId) && Distance(t.DistanceFeet) && Distance(t.ApplicableReachFeet);
    private static bool Threatens(NativePositionThreat t) =>
        t.MeaningfullyThreatens && t.DistanceFeet <= t.ApplicableReachFeet;
    private static NativePositionAttackPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativePositionAttackPlan Plan(NativeCatalogSnapshot catalog, NativePositionAttackRequest r,
        INativePositionAttackAuthority authority)
    {
        if (r.Attack is not { } attack || !Id(r.PositionOwnerId) || !Id(r.SelectedLocationId) ||
            r.ExpectedPositionRevision is < 0 or long.MaxValue || !Id(attack.EncounterId) ||
            !Id(attack.EventId) || !Id(attack.AttackerId) || !Id(attack.DefenderId) ||
            !Id(attack.SourceId) || attack.AttackKind is not ("melee" or "ranged"))
            return Fail("invalid-input", "Exact attack and selected-location identity required.");
        if (attack.RulesetId != catalog.RulesetId || attack.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        var g = authority.Load(catalog, r);
        if (g is null)
            return Fail("evidence-required", "Actual complete attack geometry and perception evidence required.");
        if (g.PositionRevision != r.ExpectedPositionRevision)
            return Fail("stale-revision", "Current position owner revision changed.");
        if (g.PositionOwnerId != r.PositionOwnerId || g.EncounterId != attack.EncounterId ||
            g.AttackEventId != attack.EventId || g.AttackerId != attack.AttackerId ||
            g.DefenderId != attack.DefenderId || g.SourceId != attack.SourceId ||
            g.SelectedLocationId != r.SelectedLocationId || !Id(g.EvidenceId) ||
            !Enum.IsDefined(g.EffectiveCover) ||
            g.TargetLocationKnown && !g.TargetOccupiesSelectedLocation)
            return Fail("invalid-input", "Geometry must bind this exact attack, source and selected location.");
        NativeRangedAttackPenaltyFacts? ranged = null;
        bool flank = false;
        if (attack.AttackKind == "melee")
        {
            if (g.Range is not null || g.MeleeDistanceFeet is not decimal d ||
                g.ApplicableMeleeReachFeet is not decimal reach || !Distance(d) || !Distance(reach) ||
                g.AttackerMeaningfullyThreatens is null || g.Flanks is null || g.Flanks.Count > 10000 ||
                g.Flanks.Any(x => x is null || !ValidThreat(x.AllyThreat, attack.DefenderId, attack.AttackerId) ||
                    !Id(x.FootprintEvidenceId)) ||
                g.Flanks.Select(x => x.AllyThreat.ActorId).Distinct(StringComparer.Ordinal).Count() != g.Flanks.Count)
                return Fail("evidence-required", "Exact melee reach and complete verified flanking facts required.");
            if (d > reach)
                return Fail("ineligible", "The selected location is beyond applicable melee reach.");
            flank = g.TargetOccupiesSelectedLocation && g.AttackerMeaningfullyThreatens == true &&
                g.Flanks.Any(x => x.OppositeSides && Threatens(x.AllyThreat));
        }
        else
        {
            if (g.MeleeDistanceFeet is not null || g.ApplicableMeleeReachFeet is not null ||
                g.AttackerMeaningfullyThreatens is not null || g.Flanks is not null ||
                g.Range is not { } range || !Distance(range.DistanceFeet) ||
                !Distance(range.NormalRangeFeet) || !Distance(range.MaximumRangeFeet) ||
                range.NormalRangeFeet > range.MaximumRangeFeet || range.HostileThreats is null ||
                range.HostileThreats.Count > 10000 ||
                range.HostileThreats.Any(t => !ValidThreat(t, attack.AttackerId, attack.AttackerId)) ||
                range.HostileThreats.Select(t => t.ActorId).Distinct(StringComparer.Ordinal).Count() != range.HostileThreats.Count ||
                range.CloseRangeSuppressionGrantId is not null && !Id(range.CloseRangeSuppressionGrantId))
                return Fail("evidence-required", "Exact ranged distance and complete hostile reach evidence required.");
            if (range.DistanceFeet > range.MaximumRangeFeet)
                return Fail("ineligible", "The selected location is beyond applicable ranged distance.");
            ranged = new(range.DistanceFeet > range.NormalRangeFeet,
                range.HostileThreats.Any(Threatens), range.CloseRangeSuppressionGrantId is not null);
        }
        var facts = new NativeAttackPositionFacts(g.AttackerSqueezing, g.DefenderSqueezing,
            g.DefenderMountedRelationship, g.MountAttackCanReachRider,
            RangedPenalties: ranged, EffectiveCover: g.EffectiveCover,
            Perception: new(g.AttackerPerceivesTarget, g.DefenderPerceivesAttacker), QualifyingFlank: flank);
        var defense = NativePositionDefense.Resolve(attack with { PositionFacts = facts });
        if (defense.Status != "resolved")
            return Fail(defense.Status, defense.Reason ?? "Direct attack delivery is not eligible.");
        if (!g.TargetOccupiesSelectedLocation)
            return new("location-miss", Geometry: g, Reason: "The verified suspected location does not contain the target.");
        if (attack.PositionFacts is not null && attack.PositionFacts != facts)
            return Fail("invalid-input", "Supplied positional modifiers disagree with verified geometry.");
        return new("resolved", facts, g);
    }
}

// A location miss is terminal delivery of an actual paid attack, not a
// failed declaration or a new attack permission. Preserve prior roll,
// release, effects and payment; do not infer damage or refund.
internal sealed record NativePositionMissRequest(NativePositionAttackRequest Position,
    long ExpectedAttackerRevision, long ExpectedDefenderRevision, string PaidEntitlementReceiptId,
    NativeCombatEventCommand Completion, string? HistoricalRollReceiptId = null);
internal sealed record NativePositionMissPlan(string Status, NativeCombatEventState? Events = null,
    NativeCombatExecutionEnvelope? Envelope = null, string? ConsumedEntitlementReceiptId = null,
    string? Reason = null);

internal interface INativePositionMissAuthority : INativePositionAttackAuthority, INativeCombatEventAuthority
{
    // Verify the actual unconsumed paid source entitlement (including release
    // where required), exact prior roll receipt if one exists, no unresolved
    // critical failure or other dependent consequences, and actual location
    // selection/occupancy at the delivery checkpoint. No replay or new cost.
    bool AuthorizesMiss(NativeCatalogSnapshot catalog, NativeCombatActivityState attacker,
        NativeCombatActivityState defender, NativeCombatEventState events, NativePositionMissRequest request,
        NativePositionAttackGeometry geometry);
    bool CanReceiveMissAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState attacker,
        NativeCombatActivityState defender, NativeCombatEventState events, NativePositionMissRequest request,
        NativePositionMissPlan candidate);
}

internal static class NativePositionMissReceiving
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativePositionMissPlan Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativePositionMissPlan Plan(NativeCatalogSnapshot catalog, NativeCombatActivityState attacker,
        NativeCombatActivityState defender, NativeCombatEventState events, NativePositionMissRequest r,
        INativePositionMissAuthority authority)
    {
        if (!NativeCombatActivityResolution.Valid(attacker) || !NativeCombatActivityResolution.Valid(defender) ||
            attacker.EncounterId != events.EncounterId || defender.EncounterId != events.EncounterId ||
            attacker.Budget.PolicyId != defender.Budget.PolicyId ||
            r.Position?.Attack is not { } attack || attack.EncounterId != events.EncounterId ||
            attack.AttackerId != attacker.ActorId || attack.DefenderId != defender.ActorId ||
            !Id(r.PaidEntitlementReceiptId) || r.Completion is not { Operation: NativeCombatEventOperation.Resolve,
                Outcome: NativeCombatEventOutcome.Completed } cp || cp.EncounterId != events.EncounterId ||
            cp.ActivityId != attack.EventId || !Id(cp.CommandId) || !Id(cp.EvidenceId) ||
            r.HistoricalRollReceiptId is not null && !Id(r.HistoricalRollReceiptId))
            return Fail("invalid-input", "Exact paid attack and distinct terminal delivery checkpoint required.");
        if (attacker.Revision != r.ExpectedAttackerRevision || defender.Revision != r.ExpectedDefenderRevision ||
            events.Revision != cp.ExpectedRevision)
            return Fail("stale-revision", "Current attack delivery state changed.");
        if (events.Stack?.LastOrDefault() is not { Opening: { } opening } frame ||
            opening.ActivityId != attack.EventId || opening.ActorId != attacker.ActorId ||
            opening.SourceId != attack.SourceId || opening.Kind != NativeCombatEventKind.Activity ||
            frame.Phase == NativeCombatEventPhase.After ||
            (frame.Phase == NativeCombatEventPhase.During
                ? r.HistoricalRollReceiptId is null || frame.ProvisionalEvidenceId != r.HistoricalRollReceiptId
                : r.HistoricalRollReceiptId is not null))
            return Fail("invalid-timing", "Exact current unresolved paid delivery and historical roll, if any, required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate actual interrupted attack delivery first.");
        var position = NativePositionAttackReceiving.Plan(catalog, r.Position, authority);
        if (position.Status != "location-miss" || position.Geometry is not { } g)
            return Fail(position.Status == "resolved" ? "ineligible" : position.Status,
                position.Reason ?? "Only an actual incorrect guessed location uses this receiver.");
        var references = new[] { attack.EventId, opening.EvidenceId, opening.ParentId, opening.ResourceAuthorizationId,
            opening.TriggerEvidenceId, frame.ReevaluationEvidenceId, r.HistoricalRollReceiptId,
            r.PaidEntitlementReceiptId, g.EvidenceId, g.SelectedLocationId };
        if (cp.CommandId == cp.EvidenceId || references.Contains(cp.CommandId) || references.Contains(cp.EvidenceId))
            return Fail("duplicate-event", "Terminal miss receipts must not alias earlier paid or geometry evidence.");
        if (!authority.AuthorizesMiss(catalog, attacker, defender, events, r, g))
            return Fail("unauthorized", "Actual paid source and complete prior consequences not verified.");
        var advanced = NativeCombatEventResolution.Plan(events, cp, authority);
        if (advanced.Status != "resolved" || advanced.State is not { } next)
            return Fail(advanced.Status, advanced.Reason ?? "Terminal miss receiving rejected.");
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint, events.EncounterId,
            attacker.ActorId, defender.ActorId, attack.SourceId, attack.EventId, cp.EvidenceId!, cp.CommandId,
            Array.AsReadOnly(new[] { cp.CommandId, cp.EvidenceId! }),
            Array.AsReadOnly(new NativeCombatExecutionRevision[] {
                new("activity", attacker.ActorId, attacker.Revision, attacker.Revision),
                new("activity", defender.ActorId, defender.Revision, defender.Revision),
                new("events", events.EncounterId, events.Revision, next.Revision),
                new("position", g.PositionOwnerId, g.PositionRevision, g.PositionRevision)
            }));
        var candidate = new NativePositionMissPlan("ready-for-owner-commit", next, envelope, r.PaidEntitlementReceiptId);
        return authority.CanReceiveMissAtomically(catalog, attacker, defender, events, r, candidate)
            ? candidate : Fail("owner-transaction-unavailable", "Exact miss and paid entitlement must receive atomically.");
    }
}
