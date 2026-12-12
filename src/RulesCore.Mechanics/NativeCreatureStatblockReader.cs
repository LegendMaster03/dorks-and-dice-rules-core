using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Retained source totals are evidence, not native derived
/// contributions. Never interpret source accuracy as BAB, normal AC as
/// typed defense, or a source damage formula as a governing ability.</summary>
public sealed record NativeCreatureSourceAttack(string Name, string Delivery,
    int Accuracy, decimal? ReachFeet, decimal? NormalRangeFeet, decimal? MaximumRangeFeet,
    NativeContextualDamageDice Damage, int AverageDamage, bool HasUnconvertedConsequences);

public sealed record NativeCreatureTypeSenseDefault(string Kind, int? RangeFeet);
public sealed record NativeCreatureTypeDefaults(IReadOnlyList<string> TypeChain,
    int? HitDieFaces, IReadOnlyList<string>? StrongSaves,
    bool? NaturalWeaponCompetency, IReadOnlyList<NativeCreatureTypeSenseDefault> Senses);

public sealed record NativeCreatureSourceCombatFacts(int? NormalArmorClass,
    IReadOnlyDictionary<string, int> SkillTotals, IReadOnlyDictionary<string, int> SaveTotals,
    IReadOnlyList<NativeCreatureSourceAttack> Attacks, bool AttackCoverageComplete);

/// <summary>One statblock input reader for all ordinary creature
/// occurrences. The existing native effective projector still owns all
/// arithmetic. Source compatibility is deliberately bounded to explicit
/// fields and exact parseable source notation. No creature-name branches,
/// fallback BAB/save/defense rules or runtime content mutation.</summary>
internal static class NativeCreatureStatblockReader
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private static readonly string[] TypedKeys =
    [
        "abilityScores", "movementSpeeds", "sizeId", "senses", "defenseContributions",
        "hitDice", "baseAttackBonus", "proficiencyBonus", "baseSaves", "proficientSaves",
        "skills", "competencies", "naturalAttacks", "resources", "creatureTypeId", "challengeRating", "damageDefenses", "innateSpells", "attackDamageRiders", "attackConditionRiders", "regeneration"
    ];
    private static readonly (string Short, string Long)[] Abilities =
    [
        ("str","strength"), ("dex","dexterity"), ("con","constitution"),
        ("int","intelligence"), ("wis","wisdom"), ("cha","charisma")
    ];
    private static readonly string[] Modes = ["walk","fly","swim","climb","burrow"];
    private static readonly string[] DamageTypes =
    [
        "acid","bludgeoning","cold","fire","force","lightning","necrotic","piercing",
        "poison","psychic","radiant","slashing","thunder"
    ];
    private static readonly Regex Hp = new(
        @"^(?<count>[0-9]{1,4})d(?<faces>[0-9]{1,4})(?:\s*(?<sign>[+-])\s*(?<modifier>[0-9]{1,7}))?$",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static readonly Regex SourceAttack = new(
        @"^\{@atkr (?<delivery>m|r)\}\s+\{@hit (?<accuracy>[+-]?[0-9]{1,7})\},\s*(?:reach (?<reach>[0-9]{1,6}) ft\.|range (?<normal>[0-9]{1,6})/(?<maximum>[0-9]{1,6}) ft\.)\s+\{@h\}(?<average>[0-9]{1,7})(?:\s+\(\{@damage (?<dice>[^{}]{1,40})\}\))?\s+(?<type>[A-Za-z]+) damage\.(?<tail>.*)$",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static bool Field(JsonElement e, string name, out JsonElement value)
    {
        value = default;
        return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out value);
    }
    private static string? String(JsonElement e, string name) =>
        Field(e, name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static int? Integer(JsonElement e, string name) =>
        Field(e, name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) ? n : null;
    private static int? Signed(string? s) => int.TryParse(s, NumberStyles.AllowLeadingSign,
        CultureInfo.InvariantCulture, out var n) ? n : null;

    private static (int Count, int Faces, int Modifier)? Dice(string? formula)
    {
        if (formula is null || formula.Length > 40) return null;
        var m = Hp.Match(formula);
        if (!m.Success || Signed(m.Groups["count"].Value) is not int count ||
            Signed(m.Groups["faces"].Value) is not int faces || count is < 1 or > 1000 ||
            faces is < 2 or > 1000) return null;
        var modifier = m.Groups["modifier"].Success
            ? Signed(m.Groups["sign"].Value + m.Groups["modifier"].Value) : 0;
        return modifier is int bonus ? (count, faces, bonus) : null;
    }

    internal static string? SourceChallengeText(JsonElement body)
    {
        if (!Field(body, "cr", out var cr)) return null;
        if (cr.ValueKind == JsonValueKind.Object && !Field(cr, "cr", out cr)) return null;
        return cr.ValueKind switch
        {
            JsonValueKind.String => cr.GetString(),
            JsonValueKind.Number => cr.GetRawText(),
            _ => null
        };
    }

    private static decimal? Challenge(JsonElement body)
    {
        var text = SourceChallengeText(body);
        if (text is null) return null;
        return text switch
        {
            "1/8" => 0.125m, "1/4" => 0.25m, "1/2" => 0.5m,
            _ => decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n)
                && n is >= 0 and <= 1000000 ? n : null
        };
    }

    internal static int? NormalArmor(JsonElement body) =>
        Field(body, "ac", out var a) && a.ValueKind == JsonValueKind.Array &&
        a.GetArrayLength() == 1 && a[0].ValueKind == JsonValueKind.Number &&
        a[0].TryGetInt32(out var ac) ? ac : null;

    private static IReadOnlyDictionary<string,int> SourceTotals(JsonElement body, string key)
    {
        var result = new Dictionary<string,int>(StringComparer.Ordinal);
        if (Field(body, key, out var obj) && obj.ValueKind == JsonValueKind.Object)
            foreach (var value in obj.EnumerateObject())
            {
                var amount = value.Value.ValueKind == JsonValueKind.String ? Signed(value.Value.GetString()) :
                    value.Value.ValueKind == JsonValueKind.Number && value.Value.TryGetInt32(out var n) ? n : null;
                if (amount is int total) result[value.Name] = total;
            }
        return result.ToFrozenDictionary(StringComparer.Ordinal);
    }

    internal static NativeCreatureSourceCombatFacts SourceCombat(JsonElement body)
    {
        var attacks = new List<NativeCreatureSourceAttack>();
        bool complete = Field(body, "action", out var actions);
        if (complete)
        {
            if (actions.ValueKind != JsonValueKind.Array || actions.GetArrayLength() > 100) complete = false;
            else foreach (var action in actions.EnumerateArray())
            {
                var name = String(action, "name");
                if (string.IsNullOrWhiteSpace(name) || !Field(action, "entries", out var entries) ||
                    entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() == 0 ||
                    entries[0].ValueKind != JsonValueKind.String ||
                    entries[0].GetString() is not { Length: <= 4000 } text)
                { complete = false; continue; }
                var match = SourceAttack.Match(text);
                var type = match.Groups["type"].Value.ToLowerInvariant();
                if (!match.Success || !DamageTypes.Contains(type) ||
                    Signed(match.Groups["accuracy"].Value) is not int accuracy ||
                    Signed(match.Groups["average"].Value) is not int average)
                { complete = false; continue; }
                var delivery = match.Groups["delivery"].Value == "m" ? "melee" : "ranged";
                decimal? reach = Signed(match.Groups["reach"].Value);
                decimal? normal = Signed(match.Groups["normal"].Value);
                decimal? maximum = Signed(match.Groups["maximum"].Value);
                if (!NativeContextualAttackProfiles.ValidDeliveryRanges(delivery, reach, normal, maximum))
                { complete = false; continue; }
                NativeContextualDamageDice damage;
                if (match.Groups["dice"].Success)
                {
                    if (Dice(match.Groups["dice"].Value) is not { } dice)
                    { complete = false; continue; }
                    damage = new(type, dice.Count, dice.Faces, dice.Modifier);
                }
                else damage = new(type, 0, 0, average);
                bool tail = entries.GetArrayLength() != 1 || !string.IsNullOrWhiteSpace(match.Groups["tail"].Value);
                attacks.Add(new(name, delivery, accuracy, reach, normal, maximum, damage, average, tail));
                if (tail) complete = false;
            }
        }
        return new(NormalArmor(body), SourceTotals(body, "skill"), SourceTotals(body, "save"),
            attacks.AsReadOnly(), complete);
    }

    internal static Dictionary<string,int> SourceAbilityScores(JsonElement body) =>
        Abilities.Where(a=>Integer(body,a.Short) is not null)
            .ToDictionary(a=>a.Long,a=>Integer(body,a.Short)!.Value,StringComparer.Ordinal);

    internal static IReadOnlyList<string> AbilityNames { get; } =
        Array.AsReadOnly(Abilities.Select(a=>a.Long).ToArray());

    // The source record is already part of the native catalog and explicitly
    // adopts the initial statblock foundation. Normalize only represented
    // fields. No inferred absence of resources, training or defenses.
    private static NativeCreatureInnateProfile FromSource(NativeCatalogSnapshot catalog, string id, JsonElement body)
    {
        var abilities = SourceAbilityScores(body).Where(a=>a.Value is >= 0 and <= 1000)
            .ToDictionary(a=>a.Key,a=>a.Value,StringComparer.Ordinal);
        Dictionary<string,int>? speeds = null;
        if (Field(body,"speed",out var speed) && speed.ValueKind == JsonValueKind.Object)
        {
            speeds = new(StringComparer.Ordinal);
            foreach (var mode in Modes)
                if (Integer(speed, mode) is >= 0 and <= 1000000 and int feet) speeds.Add(mode,feet);
        }
        string? size = null;
        if (Field(body,"size",out var sizes) && sizes.ValueKind == JsonValueKind.Array &&
            sizes.GetArrayLength() == 1 && sizes[0].ValueKind == JsonValueKind.String)
            size = sizes[0].GetString() switch
            {
                "T"=>"size.tiny", "S"=>"size.small", "M"=>"size.medium",
                "L"=>"size.large", "H"=>"size.huge", "G"=>"size.gargantuan", _=>null
            };
        string? type = String(body,"type");
        if (type is null && Field(body,"type",out var complexType)) type = String(complexType,"type");
        string? typeId = type is null ? null : "creature-type." + type;
        if (typeId is not null && (!catalog.TryGetById(typeId, out var entry) || entry?.Category != "creatureType"))
            typeId = null;
        Dictionary<string,int>? senses = null;
        if (Field(body,"senses",out var ss) && ss.ValueKind == JsonValueKind.Array && ss.GetArrayLength() <= 100)
        {
            senses = new(StringComparer.Ordinal);
            foreach (var sense in ss.EnumerateArray())
            {
                if (sense.ValueKind != JsonValueKind.String || sense.GetString() is not { } text) continue;
                foreach (var name in new[] { "darkvision","blindsight","tremorsense","truesight" })
                {
                    var prefix = name + " ";
                    if (!text.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) || !text.EndsWith(" ft.",StringComparison.Ordinal))
                        continue;
                    if (Signed(text[prefix.Length..^4]) is >= 0 and <= 1000000 and int range)
                        senses["sense."+name] = range;
                }
            }
        }
        IReadOnlyList<NativeCreatureDiePool>? pools = null;
        if (Field(body,"hp",out var hp) && Integer(hp,"average") is >= 1 and <= 1000000 and int average &&
            Dice(String(hp,"formula")) is { } formula && abilities.TryGetValue("constitution",out var con) &&
            formula.Modifier == NativeStatisticArithmetic.AbilityModifier(con) * formula.Count)
        {
            var pool = new NativeCreatureDiePool("innate",id,formula.Faces,
                FixedCount:formula.Count, FixedBaseHitPoints:average-formula.Modifier);
            // Only preserve an explicit, constitution-consistent baseline.
            // Do not infer the count from HP or invent individual die rolls.
            if (pool.ValidGains) pools = [pool];
        }
        return new(AbilityScores:abilities, MovementSpeeds:speeds, SizeId:size, Senses:senses,
            HitDice:pools, CreatureTypeId:typeId, ChallengeRating:Challenge(body));
    }

    // Bounded ordinary single-parent inheritance. Ambiguous or cyclic
    // ancestry remains unresolved; never pick one of multiple parents.
    // Preserve exact qualitative traits separately from numeric projection.
    private static NativeCreatureTypeDefaults? TypeDefaults(NativeCatalogSnapshot catalog, string? typeId)
    {
        if (typeId is null ||
            !catalog.TryGetById("rule.creature-type-inheritance",out var rule) ||
            rule?.Category != "rule") return null;
        var chain = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var definitions = new List<JsonElement>();
        string? current = typeId;
        while (current is not null && current != "creature")
        {
            if (chain.Count >= 32 || !seen.Add(current) ||
                !catalog.TryGetById(current,out var type) || type?.Category != "creatureType")
                return null;
            chain.Add(current);
            definitions.Add(type.Definition);
            if (!Field(type.Definition,"parent",out var parent) || parent.ValueKind != JsonValueKind.String ||
                parent.GetString() is not { Length: > 0 } parentId) return null;
            current = parentId;
        }
        if (current != "creature") return null;
        if (Field(rule.Definition,"genericParent",out var root)) definitions.Add(root);
        int? faces = null;
        IReadOnlyList<string>? strong = null;
        bool? natural = null;
        var senses = new Dictionary<string,NativeCreatureTypeSenseDefault>(StringComparer.Ordinal);
        foreach (var definition in definitions.AsEnumerable().Reverse())
        {
            if (Field(definition,"hitDie",out var hd))
                faces = hd.ValueKind == JsonValueKind.Number && hd.TryGetInt32(out var die) &&
                    die is >= 2 and <= 1000 ? die : null;
            if (Field(definition,"savingThrowDefaults",out var saves) && Field(saves,"strong",out var strengths))
                strong = strengths.ValueKind == JsonValueKind.Array &&
                    strengths.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String &&
                        x.GetString() is "fortitude" or "reflex" or "will")
                    ? Array.AsReadOnly(strengths.EnumerateArray().Select(x=>x.GetString()!).Distinct(StringComparer.Ordinal).ToArray()) : null;
            if (Field(definition,"naturalWeaponCompetency",out var competency))
                natural = competency.ValueKind switch
                {
                    JsonValueKind.True => true, JsonValueKind.False => false, _ => null
                };
            if (Field(definition,"senses",out var ss) && ss.ValueKind == JsonValueKind.Array)
                foreach (var sense in ss.EnumerateArray())
                    if (String(sense,"kind") is { Length: > 0 } kind)
                        senses[kind] = new(kind,Integer(sense,"rangeFeet") is >= 0 and <= 1000000 and int n ? n : null);
        }
        return new(chain.AsReadOnly(),faces,strong,natural,Array.AsReadOnly(senses.Values.ToArray()));
    }

    // A typed pool may omit its die size and use the actual inherited
    // default. Explicit invalid/overridden sizes are never repaired. Counts
    // and gains remain supplied by the creature definition.
    private static JsonElement WithInheritedFaces(JsonElement overlay,int? faces)
    {
        if (faces is null || !Field(overlay,"hitDice",out var pools) ||
            pools.ValueKind != JsonValueKind.Array) return overlay;
        if (!pools.EnumerateArray().Any(p => p.ValueKind == JsonValueKind.Object && !Field(p,"faces",out _)))
            return overlay;
        var obj = overlay.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value,StringComparer.Ordinal);
        var rows = pools.EnumerateArray().Select(p =>
        {
            if (p.ValueKind != JsonValueKind.Object || Field(p,"faces",out _)) return p;
            var fields = p.EnumerateObject().ToDictionary(x=>x.Name,x=>x.Value,StringComparer.Ordinal);
            fields.Add("faces",JsonSerializer.SerializeToElement(faces.Value));
            return JsonSerializer.SerializeToElement(fields);
        }).ToArray();
        obj["hitDice"] = JsonSerializer.SerializeToElement(rows);
        return JsonSerializer.SerializeToElement(obj);
    }

    // Overlay at field granularity. An explicit null is unknown, an explicit
    // empty collection is an authored empty collection, and an absent field
    // can use an independently supported source field. Do not merge partial
    // maps or silently resolve conflicting authored profiles.
    private static NativeCreatureInnateProfile Overlay(NativeCreatureInnateProfile basis, JsonElement overlay)
    {
        var x = overlay.Deserialize<NativeCreatureInnateProfile>(Json)
            ?? throw new JsonException("Expected native statblock object.");
        bool Has(string key) => overlay.TryGetProperty(key,out _);
        return basis with
        {
            AbilityScores=Has("abilityScores")?x.AbilityScores:basis.AbilityScores,
            MovementSpeeds=Has("movementSpeeds")?x.MovementSpeeds:basis.MovementSpeeds,
            SizeId=Has("sizeId")?x.SizeId:basis.SizeId,
            Senses=Has("senses")?x.Senses:basis.Senses,
            DefenseContributions=Has("defenseContributions")?x.DefenseContributions:basis.DefenseContributions,
            HitDice=Has("hitDice")?x.HitDice:basis.HitDice,
            BaseAttackBonus=Has("baseAttackBonus")?x.BaseAttackBonus:basis.BaseAttackBonus,
            ProficiencyBonus=Has("proficiencyBonus")?x.ProficiencyBonus:basis.ProficiencyBonus,
            BaseSaves=Has("baseSaves")?x.BaseSaves:basis.BaseSaves,
            ProficientSaves=Has("proficientSaves")?x.ProficientSaves:basis.ProficientSaves,
            Skills=Has("skills")?x.Skills:basis.Skills,
            Competencies=Has("competencies")?x.Competencies:basis.Competencies,
            NaturalAttacks=Has("naturalAttacks")?x.NaturalAttacks:basis.NaturalAttacks,
            Resources=Has("resources")?x.Resources:basis.Resources,
            CreatureTypeId=Has("creatureTypeId")?x.CreatureTypeId:basis.CreatureTypeId,
            ChallengeRating=Has("challengeRating")?x.ChallengeRating:basis.ChallengeRating,
            DamageDefenses=Has("damageDefenses")?x.DamageDefenses:basis.DamageDefenses,
            InnateSpells=Has("innateSpells")?x.InnateSpells:basis.InnateSpells,
            AttackDamageRiders=Has("attackDamageRiders")?x.AttackDamageRiders:basis.AttackDamageRiders,
            AttackConditionRiders=Has("attackConditionRiders")?x.AttackConditionRiders:basis.AttackConditionRiders,
            Regeneration=Has("regeneration")?x.Regeneration:basis.Regeneration
        };
    }

    internal static NativeCreatureInnateProfile? Read(NativeCatalogSnapshot catalog, string id,
        JsonElement record, JsonElement body, out NativeCreatureTypeDefaults? defaults)
    {
        defaults = null;
        bool sourceFoundation = String(record,"statBlockFoundationId") == "rule.monster-statblock-foundation" &&
            catalog.TryGetById("rule.monster-statblock-foundation",out var foundation) && foundation?.Category == "rule";
        var direct = body.EnumerateObject().Where(p => TypedKeys.Contains(p.Name,StringComparer.Ordinal) &&
            (p.Name != "senses" || p.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Null))
            .ToDictionary(p => p.Name,p => p.Value,StringComparer.Ordinal);
        bool hasProfile = Field(body,"nativeEffectiveProfile",out var profile);
        if (!sourceFoundation && direct.Count == 0 && !hasProfile && !Field(record,"parentFamilyIds",out _)) return null;
        var basis = sourceFoundation ? FromSource(catalog,id,body) : new NativeCreatureInnateProfile();
        var directJson = JsonSerializer.SerializeToElement(direct);
        var typeId = basis.CreatureTypeId;
        if (Field(directJson,"creatureTypeId",out _)) typeId = String(directJson,"creatureTypeId");
        if (hasProfile && Field(profile,"creatureTypeId",out _)) typeId = String(profile,"creatureTypeId");
        defaults = TypeDefaults(catalog,typeId);
        if (direct.Count != 0) basis = Overlay(basis,WithInheritedFaces(directJson,defaults?.HitDieFaces));
        if (hasProfile) basis = Overlay(basis,WithInheritedFaces(profile,defaults?.HitDieFaces));
        // Preserve previously reconciled source senses and explicit empty
        // or unknown overrides. For a newly authored ordinary typed block,
        // inherit only numeric sensory defaults when no field is authored.
        if (!sourceFoundation && !Field(record,"parentFamilyIds",out _) && !Field(body,"senses",out _) &&
            !(hasProfile && Field(profile,"senses",out _)) && defaults is not null)
            basis = basis with { Senses = defaults.Senses.Where(s=>s.RangeFeet is not null)
                .ToDictionary(s=>"sense."+s.Kind,s=>s.RangeFeet!.Value,StringComparer.Ordinal) };
        // The selected initial monster-statblock foundation explicitly keeps
        // the 5.x CR proficiency scale. Use the final authored CR after
        // overrides; never mix the scale with an authored native BAB field
        // or fabricate progression points. An explicit null PM remains unknown.
        if (sourceFoundation && !Field(directJson,"baseAttackBonus",out _) &&
            !(hasProfile && Field(profile,"baseAttackBonus",out _)) &&
            !Field(directJson,"proficiencyBonus",out _) && !(hasProfile && Field(profile,"proficiencyBonus",out _)))
        {
            var cr = basis.ChallengeRating;
            int? pm = cr is decimal rating && rating is >= 0 and <= 30 &&
                (rating == decimal.Truncate(rating) || rating is 0.125m or 0.25m or 0.5m)
                ? 2 + (int)Math.Floor(Math.Max(0m,rating-1m)/4m) : null;
            basis = basis with { ProficiencyBonus = pm };
        }
        return NativeCreatureFamilyCatalog.Compose(catalog,id,record,body,basis);
    }
}
