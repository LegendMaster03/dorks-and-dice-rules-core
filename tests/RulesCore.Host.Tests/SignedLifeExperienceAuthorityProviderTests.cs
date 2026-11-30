using System.Security.Cryptography;
using System.Text.Json;
using RulesCore.Content;
using RulesCore.Host;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Host.Tests;

public sealed class SignedLifeExperienceAuthorityProviderTests
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static NativeCatalogSnapshot Catalog()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var root = Path.Combine(directory.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "rules", "creature-origination.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            directory = directory.Parent;
        }
        throw new InvalidOperationException("First-party native ruleset missing.");
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeSeconds(1800000000);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task AuthenticatedPersistedProposalIsRevisionBoundAndDoesNotAuthorizeMissingContent(long originRevision)
    {
        var snapshot = Catalog();
        var store = new NativeCatalogStore(snapshot.RulesetId);
        store.Publish(snapshot);
        var key = RandomNumberGenerator.GetBytes(32);
        var clock = new FixedClock();
        var provider = new SignedLifeExperienceAuthorityProvider(store, key, clock);
        var actor = Guid.NewGuid();
        var character = Guid.NewGuid();
        var proposal = new NativeLifeExperienceProposal("upbringing.elf.wood", "background.sage");
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var payload = new SignedLifeExperienceAuthorityProvider.EvidencePayload(
            SignedLifeExperienceAuthorityProvider.Purpose, actor, character, 7, originRevision,
            snapshot.RulesetId, snapshot.Fingerprint, Guid.NewGuid(), Guid.NewGuid(),
            proposal, now, now + 120);
        LifeExperienceSignedEvidence Sign(SignedLifeExperienceAuthorityProvider.EvidencePayload value)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(value, Wire);
            return new(Convert.ToBase64String(bytes), Convert.ToHexStringLower(HMACSHA256.HashData(key, bytes)));
        }
        var request = new NativeLifeExperienceEndpoints.VerifiedRequest(character, originRevision,
            snapshot.RulesetId, snapshot.Fingerprint, proposal, 7, Sign(payload));
        var verified = await provider.VerifyAsync(actor, request, default);
        Assert.NotNull(verified);
        Assert.Equal(7L, verified.CharacterRevision);
        Assert.Equal(originRevision, verified.OriginRevision);
        Assert.Equal(3, verified.Authorization.SourceOccurrenceIds.Count);
        Assert.Equal(3, verified.Authorization.SourceOccurrenceIds.Values.Distinct().Count());
        Assert.Contains("upbringing.elf.general", verified.Authorization.SourceOccurrenceIds.Keys);
        var same = await provider.VerifyAsync(actor, request, default);
        Assert.Equal(verified.Authorization.SourceOccurrenceIds["upbringing.elf.general"],
            same!.Authorization.SourceOccurrenceIds["upbringing.elf.general"]);
        var result = new NativeLifeExperienceResolver(snapshot).Resolve(proposal, verified.Authorization);
        Assert.Null(result.EarnedProjection);
        Assert.Contains(result.Issues, issue => issue.Code == "starting-item-unverified");
        Assert.Null(await provider.VerifyAsync(Guid.NewGuid(), request, default));
        Assert.Null(await provider.VerifyAsync(actor, request with { CharacterId = Guid.NewGuid() }, default));
        Assert.Null(await provider.VerifyAsync(actor, request with { CharacterRevision = 8 }, default));
        Assert.Null(await provider.VerifyAsync(actor, request with { OriginRevision = originRevision + 1 }, default));
        Assert.Null(await provider.VerifyAsync(actor, request with { Fingerprint = "stale" }, default));
        Assert.Null(await provider.VerifyAsync(actor, request with { Proposal = proposal with { BackgroundId = "background.criminal" } }, default));
        Assert.Null(await provider.VerifyAsync(actor, request with { AuthorityEvidence = null }, default));
        Assert.Null(await provider.VerifyAsync(actor, request with { AuthorityEvidence = request.AuthorityEvidence! with { Signature = new string('0', 64) } }, default));
        Assert.Null(await provider.VerifyAsync(actor, request with { AuthorityEvidence = Sign(payload with { IssuedAt = now - 121, ExpiresAt = now - 1 }) }, default));
        Assert.Null(await provider.VerifyAsync(actor, request with { AuthorityEvidence = Sign(payload with { Purpose = "other-operation" }) }, default));
    }


    [Theory]
    [InlineData("background.sage", "skill.perception", "cooking", false, 5)]
    [InlineData("background.criminal", "skill.stealth", "thieves-tools", true, 3)]
    public async Task StreetRaisedPairPreservesNativeCandidateBenefitsAndWithholdsEarnedGrants(
        string backgroundId, string skill, string competency, bool duplicates, int itemCount)
    {
        var snapshot = Catalog();
        var store = new NativeCatalogStore(snapshot.RulesetId);
        store.Publish(snapshot);
        var key = RandomNumberGenerator.GetBytes(32);
        var clock = new FixedClock();
        var provider = new SignedLifeExperienceAuthorityProvider(store, key, clock);
        var actor = Guid.NewGuid();
        var character = Guid.NewGuid();
        var choices = new Dictionary<string, IReadOnlyList<string>>
        {
            ["upbringing.street-raised/street-raised-formative-skill"] = [skill],
            ["upbringing.street-raised/street-raised-community-competency"] = [competency],
            // These are proposed open language selections, not published or
            // independently verified language identities.
            ["upbringing.street-raised/street-raised-community-language"] = ["language.common"]
        };
        if (!duplicates) choices["background.sage/sage-learned-language"] = ["language.elvish"];
        var proposal = new NativeLifeExperienceProposal("upbringing.street-raised", backgroundId, choices);
        var resolver = new NativeLifeExperienceResolver(snapshot);
        var discovered = resolver.Resolve(proposal);
        foreach (var choice in discovered.Choices.Where(c => c.Kind == "equipment-type"))
            choices[choice.Key] = choice.OptionIds.Take(choice.Count).ToArray();
        discovered = resolver.Resolve(proposal);
        if (duplicates)
        {
            var duplicateSkill = Assert.Single(discovered.Choices, c => c.Kind == "duplicate-skill");
            var duplicateTool = Assert.Single(discovered.Choices, c => c.Kind == "duplicate-tool");
            Assert.DoesNotContain("skill.stealth", duplicateSkill.OptionIds);
            Assert.DoesNotContain("equipment.tool.thieves-tools", duplicateTool.OptionIds);
            choices[duplicateSkill.Key] = [duplicateSkill.OptionIds[0]];
            choices[duplicateTool.Key] = [duplicateTool.OptionIds[0]];
        }
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var payload = new SignedLifeExperienceAuthorityProvider.EvidencePayload(
            SignedLifeExperienceAuthorityProvider.Purpose, actor, character, 7, 0,
            snapshot.RulesetId, snapshot.Fingerprint, Guid.NewGuid(), Guid.NewGuid(), proposal, now, now + 120);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, Wire);
        var proof = new LifeExperienceSignedEvidence(Convert.ToBase64String(bytes),
            Convert.ToHexStringLower(HMACSHA256.HashData(key, bytes)));
        var verified = await provider.VerifyAsync(actor, new(character, 0, snapshot.RulesetId,
            snapshot.Fingerprint, proposal, 7, proof), default);
        Assert.NotNull(verified);
        var result = resolver.Resolve(proposal, verified.Authorization);
        Assert.NotEqual("invalid", result.Status);
        Assert.Null(result.EarnedProjection);
        Assert.Equal(itemCount, result.StartingItems.Count);
        Assert.All(result.StartingItems, item => Assert.Null(item.VerifiedItemId));
        Assert.Contains(result.Issues, issue => issue.Code == "starting-item-unverified");
        Assert.Contains(result.Issues, issue => issue.Code == "language-choice-unverified");
        Assert.All(result.CandidateGrants, grant =>
            Assert.Equal(verified.Authorization.SourceOccurrenceIds[grant.SourceId], grant.OccurrenceId));
        Assert.All(result.CandidateGrants.Where(g => g.Kind == "skill-training"), g =>
        {
            Assert.True(g.Proficient);
            Assert.Equal(0, g.Ranks);
        });
        if (duplicates)
        {
            Assert.Single(result.CandidateGrants.Where(g => g.Kind == "skill-training" && g.TargetId == "skill.stealth"));
            Assert.Single(result.CandidateGrants.Where(g => g.OriginalTargetId == "skill.stealth"));
            Assert.Single(result.EquipmentReplacements);
            Assert.Empty(result.CandidateGrants.Where(g => g.Kind == "competency-training"));
        }
        else
        {
            Assert.Contains(result.CandidateGrants, g => g.TargetId == "skill.arcana");
            Assert.Contains(result.CandidateGrants, g => g.TargetId == "skill.history");
            var grant = Assert.Single(result.CandidateGrants, g => g.Kind == "competency-training");
            Assert.Equal("competency.cooking", grant.TargetId);
            Assert.False(grant.Proficient);
            Assert.Equal(1, grant.Ranks);
        }
    }

    [Fact]
    public void InvalidKeyIsRejected()
    {
        Assert.Throws<InvalidOperationException>(() => SignedLifeExperienceAuthorityProvider.DecodeKey("not-a-key"));
        Assert.Throws<InvalidOperationException>(() => SignedLifeExperienceAuthorityProvider.DecodeKey(Convert.ToBase64String(new byte[16])));
        Assert.Equal(32, SignedLifeExperienceAuthorityProvider.DecodeKey(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))).Length);
    }
}
