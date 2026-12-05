namespace RulesCore.Mechanics;

public enum NativeMountType { Controlled, Independent, Unwilling }
public enum NativeMountedOperation { Mount, Dismount, Traverse, ShakeOff }
public enum NativeShakeOffAbility { Strength, Dexterity }

public sealed record NativeMountedRelationship(string Id, string RiderId, string MountId,
    NativeMountType Type, string? BodyLocationId = null);
public sealed record NativeMountedState(string EncounterId, long Revision,
    IReadOnlyList<NativeMountedRelationship> Relationships);
public sealed record NativeMountedMovement(string RiderSizeId, string MountSizeId,
    decimal ApplicableSpeed, decimal MovementLimit, decimal OrdinaryTraversalCost = 0,
    bool MountConscious = true, bool RiderHasClimbSpeed = false);
public sealed record NativeShakeOffSave(string RelationshipId, string EvidenceId,
    NativeShakeOffAbility Ability, int? SaveTotal, bool Braced, bool BracingAdvantageGranted,
    bool AutomaticFailure = false);

public sealed record NativeMountedCommand(string EventId, long ExpectedRevision,
    long ExpectedActivityRevision, string ActorId, string SourceId, NativeMountedOperation Operation,
    string? RelationshipId = null, string? MountId = null, NativeMountType? MountType = null,
    NativeMountedMovement? Movement = null, string? BodyLocationId = null,
    bool VerifiedSizeException = false, bool UseActionInsteadOfBonus = false,
    string? GrantedActionId = null, int? MountProficiencyModifier = null,
    int? MountStrengthModifier = null, IReadOnlyList<NativeShakeOffSave>? Saves = null);

public interface INativeMountedAuthority : INativeCombatActivityAuthority
{
    /// <summary>Verify source, identities, current relationships, actual
    /// anatomy, mounting distance, consent/type, applicable size/speed, path,
    /// exact arrival and landing, location, saves and selected abilities,
    /// all applicable modifiers/roll modes including live bracing grants,
    /// event uniqueness and non-replay. Commit actual position, resources,
    /// condition occurrences, falls and event transitions at the host.</summary>
    bool Authorizes(NativeMountedState state, NativeCombatActivityState activity, NativeMountedCommand command);
}

public sealed record NativeMountedRemoval(string RiderId, string RelationshipId, bool FallProne,
    bool EvaluateFalling);
public sealed record NativeMountedPlan(string Status, NativeMountedState? State = null,
    NativeCombatActivityState? ActivityState = null, int? ShakeOffDc = null,
    IReadOnlyList<NativeMountedRemoval>? Removed = null, string? Reason = null);

public static class NativeMountedResolution
{
    private const int Limit = 10000;
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativeMountedPlan Fail(string status, string reason) => new(status, Reason: reason);
    public static NativeMountedState Initialize(string encounterId) =>
        Id(encounterId) ? new(encounterId, 0, []) : throw new ArgumentException("Encounter identity required.");

    internal static bool Valid(NativeMountedState s) =>
        Id(s.EncounterId) && s.Revision is >= 0 and < long.MaxValue &&
        s.Relationships is not null && s.Relationships.Count <= Limit &&
        s.Relationships.All(x => x is not null && Id(x.Id) && Id(x.RiderId) && Id(x.MountId) &&
            x.RiderId != x.MountId && Enum.IsDefined(x.Type) &&
            (x.BodyLocationId is null || Id(x.BodyLocationId))) &&
        s.Relationships.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() == s.Relationships.Count &&
        s.Relationships.Select(x => x.RiderId).Distinct(StringComparer.Ordinal).Count() == s.Relationships.Count &&
        !HasCycle(s.Relationships);

    private static bool HasCycle(IReadOnlyList<NativeMountedRelationship> relationships)
    {
        var parents = relationships.ToDictionary(x => x.RiderId, x => x.MountId, StringComparer.Ordinal);
        var complete = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rider in parents.Keys)
        {
            var path = new HashSet<string>(StringComparer.Ordinal);
            string current = rider;
            while (!complete.Contains(current) && parents.TryGetValue(current, out var parent))
            {
                if (!path.Add(current)) return true;
                current = parent;
            }
            complete.UnionWith(path);
        }
        return false;
    }

    public static NativeMountedPlan Plan(NativeMountedState state, NativeCombatActivityState activity,
        NativeMountedCommand c, INativeMountedAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(authority);
        bool shake = c.Operation == NativeMountedOperation.ShakeOff;
        bool mount = c.Operation == NativeMountedOperation.Mount;
        bool traverse = c.Operation == NativeMountedOperation.Traverse;
        if (!Valid(state) || !Id(c.EventId) || !Id(c.ActorId) || !Id(c.SourceId) ||
            !Enum.IsDefined(c.Operation) || activity.EncounterId != state.EncounterId ||
            activity.ActorId != c.ActorId ||
            (shake ? c.RelationshipId is not null || c.Movement is not null :
                !Id(c.RelationshipId) || c.Movement is null) ||
            (mount ? !Id(c.MountId) || c.MountId == c.ActorId || c.MountType is not { } t || !Enum.IsDefined(t)
                : c.MountId is not null || c.MountType is not null) ||
            (c.BodyLocationId is not null && (!(mount || traverse) || !Id(c.BodyLocationId))) ||
            (traverse && !Id(c.BodyLocationId)) ||
            (c.VerifiedSizeException && !mount && !traverse) ||
            (shake ? c.MountProficiencyModifier is not >= 0 || c.MountStrengthModifier is null || c.Saves is null :
                c.MountProficiencyModifier is not null || c.MountStrengthModifier is not null || c.Saves is not null ||
                c.UseActionInsteadOfBonus || c.GrantedActionId is not null) ||
            (c.GrantedActionId is not null && (!Id(c.GrantedActionId) || !c.UseActionInsteadOfBonus)))
            return Fail("invalid-input", "Invalid mounted procedure or associated evidence.");
        if (state.Revision != c.ExpectedRevision || activity.Revision != c.ExpectedActivityRevision)
            return Fail("stale-revision", "Mounted relationship or activity state changed.");
        if (!authority.Authorizes(state, activity, c))
            return Fail("unauthorized", "The exact mounted procedure and current evidence were not verified.");

        var relationships = state.Relationships.ToList();
        var removed = new List<NativeMountedRemoval>();
        decimal cost = 0, ceiling = 0;
        int? dc = null;
        if (shake)
        {
            var unwanted = relationships.Where(x => x.MountId == c.ActorId && x.Type == NativeMountType.Unwilling).ToArray();
            if (unwanted.Length == 0)
                return Fail("unavailable", "No unwanted riders to Shake Off.");
            var saves = c.Saves!;
            if (saves.Count != unwanted.Length || saves.Any(s => s is null || !Id(s.RelationshipId) ||
                !Id(s.EvidenceId) || !Enum.IsDefined(s.Ability) ||
                s.BracingAdvantageGranted != s.Braced || s.AutomaticFailure == (s.SaveTotal is not null)) ||
                saves.Select(s => s.RelationshipId).Distinct(StringComparer.Ordinal).Count() != saves.Count ||
                saves.Select(s => s.EvidenceId).Distinct(StringComparer.Ordinal).Count() != saves.Count ||
                unwanted.Any(x => !saves.Any(s => s.RelationshipId == x.Id)))
                return Fail("invalid-input", "Resolve one verified Strength or Dexterity save for every unwanted rider, including bracing.");
            long value = 8L + c.MountProficiencyModifier!.Value + c.MountStrengthModifier!.Value;
            if (value is < int.MinValue or > int.MaxValue)
                return Fail("invalid-input", "Shake Off DC exceeds supported range.");
            dc = (int)value;
            foreach (var relation in unwanted)
                if (saves.Single(s => s.RelationshipId == relation.Id) is { } save &&
                    (save.AutomaticFailure || save.SaveTotal < dc))
                {
                    relationships.Remove(relation);
                    removed.Add(new(relation.RiderId, relation.Id, true, true));
                }
        }
        else
        {
            var m = c.Movement!;
            if (NativeCombatSize.Difference(m.MountSizeId, m.RiderSizeId) is not int difference ||
                m.ApplicableSpeed is <= 0 or > 1_000_000m || m.MovementLimit is < 0 or > 1_000_000m ||
                (traverse ? m.OrdinaryTraversalCost is <= 0 or > 1_000_000m : m.OrdinaryTraversalCost != 0))
                return Fail("invalid-input", "Verified applicable size and movement expenditure required.");
            ceiling = m.MovementLimit;
            var relation = relationships.SingleOrDefault(x => x.Id == c.RelationshipId);
            if (mount)
            {
                if (relation is not null || relationships.Count >= Limit || relationships.Any(x => x.RiderId == c.ActorId))
                    return Fail("unavailable", "Rider or relationship identity already occupied.");
                int minimum = c.MountType == NativeMountType.Unwilling ? 2 : 1;
                if (difference < minimum && !c.VerifiedSizeException)
                    return Fail("ineligible", "Mount is not sufficiently larger for this relationship.");
                relationships.Add(new(c.RelationshipId!, c.ActorId, c.MountId!, c.MountType!.Value, c.BodyLocationId));
                if (HasCycle(relationships))
                    return Fail("invalid-input", "Mounted relationships cannot form a cycle.");
                cost = m.ApplicableSpeed / 2;
            }
            else
            {
                if (relation is null || relation.RiderId != c.ActorId)
                    return Fail("unavailable", "Exact mounted relationship unavailable.");
                if (traverse)
                {
                    if (difference < 2 && !c.VerifiedSizeException)
                        return Fail("ineligible", "Body traversal requires the applicable size difference.");
                    if (relation.BodyLocationId == c.BodyLocationId)
                        return Fail("invalid-input", "Traversal must change body location.");
                    cost = m.OrdinaryTraversalCost * (m.MountConscious && !m.RiderHasClimbSpeed ? 2 : 1);
                    relationships[relationships.IndexOf(relation)] = relation with { BodyLocationId = c.BodyLocationId };
                }
                else
                {
                    relationships.Remove(relation);
                    removed.Add(new(relation.RiderId, relation.Id, false, false));
                    cost = m.ApplicableSpeed / 2;
                }
            }
        }
        var payment = shake ? c.UseActionInsteadOfBonus ?
            (c.GrantedActionId is null ? NativeCombatPayment.PrimaryAction : NativeCombatPayment.GrantedAction) :
            NativeCombatPayment.BonusAction : NativeCombatPayment.None;
        var paid = NativeCombatActivityResolution.Plan(activity,
            new(c.EventId, activity.Revision, state.EncounterId, c.ActorId, activity.TurnId, c.SourceId,
                shake ? NativeCombatActivityKind.BonusActivity : NativeCombatActivityKind.Move,
                payment, MovementCost: cost, MovementLimit: ceiling, GrantedActionId: c.GrantedActionId), authority);
        if (paid.Status != "resolved" || paid.State is not { } next)
            return Fail(paid.Status, paid.Reason ?? "Mounted activity payment rejected.");
        return new("resolved", state with { Revision = state.Revision + 1,
            Relationships = Array.AsReadOnly(relationships.ToArray()) }, next, dc,
            Array.AsReadOnly(removed.ToArray()));
    }
}
