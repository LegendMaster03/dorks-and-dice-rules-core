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

    [Fact]
    public void InvalidKeyIsRejected()
    {
        Assert.Throws<InvalidOperationException>(() => SignedLifeExperienceAuthorityProvider.DecodeKey("not-a-key"));
        Assert.Throws<InvalidOperationException>(() => SignedLifeExperienceAuthorityProvider.DecodeKey(Convert.ToBase64String(new byte[16])));
        Assert.Equal(32, SignedLifeExperienceAuthorityProvider.DecodeKey(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))).Length);
    }
}
