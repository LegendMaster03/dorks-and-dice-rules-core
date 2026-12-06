using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>
/// One character-earned source occurrence, including its standard or later-Class
/// grant mode. SourceId and OccurrenceId are assertions from the caller, not
/// evidence of ownership, Class entry, selected options, or prerequisites.
/// </summary>
public sealed record NativeEquipmentQualificationSource(
    string SourceId, string OccurrenceId, string GrantMode = "standard", int? ClassLevel = null);

/// <summary>
/// A snapshot-pinned request over caller-authorized source occurrences.
/// Choice keys are occurrence/choice IDs, not arbitrary equipment grants.
/// </summary>
public sealed record NativeEquipmentQualificationRequest(
    string RulesetId, string Fingerprint,
    IReadOnlyList<NativeEquipmentQualificationSource> Sources,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? SelectedChoices = null);

/// <summary>
/// One earned training grant occurrence. Minimum levels establish a floor;
/// advancement adds levels. Only one of the two amounts may be positive.
/// </summary>
public sealed record NativeEquipmentQualificationProvenance(
    string SourceId, string SourceOccurrenceId, string GrantId,
    int MinimumLevel = 1, int Advancement = 0)
{
    internal bool IsOrdinaryProficiency => MinimumLevel == 1 && Advancement == 0;
}

/// <summary>One canonical equipment type or group and its originating grants.</summary>
public sealed record NativeEquipmentQualification(
    string QualificationId, string EquipmentCategory,
    IReadOnlyList<NativeEquipmentQualificationProvenance> Provenance);

/// <summary>
/// A counted choice whose candidates come exclusively from the active native catalog.
/// </summary>
public sealed record NativeEquipmentQualificationChoice(
    string ChoiceKey, int Count, IReadOnlyList<string> EligibleQualificationIds,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? SourceId = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? SourceOccurrenceId = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Status = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? SelectedQualificationIds = null);

/// <summary>
/// A complete grant result only when Status is resolved. Unavailable and
/// needs-choices deliberately contain no usable partial qualification set.
/// </summary>
public sealed record NativeEquipmentQualificationProjection(
    int ContractVersion, string RulesetId, string Fingerprint, string Status,
    IReadOnlyList<NativeEquipmentQualification> Qualifications,
    IReadOnlyList<NativeEquipmentQualificationChoice> RequiredChoices,
    IReadOnlyList<NativeIssue> Issues);

/// <summary>One effective training level; proficiency and mastery are derived.</summary>
public sealed record NativeEquipmentCoverage(
    string Status, int? TrainingLevel,
    IReadOnlyList<NativeEquipmentQualificationProvenance> Provenance,
    IReadOnlyList<NativeIssue> Issues)
{
    public bool? Proficient => TrainingLevel is int level ? level >= 1 : null;
    public int? MasteryLevel => TrainingLevel is int level ? Math.Max(0, level - 1) : null;
}

/// <summary>
/// Resolves authored native qualification grants and scoped equipment coverage.
/// It neither awards equipment nor converts Skills/Competencies into equipment training.
/// </summary>
public sealed partial class NativeEquipmentQualifications
{
    // One immutable native snapshot serves all equipment training.
    private readonly NativeCatalogSnapshot catalog;

    public NativeEquipmentQualifications(NativeCatalogSnapshot catalog) =>
        this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    private static readonly HashSet<string> Categories =
        new(["weapon", "armor", "shield", "tool"], StringComparer.Ordinal);

    /// <summary>
    /// Combines only explicitly authored grants. Validates definition shape and
    /// choices, but never attempts to prove that the character earned a source.
    /// </summary>
    public NativeEquipmentQualificationProjection Resolve(NativeEquipmentQualificationRequest request) =>
        ResolveCore(request, null);

    // Read-only established subset. Missing choices do not erase unrelated
    // fixed grants, but an invalid selection never contributes qualifications.
    // The public complete resolver retains its all-or-nothing contract.
    internal NativeEquipmentQualificationProjection ResolveEstablished(NativeEquipmentQualificationRequest request) =>
        ResolveCore(request, null, allowMissingChoices: true);

    // Only the native Life Experiences evaluator calls this internal path, after
    // validating the outer source-local choices. No public request accepts branch
    // paths or raw equipment grant blocks as proof of an earned qualification.
    internal NativeEquipmentQualificationProjection ResolveLifeExperiences(
        NativeEquipmentQualificationRequest request,
        IReadOnlyDictionary<string, IReadOnlyList<NativeLifeExperienceEquipmentBranch>> selectedBranches) =>
        ResolveCore(request, selectedBranches);

    private NativeEquipmentQualificationProjection ResolveCore(
        NativeEquipmentQualificationRequest request,
        IReadOnlyDictionary<string, IReadOnlyList<NativeLifeExperienceEquipmentBranch>>? selectedBranches,
        bool allowMissingChoices = false)
    {
        ArgumentNullException.ThrowIfNull(request);
        var issues = new List<NativeIssue>();
        var required = new List<NativeEquipmentQualificationChoice>();
        var awarded = new SortedDictionary<string, List<NativeEquipmentQualificationProvenance>>(
            StringComparer.Ordinal);
        var seenSources = new HashSet<string>(StringComparer.Ordinal);
        var seenChoices = new HashSet<string>(StringComparer.Ordinal);
        var needsChoices = false;

        // These are defensive per-request work budgets, not gameplay caps.
        // Repeating a source occurrence must not amplify authored options
        // into unbounded catalog scans or provenance allocations.
        const int maxChoiceOccurrences = 200;
        const int maxFixedGrantOccurrences = 1000;
        var choiceOccurrences = 0;
        var fixedGrantOccurrences = 0;

        NativeEquipmentQualificationProjection Finish(string status)
        {
            // The public resolver remains all-or-nothing. In the ordinary
            // established subset, invalid/stale selections are not grants,
            // but must not erase unrelated valid fixed or selected grants.
            // Structural source/definition errors still withhold the set.
            bool selectionOnly = allowMissingChoices && status == "unavailable" &&
                issues.All(i => i.Code is "invalid-equipment-selection" or "unexpected-equipment-selection");
            bool partial = allowMissingChoices && (status == "needs-choices" || selectionOnly);
            NativeEquipmentQualification[] output = status == "resolved" || partial
                ? awarded.Select(pair => new NativeEquipmentQualification(pair.Key,
                    CategoryOf(pair.Key)!,
                    (IReadOnlyList<NativeEquipmentQualificationProvenance>)pair.Value.ToArray()))
                    .ToArray()
                : [];
            return new(1, catalog.RulesetId, catalog.Fingerprint,
                partial ? "partial" : status, output,
                required.Select(choice => allowMissingChoices && !partial && status != "resolved" &&
                    choice.Status == "resolved" ? choice with { Status = "source-unavailable", SelectedQualificationIds = null } : choice)
                    .ToArray(), issues.ToArray());
        }

        if (request.RulesetId != catalog.RulesetId ||
            request.Fingerprint != catalog.Fingerprint)
        {
            issues.Add(new("ruleset-version-mismatch", "ruleset",
                "The requested ruleset version is not the active native snapshot."));
            return Finish("invalid");
        }
        if (request.Sources is null || request.Sources.Count > 100 ||
            request.SelectedChoices?.Count > maxChoiceOccurrences ||
            request.SelectedChoices?.Any(pair => pair.Key.Length > 321 ||
                pair.Value is null || pair.Value.Count > 32 ||
                pair.Value.Any(value => !ValidId(value))) == true)
        {
            issues.Add(new("invalid-equipment-qualification-input", "sources",
                "Sources and selections must fit the transport limits."));
            return Finish("invalid");
        }

        foreach (var source in request.Sources)
        {
            if (source is null || !ValidId(source.SourceId) ||
                !ValidChoiceKeyComponent(source.OccurrenceId) ||
                source.GrantMode is not ("standard" or "multiclass") || source.ClassLevel is < 1 ||
                !seenSources.Add(source.OccurrenceId))
            {
                issues.Add(new("invalid-equipment-source", "sources",
                    "Every source occurrence needs a unique bounded identity without the choice-key separator."));
                continue;
            }
            if (!catalog.TryGetById(source.SourceId, out var entity) || entity is null)
            {
                issues.Add(new("unknown-equipment-source", source.SourceId,
                    "The source must be an authored native rule."));
                continue;
            }

            var definition = entity.Definition;
            if (source.GrantMode == "multiclass" && entity.Category != "class")
            {
                issues.Add(new("invalid-equipment-source-mode", source.SourceId,
                    "Multiclass equipment grants apply only to Class sources."));
                continue;
            }

            if (entity.Category == "classFeature" &&
                (Number(definition, "classLevel") is not int unlocked ||
                 source.ClassLevel is not int level || level < unlocked))
            {
                issues.Add(new("unearned-equipment-training-feature", source.SourceId,
                    "The verified parent-Class level must meet the feature level."));
                continue;
            }

            // Both native source shapes are supported, but having
            // both on one source is ambiguous. Never silently prefer either one.
            var hasRoot = definition.TryGetProperty("equipmentTrainingGrants",
                out var rootGrants);
            JsonElement nestedGrants = default;
            var hasNested = TryObject(definition, "definition", out var nested) &&
                nested.TryGetProperty("equipmentTrainingGrants", out nestedGrants);
            if (hasRoot && hasNested)
            {
                issues.Add(new("ambiguous-equipment-grants", source.SourceId,
                    "A source cannot define equipment grants at both the root and inside definition."));
                continue;
            }
            JsonElement grants;
            if (selectedBranches is not null)
            {
                if (entity.Category is not ("upbringing" or "background") ||
                    source.GrantMode != "standard" || hasNested ||
                    !selectedBranches.TryGetValue(source.OccurrenceId, out var branches) ||
                    !TryLifeExperienceGrantBlock(definition, branches, out grants))
                {
                    issues.Add(new("invalid-origin-equipment-source", source.SourceId,
                        "The selected native Life Experiences equipment path is unavailable."));
                    continue;
                }
            }
            else
            {
                if (!hasRoot && !hasNested)
                {
                    issues.Add(new("equipment-grants-not-reconciled", source.SourceId,
                        "The source has no executable equipment training grants."));
                    continue;
                }
                grants = hasRoot ? rootGrants : nestedGrants;
            }
            if (grants.ValueKind != JsonValueKind.Object)
            {
                issues.Add(new("invalid-equipment-grants", source.SourceId,
                    "An equipment grant block must be an object."));
                continue;
            }

            // Reject unknown keys at the grant-block level as well as on each
            // entry. In particular, future conditional grants must never
            // silently degrade into an unconditional or empty grant set.
            if (grants.EnumerateObject().Any(field => field.Name is not
                ("fixed" or "choices" or "multiclassFixed" or "multiclassChoices")))
            {
                issues.Add(new("unsupported-equipment-grants", source.SourceId,
                    "The equipment grant block contains an unsupported property."));
                continue;
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            var fixedField = source.GrantMode == "multiclass" ? "multiclassFixed" : "fixed";
            var choiceField = source.GrantMode == "multiclass" ? "multiclassChoices" : "choices";
            if (!grants.TryGetProperty(fixedField, out _) &&
                !grants.TryGetProperty(choiceField, out _))
            {
                issues.Add(new(source.GrantMode == "multiclass"
                        ? "equipment-multiclass-grants-not-reconciled"
                        : "equipment-grants-not-reconciled",
                    source.SourceId,
                    "No explicit equipment grant policy exists for the requested source mode."));
                continue;
            }
            if (grants.TryGetProperty(fixedField, out var fixedGrants))
            {
                if (fixedGrants.ValueKind != JsonValueKind.Array ||
                    fixedGrants.GetArrayLength() > 100 ||
                    fixedGrantOccurrences > maxFixedGrantOccurrences - fixedGrants.GetArrayLength())
                {
                    issues.Add(new("invalid-equipment-grants", source.SourceId,
                        "Fixed grants exceed per-source or per-request work limits."));
                }
                else
                {
                    fixedGrantOccurrences += fixedGrants.GetArrayLength();
                    foreach (var grant in fixedGrants.EnumerateArray())
                    {
                        // Unrecognized fields could hide conditions. Fail closed
                        // instead of accidentally granting a conditional benefit.
                        if (grant.ValueKind != JsonValueKind.Object ||
                            grant.EnumerateObject().Any(field =>
                                field.Name is not ("id" or "targetId" or "minimumLevel" or "advancement")))
                        {
                            issues.Add(new("unsupported-equipment-grant", source.SourceId,
                                "Only unconditional fixed qualification targets are supported."));
                            continue;
                        }
                        var id = Text(grant, "id");
                        var target = Text(grant, "targetId");
                        if (!ValidId(id) || !ValidId(target) || !ids.Add(id!))
                        {
                            issues.Add(new("invalid-equipment-grant", source.SourceId,
                                "Grant identity and target must be unique and explicit."));
                            continue;
                        }
                        if (CategoryOf(target!) is null)
                        {
                            issues.Add(new("unknown-equipment-qualification", target!,
                                "Grant target must be a native equipment type or group."));
                            continue;
                        }
                        if (!TryTrainingAmounts(grant, out var minimum, out var advancement))
                        {
                            issues.Add(new("invalid-equipment-training-amount", id!,
                                "Declare one positive minimum level or advancement; omission means minimum level one."));
                            continue;
                        }
                        Add(target!, new(source.SourceId, source.OccurrenceId, id!, minimum, advancement));
                    }
                }
            }
            if (!grants.TryGetProperty(choiceField, out var choices))
                continue;
            if (choices.ValueKind != JsonValueKind.Array ||
                choices.GetArrayLength() > 100 ||
                choiceOccurrences > maxChoiceOccurrences - choices.GetArrayLength())
            {
                issues.Add(new("invalid-equipment-choices", source.SourceId,
                    "Choices exceed per-source or per-request work limits."));
                continue;
            }
            choiceOccurrences += choices.GetArrayLength();
            foreach (var choice in choices.EnumerateArray())
            {
                if (choice.ValueKind != JsonValueKind.Object ||
                    choice.EnumerateObject().Any(field => field.Name is not
                        ("id" or "count" or "countByClassLevel" or "fromCategory" or "selectionKind" or "fromGroupIds" or "fromTypeIds" or "minimumLevel" or "advancement")))
                {
                    issues.Add(new("unsupported-equipment-choice", source.SourceId,
                        "Conditional and unrecognized equipment choices are not executable."));
                    continue;
                }
                var id = Text(choice, "id");
                var hasCount = choice.TryGetProperty("count", out _);
                var hasProgression = choice.TryGetProperty("countByClassLevel", out var progression);
                var count = hasCount ? Number(choice, "count") :
                    hasProgression && entity.Category == "classFeature"
                        ? CountForClassLevel(progression, source.ClassLevel) : null;
                var category = Text(choice, "fromCategory");
                var selectionKind = Text(choice, "selectionKind") ?? "equipment-type";
                if (!ValidChoiceKeyComponent(id) || !ids.Add(id!) ||
                    hasCount == hasProgression || count is null or < 1 or > 32 || !Categories.Contains(category ?? "") ||
                    selectionKind is not ("equipment-type" or "equipment-group"))
                {
                    issues.Add(new("invalid-equipment-choice", source.SourceId,
                        "Choice needs an unambiguous ID, count, category, and supported selection kind."));
                    continue;
                }
                // For type choices, fromGroupIds filters eligible descendants.
                // For group choices, it is an explicit whitelist of grantable
                // groups. Requiring that whitelist prevents an ordinary
                // "choose a weapon family" option from granting All Weapons.
                var groups = new List<string>();
                if (selectionKind == "equipment-group" &&
                    !choice.TryGetProperty("fromGroupIds", out _))
                {
                    issues.Add(new("invalid-equipment-choice", id!,
                        "Selectable equipment groups require an explicit eligible-group list."));
                    continue;
                }
                if (choice.TryGetProperty("fromGroupIds", out var restrictions))
                {
                    if (restrictions.ValueKind != JsonValueKind.Array ||
                        restrictions.GetArrayLength() is < 1 or > 32)
                    {
                        issues.Add(new("invalid-equipment-choice", id!,
                            "Group filters must enumerate one to 32 eligible groups."));
                        continue;
                    }
                    foreach (var group in restrictions.EnumerateArray())
                    {
                        var target = group.ValueKind == JsonValueKind.String
                            ? group.GetString() : null;
                        if (!ValidId(target) || CategoryOf(target!) != category ||
                            !catalog.TryGetById(target!, out var scope) ||
                            scope?.Category != "equipment-group")
                            issues.Add(new("unknown-equipment-group", id!,
                                "Choice filter must reference a group of the selected category."));
                        else groups.Add(target!);
                    }
                }
                // An explicit type list narrows an otherwise eligible category
                // or group selection. It never widens the approved category.
                HashSet<string>? eligibleTypeIds = null;
                if (choice.TryGetProperty("fromTypeIds", out var typeRestrictions))
                {
                    if (selectionKind != "equipment-type" ||
                        typeRestrictions.ValueKind != JsonValueKind.Array ||
                        typeRestrictions.GetArrayLength() is < 1 or > 100)
                    {
                        issues.Add(new("invalid-equipment-choice", id!,
                            "Explicit type choices require a bounded, nonempty type list."));
                        continue;
                    }
                    eligibleTypeIds = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var typeReference in typeRestrictions.EnumerateArray())
                    {
                        var targetId = typeReference.ValueKind == JsonValueKind.String
                            ? typeReference.GetString() : null;
                        if (!ValidId(targetId) ||
                            !eligibleTypeIds.Add(targetId!) ||
                            CategoryOf(targetId!) != category ||
                            !catalog.TryGetById(targetId!, out var typeRule) ||
                            typeRule?.Category != "equipment-type")
                        {
                            issues.Add(new("unknown-equipment-type-choice", id!,
                                "Every explicit candidate must be a distinct native type in the selected category."));
                        }
                    }
                }
                if (!TryTrainingAmounts(choice, out var minimum, out var advancement))
                {
                    issues.Add(new("invalid-equipment-training-amount", id!,
                        "A selected target must receive one positive minimum level or advancement."));
                    continue;
                }
                // A contextual scope can be selected as a group, but choosing
                // a permanent type through that scope needs a separate authored
                // selection policy. Do not turn current handling into ownership.
                if (selectionKind == "equipment-type" && groups.Contains(ConditionalMartialGroup))
                {
                    issues.Add(new("conditional-equipment-type-choice-unsupported", id!,
                        "Select a conditional group grant or explicitly author a permanent type choice."));
                    continue;
                }
                var choiceKey = source.OccurrenceId + "/" + id;
                seenChoices.Add(choiceKey);
                var eligible = new SortedSet<string>(StringComparer.Ordinal);
                // Type restrictions narrow authored descendants. Group choices
                // permit only explicitly enumerated group IDs; they do not
                // traverse to broader parents (All Weapons, Martial, etc.).
                foreach (var candidate in EquipmentOfKind(selectionKind))
                {
                    if (CategoryOf(candidate.Id) != category ||
                        (eligibleTypeIds is not null && !eligibleTypeIds.Contains(candidate.Id))) continue;
                    if (selectionKind == "equipment-group")
                    {
                        if (groups.Contains(candidate.Id)) eligible.Add(candidate.Id);
                        continue;
                    }
                    if (groups.Count == 0)
                    {
                        eligible.Add(candidate.Id);
                        continue;
                    }
                    foreach (var groupId in groups)
                    {
                        var coverage = GroupCovers(groupId, candidate.Id);
                        if (coverage is null)
                            issues.Add(new("unresolved-equipment-group", groupId,
                                "The equipment group has invalid or cyclic membership."));
                        if (coverage == true) { eligible.Add(candidate.Id); break; }
                    }
                }
                if (eligible.Count < count)
                    issues.Add(new("equipment-choice-options-unavailable", choiceKey,
                        "The native equipment catalog has too few verified eligible options."));
                var choiceDescriptor = new NativeEquipmentQualificationChoice(choiceKey, count.Value, eligible.ToArray(),
                    allowMissingChoices ? source.SourceId : null, allowMissingChoices ? source.OccurrenceId : null,
                    allowMissingChoices ? "incomplete" : null);
                required.Add(choiceDescriptor);
                if (request.SelectedChoices?.TryGetValue(choiceKey, out var selected) != true)
                {
                    needsChoices = true;
                    continue;
                }
                if (allowMissingChoices && selected is not null && selected.Count < count.Value &&
                    selected.Distinct(StringComparer.Ordinal).Count() == selected.Count &&
                    selected.All(eligible.Contains))
                {
                    // A partially configured counted choice grants nothing
                    // from that choice until all its selections are valid.
                    needsChoices = true;
                    continue;
                }
                if (selected is null || selected.Count != count.Value ||
                    selected.Distinct(StringComparer.Ordinal).Count() != count.Value ||
                    selected.Any(value => !eligible.Contains(value)))
                {
                    issues.Add(new("invalid-equipment-selection", choiceKey,
                        "Selections must be distinct eligible qualifications of the required count."));
                    if (allowMissingChoices) required[^1] = choiceDescriptor with { Status = "invalid" };
                    continue;
                }
                if (allowMissingChoices) required[^1] = choiceDescriptor with
                {
                    Status = "resolved", SelectedQualificationIds = selected.ToArray()
                };
                foreach (var selectedId in selected)
                    Add(selectedId, new(source.SourceId, source.OccurrenceId, id!, minimum, advancement));
            }
        }

        foreach (var supplied in request.SelectedChoices?.Keys ?? [])
            if (!seenChoices.Contains(supplied))
                issues.Add(new("unexpected-equipment-selection", supplied,
                    "Selection does not correspond to an active authored choice."));

        return Finish(issues.Count != 0 ? "unavailable" :
            needsChoices ? "needs-choices" : "resolved");

        void Add(string targetId, NativeEquipmentQualificationProvenance provenance)
        {
            if (!awarded.TryGetValue(targetId, out var list))
                awarded[targetId] = list = [];
            list.Add(provenance);
        }
    }

    /// <summary>
    /// Checks a canonical base equipment type or a reconciled native item
    /// definition explicitly linked by equipmentTypeId. Different mundane
    /// and magical item definitions can share that base type and qualification.
    /// This does not identify inventory instances, compose magic variants,
    /// or evaluate exceptional item-specific proficiency alternatives.
    /// Unknown or unsupported links never silently count as nonproficient.
    /// </summary>
    public NativeEquipmentCoverage Covers(
        NativeEquipmentQualificationProjection projection, string equipmentId) =>
        CoversCore(projection, equipmentId, new Dictionary<string, bool>(StringComparer.Ordinal), []);

    private const string ConditionalMartialGroup = "equipment.group.weapon.martial-finesse-or-light";

    // Context is resolved internally. A conditional qualification is an
    // earned scope, not permanent static membership or a new training track.
    private NativeEquipmentCoverage CoversCore(
        NativeEquipmentQualificationProjection projection, string equipmentId,
        IReadOnlyDictionary<string, bool> facts, IReadOnlyList<NativeTraitGrantSource> extraSources)
    {
        ArgumentNullException.ThrowIfNull(projection);
        if (projection.Status != "resolved" ||
            projection.RulesetId != catalog.RulesetId ||
            projection.Fingerprint != catalog.Fingerprint)
            return new("unavailable", null, [], [
                new("equipment-projection-unavailable", "qualifications",
                    "Resolve a complete qualification projection for the active catalog first.")
            ]);
        if (!ValidId(equipmentId) ||
            !catalog.TryGetById(equipmentId, out var equipment) || equipment is null)
            return new("unresolved", null, [], [
                new("unknown-equipment-type", equipmentId ?? "equipment",
                    "No native equipment type or linked item was found.")
            ]);
        var typeId = equipment.Category == "item"
            ? Text(equipment.Definition, "equipmentTypeId") : equipmentId;
        if (typeId is null || !catalog.TryGetById(typeId, out var type) ||
            type?.Category != "equipment-type" || CategoryOf(typeId) is null)
            return new("unresolved", null, [], [
                new("unknown-equipment-type", equipmentId,
                    "A physical item must explicitly link to a canonical equipment type.")
            ]);

        var matches = new List<NativeEquipmentQualificationProvenance>();
        var uncertain = new List<NativeEquipmentQualificationProvenance>();
        foreach (var grant in projection.Qualifications)
        {
            if (CategoryOf(grant.QualificationId) != CategoryOf(typeId)) continue;
            if (grant.QualificationId == ConditionalMartialGroup)
            {
                var martial = GroupCovers("equipment.group.weapon.martial", typeId);
                if (martial is null) return UnresolvedGroup(grant.QualificationId);
                if (martial == false) continue;
                // Training-independent property availability avoids circular
                // proficiency: a mastery unlock cannot establish its own gate.
                var light = facts.TryGetValue("equipment.handling.light", out var isLight)
                    ? (bool?)isLight : null;
                var ordinary = ResolveEquipmentTraits(equipmentId, 0, facts, extraSources);
                if (ordinary.Status != "resolved") return UnresolvedGroup(grant.QualificationId);
                var finesse = ordinary.Traits.SingleOrDefault(t => t.TraitId == "trait.equipment.finesse");
                if (light == true || finesse?.Status == "available")
                    matches.AddRange(grant.Provenance);
                else if (light is null || finesse?.Status == "unresolved")
                    uncertain.AddRange(grant.Provenance);
                continue;
            }
            bool? covers = grant.QualificationId == typeId ? true :
                catalog.TryGetById(grant.QualificationId, out var group) &&
                group?.Category == "equipment-group"
                    ? GroupCovers(grant.QualificationId, typeId) : false;
            if (covers is null) return UnresolvedGroup(grant.QualificationId);
            if (covers == true) matches.AddRange(grant.Provenance);
        }
        // A duplicate already verified through an unconditional path does
        // not require another decision; other uncertain provenance fails closed.
        if (uncertain.Any(p => !matches.Contains(p)))
            return new("unresolved", null, [], [new("conditional-equipment-training-context-required",
                ConditionalMartialGroup, "Current relative Light handling or intrinsic Finesse is needed.")]);
        return ReduceTraining(matches);

        static NativeEquipmentCoverage UnresolvedGroup(string id) =>
            new("unresolved", null, [], [new("unresolved-equipment-group", id,
                "The group membership or intrinsic property projection is incomplete.")]);
    }

    private static bool TryTrainingAmounts(JsonElement grant, out int minimum, out int advancement)
    {
        minimum = 0;
        advancement = 0;
        var hasMinimum = grant.TryGetProperty("minimumLevel", out var rawMinimum);
        var hasAdvancement = grant.TryGetProperty("advancement", out var rawAdvancement);
        if (!hasMinimum && !hasAdvancement)
        {
            minimum = 1;
            return true;
        }
        if (hasMinimum == hasAdvancement) return false;
        return hasMinimum
            ? rawMinimum.ValueKind == JsonValueKind.Number && rawMinimum.TryGetInt32(out minimum) && minimum > 0
            : rawAdvancement.ValueKind == JsonValueKind.Number && rawAdvancement.TryGetInt32(out advancement) && advancement > 0;
    }

    /// <summary>Common reducer for a single equipment type. Distinct source
    /// occurrences accumulate; multiple matching targets or ancestry paths
    /// for the same grant do not multiply its effect. No gameplay level cap.</summary>
    private static NativeEquipmentCoverage ReduceTraining(
        IEnumerable<NativeEquipmentQualificationProvenance> contributions)
    {
        var grants = contributions.GroupBy(p => (p.SourceId, p.SourceOccurrenceId, p.GrantId))
            .Select(g => g.Distinct().ToArray()).ToArray();
        if (grants.Any(g => g.Length != 1 || g[0].MinimumLevel < 0 || g[0].Advancement < 0 ||
            (g[0].MinimumLevel > 0) == (g[0].Advancement > 0)))
            return new("unresolved", null, [], [new("invalid-equipment-training-contribution",
                "training", "One earned grant cannot specify conflicting or invalid training amounts.")]);
        var unique = grants.Select(g => g[0]).OrderBy(g => g.SourceId, StringComparer.Ordinal)
            .ThenBy(g => g.SourceOccurrenceId, StringComparer.Ordinal)
            .ThenBy(g => g.GrantId, StringComparer.Ordinal).ToArray();
        var minimum = unique.Select(g => g.MinimumLevel).DefaultIfEmpty(0).Max();
        long level = minimum + unique.Sum(g => (long)g.Advancement);
        if (level > int.MaxValue)
            return new("unresolved", null, [], [new("equipment-training-overflow", "training",
                "The effective training level exceeds the supported numeric representation.")]);
        return new("resolved", (int)level, unique, []);
    }

    // Re-resolve the exact selected source/benefit/option path from the same
    // catalog. The existing fixed/choice evaluator then checks all targets,
    // counts, and group membership. Unselected sibling options are never read.
    private static bool TryLifeExperienceGrantBlock(JsonElement definition,
        IReadOnlyList<NativeLifeExperienceEquipmentBranch> branches, out JsonElement result)
    {
        result = default;
        var blocks = new List<JsonElement>();
        if (definition.TryGetProperty("equipmentTrainingGrants", out var root))
            blocks.Add(root);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var branch in branches)
        {
            if (!seen.Add(branch.BenefitId) ||
                !TryArray(definition, "benefits", out var benefits)) return false;
            var matches = benefits.EnumerateArray().Where(x =>
                Text(x, "id") == branch.BenefitId &&
                Text(x, "grantType") == "benefit-choice").ToArray();
            if (matches.Length != 1 || !TryArray(matches[0], "options", out var options))
                return false;
            var selected = options.EnumerateArray().Where(x =>
                Text(x, "id") == branch.OptionId).ToArray();
            if (selected.Length != 1 ||
                !TryObject(selected[0], "equipmentTrainingGrants", out var block))
                return false;
            blocks.Add(block);
        }
        var combined = new Dictionary<string, List<JsonElement>>(StringComparer.Ordinal);
        foreach (var block in blocks)
        {
            if (block.ValueKind != JsonValueKind.Object ||
                block.EnumerateObject().Any(field => field.Name is not ("fixed" or "choices") ||
                    field.Value.ValueKind != JsonValueKind.Array)) return false;
            foreach (var field in block.EnumerateObject())
            {
                if (!combined.TryGetValue(field.Name, out var list))
                    combined[field.Name] = list = [];
                list.AddRange(field.Value.EnumerateArray());
            }
        }
        if (combined.Count == 0) return false;
        result = JsonSerializer.SerializeToElement(combined);
        return true;
    }

    private IEnumerable<NativeRuleEntity> EquipmentOfKind(string kind)
    {
        // NativeCatalogSnapshot already owns the immutable catalog; page its
        // indexed category instead of rebuilding a separate mutable registry.
        for (var offset = 0; ; offset += 100)
        {
            var page = catalog.Search(category: kind, offset: offset, limit: 100);
            foreach (var entry in page.Items) yield return entry;
            if (offset + page.Items.Length >= page.Total) yield break;
        }
    }

    /// <summary>
    /// Follow type membership toward broader parent groups. A parent confers
    /// coverage to descendants; a sibling group never does. Null indicates
    /// broken membership rather than an ordinary nonmatch.
    /// </summary>
    private bool? GroupCovers(string groupId, string typeId)
    {
        var groups = ResolveDirectGroupClosure(typeId);
        return groups is null ? null : groups.Contains(groupId);
    }

    private string? CategoryOf(string id)
    {
        if (!catalog.TryGetById(id, out var entity) ||
            entity?.Category is not ("equipment-type" or "equipment-group"))
            return null;
        var category = Text(entity.Definition, "equipmentCategory");
        return Categories.Contains(category ?? "") ? category : null;
    }

    private static bool ValidId(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 160 &&
        value == value.Trim();

    // A slash separates occurrence from choice in persisted selection keys.
    // Reserving it in both components makes the mapping injective.
    private static bool ValidChoiceKeyComponent(string? value) =>
        ValidId(value) && !value!.Contains('/');

    private static bool TryObject(JsonElement obj, string name, out JsonElement value)
    {
        value = default;
        return obj.ValueKind == JsonValueKind.Object &&
            obj.TryGetProperty(name, out value) && value.ValueKind == JsonValueKind.Object;
    }

    private static bool TryArray(JsonElement obj, string name, out JsonElement value)
    {
        value = default;
        return obj.ValueKind == JsonValueKind.Object &&
            obj.TryGetProperty(name, out value) && value.ValueKind == JsonValueKind.Array;
    }

    private static string? Text(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object &&
        obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static int? Number(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object &&
        obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out var number) ? number : null;

    private static int? CountForClassLevel(JsonElement progression, int? classLevel)
    {
        if (classLevel is null || progression.ValueKind != JsonValueKind.Array ||
            progression.GetArrayLength() is < 1 or > 100)
            return null;
        var lastLevel = 0;
        int? count = null;
        foreach (var step in progression.EnumerateArray())
        {
            if (step.ValueKind != JsonValueKind.Array || step.GetArrayLength() != 2 ||
                step[0].ValueKind != JsonValueKind.Number ||
                !step[0].TryGetInt32(out var level) || level <= lastLevel ||
                step[1].ValueKind != JsonValueKind.Number ||
                !step[1].TryGetInt32(out var size) || size is < 1 or > 32)
                return null;
            lastLevel = level;
            if (classLevel >= level) count = size;
        }
        return count;
    }
}
