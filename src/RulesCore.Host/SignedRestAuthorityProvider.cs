using System.Security.Cryptography;
using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

public sealed record NativeRestSignedEvidence(string Payload, string Signature);

/// <summary>
/// Production verifier of a short-lived completed-rest attestation from the
/// independently trusted owner service. The owner issuer must establish
/// the current effective projection, physiology, completed event and policy
/// before signing. Delegation alone never authorizes a transition.
/// Replays are rejected by the owner transaction's durable event receipts.
/// </summary>
public sealed class SignedRestAuthorityProvider(NativeCatalogStore catalogStore,
    byte[] key, TimeProvider clock) : INativeRestHostAuthorityProvider
{
    public const string Purpose = "dorks-and-dice:completed-rest:v1";
    private const int LifetimeSeconds = 120;
    private const int MaxPayloadBytes = 262144;
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public sealed record EvidencePayload(string Purpose, Guid ActorId, Guid CharacterId,
        long CharacterRevision, string RulesetId, string Fingerprint, string RestEventId,
        NativeRestContext Context, NativeRestCommand Command, long IssuedAt, long ExpiresAt);

    public static byte[] DecodeKey(string configured)
    {
        byte[] decoded;
        try { decoded = Convert.FromBase64String(configured); }
        catch (FormatException) { throw new InvalidOperationException("Invalid rest authority key configuration."); }
        if (decoded.Length != 32)
            throw new InvalidOperationException("Rest authority key must be 32 base64-encoded bytes.");
        return decoded;
    }

    public Task<VerifiedNativeRestAuthorization?> VerifyAsync(Guid actorId,
        NativeRestEndpoints.Request request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var snapshot = catalogStore.Snapshot;
        return Task.FromResult(snapshot is null ? null : VerifyEvidence(actorId, request,
            snapshot.RulesetId, snapshot.Fingerprint, key, clock.GetUtcNow().ToUnixTimeSeconds()));
    }

    // Separate pure verification entrypoint permits exact-wire tests without
    // granting anyone a production authority or allowing a caller-selected key.
    public static VerifiedNativeRestAuthorization? VerifyEvidence(Guid actorId,
        NativeRestEndpoints.Request request, string rulesetId, string fingerprint,
        byte[] key, long now)
    {
        if (request is null || actorId == Guid.Empty || request.CharacterId == Guid.Empty ||
            request.CharacterRevision is < 0 or long.MaxValue ||
            request.RulesetId != rulesetId || request.Fingerprint != fingerprint ||
            string.IsNullOrWhiteSpace(request.RestEventId) || request.RestEventId.Length > 160 ||
            key.Length != 32 || request.AuthorityEvidence is not { } evidence ||
            string.IsNullOrEmpty(evidence.Payload) || evidence.Payload.Length > 350000 ||
            string.IsNullOrEmpty(evidence.Signature) || evidence.Signature.Length != 64)
            return null;
        EvidencePayload? payload;
        try
        {
            var bytes = Convert.FromBase64String(evidence.Payload);
            var signature = Convert.FromHexString(evidence.Signature);
            if (bytes.Length is 0 or > MaxPayloadBytes ||
                !CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(key, bytes), signature))
                return null;
            payload = JsonSerializer.Deserialize<EvidencePayload>(bytes, Wire);
        }
        catch (Exception error) when (error is FormatException or JsonException or ArgumentException or NotSupportedException)
        { return null; }

        if (payload is null || payload.Purpose != Purpose ||
            payload.ActorId != actorId || payload.CharacterId != request.CharacterId ||
            payload.CharacterRevision != request.CharacterRevision ||
            payload.RulesetId != rulesetId || payload.Fingerprint != fingerprint ||
            payload.RestEventId != request.RestEventId ||
            payload.IssuedAt < now - LifetimeSeconds || payload.IssuedAt > now + 5 ||
            payload.ExpiresAt < now || payload.ExpiresAt <= payload.IssuedAt ||
            payload.ExpiresAt > payload.IssuedAt + LifetimeSeconds ||
            payload.Context is not { } context || payload.Command is not { } command ||
            context.Health is not { } health || context.Character is not { } character ||
            context.RestEventId != request.RestEventId ||
            health.OwnerId != request.CharacterId.ToString("D") ||
            health.Revision != request.CharacterRevision ||
            command.ExpectedRevision != request.CharacterRevision ||
            character.ContractVersion != 1 || character.RulesetId != rulesetId ||
            character.Fingerprint != fingerprint)
            return null;

        // Bind only the exact decoded context and command. The native
        // resolver independently validates the mechanics; no generic
        // permissive INativeRestAuthority is registered.
        return new(request.CharacterId, context, command, new ExactAuthority(context, command));
    }

    private sealed class ExactAuthority(NativeRestContext context, NativeRestCommand command)
        : INativeRestAuthority
    {
        public bool Authorizes(NativeRestContext candidate, NativeRestCommand requested) =>
            ReferenceEquals(context, candidate) && ReferenceEquals(command, requested);
    }
}
