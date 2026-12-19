using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMagicInitiateReferenceTests
{
    private sealed class Owner(bool allowed) : INativeMagicInitiateSelectionAuthority
    {
        public bool Authorizes(NativeRecipientFeatScope scope, NativeMagicInitiateSelection selection) => allowed;
    }

    [Fact]
    public void CurrentActiveCatalogHasNoPublishedOptedInSource()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (!File.Exists(Path.Combine(directory.FullName, "RulesCore.slnx"))) continue;
            var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
                Path.Combine(directory.FullName, "data", "rulesets"), "first-party-001"));
            Assert.Empty(NativeMagicInitiateReference.ListSources(catalog));
            return;
        }

        throw new DirectoryNotFoundException("Rules Core checkout not found.");
    }

    [Fact]
    public void OnlyOptedInPublishedListsCanProduceAnOwnerVerifiedSelection()
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var package = Path.Combine(root, "first-party-001");
        try
        {
            Directory.CreateDirectory(Path.Combine(package, "native"));
            File.WriteAllText(Path.Combine(package, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(package, "native", "fixture.json"), """
                [
                  {"id":"class.cleric","name":"Cleric","kind":"class","definition":{"magicInitiateEligible":true,"spellcasting":{"repertoire":"explicit","spellIds":["spell.c1","spell.c2","spell.s1"]}}},
                  {"id":"class.druid","name":"Druid","kind":"class","definition":{"spellcasting":{"repertoire":"explicit","spellIds":["spell.c1","spell.c2","spell.s1"]}}},
                  {"id":"class.warlock","name":"Warlock","kind":"class","definition":{"magicInitiateEligible":true,"spellcasting":{"repertoire":"explicit","spellIds":["spell.c1","spell.c2","spell.s1"]}}},
                  {"id":"spell.c1","name":"Cantrip one","kind":"spell","level":0,"components":{"v":true},"time":[{"number":1,"unit":"action"}]},
                  {"id":"spell.c2","name":"Cantrip two","kind":"spell","level":0,"components":{"v":true},"time":[{"number":1,"unit":"action"}]},
                  {"id":"spell.c3","name":"Off-list cantrip","kind":"spell","level":0,"components":{"v":true},"time":[{"number":1,"unit":"action"}]},
                  {"id":"spell.s1","name":"Level one","kind":"spell","level":1,"components":{"v":true},"time":[{"number":1,"unit":"action"}]}
                ]
                """);
            var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            Assert.Equal("class.cleric", Assert.Single(NativeMagicInitiateReference.ListSources(catalog)).SourceId);
            var scope = new NativeRecipientFeatScope(Guid.NewGuid(), Guid.NewGuid(), 3, catalog.RulesetId, catalog.Fingerprint);
            var selection = new NativeMagicInitiateSelection("class.cleric", "wisdom", "spell.c1", "spell.c2", "spell.s1");
            NativeMagicInitiateSelectionResult Check(NativeMagicInitiateSelection choice, bool authorized = true) =>
                NativeMagicInitiateReference.Validate(catalog, scope, choice, new Owner(authorized));
            Assert.Equal(selection, Check(selection).Selection);
            Assert.Equal(scope, Check(selection).Scope);
            Assert.Equal("ineligible", Check(selection with { SourceId = "class.warlock" }).Status);
            Assert.Equal("ineligible", Check(selection with { FirstCantripId = "spell.c2" }).Status);
            Assert.Equal("ineligible", Check(selection with { FirstCantripId = "spell.c3" }).Status);
            Assert.Equal("ineligible", Check(selection with { LevelOneSpellId = "spell.c1" }).Status);
            Assert.Equal("ineligible", Check(selection with { CastingAbility = "strength" }).Status);
            Assert.Equal("unauthorized", Check(selection, false).Status);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
