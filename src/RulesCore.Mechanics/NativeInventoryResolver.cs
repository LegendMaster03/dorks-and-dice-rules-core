using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

// Character-owned input only. Never accepts player-supplied item statistics,
// source authority, or effect grants. A null definition is a custom item.
public sealed record NativeInventoryOccurrenceInput(
    string OccurrenceId, string? DefinitionId, int Quantity,
    bool IsCarried, bool IsEquipped, bool IsAttuned,
    string? ContainerOccurrenceId = null, int? ArmorManufacturedSizeIndex = null);

public sealed record NativeInventoryItemProjection(
    string OccurrenceId, string? DefinitionId, string? EquipmentTypeId,
    string? EquipmentCategory, decimal? UnitWeightPounds, bool? RequiresAttunement,
    bool? EffectiveCarried, string Status, string? InventoryCategory = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeInventoryEquipmentCoverage? EquipmentCoverage = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeArmorHandlingReference? ArmorHandlingReference = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    decimal? ArmorReferenceWeightPounds = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? ArmorManufacturedSizeIndex = null);

/// <summary>Numerical equipment coverage, not an attack/defense modifier.
/// A known-source subset establishes only a lower bound, not an exact level
/// or a negative result. The proficiency flag remains a derived convenience.</summary>
public sealed record NativeInventoryEquipmentCoverage(string Scope, string Status, bool? Proficient,
    IReadOnlyList<NativeEquipmentQualificationProvenance> Provenance,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? TrainingLevel = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? EstablishedTrainingLevel = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? MasteryLevel => TrainingLevel is int level ? Math.Max(0, level - 1) : null;
}

public sealed record NativeInventoryProjection(
    string Status, IReadOnlyList<NativeInventoryItemProjection> Items,
    decimal? CarriedWeightPounds, IReadOnlyList<NativeIssue> Issues);

/// <summary>Snapshot-bound, read-only item facts and payload. This is not a
/// permission check, crafting persistence adapter, or equipment effect engine.</summary>
public static class NativeInventoryResolver
{
    // Only internal verified projection paths supply earned qualification sets.
    internal static NativeInventoryProjection? WithEquipmentCoverage(NativeCatalogSnapshot catalog,
        NativeInventoryProjection? inventory, NativeEquipmentQualificationProjection? qualifications,
        bool complete, string partialScope = "earned-class-features")
    {
        if (inventory is null || inventory.Status == "invalid" || qualifications is null ||
            (qualifications.Status != "resolved" && (complete || qualifications.Status != "partial")) ||
            qualifications.RulesetId != catalog.RulesetId ||
            qualifications.Fingerprint != catalog.Fingerprint)
            return inventory is null ? null : inventory with
            {
                // A later composition may invalidate an earlier projection.
                // Never leave its positive coverage attached to these items.
                Items = inventory.Items.Select(item => item with { EquipmentCoverage = null }).ToArray()
            };
        var resolver = new NativeEquipmentQualifications(catalog);
        return inventory with
        {
            Items = inventory.Items.Select(item =>
            {
                if (item.EquipmentTypeId is not string type || item.EquipmentCategory is not
                    ("weapon" or "armor" or "shield" or "tool")) return item;
                // Only the positive subset is usable from a partial source set.
                var coverage = resolver.Covers(qualifications with { Status = "resolved" }, type);
                // Duplicate specific-tool alternatives may replace an earned
                // source's target. Do not assert effective coverage until
                // the whole-character composer resolves those alternatives.
                var known = coverage.Status == "resolved" &&
                    (complete || coverage.Proficient == true && item.EquipmentCategory != "tool");
                return item with { EquipmentCoverage = new(
                    complete ? "composed" : partialScope,
                    known ? "resolved" : "unresolved", known ? coverage.Proficient : null,
                    known ? coverage.Provenance : [],
                    TrainingLevel: known && complete ? coverage.TrainingLevel : null,
                    EstablishedTrainingLevel: known && !complete ? coverage.TrainingLevel : null) };
            }).ToArray()
        };
    }

    /// <summary>Trusted in-process adapter for a complete independently
    /// composed equipment result. Not a public request or authority check.</summary>
    public static NativeInventoryProjection? WithVerifiedEquipmentCoverage(NativeCatalogSnapshot catalog,
        NativeInventoryProjection? inventory, NativeEquipmentQualificationProjection qualifications) =>
        WithEquipmentCoverage(catalog, inventory, qualifications, true);

    /// <summary>Refresh the ordinary armor preview's binary proficiency from
    /// the same complete equipment composition that the trusted character
    /// receiver uses for inventory coverage. No new authority is established
    /// by this adapter; physical and numeric effects are unchanged.</summary>
    public static NativeCharacterProjection WithVerifiedCharacterEquipmentCoverage(
        NativeCatalogSnapshot catalog, NativeCharacterProjection character,
        NativeEquipmentQualificationProjection qualifications)
    {
        var inventory = WithVerifiedEquipmentCoverage(catalog, character.Inventory, qualifications);
        if (character.ArmorPreview is not { Status: "resolved" or "training-unresolved" } armor)
            return character with { Inventory = inventory };
        var refreshed = NativeArmorPreview.WithKnownTraining(armor with
        {
            Status = "training-unresolved", Proficient = null,
            AttackRollAdjustment = null, AffectedSkillDisadvantage = null
        }, inventory);
        var issues = character.Issues.Where(issue => issue.Code != "armor-training-unresolved").ToList();
        if (refreshed.Status == "training-unresolved")
            issues.Add(new("armor-training-unresolved", "inventory", "Complete armor training could not be established."));
        // Do not promote a partial character to resolved on the basis of
        // equipment alone; other dependent values may still be unresolved.
        return character with
        {
            Inventory = inventory, ArmorPreview = refreshed,
            Issues = issues.OrderBy(issue => issue.Path, StringComparer.Ordinal)
                .ThenBy(issue => issue.Code, StringComparer.Ordinal).ToArray(),
            Status = character.Status == "resolved" && refreshed.Status == "training-unresolved"
                ? "partial" : character.Status
        };
    }

    public static NativeInventoryProjection Project(NativeCatalogSnapshot catalog,
        IReadOnlyList<NativeInventoryOccurrenceInput> occurrences)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(occurrences);
        var issues = new List<NativeIssue>();
        var results = new List<NativeInventoryItemProjection>();
        bool InvalidId(string? id) => string.IsNullOrWhiteSpace(id) || id.Length > 160;
        if (occurrences.Count > 4096 || occurrences.Any(x => x is null ||
            InvalidId(x.OccurrenceId) || x.Quantity < 1 ||
            (x.DefinitionId is not null && InvalidId(x.DefinitionId)) ||
            (x.ContainerOccurrenceId is not null && InvalidId(x.ContainerOccurrenceId))) ||
            occurrences.Select(x => x.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != occurrences.Count)
            return new("invalid", [], null, [new("invalid-inventory-input", "inventory",
                "Inventory occurrence identities and quantities must be valid, bounded and unique.")]);

        var byId = occurrences.ToDictionary(x => x.OccurrenceId, StringComparer.Ordinal);
        // Validate even stored graphs. Missing parents and cycles are invalid
        // rather than silently omitted or reassigned to the character.
        var validated = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in occurrences)
        {
            var chain = new HashSet<string>(StringComparer.Ordinal);
            string? cursor = item.OccurrenceId;
            while (cursor is not null && !validated.Contains(cursor))
            {
                if (!chain.Add(cursor) || !byId.TryGetValue(cursor, out var next))
                    return new("invalid", [], null, [new("invalid-container-graph", item.OccurrenceId,
                        "Inventory container references must exist and be acyclic.")]);
                cursor = next.ContainerOccurrenceId;
            }
            validated.UnionWith(chain);
        }

        // Containment is an existing custody relation. A stored root contributes
        // no payload; an ordinary carried container contributes its own mass
        // plus each actual descendant's mass once. Unknown/special container
        // definitions do not imply ordinary weight behavior.
        var carriage = new Dictionary<string, bool?>(StringComparer.Ordinal);
        bool OrdinaryContainer(NativeInventoryOccurrenceInput parent) =>
            parent.Quantity == 1 && parent.DefinitionId is { } id &&
            catalog.TryGetById(id, out var entity) && entity is { Category: "item" } &&
            entity.Definition.TryGetProperty("status", out var status) &&
            status.ValueKind == JsonValueKind.String && status.GetString() == "inventory-facts-only" &&
            entity.Definition.TryGetProperty("inventoryCategory", out var kind) &&
            kind.ValueKind == JsonValueKind.String && kind.GetString() == "gear";
        foreach (var item in occurrences)
        {
            var chain = new Stack<NativeInventoryOccurrenceInput>();
            var cursor = item;
            while (!carriage.ContainsKey(cursor.OccurrenceId))
            {
                chain.Push(cursor);
                if (cursor.ContainerOccurrenceId is not { } parentId) break;
                cursor = byId[parentId];
            }
            while (chain.TryPop(out var current))
            {
                bool? carried = current.IsCarried;
                if (current.ContainerOccurrenceId is { } parentId)
                {
                    var parentCarried = carriage[parentId];
                    carried = parentCarried == false ? false :
                        parentCarried == true && OrdinaryContainer(byId[parentId]) ? true : null;
                }
                if (current.IsEquipped && (carried != true || current.ContainerOccurrenceId is not null))
                    carried = null;
                carriage.Add(current.OccurrenceId, carried);
            }
        }

        decimal total = 0;
        var massComplete = true;
        foreach (var item in occurrences)
        {
            var issueStart = issues.Count;
            string? typeId = null, category = null, inventoryCategory = null;
            decimal? weight = null, armorReferenceWeight = null;
            bool? attunement = null;
            int? manufacturedSize = null;
            var entity = item.DefinitionId is not null &&
                catalog.TryGetById(item.DefinitionId, out var found) ? found : null;
            if (entity is { Category: "item" })
            {
                // Only explicit native facts are used; source-edition AC,
                // template tags and display names are not interpreted.
                var definition = entity.Definition;
                if (definition.TryGetProperty("inventoryCategory", out var inventoryKind) &&
                    inventoryKind.ValueKind == JsonValueKind.String &&
                    inventoryKind.GetString() is "weapon" or "armor" or "shield" or "tool" or
                        "ammunition" or "focus" or "gear" or "trade-good" or "food" or "tack" or
                        "harvest-component" or "essence")
                    inventoryCategory = inventoryKind.GetString();
                if (definition.TryGetProperty("equipmentTypeId", out var link) &&
                    link.ValueKind == JsonValueKind.String && link.GetString() is { } key &&
                    catalog.TryGetById(key, out var type) && type is { Category: "equipment-type" } &&
                    type.Definition.TryGetProperty("equipmentCategory", out var kind) &&
                    kind.ValueKind == JsonValueKind.String)
                {
                    typeId = key;
                    category = kind.GetString();
                }
                if (definition.TryGetProperty("weightUnit", out var unit) &&
                    unit.ValueKind == JsonValueKind.String && unit.GetString() == "lb" &&
                    definition.TryGetProperty("weight", out var mass) && mass.ValueKind == JsonValueKind.Number &&
                    mass.TryGetDecimal(out var number) && number is >= 0 and <= 1_000_000)
                    weight = number;
                if (inventoryCategory == "armor" &&
                    definition.TryGetProperty("status", out var armorStatus) &&
                    armorStatus.ValueKind == JsonValueKind.String &&
                    armorStatus.GetString() == "ordinary-armor-reference")
                {
                    armorReferenceWeight = weight;
                    manufacturedSize = NativeArmorPreview.ReadManufacturedSize(item, definition);
                    // Catalog mass describes Medium armor. Non-Medium mass
                    // remains unmodeled independently of defense statistics.
                    if (manufacturedSize is not 0)
                        weight = null;
                }
                if (definition.TryGetProperty("requiresAttunement", out var required) &&
                    required.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    attunement = required.GetBoolean();
            }
            else if (entity is { Category: "crafting-material" or "construct-material" })
            {
                inventoryCategory = "material";
                // Recipe-unit mass is not an authored inventory-unit mass.
                // Retain identity, but do not convert or infer its weight.
            }
            else issues.Add(new("item-definition-unresolved", item.OccurrenceId,
                "No concrete native item definition is available."));
            if (weight is null)
                issues.Add(new("item-weight-unresolved", item.OccurrenceId, armorReferenceWeight is not null
                    ? "Actual non-Medium armor mass is unresolved; catalog mass is a Medium reference only."
                    : "Unit mass is not authored in pounds."));
            if (item.IsEquipped && (typeId is null || item.Quantity != 1))
                issues.Add(new("equipment-state-unresolved", item.OccurrenceId,
                    "Equipped state requires a concrete equipment type and individual occurrence."));
            if (item.IsAttuned && (attunement != true || item.Quantity != 1))
                issues.Add(new("attunement-state-unresolved", item.OccurrenceId,
                    "Attunement requires a supported definition and individual occurrence."));

            bool? carried = carriage[item.OccurrenceId];
            if (item.ContainerOccurrenceId is not null && carried is null)
                issues.Add(new("container-load-unresolved", item.OccurrenceId,
                    "Container mass and carriage policies are not resolved."));
            if (item.IsEquipped && carried != true)
                issues.Add(new("carriage-conflict", item.OccurrenceId,
                    "Equipped but not available as carried equipment; effective carriage is unresolved."));
            if (carried is null || (carried == true && weight is null))
                massComplete = false;
            else if (carried == true)
                total += weight!.Value * item.Quantity;
            results.Add(new(item.OccurrenceId, item.DefinitionId, typeId, category,
                weight, attunement, carried, issues.Count == issueStart ? "resolved" : "partial",
                inventoryCategory ?? category, ArmorHandlingReference:
                    inventoryCategory == "armor" && item.DefinitionId is { } armorId
                        ? NativeArmorHandlingResolution.ReadReference(catalog, armorId) : null,
                ArmorReferenceWeightPounds: armorReferenceWeight, ArmorManufacturedSizeIndex: manufacturedSize));
        }

        return new(issues.Count == 0 ? "resolved" : "partial", results,
            massComplete ? total : null, issues);
    }
}
