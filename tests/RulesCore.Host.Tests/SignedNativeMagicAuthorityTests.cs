using System.Security.Cryptography;
using System.Text.Json;
using RulesCore.Host;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Host.Tests;

public sealed class SignedNativeMagicAuthorityTests
{
    private static readonly byte[] Key = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Character = Guid.NewGuid();
    private const string Ruleset = "first-party-001";
    private static readonly string Fingerprint = new('a', 64);
    private const long Now = 10000;

    private static NativeMagicEvidencePayload Payload()
    {
        var snapshot = new NativeMagicLifecycleSnapshot(Ruleset, Fingerprint, Character.ToString("D"),
            0, 10, [], [], []);
        return new(SignedNativeMagicAuthority.Purpose, Actor, Character, 7, Ruleset, Fingerprint,
            "clock-event", "lifecycle", Now, Now + 120, Lifecycle: snapshot,
            LifecycleCommand: new("clock-event", 0, NativeMagicLifecycleEventKind.AdvanceTime,
                20, Character.ToString("D"), "verified-clock", EvidenceId: "actual-clock-event"));
    }
    private static NativeMagicPlanRequest Request(NativeMagicEvidencePayload payload)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return new(Character, 7, Ruleset, Fingerprint, "clock-event", "lifecycle",
            new(Convert.ToBase64String(bytes), Convert.ToHexString(HMACSHA256.HashData(Key, bytes))));
    }
    private static NativeMagicEvidencePayload? Verify(NativeMagicPlanRequest request, Guid? actor = null, long now = Now) =>
        SignedNativeMagicAuthority.VerifyEvidence(actor ?? Actor, request, Ruleset, Fingerprint, Key, now);

    [Fact]
    public void VerifiesExactSignedOperationAndRejectsReplaySubstitutionAndOtherAuthority()
    {
        var payload = Payload();
        var request = Request(payload);
        Assert.NotNull(Verify(request));
        Assert.Null(Verify(request, Guid.NewGuid()));
        Assert.Null(Verify(request with { CharacterRevision = 8 }));
        Assert.Null(Verify(request with { EventId = "other" }));
        Assert.Null(Verify(request with { Operation = "casting" }));
        Assert.Null(Verify(request with { Fingerprint = "wrong" }));
        Assert.Null(Verify(request, now: Now + 121));
        Assert.Null(Verify(request with { AuthorityEvidence = null }));
        Assert.Null(Verify(request with { AuthorityEvidence = request.AuthorityEvidence! with { Signature = new string('0', 64) } }));
        Assert.Null(Verify(Request(payload with { Purpose = SignedRestAuthorityProvider.Purpose })));
        Assert.Null(Verify(Request(payload with { Lifecycle = payload.Lifecycle! with { ScopeId = "other" } })));
        Assert.Null(Verify(Request(payload with { LifecycleCommand = payload.LifecycleCommand! with { ExpectedRevision = 1 } })));
        Assert.Null(Verify(Request(payload with { LifecycleCommand = payload.LifecycleCommand! with
            { Kind = NativeMagicLifecycleEventKind.Trigger, ActionReceiptId = "external" } })));
    }
}
