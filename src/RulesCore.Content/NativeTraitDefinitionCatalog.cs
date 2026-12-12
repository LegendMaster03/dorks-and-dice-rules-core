using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace RulesCore.Content;

/// <summary>
/// One canonical trait category. Authored Origin family selects the existing
/// Origin payload contract; neither identity nor family grants an entitlement.
/// Origin traits remain excluded as direct-grant sources; an explicitly
/// supported source-neutral leaf can be a direct-grant target.
/// </summary>
public static class NativeTraitDefinitionCatalog
{
    public static bool IsTrait([NotNullWhen(true)] NativeRuleEntity? entity) =>
        entity?.Category == "trait";

    public static bool IsOriginTrait([NotNullWhen(true)] NativeRuleEntity? entity) =>
        IsTrait(entity) && OriginFamily(entity) is not null;

    // Preserve the current direct-grant owner admission boundary during the
    // representation cutover. The explicit Origin usage maps replace the
    // old exclusive canonical family field; they do not grant acquisition.
    // Broader cross-owner admission remains a central disposition decision.
    internal static bool SupportsDirectGrants(NativeRuleEntity? originRule,
        [NotNullWhen(true)] NativeRuleEntity? entity) =>
        IsTrait(entity) &&
        !TryReadBiologicalUsage(originRule, entity.Id, out _) &&
        !TryReadConstructUsage(originRule, entity.Id, out _);

    public static bool SupportsDirectGrants(NativeCatalogSnapshot catalog,
        [NotNullWhen(true)] NativeRuleEntity? entity)
    {
        catalog.TryGetById("rule.creature-origination", out var originRule);
        return SupportsDirectGrants(originRule, entity);
    }

    // Retain only the already implemented exact Low-Light Vision exception
    // while the disputed direct-grant receiving path awaits disposition.
    internal static bool SupportsDirectGrantTarget(NativeRuleEntity? originRule,
        [NotNullWhen(true)] NativeRuleEntity? entity) =>
        SupportsDirectGrants(originRule, entity) ||
        (entity?.Id == "trait.low-light-vision" &&
         TryReadBiologicalPayload(originRule, entity, out var payload) &&
         IsLowLightPayload(payload));

    public static bool SupportsDirectGrantTarget(NativeCatalogSnapshot catalog,
        [NotNullWhen(true)] NativeRuleEntity? entity)
    {
        catalog.TryGetById("rule.creature-origination", out var originRule);
        return SupportsDirectGrantTarget(originRule, entity);
    }

    // The canonical non-Origin reader drops the native entity envelope kind,
    // not mechanical fields or admission restrictions. Keep all other fields
    // visible to the existing strict whole-shape decoders.
    public static bool TryReadFlatMechanicalPayload([NotNullWhen(true)] NativeRuleEntity? entity,
        out JsonElement payload)
    {
        payload = default;
        if (!IsTrait(entity) || entity.Definition.ValueKind != JsonValueKind.Object ||
            !entity.Definition.TryGetProperty("id", out var id) ||
            id.ValueKind != JsonValueKind.String || id.GetString() != entity.Id ||
            entity.Definition.EnumerateObject().Any(p => p.Name is "trait" or
                "originFamily" or "originBindings" or "originComposition" or
                "requiresOperationalComponent"))
            return false;

        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var field in entity.Definition.EnumerateObject())
            if (field.Name != "kind" && !fields.TryAdd(field.Name, field.Value))
                return false;
        payload = JsonSerializer.SerializeToElement(fields);
        return true;
    }

    public static bool IsLowLightPayload(JsonElement payload, string expectedId = "low-light-vision") =>
        payload.ValueKind == JsonValueKind.Object &&
        payload.EnumerateObject().All(p => p.Name is "id" or "name" or "description" or "rule") &&
        payload.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() ==
            payload.EnumerateObject().Count() &&
        payload.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String &&
        id.GetString() == expectedId &&
        payload.TryGetProperty("rule", out var rule) && rule.ValueKind == JsonValueKind.String &&
        rule.GetString() == "rule.low-light-vision";

    public static bool TryReadOriginPayload([NotNullWhen(true)] NativeRuleEntity? entity,
        out JsonElement payload)
    {
        payload = default;
        return IsOriginTrait(entity) &&
            entity.Definition.TryGetProperty("trait", out payload) &&
            payload.ValueKind == JsonValueKind.Object;
    }

    // Family is an authored Origin domain, not acquisition or transmission
    // permission. Directory placement is provenance only.
    public static string? OriginFamily(NativeRuleEntity? entity) =>
        IsTrait(entity) &&
        entity.Definition.TryGetProperty("originFamily", out var family) &&
        family.ValueKind == JsonValueKind.String &&
        family.GetString() is "biological" or "construct"
            ? family.GetString() : null;

    internal static void ValidateOriginUsages(IReadOnlyList<NativeRuleEntity> entities)
    {
        var byId = entities.ToDictionary(entity => entity.Id, StringComparer.Ordinal);
        foreach (var entity in entities)
        {
            if (entity.Category == "origin-trait" ||
                IsTrait(entity) && entity.Definition.EnumerateObject().Any(p =>
                    p.Name is "trait" or "originFamily" or "originBindings" or
                        "originComposition" or "requiresOperationalComponent"))
                throw InvalidUsage(entity.Id, "Canonical traits must use flat, source-neutral authoring.");
        }

        if (!byId.TryGetValue("rule.creature-origination", out var rule)) return;
        if (!IsOriginRule(rule))
            throw InvalidUsage(rule.Id, "Expected the canonical Origination rule.");
        if (rule.Definition.TryGetProperty("biologicalTransmission", out var policy) &&
            policy.ValueKind == JsonValueKind.Object &&
            policy.TryGetProperty("genes", out var genes))
            ValidateMap(genes, false);

        if (rule.Definition.TryGetProperty("methodDefinitions", out var methods) &&
            methods.ValueKind == JsonValueKind.Array)
        {
            foreach (var method in methods.EnumerateArray())
                if (method.ValueKind == JsonValueKind.Object &&
                    method.TryGetProperty("id", out var id) &&
                    id.ValueKind == JsonValueKind.String && id.GetString() == "construct-assembly" &&
                    method.TryGetProperty("traitUsages", out var usages))
                    ValidateMap(usages, true);
        }

        void ValidateMap(JsonElement usages, bool construct)
        {
            if (usages.ValueKind != JsonValueKind.Object ||
                usages.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() !=
                    usages.EnumerateObject().Count())
                throw InvalidUsage(rule.Id, "Origin usage metadata must be a uniquely keyed object.");

            foreach (var entry in usages.EnumerateObject())
            {
                if (!byId.TryGetValue(entry.Name, out var trait) ||
                    !(construct
                        ? TryReadConstructPayload(rule, trait, false, out _)
                        : TryReadBiologicalPayload(rule, trait, out _)))
                    throw InvalidUsage(entry.Name, "Origin usage must reference a canonical trait and valid contextual metadata.");
            }
        }
    }

    private static NativeCatalogLoadException InvalidUsage(string id, string message) =>
        new("invalid_trait_origin_usage", id + ": " + message);

    // A usage entry describes the Origin owner's local characteristic, not a
    // separate definition or evidence that an individual acquired the trait.
    public static bool TryReadBiologicalUsage(NativeRuleEntity? rule, string traitId,
        out JsonElement usage)
    {
        usage = default;
        return IsOriginRule(rule) &&
            rule.Definition.TryGetProperty("biologicalTransmission", out var policy) &&
            policy.ValueKind == JsonValueKind.Object &&
            policy.TryGetProperty("genes", out var genes) &&
            TryReadUsage(genes, traitId, out usage);
    }

    public static bool TryReadBiologicalUsage(NativeCatalogSnapshot catalog, string traitId,
        out JsonElement usage)
    {
        catalog.TryGetById("rule.creature-origination", out var rule);
        return TryReadBiologicalUsage(rule, traitId, out usage);
    }

    public static bool TryReadConstructUsage(NativeRuleEntity? rule, string traitId,
        out JsonElement usage)
    {
        usage = default;
        if (!IsOriginRule(rule) ||
            !rule.Definition.TryGetProperty("methodDefinitions", out var methods) ||
            methods.ValueKind != JsonValueKind.Array)
            return false;
        var matches = methods.EnumerateArray().Where(method =>
            method.ValueKind == JsonValueKind.Object &&
            method.TryGetProperty("id", out var id) &&
            id.ValueKind == JsonValueKind.String && id.GetString() == "construct-assembly")
            .ToArray();
        return matches.Length == 1 &&
            matches[0].TryGetProperty("traitUsages", out var usages) &&
            TryReadUsage(usages, traitId, out usage);
    }

    public static bool TryReadConstructUsage(NativeCatalogSnapshot catalog, string traitId,
        out JsonElement usage)
    {
        catalog.TryGetById("rule.creature-origination", out var rule);
        return TryReadConstructUsage(rule, traitId, out usage);
    }

    public static bool TryReadBiologicalPayload(NativeRuleEntity? rule,
        [NotNullWhen(true)] NativeRuleEntity? trait, out JsonElement payload)
    {
        payload = default;
        return IsTrait(trait) && TryReadBiologicalUsage(rule, trait.Id, out var usage) &&
            TryReadContextualPayload(trait, usage, false, out payload);
    }

    public static bool TryReadBiologicalPayload(NativeCatalogSnapshot catalog,
        [NotNullWhen(true)] NativeRuleEntity? trait, out JsonElement payload)
    {
        catalog.TryGetById("rule.creature-origination", out var rule);
        return TryReadBiologicalPayload(rule, trait, out payload);
    }

    // Operational is derived by the Construct owner from the actual authored
    // source occurrence. This read does not verify an installation, authorize
    // a component, or establish that it is currently operating.
    public static bool TryReadConstructPayload(NativeRuleEntity? rule,
        [NotNullWhen(true)] NativeRuleEntity? trait, bool operational, out JsonElement payload)
    {
        payload = default;
        return IsTrait(trait) && TryReadConstructUsage(rule, trait.Id, out var usage) &&
            TryReadContextualPayload(trait, usage, operational, out payload);
    }

    public static bool TryReadConstructPayload(NativeCatalogSnapshot catalog,
        [NotNullWhen(true)] NativeRuleEntity? trait, bool operational, out JsonElement payload)
    {
        catalog.TryGetById("rule.creature-origination", out var rule);
        return TryReadConstructPayload(rule, trait, operational, out payload);
    }

    private static bool IsOriginRule([NotNullWhen(true)] NativeRuleEntity? entity) =>
        entity is { Id: "rule.creature-origination", Category: "rule" } &&
        entity.Definition.ValueKind == JsonValueKind.Object;

    private static bool TryReadUsage(JsonElement usages, string traitId, out JsonElement usage)
    {
        usage = default;
        if (usages.ValueKind != JsonValueKind.Object ||
            !usages.TryGetProperty(traitId, out var entry) ||
            entry.ValueKind != JsonValueKind.Object ||
            !entry.TryGetProperty("id", out var id) ||
            id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString()) ||
            entry.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() !=
                entry.EnumerateObject().Count())
            return false;
        foreach (var field in entry.EnumerateObject())
        {
            var valid = field.Name switch
            {
                "id" or "name" or "description" or "abilityChoiceWhen" =>
                    field.Value.ValueKind == JsonValueKind.String,
                "originBindings" or "originComposition" =>
                    field.Value.ValueKind == JsonValueKind.Object,
                _ => false
            };
            if (!valid) return false;
        }
        usage = entry;
        return true;
    }

    // Project the existing owner-facing characteristic shape from one flat
    // definition and explicit usage metadata. Never write it back into the
    // generic definition; all numerical and mechanical fields remain canonical.
    private static bool TryReadContextualPayload(NativeRuleEntity trait, JsonElement usage,
        bool operational, out JsonElement payload)
    {
        payload = default;
        var definition = trait.Definition;
        if (definition.ValueKind != JsonValueKind.Object ||
            !definition.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String ||
            definition.EnumerateObject().Any(p => p.Name is "trait" or "originFamily" or
                "originBindings" or "originComposition" or "requiresOperationalComponent"))
            return false;

        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["id"] = usage.GetProperty("id"),
            ["name"] = usage.TryGetProperty("name", out var localName) ? localName : name
        };
        if (usage.TryGetProperty("description", out var localDescription))
            fields.Add("description", localDescription);
        else if (definition.TryGetProperty("description", out var description))
        {
            if (description.ValueKind != JsonValueKind.String) return false;
            fields.Add("description", description);
        }
        foreach (var field in definition.EnumerateObject())
        {
            if (field.Name is "id" or "name" or "kind" or "description" or "rulesStatus")
                continue;
            if (!fields.TryAdd(field.Name, field.Value)) return false;
        }
        if (usage.TryGetProperty("abilityChoiceWhen", out var when))
        {
            if (!fields.TryGetValue("abilityChoice", out var choice) ||
                choice.ValueKind != JsonValueKind.Object || choice.TryGetProperty("when", out _))
                return false;
            var choiceFields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var field in choice.EnumerateObject())
                if (!choiceFields.TryAdd(field.Name, field.Value)) return false;
            choiceFields.Add("when", when);
            fields["abilityChoice"] = JsonSerializer.SerializeToElement(choiceFields);
        }
        if (usage.TryGetProperty("originBindings", out var bindings))
            fields.Add("originBindings", bindings);
        if (operational)
            fields.Add("requiresOperationalComponent", JsonSerializer.SerializeToElement(true));

        payload = JsonSerializer.SerializeToElement(fields);
        return true;
    }
}
