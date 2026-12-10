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
        "skills", "competencies", "naturalAttacks", "resources", "creatureTypeId", "challengeRating"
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

    private static decimal? Challenge(JsonElement body)
    {
        if (!Field(body, "cr", out var cr)) return null;
        if (cr.ValueKind == JsonValueKind.Object && !Field(cr, "cr", out cr)) return null;
        var text = cr.ValueKind switch
        {
            JsonValueKind.String => cr.GetString(),
            JsonValueKind.Number => cr.GetRawText(),
            _ => null
        };
        if (text is null) return null;
        return text switch
        {
            "1/8" => 0.125m, "1/4" => 0.25m, "1/2" => 0.5m,
            _ => decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n)
                && n is >= 0 and <= 1000000 ? n : null
        };
    }

    private static int? NormalArmor(JsonElement body) =>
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
        bool complete = true;
        if (Field(body, "action", out var actions))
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

    // The source record is already part of the native catalog and explicitly
    // adopts the initial statblock foundation. Normalize only represented
    // fields. No inferred absence of resources, training or defenses.
    private static NativeCreatureInnateProfile FromSource(NativeCatalogSnapshot catalog, string id, JsonElement body)
    {
        var abilities = Abilities.Where(a => Integer(body,a.Short) is >= 0 and <= 1000)
            .ToDictionary(a => a.Long, a => Integer(body,a.Short)!.Value, StringComparer.Ordinal);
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
            ChallengeRating=Has("challengeRating")?x.ChallengeRating:basis.ChallengeRating
        };
    }

    internal static NativeCreatureInnateProfile? Read(NativeCatalogSnapshot catalog, string id,
        JsonElement record, JsonElement body)
    {
        bool sourceFoundation = String(record,"statBlockFoundationId") == "rule.monster-statblock-foundation" &&
            catalog.TryGetById("rule.monster-statblock-foundation",out var foundation) && foundation?.Category == "rule";
        var direct = body.EnumerateObject().Where(p => TypedKeys.Contains(p.Name,StringComparer.Ordinal) &&
            (p.Name != "senses" || p.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Null))
            .ToDictionary(p => p.Name,p => p.Value,StringComparer.Ordinal);
        bool hasProfile = Field(body,"nativeEffectiveProfile",out var profile);
        if (!sourceFoundation && direct.Count == 0 && !hasProfile) return null;
        var basis = sourceFoundation ? FromSource(catalog,id,body) : new NativeCreatureInnateProfile();
        if (direct.Count != 0) basis = Overlay(basis,JsonSerializer.SerializeToElement(direct));
        if (hasProfile) basis = Overlay(basis,profile);
        // Explicit type-derived numeric saves, proficiency progression and
        // other defaults are not invented here. Retained source values
        // override type defaults; missing native inputs remain unknown.
        return basis;
    }
}
