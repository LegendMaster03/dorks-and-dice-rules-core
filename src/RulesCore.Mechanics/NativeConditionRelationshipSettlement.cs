using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Exact automatically broken hold, linked to a staged effective
/// Incapacitated condition contribution. No new attack, release action or roll.</summary>
public sealed record NativeConditionGrappleBreak(string EventId, string HoldId, NativeConditionContribution Cause);
public sealed record NativeConditionRelationshipRequest(NativeConditionMagicRequest ConditionMagic,
    long ExpectedGrappleRevision, IReadOnlyList<NativeConditionGrappleBreak> Breaks);
public interface INativeConditionRelationshipAuthority : INativeConditionMagicAuthority, INativeGrappleAuthority
{
    /// <summary>Verify scope, complete current relationship and activity
    /// snapshots, condition/hold/source mapping, exact break receipts and
    /// all remaining consequences including inventory and payloads.
    /// Persist all candidates atomically with the originating event.</summary>
    bool Authorizes(NativeCatalogSnapshot catalog, NativeConditionOccurrenceSnapshot conditions,
        NativeMagicLifecycleSnapshot magic, NativeGrappleState grapples,
        IReadOnlyList<NativeCombatActivityState> activities, NativeConditionRelationshipRequest request);
}
public sealed record NativeConditionRelationshipPlan(string Status,
    NativeConditionOccurrencePlan? Conditions = null, NativeMagicLifecycleSnapshot? Magic = null,
    NativeGrappleState? Grapples = null, IReadOnlyList<string>? BreakReceiptIds = null,
    string? Reason = null);

public static class NativeConditionRelationshipSettlement
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativeConditionRelationshipPlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeConditionRelationshipPlan Plan(NativeCatalogSnapshot catalog,
        NativeConditionOccurrenceSnapshot conditions, NativeMagicLifecycleSnapshot magic,
        NativeGrappleState grapples, IReadOnlyList<NativeCombatActivityState> activities,
        NativeConditionRelationshipRequest request, INativeConditionRelationshipAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(magic);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(activities);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        var r = request;
        if (!NativeGrappleResolution.Valid(grapples) || grapples.EncounterId != conditions.ScopeId ||
            r.ConditionMagic is not { Conditions: { } command } ||
            r.Breaks is null || r.Breaks.Count > 10000 ||
            r.Breaks.Any(x => x is null || !Id(x.EventId) || !Id(x.HoldId) || x.Cause is null) ||
            r.Breaks.Select(x => x.HoldId).Distinct(StringComparer.Ordinal).Count() != r.Breaks.Count ||
            activities.Count > 10000 || activities.Any(a => a is null || !NativeCombatActivityResolution.Valid(a) ||
                a.EncounterId != grapples.EncounterId) ||
            activities.Select(a => a.ActorId).Distinct(StringComparer.Ordinal).Count() != activities.Count)
            return Fail("invalid-input", "Exact encounter, relationship and activity snapshots required.");
        if (r.ExpectedGrappleRevision != grapples.Revision)
            return Fail("stale-revision", "Current hold state changed.");
        var staged = NativeConditionMagicSettlement.Plan(catalog, conditions, magic, r.ConditionMagic, authority);
        if (staged.Status != "resolved" || staged.Conditions?.Contributions is not { } contributions ||
            staged.Conditions.Snapshot is not { } conditionState || staged.Magic is null)
            return Fail(staged.Status, staged.Reason ?? "Condition and magic settlement rejected.");

        var incapacitated = contributions.Where(c => c.EffectiveConditionId == "condition.incapacitated").ToHashSet();
        var actors = incapacitated.Select(c => c.Root.TargetId).ToHashSet(StringComparer.Ordinal);
        var due = grapples.Holds.Where(h => actors.Contains(h.HolderId)).ToDictionary(h => h.Id, StringComparer.Ordinal);
        if (!due.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(r.Breaks.Select(x => x.HoldId)))
            return Fail("adjudication-required", "All holds maintained by incapacitated holders must be settled.");
        var activityByActor = activities.ToDictionary(a => a.ActorId, StringComparer.Ordinal);
        var receiptIds = new HashSet<string>(StringComparer.Ordinal) { command.EventId };
        foreach (var termination in r.ConditionMagic.Terminations)
            if (!receiptIds.Add(termination.EventId))
                return Fail("invalid-input", "Duplicate dependent event receipt.");

        // Verify preexisting relationship roots, then exact dependent removals.
        var oldRoots = conditions.Roots.ToHashSet();
        var newRoots = conditionState.Roots.ToHashSet();
        var expected = new HashSet<NativeConditionOccurrenceChange>();
        foreach (var hold in grapples.Holds)
        {
            var grapple = new NativeConditionOccurrence(hold.HeldId, "condition.grappled", hold.Id);
            var pin = grapple with { ConditionId = "condition.pinned" };
            if (!oldRoots.Contains(grapple) || oldRoots.Contains(pin) != hold.Pinned)
                return Fail("invalid-input", "Current hold and independent condition roots disagree.");
            if (due.ContainsKey(hold.Id))
            {
                expected.Add(new(grapple, false));
                if (hold.Pinned) expected.Add(new(pin, false));
            }
            else if (!newRoots.Contains(grapple) || newRoots.Contains(pin) != hold.Pinned)
                return Fail("invalid-input", "Unrelated hold conditions must remain active.");
        }
        var holdIds = grapples.Holds.Select(h => h.Id).ToHashSet(StringComparer.Ordinal);
        var supplied = command.Changes.Where(x => holdIds.Contains(x.Occurrence.SourceOccurrenceId) &&
            x.Occurrence.ConditionId is "condition.grappled" or "condition.pinned").ToHashSet();
        if (!expected.SetEquals(supplied))
            return Fail("invalid-input", "Condition changes must exactly match the automatic hold breaks.");
        if (!authority.Authorizes(catalog, conditions, magic, grapples, activities, r))
            return Fail("unauthorized", "Complete relationship and consequence evidence not verified.");

        var next = grapples;
        var broken = new HashSet<NativeConditionOccurrenceChange>();
        foreach (var item in r.Breaks)
        {
            var hold = due[item.HoldId];
            if (!receiptIds.Add(item.EventId) || !incapacitated.Contains(item.Cause) ||
                item.Cause.Root.TargetId != hold.HolderId ||
                !activityByActor.TryGetValue(hold.HolderId, out var activity))
                return Fail("invalid-input", "Exact holder, live incapacity cause and distinct break receipt required.");
            var result = NativeGrappleResolution.Plan(next, activity,
                new(item.EventId, next.Revision, activity.Revision, hold.HolderId, hold.HeldId,
                    item.Cause.Root.SourceOccurrenceId, NativeGrappleOperation.Break, hold.Id,
                    BreakCause: NativeGrappleBreakCause.HolderIncapacitated), authority);
            if (result.Status != "resolved" || result.State is not { } candidate ||
                result.Conditions is null || result.Succeeded != true)
                return Fail(result.Status, result.Reason ?? "Automatic hold break rejected.");
            if (result.ActivityState != activity || result.Position is not null)
                return Fail("invalid-input", "Automatic break must not spend activity or move a creature.");
            foreach (var change in result.Conditions)
                if (!broken.Add(NativeConditionOccurrenceChange.From(change)))
                    return Fail("invalid-input", "Duplicate relationship condition consequence.");
            next = candidate;
        }
        if (!expected.SetEquals(broken))
            return Fail("invalid-input", "Relationship and condition consequences disagree.");
        return new("resolved", staged.Conditions, staged.Magic, next,
            Array.AsReadOnly(r.Breaks.Select(x => x.EventId).ToArray()));
    }
}
