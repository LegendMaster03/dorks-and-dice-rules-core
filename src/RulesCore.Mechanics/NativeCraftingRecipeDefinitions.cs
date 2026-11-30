using System.Text.Json;
using System.Text.Json.Serialization;

namespace RulesCore.Mechanics;

/// <summary>Declarative configuration of a supported compiled mechanic.
/// The procedure defines which mechanic keys and parameter schemas are legal.</summary>
public sealed record NativeCraftingRecipeMechanic(string Key,
    IReadOnlyDictionary<string, JsonElement>? Parameters = null);

public sealed record NativeCraftingRecipeCheckDefinition(string Id, string InputKey,
    string ParticipantRole, NativeCraftingRecipeMechanic Mechanic, string? ContributionKey = null);

public sealed record NativeCraftingRecipePropertyDefinition(string Id, NativeCraftingReference Definition,
    NativeCraftingRecipeMechanic Derivation, bool Dynamic = false);

public sealed record NativeCraftingRecipeProductDefinition(string Id, NativeCraftingReference Definition,
    long Quantity, NativeCraftingProductKind Kind,
    IReadOnlyList<NativeCraftingRecipePropertyDefinition>? Properties = null,
    string? RecoverySourceId = null);

/// <summary>Optional stage configuration, not a mandatory workflow. Stage
/// qualification still uses Foundation requirement phases and keys.</summary>
public sealed record NativeCraftingRecipeStageDefinition(string Id, IReadOnlyList<string> Dependencies,
    NativeCraftingWorkTarget? Work = null,
    IReadOnlyList<NativeCraftingMaterialRequirement>? Materials = null,
    IReadOnlyList<NativeCraftingRecipeProductDefinition>? Products = null,
    IReadOnlyList<NativeCraftingRecipeCheckDefinition>? Checks = null,
    NativeCraftingRecipeMechanic? Failure = null,
    NativeCraftingRecipeMechanic? Retry = null,
    IReadOnlyList<NativeCraftingRecipePoolRequirement>? Pools = null,
    NativeCraftingRecipeAttendancePolicy? Attendance = null,
    IReadOnlyList<NativeCraftingRecipeQuirkPropagationRule>? QuirkPropagation = null);

/// <summary>Opt-in, procedure-owned schema for the supported authored
/// components. No data-defined registration, executable code, or global
/// workflow. A handler chooses which parameter rules to expose.</summary>
public sealed class NativeCraftingRecipeDefinitionPolicy(
    NativeCraftingProcedureDescriptor descriptor,
    IReadOnlyDictionary<string, IReadOnlyList<NativeCraftingParameterRule>>? checkMechanics = null,
    IReadOnlyDictionary<string, IReadOnlyList<NativeCraftingParameterRule>>? propertyMechanics = null,
    IReadOnlyDictionary<string, IReadOnlyList<NativeCraftingParameterRule>>? failureMechanics = null,
    IReadOnlyDictionary<string, IReadOnlyList<NativeCraftingParameterRule>>? retryMechanics = null,
    IReadOnlyDictionary<string, IReadOnlyList<NativeCraftingParameterRule>>? dynamicCreatorPropertyMechanics = null,
    bool allowQuirkPropagation = false)
{
    public NativeCraftingParameterRule MaterialRule(string key, bool required = false, bool allowOverride = false,
        JsonElement? defaultValue = null) =>
        NativeCraftingRecipeDefinitionCodec.Typed<NativeCraftingMaterialRequirement[]>(key, JsonValueKind.Array,
            NativeCraftingRecipeMaterials.ValidateRequirements, required, allowOverride, defaultValue);
    public NativeCraftingParameterRule PoolRule(string key, bool required = false, bool allowOverride = false,
        JsonElement? defaultValue = null) =>
        NativeCraftingRecipeDefinitionCodec.Typed<NativeCraftingRecipePoolRequirement[]>(key, JsonValueKind.Array,
            ValidatePools, required, allowOverride, defaultValue);

    public bool ValidatePools(IReadOnlyList<NativeCraftingRecipePoolRequirement> pools) =>
        NativeCraftingRecipePools.ValidateRequirements(pools) && pools.All(p =>
            descriptor.ParticipantRoles.Contains(p.ParticipantRole) &&
            (p.ContributionKey is null || descriptor.ContributionKeys?.Contains(p.ContributionKey) == true));

    public NativeCraftingParameterRule AttendanceRule(string key, bool required = false, bool allowOverride = false,
        JsonElement? defaultValue = null) =>
        NativeCraftingRecipeDefinitionCodec.Typed<NativeCraftingRecipeAttendancePolicy>(key, JsonValueKind.Object,
            ValidateAttendance, required, allowOverride, defaultValue);

    public bool ValidateAttendance(NativeCraftingRecipeAttendancePolicy policy) =>
        NativeCraftingRecipeAttendance.ValidPolicy(policy) &&
        descriptor.ParticipantRoles.Contains(policy.Role) &&
        (policy.ContributionKey is null || descriptor.ContributionKeys?.Contains(policy.ContributionKey) == true);

    public NativeCraftingParameterRule QuirkPropagationRule(string key, bool required = false,
        bool allowOverride = false, JsonElement? defaultValue = null) =>
        NativeCraftingRecipeDefinitionCodec.Typed<NativeCraftingRecipeQuirkPropagationRule[]>(key, JsonValueKind.Array,
            ValidateQuirkPropagation, required, allowOverride, defaultValue);

    public bool ValidateQuirkPropagation(IReadOnlyList<NativeCraftingRecipeQuirkPropagationRule> rules) =>
        allowQuirkPropagation && NativeCraftingRecipeQuirkPropagation.ValidateRules(rules);

    public NativeCraftingParameterRule ProductRule(string key, bool required = false, bool allowOverride = false,
        JsonElement? defaultValue = null) =>
        NativeCraftingRecipeDefinitionCodec.Typed<NativeCraftingRecipeProductDefinition[]>(key, JsonValueKind.Array,
            ValidateProducts, required, allowOverride, defaultValue);
    public NativeCraftingParameterRule StageRule(string key, bool required = false, bool allowOverride = false,
        JsonElement? defaultValue = null) =>
        NativeCraftingRecipeDefinitionCodec.Typed<NativeCraftingRecipeStageDefinition[]>(key, JsonValueKind.Array,
            ValidateStages, required, allowOverride, defaultValue);
    public NativeCraftingParameterRule CheckRule(string key, bool required = false, bool allowOverride = false,
        JsonElement? defaultValue = null) =>
        NativeCraftingRecipeDefinitionCodec.Typed<NativeCraftingRecipeCheckDefinition[]>(key, JsonValueKind.Array,
            ValidateChecks, required, allowOverride, defaultValue);
    public NativeCraftingParameterRule FailureRule(string key, bool required = false, bool allowOverride = false,
        JsonElement? defaultValue = null) =>
        NativeCraftingRecipeDefinitionCodec.Typed<NativeCraftingRecipeMechanic>(key, JsonValueKind.Object,
            m => Mechanic(m, failureMechanics) is not null, required, allowOverride, defaultValue);
    public NativeCraftingParameterRule RetryRule(string key, bool required = false, bool allowOverride = false,
        JsonElement? defaultValue = null) =>
        NativeCraftingRecipeDefinitionCodec.Typed<NativeCraftingRecipeMechanic>(key, JsonValueKind.Object,
            m => Mechanic(m, retryMechanics) is not null, required, allowOverride, defaultValue);

    public bool ValidateStages(IReadOnlyList<NativeCraftingRecipeStageDefinition> stages)
    {
        if (stages is null || stages.Count > 100 || stages.Any(s => s is null ||
            (s.Work is { } w && (w.ActiveLabor < 0 || w.Elapsed < 0)) ||
            (s.Materials is not null && !NativeCraftingRecipeMaterials.ValidateRequirements(s.Materials)) ||
            (s.Pools is not null && !ValidatePools(s.Pools)) ||
            (s.Attendance is not null && !ValidateAttendance(s.Attendance)) ||
            (s.QuirkPropagation is not null && !ValidateQuirkPropagation(s.QuirkPropagation)) ||
            (s.Products is not null && !ValidateProducts(s.Products)) ||
            (s.Checks is not null && !ValidateChecks(s.Checks)) ||
            (s.Failure is not null && Mechanic(s.Failure, failureMechanics) is null) ||
            (s.Retry is not null && Mechanic(s.Retry, retryMechanics) is null)))
            return false;
        return NativeCraftingRecipeStages.Ready(stages.Select(s =>
            new NativeCraftingRecipeStage(s.Id, s.Dependencies)).ToArray(), []).Resolved;
    }

    public bool ValidateChecks(IReadOnlyList<NativeCraftingRecipeCheckDefinition> checks)
    {
        if (checks is null || checks.Count > 128) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        return checks.All(c => c is not null && Id(c.Id) && ids.Add(c.Id) &&
            descriptor.InputKeys.Contains(c.InputKey) && descriptor.ParticipantRoles.Contains(c.ParticipantRole) &&
            (c.ContributionKey is null || descriptor.ContributionKeys?.Contains(c.ContributionKey) == true) &&
            Mechanic(c.Mechanic, checkMechanics) is not null);
    }

    public bool ValidateProducts(IReadOnlyList<NativeCraftingRecipeProductDefinition> products)
    {
        if (products is null || products.Count > 128) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        return products.All(p => p is not null && Id(p.Id) && ids.Add(p.Id) &&
            ReferenceValid(p.Definition) && p.Quantity > 0 && Enum.IsDefined(p.Kind) &&
            (p.Kind == NativeCraftingProductKind.Recovery ? Id(p.RecoverySourceId) :
                p.RecoverySourceId is null || Id(p.RecoverySourceId)) &&
            ValidateProperties(p.Properties ?? []));
    }

    public NativeCraftingParameterResult? ResolveCheck(NativeCraftingRecipeCheckDefinition check) =>
        ValidateChecks([check]) ? Mechanic(check.Mechanic, checkMechanics) : null;
    public NativeCraftingParameterResult? ResolveFailure(NativeCraftingRecipeMechanic mechanic) =>
        Mechanic(mechanic, failureMechanics);
    public NativeCraftingParameterResult? ResolveRetry(NativeCraftingRecipeMechanic mechanic) =>
        Mechanic(mechanic, retryMechanics);

    /// <summary>Build a shared Foundation product from an authored definition
    /// and explicitly resolved property sources. The caller supplies the unique
    /// occurrence ID and any separately resolved Quirk occurrences; no default
    /// propagation or effect interpretation is introduced.</summary>
    public NativeCraftingProduct? BuildProduct(NativeCraftingRecipeProductDefinition definition,
        string occurrenceId,
        Func<NativeCraftingRecipePropertyDefinition, NativeCraftingParameterResult, NativeCraftingProperty?> resolveProperty,
        IReadOnlyList<NativeCraftingQuirkOccurrence>? quirks = null)
    {
        ArgumentNullException.ThrowIfNull(resolveProperty);
        if (!Id(occurrenceId) || !ValidateProducts([definition])) return null;
        var properties = new List<NativeCraftingProperty>();
        foreach (var authored in definition.Properties ?? [])
        {
            var parameters = Mechanic(authored.Derivation,
                authored.Dynamic ? dynamicCreatorPropertyMechanics : propertyMechanics);
            if (parameters is null) return null;
            var property = resolveProperty(authored, parameters);
            if (property is null || property.PropertyId != authored.Id ||
                property.Definition != authored.Definition || !Id(property.SourceOccurrenceId) ||
                (property.Value is { } value && (value.ValueKind == JsonValueKind.Undefined ||
                    value.GetRawText().Length > 65536)) ||
                (authored.Dynamic && NativeCraftingRecipeCreatorProperties.ReadBinding(property, authored) is null))
                return null;
            properties.Add(property with { Value = property.Value?.Clone() });
        }
        return new(occurrenceId, definition.Definition, definition.Quantity, definition.Kind,
            properties.ToArray(), quirks ?? [], definition.RecoverySourceId);
    }

    private bool ValidateProperties(IReadOnlyList<NativeCraftingRecipePropertyDefinition> properties)
    {
        if (properties.Count > 128) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        return properties.All(p => p is not null && Id(p.Id) && ids.Add(p.Id) &&
            ReferenceValid(p.Definition) && Mechanic(p.Derivation,
                p.Dynamic ? dynamicCreatorPropertyMechanics : propertyMechanics) is not null);
    }

    private static NativeCraftingParameterResult? Mechanic(NativeCraftingRecipeMechanic? mechanic,
        IReadOnlyDictionary<string, IReadOnlyList<NativeCraftingParameterRule>>? supported)
    {
        if (mechanic is null || !Id(mechanic.Key) || supported is null ||
            !supported.TryGetValue(mechanic.Key, out var schema)) return null;
        var result = NativeCraftingRecipeParameters.Resolve(mechanic.Parameters, null, schema);
        return result.Resolved ? result : null;
    }

    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 200;
    private static bool ReferenceValid(NativeCraftingReference? value) =>
        value is not null && Id(value.DefinitionId) && Id(value.SourceId) && Id(value.Revision);
}

/// <summary>Strict opt-in typed serialization for data-only parameters. The
/// compiled handler chooses the type and semantic validator. Unknown fields,
/// integer enum aliases, duplicate properties and malformed data fail closed.</summary>
public static class NativeCraftingRecipeDefinitionCodec
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 32,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public static JsonElement Encode<T>(T value) => JsonSerializer.SerializeToElement(value, Options);
    public static NativeCraftingParameterRule Typed<T>(string key, JsonValueKind kind, Func<T, bool> validate,
        bool required = false, bool allowOverride = false, JsonElement? defaultValue = null) where T : class =>
        new(key, kind, required, defaultValue, allowOverride,
            value => TryRead<T>(value, out var data) && validate(data!));

    // Use only after parameter policy resolution for semantic authorization.
    public static bool TryRead<T>(JsonElement value, out T? result) where T : class
    {
        result = null;
        if (value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ||
            value.GetRawText().Length > 65536 || !Unique(value, 0)) return false;
        try
        {
            result = value.Deserialize<T>(Options);
            return result is not null;
        }
        catch (JsonException) { return false; }
        catch (NotSupportedException) { return false; }
    }

    private static bool Unique(JsonElement value, int depth)
    {
        if (depth > 32) return false;
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            return value.EnumerateObject().All(p => names.Add(p.Name) && Unique(p.Value, depth + 1));
        }
        return value.ValueKind != JsonValueKind.Array ||
            value.EnumerateArray().All(item => Unique(item, depth + 1));
    }
}
