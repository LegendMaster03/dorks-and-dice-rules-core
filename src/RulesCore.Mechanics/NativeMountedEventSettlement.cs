using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeMountedVerifiedSave(string RelationshipId,
    NativeVerifiedSavingThrowRequest Save, NativeBraceState Brace,
    NativeCombatActivityState RiderActivity, NativeBraceCommand? BraceObservation = null);

public sealed record NativeMountedEventRequest(NativeMountedCommand Command,
    NativeCombatEventCommand Resolution, IReadOnlyList<NativeMountedVerifiedSave> Saves);
public interface INativeMountedEventAuthority : INativeMountedAuthority, INativeCombatEventAuthority,
    INativeSavingThrowAuthority, INativeBraceAuthority
{
    /// <summary>Verify exact current relationship, rider and mount snapshots,
    /// scope, actual path/arrival or fall, source and complete live bracing
    /// coverage, receipts, current modifiers and all other dependencies.
    /// Already committed movement or actions are not refunded. Commit
    /// activity, relationship, event, brace and dependent receiving changes
    /// together with authoritative positions and receipts.</summary>
    bool Authorizes(NativeCatalogSnapshot catalog, NativeMountedState mounted,
        NativeCombatActivityState activity, NativeCombatEventState events, NativeMountedEventRequest request);
}
public sealed record NativeMountedEventPlan(string Status, NativeMountedPlan? Mounted = null,
    NativeCombatEventState? Events = null, IReadOnlyList<NativeBraceState>? Braces = null,
    IReadOnlyList<NativeConditionOccurrenceChange>? Conditions = null, string? Reason = null);

/// <summary>Compose mounted movement and Shake Off with the shared event
/// lifecycle. Falling, actual position and condition receipt persistence
/// remain with their owners. No new attack, mount or movement permission.</summary>
public static class NativeMountedEventSettlement
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativeMountedEventPlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeMountedEventPlan Plan(NativeCatalogSnapshot catalog,
        NativeMountedState mounted, NativeCombatActivityState activity,
        NativeCombatEventState events, NativeMountedEventRequest request, INativeMountedEventAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(mounted);
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (!NativeMountedResolution.Valid(mounted) || !NativeCombatActivityResolution.Valid(activity) ||
            r.Command is not { } command || r.Resolution is not { } resolution ||
            mounted.EncounterId != activity.EncounterId || mounted.EncounterId != events.EncounterId ||
            command.ActorId != activity.ActorId || command.EventId != resolution.ActivityId ||
            resolution.EncounterId != events.EncounterId || resolution.CommandId == command.EventId ||
            resolution.Operation != NativeCombatEventOperation.Resolve ||
            resolution.Outcome != NativeCombatEventOutcome.Completed ||
            r.Saves is null || r.Saves.Count > 10000 ||
            r.Saves.Any(x => x is null || !Id(x.RelationshipId) || x.Save is null ||
                x.Brace is null || x.RiderActivity is null) ||
            r.Saves.Select(x => x.RelationshipId).Distinct(StringComparer.Ordinal).Count() != r.Saves.Count)
            return Fail("invalid-input", "Exact mounted procedure and completion checkpoint required.");
        if (mounted.Revision != command.ExpectedRevision || activity.Revision != command.ExpectedActivityRevision ||
            events.Revision != resolution.ExpectedRevision)
            return Fail("stale-revision", "Mounted procedure or event state changed.");
        if (events.Stack?.LastOrDefault() is not { } frame || frame.Opening.ActivityId != command.EventId ||
            frame.Opening.ActorId != command.ActorId || frame.Opening.SourceId != command.SourceId ||
            frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "The exact unresolved mounted activity must be current.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted mounted activity before settling.");
        bool shake = command.Operation == NativeMountedOperation.ShakeOff;
        if (command.Saves is not null || !shake && r.Saves.Count != 0)
            return Fail("invalid-input", "Use only the exact verified saving throw path for Shake Off.");
        if (!authority.Authorizes(catalog, mounted, activity, events, r))
            return Fail("unauthorized", "Complete mounted event and consequence evidence not verified.");

        var braces = new List<NativeBraceState>();
        var saves = new List<NativeShakeOffSave>();
        if (shake)
        {
            if (command.MountProficiencyModifier is not >= 0 || command.MountStrengthModifier is null)
                return Fail("invalid-input", "Exact mount PM and Strength modifier required.");
            long dc = 8L + command.MountProficiencyModifier.Value + command.MountStrengthModifier.Value;
            if (dc is < int.MinValue or > int.MaxValue)
                return Fail("invalid-input", "Shake Off DC exceeds supported range.");
            var unwilling = mounted.Relationships.Where(x => x.MountId == command.ActorId &&
                x.Type == NativeMountType.Unwilling).ToDictionary(x => x.Id, StringComparer.Ordinal);
            if (!unwilling.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(r.Saves.Select(x => x.RelationshipId)))
                return Fail("invalid-input", "Every unwilling rider must settle exactly one verified save.");
            // These identities refer to existing events, relationships and
            // posture occurrences; none may be claimed as a new save or
            // brace observation, even by the standalone settlement path.
            var receipts = new HashSet<string>(StringComparer.Ordinal)
                { command.EventId, resolution.CommandId, frame.Opening.EvidenceId };
            foreach (var id in new[] { resolution.EvidenceId, frame.Opening.TriggerEvidenceId,
                frame.ProvisionalEvidenceId, frame.ReevaluationEvidenceId, command.GrantedActionId })
                if (id is not null) receipts.Add(id);
            receipts.UnionWith(mounted.Relationships.Select(x => x.Id));
            receipts.UnionWith(r.Saves.Where(x => x.Brace.Occurrence is not null).Select(x => x.Brace.Occurrence!.Id));
            foreach (var entry in r.Saves)
            {
                var relation = unwilling[entry.RelationshipId];
                var save = entry.Save;
                var brace = entry.Brace;
                var rider = entry.RiderActivity;
                if (save.EncounterId != events.EncounterId || save.ActorId != relation.RiderId ||
                    save.SourceId != command.SourceId || save.Dc != dc ||
                    save.SaveId is not ("strength" or "dexterity") || !Id(save.EventId) || !receipts.Add(save.EventId) ||
                    !NativeCombatActivityResolution.Valid(rider) || rider.ActorId != relation.RiderId ||
                    rider.EncounterId != events.EncounterId || rider.Budget.PolicyId != activity.Budget.PolicyId ||
                    !NativeBraceResolution.Valid(brace) || brace.ActorId != relation.RiderId ||
                    brace.EncounterId != events.EncounterId)
                    return Fail("invalid-input", "Exact rider, save, DC and current brace state required.");
                if (brace.Occurrence is not null)
                {
                    if (entry.BraceObservation is not { } observation ||
                        observation.Operation != NativeBraceOperation.Observe || !receipts.Add(observation.EventId))
                        return Fail("invalid-input", "A live brace requires a separate verified observation.");
                    var observed = NativeBraceResolution.Plan(brace, rider, observation, authority);
                    if (observed.Status != "resolved" || observed.State is not { } updated)
                        return Fail(observed.Status, observed.Reason ?? "Bracing timing unresolved.");
                    if (observed.ActivityState != rider)
                        return Fail("invalid-input", "Brace observation may not spend activity.");
                    brace = updated;
                    braces.Add(brace);
                }
                else if (entry.BraceObservation is not null)
                    return Fail("invalid-input", "No live brace to observe.");
                bool braced = NativeBraceResolution.Effects(brace).InvoluntaryMovementAdvantage;
                if (braced && !save.AdvantageGranted)
                    return Fail("invalid-input", "Verified bracing Advantage must participate in save resolution.");
                var result = NativeVerifiedSavingThrow.Resolve(catalog, save, authority);
                if (result.Status != "resolved" || result.Succeeded is not bool succeeded)
                    return Fail(result.Status, result.Reason ?? "Rider save unresolved.");
                if (result.AutomaticFailure ? succeeded || result.Total is not null :
                    result.Total is not int total || (total >= dc) != succeeded)
                    return Fail("invalid-input", "Save outcome must agree with the verified calculation.");
                saves.Add(new(entry.RelationshipId, save.EventId,
                    save.SaveId == "strength" ? NativeShakeOffAbility.Strength : NativeShakeOffAbility.Dexterity,
                    result.Total, braced, braced, result.AutomaticFailure));
            }
            command = command with { Saves = Array.AsReadOnly(saves.ToArray()) };
        }
        var planned = NativeMountedResolution.Plan(mounted, activity, command, authority);
        if (planned.Status != "resolved" || planned.State is null || planned.ActivityState is null || planned.Removed is null)
            return Fail(planned.Status, planned.Reason ?? "Mounted procedure rejected.");
        var advanced = NativeCombatEventResolution.Plan(events, resolution, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Mounted event completion rejected.");

        var conditions = planned.Removed.Where(x => x.FallProne)
            .Select(x => new NativeConditionOccurrenceChange(
                new(x.RiderId, "condition.prone", command.EventId), true)).ToArray();
        return new("resolved", planned, advanced.State, Array.AsReadOnly(braces.ToArray()),
            Array.AsReadOnly(conditions));
    }
}
