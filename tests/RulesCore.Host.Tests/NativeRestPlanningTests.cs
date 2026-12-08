using Xunit;
using RulesCore.Host;
using RulesCore.Mechanics;

namespace RulesCore.Host.Tests;

public sealed class NativeRestPlanningTests
{
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Character = Guid.NewGuid();
    private const string Fingerprint = "fixture-fingerprint";
    private const string Ruleset = "first-party-001";

    private static NativeRestEndpoints.Request Request()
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
        return new(Character, 7, Ruleset,
            Fingerprint, "rest", new("rest", NativeRecoveryEvent.ShortRest, health, projected),
            new(7, new("approved-short-rest", 0, false, []), [new("die", "occurrence", 4)], []));
    }

    private static VerifiedNativeRestAuthorization? Verify(NativeRestEndpoints.Request request, Guid? actor = null) =>
        NativeRestEndpoints.Validate(actor ?? Actor, request, Ruleset, Fingerprint);

    [Fact]
    public void SavedCompletedRestResolvesAndBindsExactContext()
    {
        var verified = Assert.IsType<VerifiedNativeRestAuthorization>(Verify(Request()));
        var result = NativeRestResolution.Resolve(verified.Context, verified.Command, verified.Authority);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(14, result.Health!.CurrentHitPoints);
        Assert.Equal(1, result.Health.HitDice[0].Remaining);
        Assert.Equal(2, result.Resources![0].Current);
        Assert.False(verified.Authority.Authorizes(verified.Context with { RestEventId = "other" }, verified.Command));
        Assert.False(verified.Authority.Authorizes(verified.Context, verified.Command with { ExpectedRevision = 8 }));
    }

    [Fact]
    public void RejectsInvalidRevisionCatalogEventAndHealthOwner()
    {
        var request = Request();
        Assert.Null(Verify(request, Guid.Empty));
        Assert.Null(Verify(request with { CharacterRevision = 8 }));
        Assert.Null(Verify(request with { Fingerprint = "other" }));
        Assert.Null(Verify(request with { RestEventId = "other" }));
        Assert.Null(Verify(request with { Context = null }));
        Assert.Null(Verify(request with { Command = null }));
        Assert.Null(Verify(request with { CharacterId = Guid.NewGuid() }));
        Assert.Null(Verify(request with { Context = request.Context! with
        { Health = request.Context.Health with { OwnerId = Guid.NewGuid().ToString("D") } } }));
    }
}
