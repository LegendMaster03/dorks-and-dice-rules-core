using Microsoft.AspNetCore.Builder;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RulesCore.Host;
using RulesCore.Content;
using Xunit;

namespace RulesCore.Host.Tests;

public sealed class NativePrivateReferenceApiTests
{
    private sealed class SiteHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(handler(request));
    }

    private static HttpResponseMessage Identity(string? source = "rules-wiki", string mode = "dorks-and-dice",
        string toolKey = "rules-core", string? userId = "u-1") =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(new
            {
                contractVersion = 1,
                toolKey,
                siteMode = mode,
                user = new { id = userId },
                privateTunnelSourceToolKey = source
            }), Encoding.UTF8, "application/json")
        };

    private sealed class TestHost : IAsyncDisposable
    {
        public WebApplication App { get; }
        public HttpClient Client { get; }
        public string Root { get; }

        private TestHost(WebApplication app, HttpClient client, string root)
        {
            App = app;
            Client = client;
            Root = root;
        }

        public static async Task<TestHost> StartAsync(HttpMessageHandler site, string surface = "PrivateOnly",
            bool foreign = false, string? referenceAccess = null, bool publicApproval = true)
        {
            var root = Path.Combine(Path.GetTempPath(), "phase3a-" + Guid.NewGuid().ToString("N"));
            var package = Path.Combine(root, "first-party-001");
            Directory.CreateDirectory(Path.Combine(package, "native"));
            Directory.CreateDirectory(Path.Combine(package, "working"));
            File.WriteAllText(Path.Combine(package, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","workingRoot":"working/","runtimeContentRoot":"native/","name":"First-party test","reviewReference":"private-marker"}""");
            File.WriteAllText(Path.Combine(package, "native", "base.json"),
                """{"id":"rule.native","name":"Native Rule","kind":"rule","description":"Approved definition"}""");
            File.WriteAllText(Path.Combine(package, "working", "unfinished.json"),
                """{"id":"rule.unfinished","name":"Unfinished Rule","kind":"rule"}""");

            var additional = new Dictionary<string, string?>();
            if (foreign)
            {
                foreach (var (id, index) in new[] { ("dnd-5e", 0), ("dnd-5-5e", 1), ("fate-condensed", 2), ("restricted-test", 3) })
                {
                    var location = NativeRulesetLayout.Resolve(root, id);
                    Directory.CreateDirectory(location.NativeDirectory);
                    File.WriteAllText(Path.Combine(root, id, "manifest.json"),
                        $$"""{"id":"{{id}}","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","workingRoot":"working/","runtimeContentRoot":"native/","name":"{{id}} test","license":"CC-BY-4.0","licenseUrl":"https://creativecommons.org/licenses/by/4.0/","attribution":"{{id}} attribution","originalSources":["https://example.org/source","file:///private/file"],"reviewReference":"private-marker"}""");
                    File.WriteAllText(Path.Combine(location.NativeDirectory, "base.json"),
                        $$"""{"id":"rule.native","name":"{{id}} rule","kind":"rule"}""");
                    additional["Rulesets:AdditionalRulesets:" + index] = id;
                    if (index == 0 && publicApproval)
                    {
                        var prefix = "RulesCore:PublicDistribution:Packages:" + id + ":";
                        additional[prefix + "Enabled"] = "true";
                        additional[prefix + "ApprovedFingerprint"] = NativeCatalogLoader.Load(location).Fingerprint;
                        additional[prefix + "RightsReviewReference"] = "TEST-FIXTURE";
                        additional[prefix + "AttributionStatement"] = "Test fixture only";
                    }
                }
            }
            var app = RulesCoreApplication.Create([], builder =>
            {
                builder.WebHost.UseUrls("http://127.0.0.1:0");
                builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RulesCore:ApiSurface"] = surface,
                    ["Rulesets:ContentRoot"] = root,
                    ["Rulesets:DefaultRuleset"] = "first-party-001",
                    ["ToolHost:BaseUrl"] = "https://site.test"
                });
                if (referenceAccess is not null)
                    additional["RulesCore:AuthenticatedReferenceAccess:AdditionalRulesetsCsv"] = referenceAccess;
                builder.Configuration.AddInMemoryCollection(additional);
            }, services =>
            {
                if (surface == "PrivateOnly")
                    services.AddHttpClient<PrivateReferenceTicketValidator>()
                        .ConfigurePrimaryHttpMessageHandler(() => site);
                else
                    services.AddHttpClient<CharacterSheetMechanicsTicketValidator>()
                        .ConfigurePrimaryHttpMessageHandler(() => site);
            });
            await app.StartAsync();
            var server = app.Services.GetRequiredService<IServer>();
            var address = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            return new TestHost(app, new HttpClient { BaseAddress = new Uri(address) }, root);
        }

        public HttpRequestMessage TicketRequest(string path, string ticket = "fresh-site-ticket",
            string introspectionPath = PrivateReferenceTicketValidator.IntrospectionPath)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Add(PrivateReferenceTicketValidator.TicketHeader, ticket);
            request.Headers.Add(PrivateReferenceTicketValidator.PathHeader, introspectionPath);
            return request;
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await App.DisposeAsync();
            Directory.Delete(Root, recursive: true);
        }
    }


    [Fact]
    public async Task FirstPartyWikiSearchExcludesInternalTraitsBeforeCountingAndPaging()
    {
        await using var host = await TestHost.StartAsync(new SiteHandler(_ => Identity()), foreign: true);
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "RulesCore.slnx")))
            root = root.Parent;
        Assert.NotNull(root);
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
            Path.Combine(root!.FullName, "data", "rulesets"), "first-party-001"));
        host.App.Services.GetRequiredService<NativeCatalogRegistry>().GetStore("first-party-001").Publish(catalog);

        const string prefix = "/api/private/rulesets/first-party-001/rules";
        async Task<JsonElement> Read(string query)
        {
            using var response = await host.Client.SendAsync(host.TicketRequest(prefix + query));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }

        var all = Enumerable.Range(0, (catalog.Count + 99) / 100)
            .SelectMany(p => catalog.Search(offset: p * 100, limit: 100).Items).ToArray();
        var firstTrait = Array.FindIndex(all, e => e.Category == "trait");
        Assert.True(firstTrait >= 0);
        var expected = all.Where(e => e.Category != "trait").ToArray();
        Assert.True(expected.Length > firstTrait);
        var offset = Math.Max(0, firstTrait - 1);
        var page = await Read("?limit=3&offset=" + offset);
        Assert.Equal(expected.Length, page.GetProperty("total").GetInt32());
        Assert.Equal(expected.Skip(offset).Take(3).Select(e => e.Id),
            page.GetProperty("rules").EnumerateArray().Select(e => e.GetProperty("id").GetString()));
        Assert.DoesNotContain(page.GetProperty("categoryFacets").EnumerateArray(),
            e => e.GetProperty("kind").GetString() == "trait");
        Assert.Equal(0, (await Read("?category=TRAIT")).GetProperty("total").GetInt32());
        Assert.Equal(0, (await Read("?q=trait.low-light-vision")).GetProperty("total").GetInt32());
        using var listResponse = await host.Client.SendAsync(host.TicketRequest("/api/private/rulesets"));
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = await listResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(expected.Length, list.GetProperty("rulesets").EnumerateArray()
            .Single(e => e.GetProperty("id").GetString() == "first-party-001")
            .GetProperty("entityCount").GetInt32());

        // Exact-ID reads and the internal snapshot still support contextual references.
        Assert.True(catalog.TryGetById("trait.low-light-vision", out _));
        using var detail = await host.Client.SendAsync(host.TicketRequest(prefix + "/trait.low-light-vision"));
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var originDetail = await detail.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(originDetail.TryGetProperty("descriptionPresentation", out _));

        // Exact equipment references supply an authored preview, not a grant.
        // Preserve the raw definition for existing mechanical/contextual readers.
        var slow = await Read("/trait.equipment.slow");
        Assert.Equal("authored-reference", slow.GetProperty("descriptionScope").GetString());
        var presentation = slow.GetProperty("descriptionPresentation");
        Assert.True(presentation.GetProperty("isResolved").GetBoolean());
        Assert.Contains("10 ft", presentation.GetProperty("text").GetString()!);
        Assert.Contains("{speedEffect.value}", slow.GetProperty("rule")
            .GetProperty("definition").GetProperty("description").GetString()!);
        Assert.False(slow.TryGetProperty("grants", out _));
        Assert.Equal(catalog.Fingerprint, slow.GetProperty("fingerprint").GetString());
        var parry = await Read("/trait.equipment.parry");
        Assert.Contains("+2 applicable AC", parry.GetProperty("descriptionPresentation")
            .GetProperty("text").GetString()!);
        var quickParry = await Read("/trait.equipment.quick-parry");
        Assert.Contains("+4", quickParry.GetProperty("descriptionPresentation")
            .GetProperty("text").GetString()!);
    }

    [Fact]
    public async Task OriginReferenceReadsUseActualExpandedSnapshotAndExactFingerprint()
    {
        await using var host = await TestHost.StartAsync(new SiteHandler(_ => Identity()), foreign: true);
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "RulesCore.slnx")))
            root = root.Parent;
        Assert.NotNull(root);
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
            Path.Combine(root!.FullName, "data", "rulesets"), "first-party-001"));
        host.App.Services.GetRequiredService<NativeCatalogRegistry>().GetStore("first-party-001").Publish(catalog);
        const string prefix = "/api/private/rulesets/first-party-001/origins/";
        var capture = Environment.GetEnvironmentVariable("ORIGIN_REFERENCE_FIXTURE_DIRECTORY");
        if (!string.IsNullOrWhiteSpace(capture)) Directory.CreateDirectory(capture);
        async Task<JsonElement> Read(string path)
        {
            using var response = await host.Client.SendAsync(host.TicketRequest(
                prefix + path + "?fingerprint=" + Uri.EscapeDataString(catalog.Fingerprint)));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(catalog.Fingerprint, body.GetProperty("fingerprint").GetString());
            Assert.Equal("first-party-001", body.GetProperty("rulesetId").GetString());
            Assert.Equal(1, body.GetProperty("contractVersion").GetInt32());
            // Optional fixture capture uses the actual authenticated HTTP envelope, not raw disk JSON.
            if (!string.IsNullOrWhiteSpace(capture))
                await File.WriteAllTextAsync(Path.Combine(capture, path.Replace('/', '-') + ".json"),
                    body.GetRawText());
            return body;
        }
        var tree = await Read("hierarchy/biological");
        Assert.True(tree.GetProperty("complete").GetBoolean());
        var dragonborn = tree.GetProperty("rows").EnumerateArray().Single(
            row => row.GetProperty("id").GetString() == "species.dragonborn");
        Assert.False(dragonborn.GetProperty("selectable").GetBoolean());
        var lineage = (await Read("source/ancestry.dragonborn.red")).GetProperty("lineage");
        Assert.Equal(new[] { "species.dragonborn", "ancestry.dragonborn.chromatic",
            "ancestry.dragonborn.red" },
            lineage.EnumerateArray().Select(x => x.GetProperty("id").GetString()).ToArray());
        var occurrence = lineage[0].GetProperty("traitOccurrences")[2];
        Assert.Equal("trait.breath-weapon", occurrence.GetProperty("canonicalTraitId").GetString());
        Assert.Equal("/traits/2", occurrence.GetProperty("path").GetString());
        Assert.Equal("leaf", occurrence.GetProperty("trait").GetProperty("originBindings")
            .GetProperty("damageType").GetProperty("lookup").GetString());
        var wood = await Read("source/ancestry.elf.wood");
        Assert.False(wood.GetProperty("effectiveProjectionAvailable").GetBoolean());
        var speed = wood.GetProperty("directReference").GetProperty("fixedValues").EnumerateArray()
            .Single(x => x.GetProperty("slot").GetString() == "walkingSpeedFeet");
        Assert.Equal(35, speed.GetProperty("value").GetInt32());
        Assert.Equal("ancestry.elf.wood", speed.GetProperty("sourceId").GetString());
        Assert.Equal(JsonValueKind.Null, (await Read("source/species.dragonborn")).GetProperty("directReference").ValueKind);
        var red = await Read("source/ancestry.dragonborn.red");
        var breath = red.GetProperty("directReference").GetProperty("candidates").EnumerateArray()
            .Single(x => x.GetProperty("sourceId").GetString() == "species.dragonborn" && x.GetProperty("path").GetString() == "/traits/2");
        Assert.Equal("fire", breath.GetProperty("authoredParameters").GetProperty("damageType").GetString());
        var methods = await Read("methods/all");
        Assert.Equal("all", methods.GetProperty("scope").GetString());
        var typeMethods = await Read("methods/creature-type.dragon");
        Assert.Equal("creature-type.dragon", typeMethods.GetProperty("scope").GetString());
        Assert.Contains(methods.GetProperty("methods").EnumerateArray(), x =>
            x.GetProperty("reference").GetProperty("methodId").GetString() == "rite-of-rebirth" &&
            x.GetProperty("stage").GetString() == "post-origination" && !x.GetProperty("createsNewIndividual").GetBoolean());
        var characteristics = await Read("hierarchy/characteristics");
        Assert.True(characteristics.GetProperty("complete").GetBoolean());
        Assert.All(characteristics.GetProperty("rows").EnumerateArray(), row =>
            Assert.Equal(JsonValueKind.Null, row.GetProperty("selectable").ValueKind));
        Assert.True((await Read("hierarchy/upbringing")).GetProperty("complete").GetBoolean());
        Assert.True((await Read("hierarchy/backgrounds")).GetProperty("complete").GetBoolean());
        Assert.True((await Read("hierarchy/construct-components")).GetProperty("complete").GetBoolean());
        var constructOptions = await Read("hierarchy/construct-options");
        Assert.True(constructOptions.GetProperty("complete").GetBoolean());
        Assert.All(constructOptions.GetProperty("rows").EnumerateArray(), row =>
            Assert.Equal(JsonValueKind.Null, row.GetProperty("selectable").ValueKind));
        using var backgroundResponse = await host.Client.SendAsync(host.TicketRequest(
            "/api/private/rulesets/first-party-001/rules/background.acolyte"));
        Assert.Equal(HttpStatusCode.OK, backgroundResponse.StatusCode);
        var backgroundEnvelope = await backgroundResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(catalog.Fingerprint, backgroundEnvelope.GetProperty("fingerprint").GetString());
        var background = backgroundEnvelope.GetProperty("rule").GetProperty("definition");
        Assert.Equal("background.acolyte", background.GetProperty("id").GetString());
        Assert.Equal("skill.insight", background.GetProperty("benefits")[0].GetProperty("skill").GetString());
        Assert.Equal(2, background.GetProperty("startingEquipment").GetProperty("items")[1]
            .GetProperty("options").GetArrayLength());
        Assert.False(backgroundEnvelope.TryGetProperty("grants", out _));
        Assert.Equal(30, wood.GetProperty("lineage")[0].GetProperty("definition").GetProperty("walkingSpeedFeet").GetInt32());
        Assert.Equal(35, wood.GetProperty("lineage")[1].GetProperty("definition").GetProperty("walkingSpeedFeet").GetInt32());
        Assert.True(wood.GetProperty("lineage")[1].GetProperty("definition").GetProperty("overridesAncestorWalkingSpeed").GetBoolean());
        var culture = (await Read("source/upbringing.elf.wood")).GetProperty("lineage");
        Assert.Equal("upbringing.elf.general", culture[0].GetProperty("id").GetString());
        Assert.False(culture[0].GetProperty("definition").GetProperty("selectable").GetBoolean());
        var reverse = await Read("trait-sources/trait.low-light-vision");
        Assert.Contains(reverse.GetProperty("sources").EnumerateArray(),
            x => x.GetProperty("sourceId").GetString() == "species.elf" &&
                x.GetProperty("path").GetString() == "/traits/0");
        var component = await Read("component/construct-component.locomotion-unit");
        Assert.Equal("locomotion", component.GetProperty("componentCategory").GetString());
        Assert.Contains(component.GetProperty("materialAssignmentOptions").EnumerateArray(),
            x => x.GetProperty("id").GetString() == "construct-material.steel");
        var componentReverse = await Read("component-sources/crafting-recipe.construct-component.locomotion-unit");
        Assert.Equal("construct-component.locomotion-unit", componentReverse.GetProperty("output").GetProperty("id").GetString());
        Assert.Contains(componentReverse.GetProperty("sources").EnumerateArray(), x =>
            x.GetProperty("sourceId").GetString() == "construct-component.locomotion-unit" &&
            x.GetProperty("relation").GetString() == "default-recipe");
        Assert.Contains(component.GetProperty("recipes").EnumerateArray(),
            x => x.GetProperty("id").GetString() == "crafting-recipe.construct-component.locomotion-unit");
        Assert.Contains((await Read("trait-sources/trait.construct.ordinary-ground-movement"))
            .GetProperty("sources").EnumerateArray(), x =>
                x.GetProperty("sourceId").GetString() == "construct-component.locomotion-unit" &&
                x.GetProperty("relation").GetString() == "construct-operational-reference");
        using var stale = await host.Client.SendAsync(host.TicketRequest(prefix + "hierarchy/biological?fingerprint=stale"));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var missing = await host.Client.SendAsync(host.TicketRequest(prefix + "source/species.missing?fingerprint=" + catalog.Fingerprint));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var foreign = await host.Client.SendAsync(host.TicketRequest(
            "/api/private/rulesets/dnd-5e/origins/hierarchy/biological?fingerprint=" + catalog.Fingerprint));
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await host.Client.GetAsync(prefix + "hierarchy/biological?fingerprint=" + catalog.Fingerprint)).StatusCode);
    }

    [Fact]
    public async Task DragonReferenceIsSnapshotBoundAndReadOnly()
    {
        await using var host = await TestHost.StartAsync(new SiteHandler(_ => Identity()), foreign: true);
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "RulesCore.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
            Path.Combine(root!.FullName, "data", "rulesets"), "first-party-001"));
        host.App.Services.GetRequiredService<NativeCatalogRegistry>().GetStore("first-party-001").Publish(catalog);
        const string route = "/api/private/rulesets/first-party-001/creature-reference/monster.dragon-gold";
        string uri = route + "?fingerprint=" + catalog.Fingerprint + "&level=7";
        using var valid = await host.Client.SendAsync(host.TicketRequest(uri));
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.True(valid.Headers.CacheControl?.NoStore);
        var data = await valid.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(4, data.GetProperty("presets").GetArrayLength());
        Assert.Equal(7, data.GetProperty("preview").GetProperty("creatureLevel").GetInt32());
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync(uri)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await host.Client.SendAsync(host.TicketRequest(
            route + "?fingerprint=stale&level=7"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Client.SendAsync(host.TicketRequest(
            uri + "&level=8"))).StatusCode);
        using var wolf = await host.Client.SendAsync(host.TicketRequest(
            "/api/private/rulesets/first-party-001/creature-reference/monster.wolf?fingerprint=" + catalog.Fingerprint));
        Assert.Equal(HttpStatusCode.OK, wolf.StatusCode);
        var wolfData = await wolf.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, wolfData.GetProperty("minimumLevel").GetInt32());
        Assert.Equal(8, wolfData.GetProperty("maximumLevel").GetInt32());
        Assert.Equal(2, wolfData.GetProperty("preview").GetProperty("creatureLevel").GetInt32());
    }

    [Fact]
    public async Task ClassReferenceCalculationsUseCurrentAuthorizedSnapshotWithoutCharacterAuthority()
    {
        await using var host = await TestHost.StartAsync(new SiteHandler(_ => Identity()), foreign: true);
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "RulesCore.slnx")))
            root = root.Parent;
        Assert.NotNull(root);
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
            Path.Combine(root!.FullName, "data", "rulesets"), "first-party-001"));
        host.App.Services.GetRequiredService<NativeCatalogRegistry>().GetStore("first-party-001").Publish(catalog);
        const string prefix = "/api/private/rulesets/first-party-001/class-reference/";
        string PathFor(string id, string inputs = "{}") => prefix + id + "?fingerprint=" +
            Uri.EscapeDataString(catalog.Fingerprint) + "&inputs=" + Uri.EscapeDataString(inputs);
        async Task<JsonElement> Read(string id, string inputs = "{}")
        {
            using var response = await host.Client.SendAsync(host.TicketRequest(PathFor(id, inputs)));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(catalog.Fingerprint, body.GetProperty("fingerprint").GetString());
            Assert.Equal(id, body.GetProperty("ruleId").GetString());
            Assert.Equal(1, body.GetProperty("contractVersion").GetInt32());
            return body.GetProperty("preview");
        }
        var bard = await Read("class.bard", """{"charismaModifier":-2}""");
        Assert.Equal("1", bard.GetProperty("facts")[0].GetProperty("value").GetString());
        Assert.Equal(20, bard.GetProperty("tables")[0].GetProperty("rows").GetArrayLength());
        var dieChart = bard.GetProperty("charts")[0];
        Assert.Equal(20, dieChart.GetProperty("series")[0].GetProperty("points").GetArrayLength());
        Assert.Equal(6, dieChart.GetProperty("series")[0].GetProperty("points")[0].GetProperty("y").GetInt32());
        Assert.Equal(2, dieChart.GetProperty("series")[1].GetProperty("points")[0].GetProperty("x").GetInt32());
        foreach (var (expression, controlKey) in new[] { ("cooking", "fusion"), ("painting", "muralism") })
        {
            var ruleId = "artistic-expression.bard." + expression;
            var below = await Read(ruleId, """{"level":9}""");
            var before = below.GetProperty("controls").EnumerateArray().Single(c => c.GetProperty("key").GetString() == controlKey);
            Assert.True(before.GetProperty("disabled").GetBoolean());
            Assert.Contains("Bard level 10", before.GetProperty("help").GetString()!);
            Assert.Contains("Competency 1", before.GetProperty("help").GetString()!);
            var at = await Read(ruleId, """{"level":10}""");
            var enabled = at.GetProperty("controls").EnumerateArray().Single(c => c.GetProperty("key").GetString() == controlKey);
            Assert.False(enabled.GetProperty("disabled").GetBoolean());
            Assert.Equal(before.GetProperty("help").GetString(), enabled.GetProperty("help").GetString());
        }
        var cooking = await Read("artistic-expression.bard.cooking", """{"level":10,"charismaModifier":4}""");
        Assert.Equal("4", cooking.GetProperty("facts")[0].GetProperty("value").GetString());
        Assert.Equal("d10", cooking.GetProperty("facts")[1].GetProperty("value").GetString());
        var flavors = cooking.GetProperty("groups")[0].GetProperty("cards").EnumerateArray().ToArray();
        Assert.Equal(Enum.GetValues<RulesCore.Mechanics.NativeBardFlavor>().Length, flavors.Length);
        var sweet = flavors.Single(card => card.GetProperty("title").GetString() == "Sweet");
        Assert.Contains(sweet.GetProperty("facts").EnumerateArray(), fact =>
            fact.GetProperty("label").GetString() == "Temporary hit points" &&
            fact.GetProperty("value").GetString() == "5–14");
        var sour = flavors.Single(card => card.GetProperty("title").GetString() == "Sour");
        Assert.Contains(sour.GetProperty("facts").EnumerateArray(), fact => fact.GetProperty("value").GetString() == "d10");
        var mixed = await Read("artistic-expression.bard.cooking",
            """{"level":10,"charismaModifier":3,"fusion":true,"portion0":0,"portion1":1,"portion2":4}""");
        var mixedCards = mixed.GetProperty("groups")[1].GetProperty("cards").EnumerateArray().ToArray();
        Assert.Equal(3, mixedCards.Length);
        Assert.Equal(new[] { "Bitter", "Salty", "Umami" }, mixedCards.Select(card =>
            card.GetProperty("facts")[0].GetProperty("value").GetString()).ToArray());
        var uniform = await Read("artistic-expression.bard.cooking",
            """{"level":1,"charismaModifier":2,"fusion":true,"batchFlavor":3,"portion0":0}""");
        Assert.All(uniform.GetProperty("groups")[1].GetProperty("cards").EnumerateArray(), card =>
            Assert.Equal("Sweet", card.GetProperty("facts")[0].GetProperty("value").GetString()));
        var singing = await Read("artistic-expression.bard.singing", """{"level":9}""");
        Assert.Equal("9", singing.GetProperty("facts")[0].GetProperty("value").GetString());
        var songs = singing.GetProperty("groups")[0].GetProperty("cards").EnumerateArray().ToArray();
        var fascinate = songs.Single(card => card.GetProperty("title").GetString() == "Fascinate");
        Assert.Equal("fascinate", fascinate.GetProperty("activityId").GetString());
        Assert.Contains(fascinate.GetProperty("facts").EnumerateArray(), fact =>
            fact.GetProperty("label").GetString() == "Maximum rounds" && fact.GetProperty("value").GetString() == "9");
        var painting = await Read("artistic-expression.bard.painting",
            """{"level":10,"muralism":true,"reservedSquareFeet":25,"widthFeet":2,"heightFeet":3,"depthFeet":4}""");
        Assert.Equal("150", painting.GetProperty("facts")[0].GetProperty("value").GetString());
        Assert.Equal("125", painting.GetProperty("facts")[1].GetProperty("value").GetString());
        Assert.Equal(125, painting.GetProperty("meters")[0].GetProperty("value").GetInt32());
        Assert.Equal(150, painting.GetProperty("meters")[0].GetProperty("maximum").GetInt32());
        Assert.True(painting.GetProperty("tables")[0].GetProperty("detailOnly").GetBoolean());
        var sizes = painting.GetProperty("sizeComparisons")[0].GetProperty("sizes").EnumerateArray().ToArray();
        Assert.Equal(Enum.GetValues<RulesCore.Mechanics.NativePaintingSizePreset>().Length, sizes.Length);
        Assert.Equal(2.5m, sizes[0].GetProperty("width").GetDecimal());
        Assert.True(sizes[0].GetProperty("geometryEligible").GetBoolean());
        Assert.Equal("12", painting.GetProperty("facts")[3].GetProperty("value").GetString());
        var early = await Read("artistic-expression.bard.painting", """{"level":1,"muralism":true}""");
        Assert.Equal("10", early.GetProperty("facts")[0].GetProperty("value").GetString());
        Assert.Equal(JsonValueKind.Null, (await Read("class.warlock")).ValueKind);
        var earlyFiend = await Read("patron.warlock.fiend", """{"level":7}""");
        Assert.Equal("Available at Warlock level 8.", earlyFiend.GetProperty("availabilityMessage").GetString());
        var firstFiend = await Read("patron.warlock.fiend", """{"level":8}""");
        Assert.False(firstFiend.TryGetProperty("availabilityMessage", out var firstMessage) && firstMessage.ValueKind != JsonValueKind.Null);
        Assert.Contains(earlyFiend.GetProperty("facts").EnumerateArray(), fact =>
            fact.GetProperty("label").GetString() == "Uses" &&
            fact.GetProperty("value").GetString() == "Not yet available");
        var fiend = await Read("patron.warlock.fiend", """{"level":13}""");
        Assert.Contains(fiend.GetProperty("facts").EnumerateArray(), fact =>
            fact.GetProperty("label").GetString() == "Fire damage per qualifying hit" &&
            fact.GetProperty("value").GetString() == "2d6");
        var blade = await Read("pact.warlock.blade", """{"level":5}""");
        Assert.Contains(blade.GetProperty("facts").EnumerateArray(), fact =>
            fact.GetProperty("label").GetString() == "Attacks" && fact.GetProperty("value").GetString() == "2");
        var earlyTome = await Read("pact.warlock.tome", """{"level":4}""");
        Assert.All(earlyTome.GetProperty("groups")[0].GetProperty("cards").EnumerateArray(), card =>
            Assert.Contains(card.GetProperty("facts").EnumerateArray(), fact =>
                fact.GetProperty("label").GetString() == "Independent uses" &&
                fact.GetProperty("value").GetString() == "Not yet available"));
        var tome = await Read("pact.warlock.tome", """{"level":5}""");
        Assert.Equal(3, tome.GetProperty("groups")[0].GetProperty("cards").GetArrayLength());
        var talisman = await Read("pact.warlock.talisman", """{"level":13}""");
        Assert.Equal("5", talisman.GetProperty("facts")[0].GetProperty("value").GetString());
        var protection = await Read("invocation.protection-of-the-talisman", """{"level":6}""");
        Assert.Equal("Not yet available", protection.GetProperty("facts")[0].GetProperty("value").GetString());
        var bond = await Read("invocation.bond-of-the-talisman", """{"level":12}""");
        Assert.Equal("4", bond.GetProperty("facts")[0].GetProperty("value").GetString());
        // The newly published specialization records and linked feature IDs
        // are independently resolvable without adding a preview implementation.
        foreach (var (expressionId, specializationIds) in new[]
        {
            ("artistic-expression.bard.painting", new[] { "quadratura", "cubism", "futurism", "thinner" }),
            ("artistic-expression.bard.singing", new[] { "chanting", "throat-singing", "a-cappella" })
        })
        {
            async Task<JsonElement> Rule(string id)
            {
                using var response = await host.Client.SendAsync(host.TicketRequest(
                    "/api/private/rulesets/first-party-001/rules/" + id));
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                var envelope = await response.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Equal(catalog.Fingerprint, envelope.GetProperty("fingerprint").GetString());
                return envelope.GetProperty("rule").GetProperty("definition");
            }
            var expression = await Rule(expressionId);
            foreach (var suffix in specializationIds)
            {
                var id = "artistic-specialization.bard." + suffix;
                Assert.Contains(expression.GetProperty("specializationIds").EnumerateArray(), value => value.GetString() == id);
                var specialization = await Rule(id);
                Assert.Equal(expressionId, specialization.GetProperty("parentExpression").GetString());
                var improvement = specialization.GetProperty("progression").EnumerateArray()
                    .Single(row => row.GetProperty("bardLevel").GetInt32() == 6);
                foreach (var reference in improvement.GetProperty("featureIds").EnumerateArray())
                {
                    var feature = await Rule(reference.GetString()!);
                    Assert.Equal(id, feature.GetProperty("parentSpecialization").GetString());
                    Assert.Equal(6, feature.GetProperty("minimumBardLevel").GetInt32());
                }
            }
        }
        foreach (var invalid in new[] { """{"level":21}""", """{"level":2,"level":3}""",
                     """{"level":"2"}""", """{"characterId":"x"}""", """{"widthFeet":0}""" })
        {
            using var bad = await host.Client.SendAsync(host.TicketRequest(PathFor("artistic-expression.bard.painting", invalid)));
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }
        using var stale = await host.Client.SendAsync(host.TicketRequest(prefix + "class.bard?fingerprint=stale"));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var unknown = await host.Client.SendAsync(host.TicketRequest(PathFor("class.missing")));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        using var foreign = await host.Client.SendAsync(host.TicketRequest(
            "/api/private/rulesets/dnd-5e/class-reference/class.bard?fingerprint=" + catalog.Fingerprint));
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var unauthenticated = await host.Client.GetAsync(PathFor("class.bard"));
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
    }

    [Fact]
    public async Task AuthoredClassReferenceFollowsRealCatalogPublicationWithoutChangingHostCode()
    {
        await using var host = await TestHost.StartAsync(new SiteHandler(_ => Identity()));
        var directory = Path.Combine(host.Root, "first-party-001", "native");
        var classPath = Path.Combine(directory, "fixture-class.json");
        var pactPath = Path.Combine(directory, "fixture-option.json");
        void Write(int first, int second, string name)
        {
            File.WriteAllText(classPath, JsonSerializer.Serialize(new
            {
                id = "class.fixture", name = "Fixture class", kind = "class",
                definition = new { progression = new[] {
                    new { level = 1, proficiencyBonus = first }, new { level = 2, proficiencyBonus = second } } }
            }));
            File.WriteAllText(pactPath, JsonSerializer.Serialize(new
            {
                id = "pact.fixture", name, kind = "pact", parentClass = "class.fixture",
                referenceMechanics = new { title = name, resource = new { progressionField = "proficiencyBonus", recovery = "Long Rest" } }
            }));
        }
        NativeCatalogSnapshot Publish()
        {
            var snapshot = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(host.Root, "first-party-001"));
            host.App.Services.GetRequiredService<NativeCatalogRegistry>().GetStore("first-party-001").Publish(snapshot);
            return snapshot;
        }
        string PathFor(string fingerprint) => "/api/private/rulesets/first-party-001/class-reference/pact.fixture?fingerprint=" +
            Uri.EscapeDataString(fingerprint) + "&inputs=" + Uri.EscapeDataString("""{"level":2}""");
        async Task<JsonElement> Read(NativeCatalogSnapshot snapshot)
        {
            using var response = await host.Client.SendAsync(host.TicketRequest(PathFor(snapshot.Fingerprint)));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("preview");
        }
        Write(2, 3, "Initial fixture");
        var original = Publish();
        var initial = await Read(original);
        Assert.Equal("Initial fixture", initial.GetProperty("title").GetString());
        Assert.Equal("3", initial.GetProperty("facts")[0].GetProperty("value").GetString());
        Write(7, 9, "Revised fixture");
        var revised = Publish();
        Assert.NotEqual(original.Fingerprint, revised.Fingerprint);
        using var stale = await host.Client.SendAsync(host.TicketRequest(PathFor(original.Fingerprint)));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var updated = await Read(revised);
        Assert.Equal("Revised fixture", updated.GetProperty("title").GetString());
        Assert.Equal("9", updated.GetProperty("facts")[0].GetProperty("value").GetString());
        // Malformed nested reference rows must fail closed, not raise an
        // unhandled JSON property-access exception in the request pipeline.
        File.WriteAllText(pactPath, """{"id":"pact.fixture","name":"Invalid fixture","kind":"pact","parentClass":"class.fixture","referenceMechanics":{"title":"Invalid","progression":[5],"columns":["Level","Amount"]}}""");
        var malformed = Publish();
        using var invalid = await host.Client.SendAsync(host.TicketRequest(PathFor(malformed.Fingerprint)));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        File.Delete(pactPath);
        var removed = Publish();
        using var absent = await host.Client.SendAsync(host.TicketRequest(PathFor(removed.Fingerprint)));
        Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
    }

    [Fact]
    public async Task OriginReferenceFamiliesFailRatherThanTruncate()
    {
        await using var host = await TestHost.StartAsync(new SiteHandler(_ => Identity()));
        var directory = Path.Combine(host.Root, "first-party-001", "native");
        for (var i = 0; i < 257; i++)
            File.WriteAllText(Path.Combine(directory, $"upbringing-{i}.json"), JsonSerializer.Serialize(new
            {
                id = $"upbringing.fixture-{i}", name = $"Fixture {i}",
                kind = "upbringing", selectable = true
            }));
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(host.Root, "first-party-001"));
        host.App.Services.GetRequiredService<NativeCatalogRegistry>().GetStore("first-party-001").Publish(catalog);
        var path = "/api/private/rulesets/first-party-001/origins/hierarchy/upbringing?fingerprint=" + catalog.Fingerprint;
        using var response = await host.Client.SendAsync(host.TicketRequest(path));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("origin_reference_family_limit",
            (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
        using var duplicate = await host.Client.SendAsync(host.TicketRequest(path + "&fingerprint=" + catalog.Fingerprint));
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
    }

    [Fact]
    public async Task PrivateReadsUseRedeemedIdentityAndOnlyNativeSnapshot()
    {
        var calls = 0;
        await using var host = await TestHost.StartAsync(new SiteHandler(request =>
        {
            calls++;
            Assert.Equal("/tool-host/registrations/rules-core/api/introspect", request.RequestUri!.AbsolutePath);
            Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
            Assert.Equal("fresh-site-ticket", request.Headers.Authorization.Parameter);
            return Identity();
        }));
        using var listResponse = await host.Client.SendAsync(host.TicketRequest("/api/private/rulesets"));
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = (await listResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("rulesets")[0];
        Assert.Equal(1, list.GetProperty("entityCount").GetInt32());
        var metadata = list.GetProperty("metadata");
        Assert.Equal("first-party-001", metadata.GetProperty("rulesetId").GetString());
        Assert.Equal("First-party test", metadata.GetProperty("displayName").GetString());
        Assert.Equal(JsonValueKind.Null, metadata.GetProperty("licenseIdentifier").ValueKind);
        Assert.DoesNotContain("private-marker", list.ToString());
        var fingerprint = list.GetProperty("fingerprint").GetString();

        using var browseResponse = await host.Client.SendAsync(host.TicketRequest(
            "/api/private/rulesets/first-party-001/rules?q=NATIVE&category=rule&limit=10&offset=0"));
        Assert.Equal(HttpStatusCode.OK, browseResponse.StatusCode);
        var browse = await browseResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, browse.GetProperty("total").GetInt32());
        Assert.Equal(fingerprint, browse.GetProperty("fingerprint").GetString());
        Assert.Equal("rule.native", browse.GetProperty("rules")[0].GetProperty("id").GetString());
        Assert.Equal("rule", browse.GetProperty("categoryFacets")[0].GetProperty("kind").GetString());
        Assert.DoesNotContain("unfinished", browse.ToString(), StringComparison.OrdinalIgnoreCase);

        using var detailResponse = await host.Client.SendAsync(host.TicketRequest(
            "/api/private/rulesets/first-party-001/rules/rule.native"));
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var detail = await detailResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(fingerprint, detail.GetProperty("fingerprint").GetString());
        Assert.Equal("Approved definition", detail.GetProperty("rule").GetProperty("definition")
            .GetProperty("description").GetString());
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task WikiReadsOnlyFirstPartyAndIndependentlyApprovedForeignPackages()
    {
        await using var host = await TestHost.StartAsync(new SiteHandler(_ => Identity()), foreign: true);
        using var listing = await host.Client.SendAsync(host.TicketRequest("/api/private/rulesets"));
        Assert.Equal(HttpStatusCode.OK, listing.StatusCode);
        var body = await listing.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "dnd-5e", "first-party-001" },
            body.GetProperty("rulesets").EnumerateArray().Select(item => item.GetProperty("id").GetString()).ToArray());
        var foreignMetadata = body.GetProperty("rulesets")[0].GetProperty("metadata");
        Assert.Equal("dnd-5e", foreignMetadata.GetProperty("rulesetId").GetString());
        Assert.Equal("dnd-5e attribution", foreignMetadata.GetProperty("attributionStatement").GetString());
        Assert.Equal("CC-BY-4.0", foreignMetadata.GetProperty("licenseIdentifier").GetString());
        Assert.Equal("https://creativecommons.org/licenses/by/4.0/", foreignMetadata.GetProperty("licenseUrl").GetString());
        Assert.Single(foreignMetadata.GetProperty("originalSources").EnumerateArray());
        Assert.DoesNotContain("private-marker", body.ToString());
        Assert.DoesNotContain("dnd-5-5e", body.ToString());
        Assert.DoesNotContain("TEST-FIXTURE", body.ToString());
        using var detail = await host.Client.SendAsync(host.TicketRequest("/api/private/rulesets/dnd-5e/rules/rule.native"));
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var rule = await detail.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("dnd-5e rule", rule.GetProperty("rule").GetProperty("name").GetString());
        using var denied = await host.Client.SendAsync(host.TicketRequest("/api/private/rulesets/dnd-5-5e/rules/rule.native"));
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
    }

    [Theory]
    [InlineData("PrivateOnly", "/api/private/rulesets")]
    [InlineData("PublicOnly", "/api/consumer/v1/rulesets")]
    public async Task ExplicitAuthenticatedReferenceAccessDoesNotApprovePublication(string surface, string route)
    {
        await using var host = await TestHost.StartAsync(
            new SiteHandler(_ => Identity(source: surface == "PrivateOnly" ? "rules-wiki" : null)),
            surface, foreign: true, referenceAccess: "dnd-5e,dnd-5-5e,fate-condensed", publicApproval: false);
        using var listing = await host.Client.SendAsync(host.TicketRequest(route));
        Assert.Equal(HttpStatusCode.OK, listing.StatusCode);
        var body = await listing.Content.ReadFromJsonAsync<JsonElement>();
        var descriptors = body.GetProperty("rulesets").EnumerateArray().ToArray();
        Assert.Equal(new[] { "dnd-5-5e", "dnd-5e", "fate-condensed", "first-party-001" },
            descriptors.Select(item => item.GetProperty("id").GetString()).ToArray());
        foreach (var descriptor in descriptors)
        {
            var id = descriptor.GetProperty("id").GetString();
            var fingerprint = descriptor.GetProperty("fingerprint").GetString();
            using var page = await host.Client.SendAsync(host.TicketRequest($"{route}/{id}/rules"));
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            var search = await page.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(id, search.GetProperty("rulesetId").GetString());
            Assert.Equal(fingerprint, search.GetProperty("fingerprint").GetString());
            using var result = await host.Client.SendAsync(host.TicketRequest($"{route}/{id}/rules/rule.native"));
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            var detail = await result.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(id, detail.GetProperty("rulesetId").GetString());
            Assert.Equal(fingerprint, detail.GetProperty("fingerprint").GetString());
            Assert.Equal(id == "first-party-001" ? "Native Rule" : $"{id} rule",
                detail.GetProperty("rule").GetProperty("name").GetString());
            Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync($"{route}/{id}/rules")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync($"{route}/{id}/rules/rule.native")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync($"/api/rulesets/{id}/rules")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync($"/api/rulesets/{id}/rules/rule.native")).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync(route)).StatusCode);
        Assert.True(host.App.Services.GetRequiredService<NativeCatalogRegistry>().GetStore("restricted-test").Current().IsReady);
        foreach (var id in new[] { "restricted-test", "unknown" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await host.Client.SendAsync(host.TicketRequest($"{route}/{id}/rules"))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await host.Client.SendAsync(host.TicketRequest($"{route}/{id}/rules/rule.native"))).StatusCode);
        }
        if (surface == "PublicOnly")
        {
            var anonymous = await host.Client.GetFromJsonAsync<JsonElement>("/api/rulesets");
            Assert.Empty(anonymous.GetProperty("rulesets").EnumerateArray());
        }
        else
            Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/api/rulesets")).StatusCode);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("dnd-5e,")]
    [InlineData("dnd-5e,dnd-5e")]
    [InlineData("first-party-001")]
    [InlineData("DND-5E")]
    public void MalformedReferenceAllowlistFailsClosed(string csv)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RulesCore:AuthenticatedReferenceAccess:AdditionalRulesetsCsv"] = csv
        }).Build();
        Assert.Throws<ArgumentException>(() => new NativeReferenceAccessPolicy(configuration));
    }

    [Theory]
    [InlineData("different-tool", "dorks-and-dice", HttpStatusCode.Forbidden)]
    [InlineData("", "dorks-and-dice", HttpStatusCode.Forbidden)]
    [InlineData("rules-wiki", "development", HttpStatusCode.Forbidden)]
    public async Task IncorrectPrivateProvenanceOrModeIsDenied(string source, string mode, HttpStatusCode expected)
    {
        await using var host = await TestHost.StartAsync(new SiteHandler(_ => Identity(source, mode)));
        using var response = await host.Client.SendAsync(host.TicketRequest("/api/private/rulesets"));
        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task BadAndMissingTicketsFailClosedAndHealthStaysAvailable()
    {
        await using var host = await TestHost.StartAsync(new SiteHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync("/api/private/rulesets")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await host.Client.SendAsync(host.TicketRequest("/api/private/rulesets"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.SendAsync(host.TicketRequest(
            "/api/private/rulesets", introspectionPath: "/tool-host/registrations/other/api/introspect"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/ready")).StatusCode);
    }

    [Fact]
    public async Task PublicIngressDoesNotMapPrivateApi()
    {
        await using var host = await TestHost.StartAsync(new SiteHandler(_ => Identity()), "PublicOnly");
        Assert.Equal(HttpStatusCode.NotFound,
            (await host.Client.SendAsync(host.TicketRequest("/api/private/rulesets"))).StatusCode);
    }

    [Theory]
    [InlineData("/api/private/rulesets/first-party-001/rules?limit=101", HttpStatusCode.BadRequest)]
    [InlineData("/api/private/rulesets/first-party-001/rules?limit=0", HttpStatusCode.BadRequest)]
    [InlineData("/api/private/rulesets/first-party-001/rules?offset=-1", HttpStatusCode.BadRequest)]
    [InlineData("/api/private/rulesets/first-party-001/rules?limit=2&limit=3", HttpStatusCode.BadRequest)]
    [InlineData("/api/private/rulesets/first-party-001/rules/rule.missing", HttpStatusCode.NotFound)]
    [InlineData("/api/private/rulesets/unknown/rules", HttpStatusCode.NotFound)]
    public async Task InvalidOrMissingRecordsAreBounded(string path, HttpStatusCode expected)
    {
        await using var host = await TestHost.StartAsync(new SiteHandler(_ => Identity()));
        Assert.Equal(expected, (await host.Client.SendAsync(host.TicketRequest(path))).StatusCode);
    }
    [Fact]
    public async Task ForgedSourceHeaderCanNotReplaceSiteIssuedProvenance()
    {
        await using var host = await TestHost.StartAsync(new SiteHandler(_ => Identity(source: "other-tool")));
        using var request = host.TicketRequest("/api/private/rulesets");
        request.Headers.TryAddWithoutValidation("X-Dorks-Tool-Private-Tunnel-Source", "rules-wiki");
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task WrongTargetOrMissingStableUserIsDenied()
    {
        await using var wrongTarget = await TestHost.StartAsync(new SiteHandler(_ => Identity(toolKey: "character-sheet")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await wrongTarget.Client.SendAsync(
            wrongTarget.TicketRequest("/api/private/rulesets"))).StatusCode);
        await using var missingUser = await TestHost.StartAsync(new SiteHandler(_ => Identity(userId: null)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await missingUser.Client.SendAsync(
            missingUser.TicketRequest("/api/private/rulesets"))).StatusCode);
    }

    [Fact]
    public async Task MissingCatalogFailsClosedAfterAuthentication()
    {
        await using var host = await TestHost.StartAsync(new SiteHandler(_ => Identity()));
        host.App.Services.GetRequiredService<RulesCore.Content.NativeCatalogStore>()
            .MarkUnavailable("native_content_invalid");
        using var response = await host.Client.SendAsync(host.TicketRequest("/api/private/rulesets"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.DoesNotContain(host.Root, await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await host.Client.GetAsync("/ready")).StatusCode);
    }

}
