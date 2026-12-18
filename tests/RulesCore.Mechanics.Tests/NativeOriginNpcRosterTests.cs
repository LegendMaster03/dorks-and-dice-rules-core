using System.Text.Json;
using System.Text.RegularExpressions;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeOriginNpcRosterTests
{
    private const string Warrior = "creature-advancement.origin-npc-warrior";
    private const string MagicUser = "creature-advancement.origin-npc-magic-user";
    private static readonly string Root = FindRoot();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Lazy<NativeCatalogSnapshot> Catalog = new(() => NativeCatalogLoader.Load(
        NativeRulesetLayout.Resolve(Path.Combine(Root, "data", "rulesets"), "first-party-001")));
    private sealed record Fixture(string SourceId, string ClassId, string SourceFeature, string Pending,
        string? TalentTraitId = null, NativeOriginNpcSpellSelection? Spells = null)
    {
        public NativeOriginNpcClassSelection Selection => new(ClassId, TalentTraitId, Spells);
    }

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "RulesCore.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Rules Core checkout not found.");
    }

    private static Fixture[] Roster() => JsonSerializer.Deserialize<Fixture[]>(
        File.ReadAllText(Path.Combine(Root, "tests", "fixtures", "origin-npc-roster.json")), Json)!;

    public static IEnumerable<object[]> Candidates() =>
        Roster().Select(f => new object[] { f.SourceId });

    private static NativeOriginProposal Direct(string id) =>
        new("origin-npc-roster", NativeOriginIntent.Direct, new("rule.creature-origination", "biological"),
            [], [], [], SelectedSpeciesId: id.StartsWith("species.", StringComparison.Ordinal) ? id : null,
            SelectedAncestryId: id.StartsWith("ancestry.", StringComparison.Ordinal) ? id : null);

    [Fact]
    public void FixtureSetHasAllReviewedDistinctRolesAndDoesNotTurnClassesIntoCreatureAdvancement()
    {
        var rows = Roster();
        Assert.Equal(23, rows.Length);
        Assert.Equal(23, rows.Select(r => r.SourceId).Distinct().Count());
        Assert.Equal(17, rows.Count(r => r.ClassId == Warrior && r.Spells is null));
        var magic = rows.Where(r => r.ClassId == MagicUser).ToArray();
        Assert.Equal(6, magic.Length);
        Assert.Equal(6, magic.Select(r => string.Join(",", r.Spells!.SpellIds.Order())).Distinct().Count());
        Assert.Null(NativeCreatureAdvancement.Read(Catalog.Value, Warrior));
        Assert.Null(NativeCreatureAdvancement.Read(Catalog.Value, MagicUser));
    }

    [Theory]
    [MemberData(nameof(Candidates))]
    public void RoleUsesItsNpcClassAndAnIndependentOrigin(string sourceId)
    {
        var f = Roster().Single(r => r.SourceId == sourceId);
        var catalog = Catalog.Value;
        Assert.False(catalog.TryGetById(f.SourceId, out _));
        using var historical = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "data", "rulesets",
            "first-party-001", "working", "bestiary", f.SourceId["monster.".Length..] + ".json")));
        var sourceBody = historical.RootElement.GetProperty("definition");
        var features = new[] { "trait", "action", "bonus", "reaction", "spellcasting" }
            .Where(k => sourceBody.TryGetProperty(k, out _)).SelectMany(k => sourceBody.GetProperty(k).EnumerateArray())
            .Select(entry => entry.TryGetProperty("name", out var value) ? value.GetString() : null);
        Assert.Contains(f.SourceFeature, features);
        Assert.False(string.IsNullOrWhiteSpace(f.Pending));
        if (f.Spells is not null)
        {
            var sourceSpells = Regex.Matches(sourceBody.GetProperty("spellcasting").GetRawText(),
                @"\{@spell ([^|}]+)").Select(m => "spell." + Regex.Replace(m.Groups[1].Value.ToLowerInvariant(),
                "[^a-z0-9]+", "-").Trim('-')).ToHashSet(StringComparer.Ordinal);
            Assert.All(f.Spells.SpellIds, id => Assert.Contains(id, sourceSpells));
        }
        var owner = new NativeOriginNpcStatblockProjector(catalog);
        foreach (int level in new[] { 1, 5, 10, 20 })
        {
            var dr = owner.PreviewClassedDirect(level, Direct("ancestry.dragonborn.gold"), f.Selection);
            var dw = owner.PreviewClassedDirect(level, Direct("species.dwarf"), f.Selection);
            var dragonborn = Check(dr);
            var dwarf = Check(dw);
            Assert.Equal(level, dr.CreatureLevel);
            Assert.Equal(level, dw.CreatureLevel);
            Assert.Equal(Assert.Single(dragonborn.HitDice), Assert.Single(dwarf.HitDice));
            Assert.Equal(dragonborn.Values["hit-points.maximum"].Value + level, dwarf.Values["hit-points.maximum"].Value);
            Assert.Equal("fire", Assert.Single(dragonborn.DamageDefenses!).DamageTypeId);
            Assert.Contains(dr.OriginTraitBindings!, t => t.TraitId == "trait.breath-weapon");
            Assert.DoesNotContain(dw.OriginTraitBindings!, t => t.TraitId == "trait.breath-weapon");
            Assert.Null(dragonborn.ChallengeRating);
            Assert.Null(dragonborn.SourceCombat); // The SRD stat block was not copied into the preview.
            Assert.Empty(dragonborn.Resources); // No spell slots inferred from source or CR.
            Assert.Empty(dragonborn.RecipientSpellAccess ?? []); // No executable grant.
            if (f.TalentTraitId == "trait.npc-watchful")
                Assert.Equal(2, dragonborn.Values["skill.spot.total"].Value);
            else if (f.TalentTraitId is not null)
                Assert.Equal(f.TalentTraitId,
                    Assert.IsType<NativeOriginNpcTalentPreview>(dr.EncounterTalent).TraitId);
            if (f.Spells is null) Assert.Null(dr.ClassSpells);
            else
            {
                var casting = Assert.IsType<NativeOriginNpcClassSpellPreview>(dr.ClassSpells);
                Assert.Equal(f.Spells.CastingAbility, casting.CastingAbility);
                Assert.Equal(f.Spells.SpellIds.ToArray(), casting.Spells.Select(s => s.SpellId).ToArray());
                Assert.Equal(casting.Spells.Select(s => (s.SpellId, s.Status)),
                    dw.ClassSpells!.Spells.Select(s => (s.SpellId, s.Status)));
                Assert.Contains(casting.Spells, s => s.Status == "eligible");
                Assert.All(casting.Spells, s =>
                {
                    Assert.False(s.Executable);
                    Assert.Equal(s.Facts!.Level <= casting.MaximumSpellTier ? "eligible" : "ineligible", s.Status);
                });
                if (level == 20) Assert.All(casting.Spells, s => Assert.Equal("eligible", s.Status));
            }

            NativeEffectiveCreatureProjection Check(NativeOriginNpcStatblockPreview preview)
            {
                Assert.True(preview.Status == "preview", $"{f.SourceId}: {string.Join("; ", preview.Reasons)}");
                var stats = Assert.IsType<NativeEffectiveCreatureProjection>(preview.Statblock);
                var pool = Assert.Single(stats.HitDice);
                Assert.Equal(f.ClassId, pool.SourceId);
                Assert.Equal(level, pool.Maximum);
                Assert.Equal(f.ClassId == Warrior ? 10 : 6, pool.Faces);
                Assert.Equal(level, stats.CreatureLevel);
                return stats;
            }
        }
    }

    [Theory]
    [MemberData(nameof(Candidates))]
    public void CatalogPresetsResolveFromAuthoredDefaultsAndAllowOriginAndLevelEdits(string sourceId)
    {
        var fixture = Roster().Single(f => f.SourceId == sourceId);
        var catalog = Catalog.Value;
        string id = "npc-preset." + sourceId["monster.".Length..];
        var owner = new NativeOriginNpcPresets(catalog);
        var baseline = owner.Preview(id);
        Assert.True(baseline.Status == "preview", $"{id}: {baseline.Reason}");
        var edited = owner.Preview(id, "ancestry.dragonborn.gold", 10);
        Assert.True(edited.Status == "preview", $"{id}: {edited.Reason}");
        Assert.Equal("ancestry.dragonborn.gold", edited.OriginId);
        Assert.Equal(10, edited.Level);
        Assert.Equal(fixture.Selection.ClassId, edited.Preview!.ClassSelection!.ClassId);
        Assert.Equal(fixture.Selection.TalentTraitId, edited.Preview.ClassSelection.TalentTraitId);
        Assert.Equal(10, Assert.Single(edited.Preview.Statblock!.HitDice).Maximum);
        Assert.Contains(edited.Preview.OriginTraitBindings!, x => x.TraitId == "trait.breath-weapon");
        Assert.All(edited.Loadout!, item => Assert.False(string.IsNullOrWhiteSpace(item.Name)));
        Assert.Equal(baseline.Loadout!.ToArray(), edited.Loadout!.ToArray());
        foreach (var (weaponId, ammoId, quantity) in new[]
        {
            ("baseitem.light-crossbow", "baseitem.crossbow-bolt", 20),
            ("baseitem.hand-crossbow", "baseitem.crossbow-bolt", 20),
            ("baseitem.heavy-crossbow", "baseitem.crossbow-bolt", 20),
            ("baseitem.longbow", "baseitem.arrow", 20),
            ("baseitem.pistol", "baseitem.firearm-bullet", 10),
        })
        {
            if (edited.Loadout!.Any(item => item.ItemId == weaponId))
                Assert.Equal(quantity, Assert.Single(edited.Loadout!, item => item.ItemId == ammoId).Quantity);
        }
        var focusId = sourceId switch
        {
            "monster.archmage" or "monster.mage" => "baseitem.wand",
            "monster.druid" => "item.sprig-of-mistletoe",
            "monster.cultist-fanatic" or "monster.priest" or "monster.priest-acolyte" => "item.emblem",
            _ => null,
        };
        if (focusId is not null)
            Assert.Equal(1, Assert.Single(edited.Loadout!, item => item.ItemId == focusId).Quantity);
        Assert.False(edited.LiveCombatReady);
        Assert.NotEmpty(edited.Unmodeled!);
        if (fixture.ClassId == MagicUser)
        {
            Assert.Contains(baseline.Preview!.ClassSpells!.Spells, spell => spell.Status == "eligible");
            Assert.All(edited.Preview.ClassSpells!.Spells, spell => Assert.False(spell.Executable));
        }
        if (edited.Loadout!.Any(item => item.ItemId is "baseitem.chain-shirt" or "baseitem.chain-mail"))
        {
            Assert.True(edited.Preview.Statblock.DefenseContributions!["armor"] > 0);
            Assert.Contains("declared-armor-physical-only-training-and-shield-unresolved", edited.Preview.Reasons);
        }
    }

    [Theory]
    [InlineData("bandit-captain")]
    [InlineData("gladiator")]
    [InlineData("druid")]
    public void StuddedLeatherUsesSharedArmorMathWithoutChangingBaseOrTouch(string role)
    {
        var catalog = Catalog.Value;
        var engine = new NativeEquipmentQualifications(catalog);
        var leather = engine.ResolveOrdinaryArmorPhysical("baseitem.leather-armor", "suit", 1);
        var studded = engine.ResolveOrdinaryArmorPhysical("baseitem.studded-leather-armor", "suit", 1);
        Assert.Equal("resolved", studded.Status);
        Assert.Equal(leather.EquipmentTypeId, studded.EquipmentTypeId);
        Assert.Equal(leather.ArmorCheckPenalty - 1, studded.ArmorCheckPenalty);
        Assert.Equal(leather.SpeedAdjustmentFeet, studded.SpeedAdjustmentFeet);
        Assert.Equal(3, studded.DefenseContributions!["armor"]);
        Assert.Equal(0, studded.DefenseContributions["armor-avoidance"]);

        var owner = new NativeOriginNpcPresets(catalog);
        var baseline = owner.Preview("npc-preset.bandit", "species.elf", 5);
        var actual = owner.Preview("npc-preset." + role, "species.elf", 5);
        Assert.Equal("preview", actual.Status);
        Assert.Equal(1, Assert.Single(actual.Loadout!, item => item.ItemId == "baseitem.studded-leather-armor").Quantity);
        var before = baseline.Preview!.Statblock!.Values;
        var after = actual.Preview!.Statblock!.Values;
        foreach (var key in new[] { "ac.base", "ac.touch", "ac.touch-flat-footed", "movement.walk" })
            Assert.Equal(before[key].Value, after[key].Value);
        foreach (var key in new[] { "ac.normal", "ac.flat-footed" })
            Assert.Equal(before[key].Value + 1, after[key].Value);
    }

    [Theory]
    [InlineData("spy", "trait.npc-escape-artist", "bonus-disengage", "background.spy")]
    [InlineData("assassin", "trait.npc-ambush", "opening-weapon-advantage", null)]
    public void SpyAndAssassinPresetsReplaceSourceBlocksAndUseOneTalentAcrossBandOne(
        string role, string talent, string procedure, string? suggestedBackground)
    {
        var catalog = Catalog.Value;
        Assert.False(catalog.TryGetById("monster." + role, out _));
        var owner = new NativeOriginNpcPresets(catalog);
        Assert.Equal("preview", owner.Preview("npc-preset." + role).Status);
        foreach (var origin in new[] { "species.elf", "ancestry.dragonborn.gold" })
        foreach (var level in Enumerable.Range(1, 20))
        {
            var preview = owner.Preview("npc-preset." + role, origin, level);
            Assert.True(preview.Status == "preview", preview.Reason);
            var block = preview.Preview!;
            Assert.Equal(new NativeOriginNpcClassSelection(Warrior, talent), block.ClassSelection);
            Assert.Equal(level, Assert.Single(block.Statblock!.HitDice).Maximum);
            Assert.Empty(block.Statblock.Resources);
            Assert.Null(block.Statblock.SourceCombat);
            Assert.False(preview.LiveCombatReady);
            var selected = Assert.IsType<NativeOriginNpcTalentPreview>(block.EncounterTalent);
            Assert.Equal(talent, selected.TraitId);
            Assert.Equal(procedure, selected.Procedure);
            Assert.False(selected.Executable);
            Assert.Equal(suggestedBackground, preview.SuggestedBackgroundId);
            Assert.DoesNotContain(preview.Loadout!, item => item.ItemId.Contains("poison", StringComparison.Ordinal));
            Assert.Contains(preview.Loadout!, item => item.ItemId == "baseitem.crossbow-bolt" && item.Quantity == 20);
            var ordinary = new NativeOriginNpcStatblockProjector(catalog).PreviewClassedDirect(level, Direct(origin), new(Warrior));
            var ordinarySpot = ordinary.Statblock!.Values.GetValueOrDefault("skill.spot.total");
            var talentSpot = block.Statblock.Values.GetValueOrDefault("skill.spot.total");
            Assert.Equal(ordinarySpot, talentSpot);
        }
    }

    [Fact]
    public void EscapeAndOpeningAttackAffordancesAreDistinctAndBounded()
    {
        var owner = new NativeOriginNpcPresets(Catalog.Value);
        var spy = owner.Preview("npc-preset.spy").Preview!.EncounterTalent!;
        var assassin = owner.Preview("npc-preset.assassin").Preview!.EncounterTalent!;
        var guard = owner.Preview("npc-preset.guard").Preview!;
        Assert.Null(guard.EncounterTalent);
        Assert.True(spy.CouldOfferDisengage(true, true, true));
        Assert.False(spy.CouldOfferDisengage(false, true, true)); // another actor's turn
        Assert.False(spy.CouldOfferDisengage(true, false, true)); // budget spent
        Assert.False(spy.CouldOfferDisengage(true, true, false)); // ordinary Disengage blocked
        Assert.False(assassin.CouldOfferDisengage(true, true, true));
        Assert.Null(spy.PreviewAttackRollMode(true, false, true, false));
        Assert.Equal(NativeRollMode.Advantage, assassin.PreviewAttackRollMode(true, false, true, false));
        Assert.Null(assassin.PreviewAttackRollMode(false, false, true, false)); // later turn
        Assert.Null(assassin.PreviewAttackRollMode(true, true, true, false)); // target beat it to initiative
        Assert.Null(assassin.PreviewAttackRollMode(true, false, false, false)); // not an ordinary weapon attack
        Assert.Null(assassin.PreviewAttackRollMode(true, false, true, true)); // another attack after spending the use
        var projector = new NativeOriginNpcStatblockProjector(Catalog.Value);
        Assert.Null(projector.PreviewClassedDirect(10, Direct("species.dwarf"),
            new(MagicUser, "trait.npc-ambush")).Statblock);
    }

    [Fact]
    public void LifeExperienceRolesAreNotCreaturesAndTheirBackgroundsRemain()
    {
        var catalog = Catalog.Value;
        foreach (var id in new[] { "monster.commoner", "monster.cultist", "monster.noble" })
            Assert.False(catalog.TryGetById(id, out _));
        foreach (var id in new[] { "background.noble", "upbringing.aristocratic", "background.acolyte",
                                   "background.spy" })
            Assert.True(catalog.TryGetById(id, out _), id);
        var owner = new NativeOriginNpcPresets(catalog);
        Assert.Equal("invalid", owner.Preview("npc-preset.guard", level: 0).Status);
        Assert.Equal("invalid", owner.Preview("npc-preset.guard", originId: "monster.assassin").Status);
        Assert.Equal("unavailable", owner.Preview("monster.guard").Status);
    }

    [Fact]
    public void ClassSpellChoicesRejectWrongClassUnknownSpellsAndDuplicateSelections()
    {
        var projector = new NativeOriginNpcStatblockProjector(Catalog.Value);
        var origin = Direct("species.dwarf");
        Assert.Null(projector.PreviewClassedDirect(10, origin,
            new(Warrior, Spells: new("wisdom", ["spell.bless"]))).Statblock);
        Assert.Null(projector.PreviewClassedDirect(10, origin,
            new(MagicUser, Spells: new("wisdom", ["spell.nonexistent"]))).Statblock);
        Assert.Null(projector.PreviewClassedDirect(10, origin,
            new(MagicUser, Spells: new("wisdom", ["spell.bless", "spell.bless"]))).Statblock);
        Assert.Null(projector.PreviewClassedDirect(10, origin,
            new(MagicUser, Spells: new("strength", ["spell.bless"]))).Statblock);
        var acolyte = Roster().Single(r => r.SourceId == "monster.priest-acolyte");
        var priest = Roster().Single(r => r.SourceId == "monster.priest");
        var former = projector.PreviewClassedDirect(1, origin, acolyte.Selection);
        var latter = projector.PreviewClassedDirect(1, origin, priest.Selection);
        Assert.Contains(former.ClassSpells!.Spells, s => s.SpellId == "spell.healing-word" && s.Status == "eligible");
        Assert.Contains(latter.ClassSpells!.Spells, s => s.SpellId == "spell.spirit-guardians" && s.Reason == "spell-access-level");
    }
}
