using System.Security.Cryptography;
using System.Text.Json;
using RulesCore.Host;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Host.Tests;

public sealed class SignedNativeClassDecisionAuthorityTests
{
    [Fact]
    public void ExactOwnerEvidenceBindsAllAcquisitionInputs()
    {
        var key = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        var actor = Guid.NewGuid();
        var character = Guid.NewGuid();
        var occurrence = Guid.NewGuid();
        var fingerprint = new string('a', 64);
        const string ruleset = "first-party-001";
        const long now = 10000;
        var primary = new NativeCharacterRequest(ruleset, fingerprint,
            new Dictionary<string, int>(), [new("class.bard", 1, occurrence.ToString("D"))]);
        var selections = new Dictionary<string, string> { ["expression"] = "artistic-expression.bard.cooking" };
        var payload = new NativeClassDecisionEvidence(SignedNativeClassDecisionAuthority.Purpose,
            actor, character, 7, 3, ruleset, fingerprint, "class.bard", null, occurrence, 1,
            selections, primary, [], now, now + 120);
        NativeClassDecisionRequest Sign(NativeClassDecisionEvidence p)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(p, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return new(character, 7, 3, ruleset, fingerprint, "class.bard", null, occurrence, 1, selections,
                new(Convert.ToBase64String(bytes), Convert.ToHexString(HMACSHA256.HashData(key, bytes))));
        }
        NativeClassDecisionEvidence? Verify(NativeClassDecisionRequest r, Guid? owner = null, long time = now) =>
            SignedNativeClassDecisionAuthority.VerifyEvidence(owner ?? actor, r, ruleset, fingerprint, key, time);
        var request = Sign(payload);
        Assert.NotNull(Verify(request));
        Assert.Null(Verify(request, Guid.NewGuid()));
        Assert.Null(Verify(request, time: now + 121));
        Assert.Null(Verify(request with { CharacterId = Guid.NewGuid() }));
        Assert.Null(Verify(request with { CharacterRevision = 8 }));
        Assert.Null(Verify(request with { OriginRevision = 4 }));
        Assert.Null(Verify(request with { ProposedOccurrenceId = Guid.NewGuid() }));
        Assert.Null(Verify(request with { ClassId = "class.warlock" }));
        Assert.Null(Verify(request with { TargetLevel = 2 }));
        Assert.Null(Verify(request with { Selections = new Dictionary<string, string>() }));
        Assert.Null(Verify(request with { AuthorityEvidence = null }));
        Assert.Null(Verify(Sign(payload with { Purpose = SignedNativeMagicAuthority.Purpose })));
        Assert.Null(Verify(Sign(payload with { Primary = primary with { Advancements = [] } })));
    }
}
