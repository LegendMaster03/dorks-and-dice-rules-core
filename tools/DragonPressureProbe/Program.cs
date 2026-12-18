using RulesCore.Content;
using RulesCore.Mechanics;

// Bounded pressure probe, not a full encounter simulator. Run from checkout root.
var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve("data/rulesets", "first-party-001"));
var projector = new NativeCreatureProjector(catalog);
string[] colors = ["black", "blue", "green", "red", "white", "brass", "bronze", "copper", "gold", "silver"];
Console.WriteLine("dragon,level,target,proxyAC,proxyHP,dragonHP,dragonAC,oneRoundMelee,oneTargetBreath,fourRoundMeanHPPercent");
foreach (string color in colors)
foreach (int level in Enumerable.Range(1, 20))
{
    var dragon = projector.ProjectAtLevel("monster.dragon-" + color, level);
    if (dragon.Status != "partial") throw new InvalidOperationException("Unusable projection: " + color);
    var claw = dragon.NaturalAttackProfiles!.Single(a => a.ProfileId == "claw");
    var attack = dragon.NaturalAttackAccuracy.Single(a => a.ProfileId == "claw").Modifier;
    var breath = dragon.LevelAbilities!.SingleOrDefault(a => a.Id == "primary-breath");
    var assault = dragon.ReferenceTraits?.Any(t => t.Id == "trait.creature.dragon-rending-assault") == true;
    // Deliberately sample survivability, not spell loadouts or either class's damage.
    // Light/Bard and armored/Warlock equipment assumptions are not class defaults.
    foreach (var target in new[] { (Class: "bard", Ac: 14, Con: 2, Save: 2), (Class: "warlock", Ac: 17, Con: 3, Save: 3) })
    {
        if (!catalog.TryGetById("class." + target.Class, out var characterClass) || characterClass is null)
            throw new InvalidOperationException("Missing class: " + target.Class);
        int hitDie = characterClass.Definition.GetProperty("definition").GetProperty("hitDie").GetProperty("faces").GetInt32();
        int hp = hitDie + target.Con + (level - 1) * (hitDie / 2 + 1 + target.Con);
        int ac = target.Ac + (level >= 10 ? 2 : 0);
        int saveModifier = target.Save + (level - 1) / 4;
        double melee = Enumerable.Range(1, 20).Average(face =>
        {
            // Use ordinary hit/miss threshold, one natural-20 extra set of damage dice.
            if (face == 1 || (face != 20 && face + attack < ac)) return 0d;
            return claw.DamageDice.Sum(d => d.StaticModifier + (face == 20 ? 2 : 1) * d.Count * (d.Faces + 1) / 2d);
        }) * (assault ? 2 : 1);
        double area = breath is null ? 0 : Enumerable.Range(1, 20).Count(face => face + saveModifier < breath.SaveDc)
            / 20d * breath.DamageDice!.Value * (breath.DamageDieFaces!.Value + 1) / 2d;
        // One breath on the first turn where available; otherwise attack on all four.
        double pressure = breath is null ? 4 * melee : area + 3 * melee;
        Console.WriteLine(FormattableString.Invariant($"{color},{level},{target.Class},{ac},{hp},{dragon.Values["hit-points.maximum"].Value},{dragon.Values["ac.normal"].Value},{melee:F2},{area:F2},{100 * pressure / hp:F1}"));
    }
}
