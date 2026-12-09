namespace RulesCore.Mechanics;

public enum NativeCompanionIntegration { Incidental, Limited, Specialized, Foundational, Central }
public enum NativeCompanionPersistence { Bonded, Ephemeral }
public enum NativeCompanionDeployment { Deployed, Withdrawn, Dismissed }
public enum NativeCompanionEligibilityStatus { Eligible, Ineligible, Unresolved }

/// <summary>Structured evidence supplied by the existing creature projection/catalog owner.
/// Null means unsupported, including for capability sets; an empty known set is distinct.
/// No parsing of imported prose or companion-specific creature definitions.</summary>
public sealed record NativeCompanionCreatureFacts(string DefinitionId, string? Type = null,
    string? Size = null, decimal? ChallengeRating = null, int? HitDice = null,
    IReadOnlySet<string>? Capabilities = null, IReadOnlySet<string>? TemplateIds = null);

public sealed record NativeCompanionEligibility(
    IReadOnlyList<string>? DefinitionIds = null, IReadOnlyList<string>? Types = null,
    IReadOnlyList<string>? Sizes = null, decimal? MaximumChallengeRating = null,
    int? MaximumHitDice = null, IReadOnlyList<string>? RequiredCapabilities = null,
    IReadOnlyList<string>? ProhibitedCapabilities = null, IReadOnlyList<string>? TemplateIds = null);

/// <summary>An already verified earned occurrence, not an acquisition engine or a public input.
/// The acquisition owner must establish provenance and current entitlement before invoking this code.
/// Invocations are peers. Degree is descriptive and does not grant mechanical benefits.</summary>
public sealed record NativeCompanionEntitlement(string CharacterId, string OccurrenceId,
    string SourceId, NativeCompanionIntegration Integration, NativeCompanionEligibility Eligibility,
    bool EstablishesAccess, IReadOnlyList<string>? ProcedureIds = null,
    IReadOnlyList<string>? AutonomousActivityIds = null, IReadOnlyList<string>? CommandIds = null,
    IReadOnlyList<string>? CooperativeCapabilityIds = null,
    IReadOnlyList<string>? AdvancementGrantSelectorIds = null,
    IReadOnlyList<string>? ExtensionProcedureIds = null);

/// <summary>Relationship references only; persistent creature data remains with its existing owner.
/// Withdrawal and dismissal do not remove the maintained relationship.</summary>
public sealed record NativeCompanionRelationship(string CharacterId, string RelationshipId,
    string DefinitionId, string CreatureOccurrenceId, NativeCompanionPersistence Persistence,
    NativeCompanionDeployment Deployment, IReadOnlyList<string> InvocationOccurrenceIds,
    string? ManifestationStateId = null);

public sealed record NativeCompanionEligibilityResult(string OccurrenceId,
    NativeCompanionEligibilityStatus Status);

/// <summary>Effective character-wide limits derived from verified explicit capacity grants.
/// Composition of conflicting capacity grants is not defined here.</summary>
public sealed record NativeCompanionCapacity(int Maintained = 1, int Deployed = 1, int Directed = 1);
public sealed record NativeCompanionCapacityGrant(string CharacterId, string OccurrenceId,
    NativeCompanionCapacity Limits);
public sealed record NativeCompanionCapacityResult(string Status, NativeCompanionCapacity? Limits = null);

/// <summary>Read-only relationship decisions; no owner commits or creature, progression,
/// initiative, health or resource mutations. Only trusted canonical inputs may be used.</summary>
public static class NativeCompanionRelationships
{
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id);
    private static bool Contains(IEnumerable<string> values, string id) =>
        values.Contains(id, StringComparer.Ordinal);

    public static NativeCompanionEligibilityStatus Evaluate(NativeCompanionEligibility rule,
        NativeCompanionCreatureFacts facts)
    {
        bool failed = false, missing = false;
        void Check(bool? match)
        {
            if (match == false) failed = true;
            else if (match == null) missing = true;
        }
        void Allowed(IReadOnlyList<string>? allowed, string? actual)
        {
            if (allowed is not null)
                Check(Id(actual) ? Contains(allowed, actual!) : null);
        }

        Allowed(rule.DefinitionIds, facts.DefinitionId);
        Allowed(rule.Types, facts.Type);
        Allowed(rule.Sizes, facts.Size);
        if (rule.MaximumChallengeRating is decimal cr)
            Check(cr < 0 ? false : facts.ChallengeRating is decimal actual && actual >= 0 ? actual <= cr : null);
        if (rule.MaximumHitDice is int hd)
            Check(hd < 0 ? false : facts.HitDice is int actualHd && actualHd >= 0 ? actualHd <= hd : null);
        foreach (var capability in rule.RequiredCapabilities ?? Array.Empty<string>())
            Check(facts.Capabilities is null ? null : Contains(facts.Capabilities, capability));
        foreach (var capability in rule.ProhibitedCapabilities ?? Array.Empty<string>())
            Check(facts.Capabilities is null ? null : !Contains(facts.Capabilities, capability));
        if (rule.TemplateIds is not null)
            Check(facts.TemplateIds is null ? null : rule.TemplateIds.Any(t => Contains(facts.TemplateIds, t)));
        if (!Id(facts.DefinitionId)) missing = true;
        return failed ? NativeCompanionEligibilityStatus.Ineligible :
            missing ? NativeCompanionEligibilityStatus.Unresolved : NativeCompanionEligibilityStatus.Eligible;
    }

    public static IReadOnlyList<NativeCompanionEligibilityResult> EvaluateInvocations(string characterId,
        NativeCompanionCreatureFacts facts, IReadOnlyList<NativeCompanionEntitlement> verified)
    {
        if (!Id(characterId) || verified.Any(x => x.CharacterId != characterId ||
            !Id(x.OccurrenceId) || !Id(x.SourceId)) ||
            verified.Select(x => x.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != verified.Count)
            throw new ArgumentException("Invalid verified invocation scope.", nameof(verified));
        return verified.OrderBy(x => x.OccurrenceId, StringComparer.Ordinal)
            .Select(x => new NativeCompanionEligibilityResult(x.OccurrenceId, Evaluate(x.Eligibility, facts)))
            .ToArray();
    }

    public static bool HasAccess(string characterId, NativeCompanionCreatureFacts facts,
        IReadOnlyList<NativeCompanionEntitlement> verified)
    {
        var results = EvaluateInvocations(characterId, facts, verified);
        return verified.Any(x => x.EstablishesAccess && results.Any(r => r.OccurrenceId == x.OccurrenceId &&
            r.Status == NativeCompanionEligibilityStatus.Eligible));
    }

    /// <summary>No implicit capacity from an invocation. Unequal explicit limits require
    /// reconciliation rather than acquisition-order precedence or an invented stacking rule.</summary>
    public static NativeCompanionCapacityResult ResolveCapacity(string characterId,
        IReadOnlyList<NativeCompanionCapacityGrant> verified)
    {
        if (!Id(characterId) || verified.Any(g => g.CharacterId != characterId ||
            !Id(g.OccurrenceId) || g.Limits.Maintained < 1 || g.Limits.Deployed < 1 ||
            g.Limits.Directed < 1) ||
            verified.Select(g => g.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != verified.Count)
            return new("invalid-input");
        var distinct = verified.Select(g => g.Limits).Distinct().ToArray();
        return distinct.Length > 1 ? new("unresolved-capacity-composition") :
            new("resolved", distinct.SingleOrDefault() ?? new());
    }

    /// <summary>Check the complete proposed maintained relationship set and the distinct
    /// participants in a single individual command. Ordinary creatures outside this system
    /// are not included. This is not a command execution or payment.</summary>
    public static string CheckCapacity(string characterId,
        IReadOnlyList<NativeCompanionRelationship> maintained,
        IReadOnlyList<string> directedRelationshipIds, NativeCompanionCapacityResult capacity)
    {
        if (capacity.Status != "resolved" || capacity.Limits is not { } limits)
            return "unresolved-capacity";
        if (!Id(characterId) || maintained.Any(r => r.CharacterId != characterId ||
            !Id(r.RelationshipId) || !Id(r.DefinitionId) || !Id(r.CreatureOccurrenceId) ||
            !Enum.IsDefined(r.Persistence) || !Enum.IsDefined(r.Deployment)) ||
            maintained.Select(r => r.RelationshipId).Distinct(StringComparer.Ordinal).Count() != maintained.Count ||
            maintained.Select(r => r.CreatureOccurrenceId).Distinct(StringComparer.Ordinal).Count() != maintained.Count ||
            directedRelationshipIds.Distinct(StringComparer.Ordinal).Count() != directedRelationshipIds.Count ||
            directedRelationshipIds.Any(id => !maintained.Any(r => r.RelationshipId == id &&
                r.Deployment == NativeCompanionDeployment.Deployed)))
            return "invalid-input";
        if (maintained.Count > limits.Maintained ||
            maintained.Count(r => r.Deployment == NativeCompanionDeployment.Deployed) > limits.Deployed ||
            directedRelationshipIds.Count > limits.Directed)
            return "capacity-exceeded";
        return "resolved";
    }
}
