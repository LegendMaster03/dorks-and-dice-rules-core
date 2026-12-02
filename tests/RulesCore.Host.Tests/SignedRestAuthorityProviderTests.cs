using Xunit;
using System.Security.Cryptography;
using System.Text.Json;
using RulesCore.Host;
using RulesCore.Mechanics;

namespace RulesCore.Host.Tests;

public sealed class SignedRestAuthorityProviderTests
{
    private static readonly byte[] Key = Enumerable.Range(1, 32).Select(x => (byte)x).ToArray();
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Character = Guid.NewGuid();
    private const string Fingerprint = "fixture-fingerprint";
    private const long Now = 10000;
    private const string Ruleset = "first-party-001";

    private static SignedRestAuthorityProvider.EvidencePayload Payload()
    {
        NativeHitDieEntitlement pool = new("occurrence", "class.warlock", 8, 2);
        var health = new NativeHealthState(Character.ToString("D"), 7, 20, 8, null,
            false, false, [new(pool, 2)]);
        var projected = new NativeCharacterProjection(1, Ruleset, Fingerprint, "partial",
            new Dictionary<string, NativeNumeric>
            {
                ["hit-points.maximum"] = new("resolved", 20),
                ["ability.constitution.modifier"] = new("resolved", 2)
            }, [], [new("resource.pact-magic", 2, 0, "short-or-long-rest")], [], [],
            HitDieEntitlements: new("resolved", [pool]));
        return new(SignedRestAuthorityProvider.Purpose, Actor, Character, 7, Ruleset,
            Fingerprint, "rest", new("rest", NativeRecoveryEvent.ShortRest, health, projected),
            new(7, new("approved-short-rest", 0, false, []), [new("die", "occurrence", 4)], []),
            Now, Now + 120);
    }

    private static NativeRestEndpoints.Request Request(SignedRestAuthorityProvider.EvidencePayload payload)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return new(Character, 7, Ruleset, Fingerprint, "rest",
            new(Convert.ToBase64String(bytes), Convert.ToHexString(HMACSHA256.HashData(Key, bytes))));
    }

    private static VerifiedNativeRestAuthorization? Verify(NativeRestEndpoints.Request request,
        Guid? actor = null, long now = Now) =>
        SignedRestAuthorityProvider.VerifyEvidence(actor ?? Actor, request, Ruleset, Fingerprint, Key, now);

    [Fact]
    public void ExactSignedEvidenceResolvesNativeRestAndCannotAuthorizeDifferentContext()
    {
        var verified = Assert.IsType<VerifiedNativeRestAuthorization>(Verify(Request(Payload())));
        var result = NativeRestResolution.Resolve(verified.Context, verified.Command, verified.Authority);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(14, result.Health!.CurrentHitPoints);
        Assert.Equal(1, result.Health.HitDice[0].Remaining);
        Assert.Equal(2, result.Resources![0].Current);
        Assert.False(verified.Authority.Authorizes(verified.Context with { RestEventId = "other" }, verified.Command));
        Assert.False(verified.Authority.Authorizes(verified.Context, verified.Command with { ExpectedRevision = 8 }));
    }

    [Fact]
    public void RejectsWrongActorRevisionCatalogPurposeExpiredOrTamperedEvidence()
    {
        var payload = Payload();
        var request = Request(payload);
        Assert.Null(Verify(request, Guid.NewGuid()));
        Assert.Null(Verify(request with { CharacterRevision = 8 }));
        Assert.Null(Verify(request with { Fingerprint = "other" }));
        Assert.Null(Verify(request with { RestEventId = "other" }));
        Assert.Null(Verify(request, now: Now + 121));
        Assert.Null(Verify(request with { AuthorityEvidence = null }));
        Assert.Null(Verify(request with { AuthorityEvidence = request.AuthorityEvidence! with
        { Signature = new string('0', 64) } }));
        Assert.Null(Verify(Request(payload with { Purpose = "life-experience-plan" })));
        Assert.Null(Verify(Request(payload with { CharacterId = Guid.NewGuid() })));
        Assert.Null(Verify(Request(payload with { Context = payload.Context with
        { Health = payload.Context.Health with { OwnerId = Guid.NewGuid().ToString("D") } } })));
    }
}
