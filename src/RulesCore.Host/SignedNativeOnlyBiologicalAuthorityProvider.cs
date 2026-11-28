using System.Security.Cryptography;
using System.Text.Json;
using RulesCore.Mechanics;

namespace RulesCore.Host;

/// <summary>
/// Verifies a short-lived, operation-specific assertion from the authoritative
/// Character Sheet application, independently of the actor's Site ticket.
/// The assertion is not a profile, an earned grant, or a parent relationship.
/// The Sheet must have verified owner, creation access and exact persisted
/// revisions before issuing it, and must compare those revisions at commit.
/// Native Core independently evaluates all mechanical choices and allocation.
/// </summary>
public sealed class SignedNativeOnlyBiologicalAuthorityProvider
    : INativeOriginHostBiologicalAuthorityProvider
{
    private readonly byte[] _key;
    private readonly TimeProvider _clock;
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public SignedNativeOnlyBiologicalAuthorityProvider(byte[] key, TimeProvider clock)
    {
        if (key.Length < 32)
            throw new ArgumentException("Origin creation authority requires at least 256 bits.");
        _key = key.ToArray();
        _clock = clock;
    }

    private sealed record Evidence(string Purpose, Guid ActorId, Guid CharacterId,
        long CharacterRevision, long DraftRevision, string RulesetId, string Fingerprint,
        long IssuedAt, long ExpiresAt, JsonElement Proposal);

    // The unscoped historical overload must never grant creation access.
    public Task<IReadOnlyList<NativeOriginVerifiedManifestedContributor>?> VerifyAsync(
        Guid actorId, Guid characterId, IReadOnlyList<NativeOriginSourceReference> sources,
        string rulesetId, string fingerprint, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<NativeOriginVerifiedManifestedContributor>?>(null);

    public Task<IReadOnlyList<NativeOriginVerifiedManifestedContributor>?> VerifyRequestAsync(
        Guid actorId, NativeOriginApiEndpoints.VerifiedBiologicalRequest request,
        IReadOnlyList<NativeOriginSourceReference> sources, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<NativeOriginVerifiedManifestedContributor>? accepted =
            Verify(actorId, request, sources) ? [] : null;
        return Task.FromResult(accepted);
    }

    private bool Verify(Guid actorId, NativeOriginApiEndpoints.VerifiedBiologicalRequest request,
        IReadOnlyList<NativeOriginSourceReference> sources)
    {
        // This restricted provider is deliberately incapable of attesting a
        // real character parent. Native exemplars alone require no parent record.
        if (sources.Count != 0 || request.Proposal.Contributors.Any(
                c => c.Source.Kind != NativeOriginSourceKind.Native) ||
            request.CreationEvidence is not { Length: > 0 and <= 500000 } token)
            return false;
        var parts = token.Split('.');
        if (parts.Length != 2) return false;
        try
        {
            var payload = Convert.FromBase64String(parts[0]);
            var signature = Convert.FromBase64String(parts[1]);
            if (!CryptographicOperations.FixedTimeEquals(
                HMACSHA256.HashData(_key, payload), signature)) return false;
            var evidence = JsonSerializer.Deserialize<Evidence>(payload, Wire);
            var now = _clock.GetUtcNow().ToUnixTimeSeconds();
            if (evidence is null || evidence.Purpose != "native-biological-creation-v1" ||
                evidence.ActorId != actorId || actorId == Guid.Empty ||
                evidence.CharacterId != request.CharacterId || request.CharacterId == Guid.Empty ||
                evidence.CharacterRevision < 0 || evidence.DraftRevision < 1 ||
                evidence.RulesetId != request.RulesetId || evidence.Fingerprint != request.Fingerprint ||
                evidence.IssuedAt < now - 60 || evidence.IssuedAt > now + 5 ||
                evidence.ExpiresAt < now || evidence.ExpiresAt > now + 60 ||
                evidence.ExpiresAt <= evidence.IssuedAt ||
                evidence.Proposal.ValueKind != JsonValueKind.Object)
                return false;
            // Compare the same native typed request, not a browser-supplied
            // hash or an assertion which could be reused for another selection.
            var signedProposal = evidence.Proposal.Deserialize<NativeOriginProposal>(Wire);
            return signedProposal is not null && JsonElement.DeepEquals(
                JsonSerializer.SerializeToElement(signedProposal, Wire),
                JsonSerializer.SerializeToElement(request.Proposal, Wire));
        }
        catch (Exception e) when (e is FormatException or JsonException or InvalidOperationException)
        {
            return false;
        }
    }
}
