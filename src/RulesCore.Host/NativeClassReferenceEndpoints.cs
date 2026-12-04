using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

/// <summary>Read-only hypothetical class reference calculations, never character
/// grants, resource spends, action authorization or execution. Core supplies the
/// supported input controls, presentation data and evaluated results.</summary>
internal static class NativeClassReferenceEndpoints
{
    private static readonly Regex SafeId = new(
        @"\A[a-z0-9-]+(?:\.[a-z0-9-]+)+\z",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    internal static void Map(RouteGroupBuilder group) =>
        group.MapGet("/{rulesetId}/class-reference/{ruleId}",
            (string rulesetId, string ruleId, HttpRequest request, NativeCatalogRegistry registry,
                NativePublicDistributionPolicy policy, NativeReferenceAccessPolicy access) =>
                Read(rulesetId, ruleId, request, registry, policy, access));

    private sealed record Choice(int Value, string Label);
    private sealed record Control(string Key, string Label, string Kind, object Value,
        decimal? Min = null, decimal? Max = null, decimal? Step = null, bool Disabled = false,
        Choice[]? Options = null, string? Group = null, string? Help = null);
    private sealed record Fact(string Label, string Value);
    private sealed record Table(string Title, string[] Columns, string[][] Rows, bool DetailOnly = false);
    private sealed record Card(string Title, Fact[] Facts, string? Description = null, string? ActivityId = null);
    private sealed record CardGroup(string Title, Card[] Cards);
    private sealed record Meter(string Label, decimal Value, decimal Maximum, string Unit);
    private sealed record EnvelopeSize(string Label, decimal Width, decimal Height, decimal Depth,
        string Unit, string RequiredCapacity, bool GeometryEligible, string Status);
    private sealed record EnvelopeGroup(string Title, EnvelopeSize[] Sizes);
    private sealed record Point(int X, int Y);
    private sealed record Series(string Name, Point[] Points);
    private sealed record ProgressionChart(string Title, string XLabel, Series[] Series);
    private sealed record Preview(string Title, string Description, Control[] Controls, Fact[] Facts, Table[] Tables,
        CardGroup[]? Groups = null, Meter[]? Meters = null, EnvelopeGroup[]? SizeComparisons = null,
        ProgressionChart[]? Charts = null, string? AvailabilityMessage = null);

    private static IResult Error(int status, string error) => Results.Json(new { error }, statusCode: status);
    private static string Number(decimal value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Die(int faces) => faces > 0 ? "d" + faces.ToString(CultureInfo.InvariantCulture) : "—";
    private static Control Slider(string key, string label, decimal value, decimal min, decimal max,
        decimal step = 1, string? group = null) =>
        new(key, label, "number", value, min, max, step, Group: group);

    private static IResult Read(string rulesetId, string ruleId, HttpRequest request,
        NativeCatalogRegistry registry, NativePublicDistributionPolicy policy, NativeReferenceAccessPolicy access)
    {
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        if (rulesetId != "first-party-001") return Error(404, "class_reference_unavailable");
        var catalog = registry.TryGetStore(rulesetId, out var store) ? store!.Snapshot : null;
        if (catalog is null) return Error(503, "native_catalog_unavailable");
        if (!NativePublicEndpoints.MayRead(catalog, policy, access, true))
            return Error(404, "ruleset_not_found");
        if (ruleId.Length > 160 || !SafeId.IsMatch(ruleId) ||
            request.Query.Keys.Any(key => key is not ("fingerprint" or "inputs")) ||
            !request.Query.TryGetValue("fingerprint", out var fingerprint) || fingerprint.Count != 1 ||
            string.IsNullOrWhiteSpace(fingerprint[0]) || fingerprint[0]!.Length > 160)
            return Error(400, "invalid_query");
        if (fingerprint[0] != catalog.Fingerprint) return Error(409, "ruleset_version_mismatch");
        if (!catalog.TryGetById(ruleId, out var rule) || rule is null)
            return Error(404, "rule_not_found");

        var raw = request.Query.TryGetValue("inputs", out var values) ? values : default;
        if (raw.Count > 1 || (raw.Count == 1 && (raw[0] is null || raw[0]!.Length > 1024)))
            return Error(400, "invalid_preview_inputs");
        try
        {
            using var json = JsonDocument.Parse(raw.Count == 1 ? raw[0]! : "{}");
            if (json.RootElement.ValueKind != JsonValueKind.Object)
                return Error(400, "invalid_preview_inputs");
            var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var property in json.RootElement.EnumerateObject())
                if (inputs.Count >= 16 || property.Name.Length is < 1 or > 40 ||
                    property.Value.ValueKind is not (JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False) ||
                    !inputs.TryAdd(property.Name, property.Value))
                    return Error(400, "invalid_preview_inputs");

            Preview? preview = (rule.Id, rule.Category) switch
            {
                ("class.bard", "class") => Bard(catalog, inputs),
                (NativeBardCulinary.ExpressionId, "artistic-expression") => Cooking(catalog, inputs),
                (NativeBardPainting.ExpressionId, "artistic-expression") => Painting(catalog, inputs),
                (NativeBardSinging.ExpressionId, "artistic-expression") => Singing(catalog, inputs),
                _ when rule.Definition.TryGetProperty("referenceMechanics", out var authored) =>
                    AuthoredReference(catalog, rule, authored, inputs),
                _ when inputs.Count == 0 => null,
                _ => throw new ArgumentException("Unsupported preview input.")
            };
            return Results.Ok(new { contractVersion = 1, rulesetId = catalog.RulesetId,
                fingerprint = catalog.Fingerprint, ruleId, preview });
        }
        catch (JsonException) { return Error(400, "invalid_preview_inputs"); }
        catch (ArgumentException) { return Error(400, "invalid_preview_inputs"); }
    }

    // Numerical limits for hypothetical controls are intentionally bounded.
    // The actual values are obtained from the same evaluators used by play.
    private static int Int(Dictionary<string, JsonElement> inputs, string key, int fallback, int min, int max)
    {
        if (!inputs.Remove(key, out var value)) return fallback;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var n) || n < min || n > max)
            throw new ArgumentException("Invalid integer input.");
        return n;
    }
    private static decimal Decimal(Dictionary<string, JsonElement> inputs, string key, decimal fallback,
        decimal min, decimal max)
    {
        if (!inputs.Remove(key, out var value)) return fallback;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var n) || n < min || n > max)
            throw new ArgumentException("Invalid decimal input.");
        return n;
    }
    private static bool Bool(Dictionary<string, JsonElement> inputs, string key)
    {
        if (!inputs.Remove(key, out var value)) return false;
        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new ArgumentException("Invalid boolean input.");
        return value.GetBoolean();
    }
    private static void Complete(Dictionary<string, JsonElement> inputs)
    {
        if (inputs.Count != 0) throw new ArgumentException("Unknown preview input.");
    }
    private static (int Min, int Max) BardRange(NativeCatalogSnapshot catalog)
    {
        if (!catalog.TryGetById("class.bard", out var bard) || bard is null)
            throw new ArgumentException("Bard unavailable.");
        var definition = bard.Definition.TryGetProperty("definition", out var inner) ? inner : bard.Definition;
        if (!definition.TryGetProperty("levelRange", out var range) || range.ValueKind != JsonValueKind.Array ||
            range.GetArrayLength() != 2 || range[0].ValueKind != JsonValueKind.Number ||
            range[1].ValueKind != JsonValueKind.Number || !range[0].TryGetInt32(out var min) ||
            !range[1].TryGetInt32(out var max) || min < 1 || max > 20 || max < min)
            throw new ArgumentException("Unsupported class level range.");
        return (min, max);
    }
    private static int DefaultLevel(int min, int max) => Math.Clamp(5, min, max);
    // Authored rule-owned reference parameters. This is a generic projection
    // over structured records, not a Warlock-specific implementation or a prose parser.
    private static string RequiredText(JsonElement obj, string key)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString())) throw new ArgumentException("Missing authored reference text.");
        return value.GetString()!;
    }
    private static int RequiredInt(JsonElement obj, string key)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.Number ||
            !value.TryGetInt32(out var n) || n < 0) throw new ArgumentException("Invalid authored reference number.");
        return n;
    }
    private static JsonElement[] ArrayOf(JsonElement obj, string key, int max)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.Array ||
            value.GetArrayLength() > max) throw new ArgumentException("Invalid authored reference array.");
        return value.EnumerateArray().ToArray();
    }
    private static string Scalar(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.Number => value.GetRawText(),
        _ => throw new ArgumentException("Invalid authored reference value.")
    };
    private static Preview AuthoredReference(NativeCatalogSnapshot catalog, NativeRuleEntity rule,
        JsonElement authored, Dictionary<string, JsonElement> inputs)
    {
        if (authored.ValueKind != JsonValueKind.Object ||
            !catalog.TryGetById(RequiredText(rule.Definition, "parentClass"), out var parent) ||
            parent?.Category != "class") throw new ArgumentException("Invalid authored reference owner.");
        var definition = parent.Definition.TryGetProperty("definition", out var inner) ? inner : parent.Definition;
        var classRows = ArrayOf(definition, "progression", 100);
        var levels = classRows.Select(r => RequiredInt(r, "level")).ToArray();
        if (levels.Length == 0 || levels[0] < 1 || !levels.SequenceEqual(levels.Distinct().Order()))
            throw new ArgumentException("Invalid class progression.");
        var min = levels[0];
        var max = levels[^1];
        var level = Int(inputs, "level", levels.OrderBy(n => Math.Abs((long)n - 5)).First(), min, max);
        Complete(inputs);
        if (!levels.Contains(level)) throw new ArgumentException("Unpublished class level.");
        var title = RequiredText(authored, "title");
        var description = authored.TryGetProperty("description", out _) ? RequiredText(authored, "description") :
            "Hypothetical reference for the published class option.";
        var facts = new List<Fact>();
        var tables = new List<Table>();
        var groups = new List<CardGroup>();
        var meters = new List<Meter>();
        var selectable = !(rule.Definition.TryGetProperty("selectable", out var selection) && selection.ValueKind == JsonValueKind.False);
        var minimum = new[] { "minimumClassLevel", "availableAtClassLevel", "minimumWarlockLevel",
            "availableAtWarlockLevel", "minimumBardLevel", "minimumLevel" }
            .Where(key => rule.Definition.TryGetProperty(key, out _)).Select(key => RequiredInt(rule.Definition, key))
            .DefaultIfEmpty(min).Max();
        var progressionRows = authored.TryGetProperty("progression", out _) ? ArrayOf(authored, "progression", 100) : [];
        var available = selectable && level >= minimum && (progressionRows.Length == 0 ||
            progressionRows.Any(row => RequiredInt(row, "level") <= level));
        var firstAvailableLevel = levels.FirstOrDefault(candidate => candidate >= minimum &&
            (progressionRows.Length == 0 || progressionRows.Any(row => RequiredInt(row, "level") <= candidate)));
        var availabilityMessage = available ? null : !selectable ? "Not selectable." :
            firstAvailableLevel > 0 ? $"Available at {parent.Name} level {firstAvailableLevel}." :
            "Unavailable at the published class levels.";
        if (authored.TryGetProperty("uses", out _)) facts.Add(new("Uses", available ? Number(RequiredInt(authored, "uses")) : "Not yet available"));
        if (authored.TryGetProperty("recovery", out _)) facts.Add(new("Recovery", RequiredText(authored, "recovery")));
        if (authored.TryGetProperty("durationRounds", out _)) facts.Add(new("Duration when granted", Number(RequiredInt(authored, "durationRounds")) + " rounds"));
        if (authored.TryGetProperty("modes", out _))
            groups.Add(new("Modes", ArrayOf(authored, "modes", 20).Select(m =>
                new Card(RequiredText(m, "name"), [], RequiredText(m, "description"))).ToArray()));
        if (authored.TryGetProperty("progression", out _))
        {
            var columns = ArrayOf(authored, "columns", 30).Select(Scalar).ToArray();
            var rows = progressionRows.Select(row =>
                (Level: RequiredInt(row, "level"), Values: ArrayOf(row, "values", 29).Select(Scalar).ToArray())).ToArray();
            if (columns.Length < 2 || rows.Length == 0 ||
                !rows.Select(r => r.Level).SequenceEqual(rows.Select(r => r.Level).Distinct().Order()) ||
                rows.Any(r => !levels.Contains(r.Level) || r.Values.Length != columns.Length - 1))
                throw new ArgumentException("Invalid authored progression.");
            tables.Add(new(title, columns, rows.Select(r => new[] { Number(r.Level) }.Concat(r.Values).ToArray()).ToArray()));
            var current = rows.LastOrDefault(r => r.Level <= level);
            if (available && current.Values is not null)
                for (var i = 0; i < current.Values.Length; i++) facts.Add(new(columns[i + 1], current.Values[i]));
            else facts.Add(new("Availability", selectable ? "Not yet available at this class level" : "Not selectable"));
        }
        if (authored.TryGetProperty("allowances", out _))
            groups.Add(new(title, ArrayOf(authored, "allowances", 100).Select(a =>
                new Card(RequiredText(a, "name"), [new("Class level", Number(RequiredInt(a, "minimumClassLevel"))),
                    new("Spell level", Number(RequiredInt(a, "spellLevel"))),
                    new("Independent uses", available && level >= RequiredInt(a, "minimumClassLevel") ? Number(RequiredInt(a, "uses")) : "Not yet available"),
                    new("Recovery", RequiredText(a, "recovery")),
                    new("Level requirement", level >= RequiredInt(a, "minimumClassLevel") ? "Met" : "Not met")])).ToArray()));
        if (authored.TryGetProperty("resource", out var resource))
        {
            var field = RequiredText(resource, "progressionField");
            var recovery = RequiredText(resource, "recovery");
            var amounts = classRows.Where(r => RequiredInt(r, "level") >= minimum).Select(r =>
                (Level: RequiredInt(r, "level"), Count: RequiredInt(r, field))).ToArray();
            tables.Add(new(title, ["Class level", "Maximum uses"], amounts.Select(r =>
                new[] { Number(r.Level), Number(r.Count) }).ToArray()));
            var current = amounts.FirstOrDefault(r => r.Level == level);
            facts.Add(new("Maximum uses", !available || current.Level == 0 ? "Not yet available" : Number(current.Count)));
            facts.Add(new("Recovery", recovery));
            if (available && current.Count > 0) meters.Add(new("Maximum uses", current.Count, current.Count, "uses"));
        }
        var levelControl = (long)max - min + 1 == levels.Length
            ? Slider("level", parent.Name + " level", level, min, max)
            : new Control("level", parent.Name + " level", "choice", level,
                Options: levels.Select(n => new Choice(n, Number(n))).ToArray());
        return new(title, description, [levelControl],
            facts.ToArray(), tables.ToArray(), groups.ToArray(), meters.ToArray(), AvailabilityMessage: availabilityMessage);
    }

    private static Preview Bard(NativeCatalogSnapshot catalog, Dictionary<string, JsonElement> inputs)
    {
        var (min, max) = BardRange(catalog);
        var charisma = Int(inputs, "charismaModifier", 3, -5, 10);
        Complete(inputs);
        var rows = Enumerable.Range(min, max - min + 1).Select(level => new[]
        {
            Number(level),
            Die(NativeBardIndependentMechanics.InspirationDieFaces(level)),
            NativeBardIndependentMechanics.InspirationRecoversOnShortRest(level) ? "Short or Long Rest" : "Long Rest",
            Die(NativeBardIndependentMechanics.RestorativeExpressionDieFaces(level)),
            string.Join(", ", Enumerable.Range(0, 7).Where(current =>
                NativeBardIndependentMechanics.ArtisticCompetencyIncrement(level, current) > 0))
        }).ToArray();
        var levels = Enumerable.Range(min, max - min + 1).ToArray();
        var charts = new List<ProgressionChart> { new("Artistic die progression", "Bard level", [
            new("Inspiration die faces", levels.Select(level => new Point(level,
                NativeBardIndependentMechanics.InspirationDieFaces(level))).ToArray()),
            new("Restorative Expression die faces", levels.Where(level =>
                NativeBardIndependentMechanics.RestorativeExpressionDieFaces(level) > 0)
                .Select(level => new Point(level, NativeBardIndependentMechanics.RestorativeExpressionDieFaces(level))).ToArray())
        ]) };
        // The published selection system, not a duplicate technique schedule,
        // determines cumulative reference opportunities.
        if (catalog.TryGetById("class.bard", out var bard) && bard is not null)
        {
            var definition = bard.Definition.TryGetProperty("definition", out var inner) ? inner : bard.Definition;
            if (definition.TryGetProperty("artisticExpressionRuleId", out var systemId) &&
                systemId.ValueKind == JsonValueKind.String &&
                catalog.TryGetById(systemId.GetString()!, out var system) && system?.Category == "rule" &&
                system.Definition.TryGetProperty("classId", out var owner) && owner.ValueKind == JsonValueKind.String &&
                owner.GetString() == bard.Id && system.Definition.TryGetProperty("techniqueSelectionLevels", out var schedule) &&
                schedule.ValueKind == JsonValueKind.Array &&
                schedule.EnumerateArray().All(v => v.ValueKind == JsonValueKind.Number &&
                    v.TryGetInt32(out var level) && levels.Contains(level)))
            {
                var occurrences = schedule.EnumerateArray().Select(v => v.GetInt32()).Distinct().ToArray();
                charts.Add(new("Elective Artistic Technique opportunities", "Bard level", [
                    new("Cumulative scheduled opportunities", levels.Select(level =>
                        new Point(level, occurrences.Count(n => n <= level))).ToArray())
                ]));
            }
        }
        return new("Shared artistic resource progression",
            "Hypothetical single-class reference. Training grant results are conditional on an eligible Expression and occurrence-time training; they do not authorize advancement.",
            [Slider("charismaModifier", "Charisma modifier", charisma, -5, 10)],
            [new("Maximum Inspiration uses", Number(NativeBardIndependentMechanics.InspirationMaximum(charisma)))],
            [new("Level-by-level resource reference",
                ["Bard level", "Inspiration die", "Recovery", "Restorative Expression die", "Current Competency levels eligible for +1"], rows)],
            Charts: charts.ToArray());
    }
    // A hypothetical option must be a current, correctly owned selectable
    // Technique. This is not a grant or prerequisite evaluation.
    private static NativeRuleEntity? TechniqueAtLevel(NativeCatalogSnapshot catalog, string id, string expressionId, int level)
    {
        if (!catalog.TryGetById(id, out var technique) || technique?.Category != "artistic-technique" ||
            !technique.Definition.TryGetProperty("parentExpression", out var parent) ||
            parent.ValueKind != JsonValueKind.String || parent.GetString() != expressionId ||
            !technique.Definition.TryGetProperty("minimumBardLevel", out var required) ||
            required.ValueKind != JsonValueKind.Number || !required.TryGetInt32(out var requiredLevel) ||
            requiredLevel > level ||
            (technique.Definition.TryGetProperty("selectable", out var selectable) && selectable.ValueKind == JsonValueKind.False))
            return null;
        return technique;
    }
    // Reference controls describe the published prerequisite without
    // claiming actual character eligibility or technique ownership.
    private static string TechniqueReferenceHelp(NativeCatalogSnapshot catalog, NativeRuleEntity technique)
    {
        var required = RequiredInt(technique.Definition, "minimumBardLevel");
        var help = $"Available for hypothetical preview at Bard level {required}.";
        if (technique.Definition.TryGetProperty("prerequisite", out var prerequisite) &&
            prerequisite.ValueKind == JsonValueKind.Object &&
            prerequisite.TryGetProperty("kind", out var kind) && kind.ValueKind == JsonValueKind.String &&
            kind.GetString() == "competency-level")
        {
            var id = RequiredText(prerequisite, "id");
            var minimum = RequiredInt(prerequisite, "minimumLevel");
            var name = catalog.TryGetById(id, out var competency) && competency is not null
                ? competency.Name : id;
            help += $" Published prerequisite: {name} Competency {minimum}.";
        }
        return help + " Actual training and technique ownership are not evaluated.";
    }
    private static NativeBardFlavor ReadFlavor(Dictionary<string, JsonElement> inputs, string key, NativeBardFlavor fallback)
    {
        var value = Int(inputs, key, (int)fallback, int.MinValue, int.MaxValue);
        if (!Enum.IsDefined((NativeBardFlavor)value)) throw new ArgumentException("Invalid flavor.");
        return (NativeBardFlavor)value;
    }
    private static string Humanize(string value) => string.Join(" ", value.Split('-'));
    private static Preview Cooking(NativeCatalogSnapshot catalog, Dictionary<string, JsonElement> inputs)
    {
        var (min, max) = BardRange(catalog);
        var level = Int(inputs, "level", DefaultLevel(min, max), min, max);
        var charisma = Int(inputs, "charismaModifier", 3, -5, 10);
        var die = NativeBardIndependentMechanics.InspirationDieFaces(level);
        var batch = NativeBardIndependentMechanics.RefreshmentBatchMaximum(charisma);
        var batchFlavor = ReadFlavor(inputs, "batchFlavor", NativeBardFlavor.Sweet);
        var requestedMixed = Bool(inputs, "fusion");
        var fusion = TechniqueAtLevel(catalog, NativeBardCulinary.FusionId, NativeBardCulinary.ExpressionId, level);
        var mixed = requestedMixed && fusion is not null;
        var options = Enum.GetValues<NativeBardFlavor>().Select(flavor => new Choice((int)flavor, flavor.ToString())).ToArray();
        var controls = new List<Control> { Slider("level", "Bard level", level, min, max),
            Slider("charismaModifier", "Charisma modifier", charisma, -5, 10) };
        // Return the toggle if the current catalog publishes the option, even
        // before its eligible level. Its bounds and identity remain Core-owned.
        var available = TechniqueAtLevel(catalog, NativeBardCulinary.FusionId, NativeBardCulinary.ExpressionId, max);
        if (available is not null) controls.Add(new("fusion", "Hypothetically apply " + available.Name,
            "boolean", mixed, Disabled: fusion is null, Help: TechniqueReferenceHelp(catalog, available)));
        if (!mixed) controls.Add(new("batchFlavor", "Batch flavor", "choice", (int)batchFlavor, Options: options));
        var portions = new List<Card>();
        // The hypothetical Charisma control bounds the batch at ten. Accept
        // previously displayed portion inputs even after a smaller batch is selected.
        for (var i = 0; i < NativeBardIndependentMechanics.RefreshmentBatchMaximum(10); i++)
        {
            var key = "portion" + i.ToString(CultureInfo.InvariantCulture);
            var flavor = ReadFlavor(inputs, key, batchFlavor);
            if (i >= batch) continue;
            if (!mixed) flavor = batchFlavor;
            var label = "Portion " + (i + 1).ToString(CultureInfo.InvariantCulture);
            if (mixed) controls.Add(new(key, label, "choice", (int)flavor, Options: options, Group: "Individual portion flavors"));
            portions.Add(new(label, [new("Flavor", flavor.ToString())]));
        }
        Complete(inputs);
        var cards = Enum.GetValues<NativeBardFlavor>().Select(flavor =>
        {
            var sweet = flavor == NativeBardFlavor.Sweet;
            var effect = NativeBardCulinary.EvaluateFlavor(flavor, die, charisma, sweet ? 1 : null)!;
            var facts = new List<Fact>();
            if (effect.PoisonResistancePercent is int resistance) facts.Add(new("Poison resistance", Number(resistance) + "%"));
            if (effect.AdvantageAgainstPoisoned) facts.Add(new("Poisoned condition", "Advantage"));
            if (effect.AdvantageOnWisdomSaves) facts.Add(new("Wisdom saves", "Advantage"));
            if (effect.CharmImmunity) facts.Add(new("Charm", "Immunity"));
            if (effect.AcidDieFaces is int acid) facts.Add(new("Additional acid damage per qualifying weapon hit", Die(acid)));
            if (effect.ArmorClassBonus is int ac) facts.Add(new("Armor Class bonus", Number(ac)));
            if (effect.TemporaryHitPoints is int temporary)
            {
                var upper = NativeBardCulinary.EvaluateFlavor(flavor, die, charisma, die)!.TemporaryHitPoints!.Value;
                facts.Add(new("Temporary hit points", Number(temporary) + "–" + Number(upper)));
            }
            facts.Add(new("Duration", Humanize(effect.Duration)));
            return new Card(flavor.ToString(), facts.ToArray());
        }).ToArray();
        return new("Refreshment preparation reference",
            "Hypothetical batch limits and Inspiration-size die, not authorization to prepare, consume or grant effects.",
            controls.ToArray(),
            [new("Maximum portions", Number(batch)), new("Inspiration die", Die(die))], [],
            [new("Magical flavors", cards), new("Hypothetical prepared batch", portions.ToArray())]);
    }
    private static Preview Singing(NativeCatalogSnapshot catalog, Dictionary<string, JsonElement> inputs)
    {
        var (min, max) = BardRange(catalog);
        var level = Int(inputs, "level", DefaultLevel(min, max), min, max);
        Complete(inputs);
        // The catalog owns the activity names and prose. A mechanical profile
        // is emitted only for an actual published foundational activity.
        catalog.TryGetById(NativeBardSinging.ExpressionId, out var singing);
        var cards = new List<Card>();
        if (singing is not null && singing.Definition.TryGetProperty("actionPresentations", out var activities) &&
            activities.ValueKind == JsonValueKind.Array)
        {
            foreach (var activity in activities.EnumerateArray())
            {
                if (!activity.TryGetProperty("id", out var identity) || identity.ValueKind != JsonValueKind.String) continue;
                var song = identity.GetString() switch
                {
                    "inspire-courage" => NativeBardSong.InspireCourage,
                    "countersong" => NativeBardSong.Countersong,
                    "fascinate" => NativeBardSong.Fascinate,
                    _ => (NativeBardSong?)null
                };
                if (song is null || NativeBardSinging.FoundationalProfile(song.Value, level) is not { } profile) continue;
                var title = activity.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
                    ? name.GetString()! : identity.GetString()!;
                var description = activity.TryGetProperty("description", out var prose) && prose.ValueKind == JsonValueKind.String
                    ? prose.GetString() : null;
                var facts = new List<Fact> { new("Range", Number(profile.RangeFeet) + " ft"),
                    new("Maintenance action required", profile.RequiresMaintenanceAction ? "Yes" : "No"),
                    new("Performance check required", profile.RequiresPerformanceCheck ? "Yes" : "No") };
                if (profile.MaximumSeconds is int seconds) facts.Add(new("Maximum duration", Number(seconds) + " seconds"));
                if (profile.MaximumRounds is int rounds) facts.Add(new("Maximum rounds", Number(rounds)));
                if (profile.MaximumTargets is int targets) facts.Add(new("Maximum targets", Number(targets)));
                if (profile.AttackBonus is int attack) facts.Add(new("Attack bonus", Number(attack)));
                if (profile.WeaponDamageBonus is int damage) facts.Add(new("Weapon damage bonus", Number(damage)));
                if (profile.FearCharmSaveBonus is int saves) facts.Add(new("Fear/charm save bonus", Number(saves)));
                cards.Add(new(title, facts.ToArray(), description, identity.GetString()));
            }
        }
        return new("Magical performance resource reference",
            "Hypothetical resource maximum and foundational performance parameters. This does not initiate, maintain or authorize a performance.",
            [Slider("level", "Bard level", level, min, max)],
            [new("Maximum performance initiations", Number(NativeBardIndependentMechanics.SingingInitiationMaximum(level)))], [],
            [new("Foundational performances", cards.ToArray())]);
    }
    private static Preview Painting(NativeCatalogSnapshot catalog, Dictionary<string, JsonElement> inputs)
    {
        var (min, max) = BardRange(catalog);
        var level = Int(inputs, "level", DefaultLevel(min, max), min, max);
        var reserved = Int(inputs, "reservedSquareFeet", 0, 0, 100000);
        var width = Decimal(inputs, "widthFeet", 5, 0.01m, 1000);
        var height = Decimal(inputs, "heightFeet", 5, 0.01m, 1000);
        var depth = Decimal(inputs, "depthFeet", 5, 0.01m, 1000);
        var requested = Bool(inputs, "muralism");
        Complete(inputs);
        var controls = new List<Control> { Slider("level", "Bard level", level, min, max) };
        var technique = TechniqueAtLevel(catalog, NativeBardPainting.MuralismId, NativeBardPainting.ExpressionId, max);
        var muralismAvailable = TechniqueAtLevel(catalog, NativeBardPainting.MuralismId, NativeBardPainting.ExpressionId, level) is not null;
        if (technique is not null)
            controls.Add(new("muralism", "Hypothetically apply " + technique.Name, "boolean",
                requested && muralismAvailable, Disabled: !muralismAvailable, Help: TechniqueReferenceHelp(catalog, technique)));
        var muralism = requested && muralismAvailable;
        var capacity = NativeBardIndependentMechanics.EvaluatePaintingCapacity(level, width, height, depth, reserved, muralism);
        controls.Add(Slider("reservedSquareFeet", "Already reserved (ft²)", reserved, 0, Math.Max(capacity.TotalSquareFeet, reserved)));
        controls.Add(Slider("widthFeet", "Width (ft)", width, 0.01m, 1000, 0.01m, "Advanced geometry"));
        controls.Add(Slider("heightFeet", "Height (ft)", height, 0.01m, 1000, 0.01m, "Advanced geometry"));
        controls.Add(Slider("depthFeet", "Depth (ft)", depth, 0.01m, 1000, 0.01m, "Advanced geometry"));
        var sizes = new List<EnvelopeSize>();
        var presets = Enum.GetValues<NativePaintingSizePreset>().Select(preset =>
        {
            var dimensions = NativeBardPainting.Preset(preset)!;
            var result = NativeBardIndependentMechanics.EvaluatePaintingCapacity(level,
                dimensions.WidthFeet, dimensions.HeightFeet, dimensions.DepthFeet, reserved, muralism);
            var envelope = NativeBardIndependentMechanics.EvaluatePaintingCapacity(max,
                dimensions.WidthFeet, dimensions.HeightFeet, dimensions.DepthFeet, 0);
            var requiredArea = envelope.RequiredSquareFeet?.ToString(CultureInfo.InvariantCulture) ?? "—";
            sizes.Add(new(preset.ToString(), dimensions.WidthFeet, dimensions.HeightFeet, dimensions.DepthFeet,
                "ft", requiredArea + " ft²", result.Status == "capacity-eligible", result.Status));
            return new[] { preset.ToString(), Number(dimensions.WidthFeet), requiredArea, result.Status };
        }).ToArray();
        return new("Manifestation capacity reference",
            "Hypothetical geometry and capacity only. Actual training, knowledge, materials, placement, activity, technique ownership and reservation identity are not authorized by this reference.",
            controls.ToArray(),
            [new("Total capacity (ft²)", Number(capacity.TotalSquareFeet)),
                new("Available capacity (ft²)", Number(capacity.AvailableSquareFeet)),
                new("Maximum dimension (ft)", Number(NativeBardIndependentMechanics.PaintingMaximumDimension(level))),
                new("Required capacity (ft²)", capacity.RequiredSquareFeet?.ToString(CultureInfo.InvariantCulture) ?? "—"),
                new("Geometry result", capacity.Status)],
            [new("Published size presets", ["Size", "Envelope side (ft)", "Required area (ft²)", "Geometry result"], presets, DetailOnly: true)],
            Meters: [new("Available canvas capacity", capacity.AvailableSquareFeet, capacity.TotalSquareFeet, "ft²")],
            SizeComparisons: [new("Relative manifestation envelopes", sizes.ToArray())]);
    }
}
