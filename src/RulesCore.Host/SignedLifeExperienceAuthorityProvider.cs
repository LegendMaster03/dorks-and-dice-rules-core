using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

public sealed record LifeExperienceSignedEvidence(string Payload, string Signature);

/// <summary>
/// A narrowly scoped, short-lived attestation from the independent character
/// owner service. The issuer reloads the authorized character, selected source
/// rows, saved choices and committed Origin; this verifier binds them to the
/// redeemed Site actor and exact native request. No evidence is a grant or
/// an atomic cross-service commit. The consuming service must recheck both
/// revisions under its character transaction.
/// </summary>
public sealed class SignedLifeExperienceAuthorityProvider(
    NativeCatalogStore catalogStore, byte[] key, TimeProvider clock)
    : INativeLifeExperienceHostAuthorityProvider
{
    public const string Purpose = "dorks-and-dice:life-experience-plan:v1";
    private const int MaxPayloadBytes = 262_144;
    private const int LifetimeSeconds = 120;
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public sealed record EvidencePayload(string Purpose, Guid ActorId, Guid CharacterId,
        long CharacterRevision, long OriginRevision, string RulesetId, string Fingerprint,
        Guid UpbringingSelectionId, Guid BackgroundSelectionId,
        NativeLifeExperienceProposal Proposal, long IssuedAt, long ExpiresAt);

    public static byte[] DecodeKey(string configured)
    {
        // Require an independently generated 256-bit service key, not a
        // password, public Tool Host capability, or client-supplied credential.
        byte[] decoded;
        try { decoded = Convert.FromBase64String(configured); }
        catch (FormatException) { throw new InvalidOperationException("Invalid Life Experiences authority key configuration."); }
        if (decoded.Length != 32)
            throw new InvalidOperationException("Life Experiences authority key must be 32 base64-encoded bytes.");
        return decoded;
    }

    public Task<VerifiedLifeExperienceHostAuthorization?> VerifyAsync(Guid actorId,
        NativeLifeExperienceEndpoints.VerifiedRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Verify(actorId, request));
    }

    private VerifiedLifeExperienceHostAuthorization? Verify(Guid actorId,
        NativeLifeExperienceEndpoints.VerifiedRequest request)
    {
        var snapshot = catalogStore.Snapshot;
        if (snapshot is null || actorId == Guid.Empty || request.CharacterId == Guid.Empty ||
            request.CharacterRevision is not >= 0 || request.OriginRevision < 0 ||
            request.RulesetId != snapshot.RulesetId || request.Fingerprint != snapshot.Fingerprint ||
            request.AuthorityEvidence is not { } evidence ||
            string.IsNullOrEmpty(evidence.Payload) || evidence.Payload.Length > 350_000 ||
            string.IsNullOrEmpty(evidence.Signature) || evidence.Signature.Length != 64 ||
            key.Length != 32 || !NativeLifeExperienceResolver.ValidProposal(request.Proposal))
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
        catch (Exception error) when (error is FormatException or JsonException or ArgumentException)
        { return null; }

        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        if (payload is null || payload.Purpose != Purpose ||
            payload.ActorId != actorId || payload.CharacterId != request.CharacterId ||
            payload.CharacterRevision != request.CharacterRevision ||
            payload.OriginRevision != request.OriginRevision ||
            payload.RulesetId != request.RulesetId || payload.Fingerprint != request.Fingerprint ||
            payload.UpbringingSelectionId == Guid.Empty || payload.BackgroundSelectionId == Guid.Empty ||
            payload.UpbringingSelectionId == payload.BackgroundSelectionId ||
            payload.IssuedAt > now + 5 || payload.IssuedAt < now - LifetimeSeconds ||
            payload.ExpiresAt < now || payload.ExpiresAt <= payload.IssuedAt ||
            payload.ExpiresAt > payload.IssuedAt + LifetimeSeconds ||
            !NativeLifeExperienceResolver.ValidProposal(payload.Proposal) ||
            !SameProposal(payload.Proposal, request.Proposal))
            return null;

        // Discover the authored source chain from this native snapshot, not
        // from IDs supplied by the caller. Stable source occurrences derive
        // from actual persisted selection row IDs, including cultural parents.
        var sources = new NativeLifeExperienceResolver(snapshot).Resolve(
            new(request.Proposal.UpbringingId, request.Proposal.BackgroundId)).Sources;
        if (sources.Count is < 2 or > 17 ||
            sources.Count(source => source.SourceId == request.Proposal.UpbringingId && !source.Inherited) != 1 ||
            sources.Count(source => source.SourceId == request.Proposal.BackgroundId && !source.Inherited) != 1)
            return null;
        var occurrences = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            var selected = source.SourceId == request.Proposal.BackgroundId
                ? payload.BackgroundSelectionId : payload.UpbringingSelectionId;
            var occurrence = "life:" + Convert.ToHexStringLower(SHA256.HashData(
                Encoding.UTF8.GetBytes(selected.ToString("D") + ":" + source.SourceId)));
            if (!occurrences.TryAdd(source.SourceId, occurrence)) return null;
        }

        // The owner-service attestation establishes the selected sources and
        // exact persisted choices ONLY. No ordinary item definitions or
        // independently verified task/language context are available yet.
        // The native resolver reports those specific missing requirements and
        // withholds the entire earned projection.
        return new(request.CharacterId, request.OriginRevision,
            new NativeLifeExperienceAuthorization(occurrences, UnavailableContext.Instance), payload.CharacterRevision);
    }

    private static bool SameProposal(NativeLifeExperienceProposal left, NativeLifeExperienceProposal right)
    {
        if (left.UpbringingId != right.UpbringingId || left.BackgroundId != right.BackgroundId)
            return false;
        var leftChoices = left.Selections ?? new Dictionary<string, IReadOnlyList<string>>();
        var rightChoices = right.Selections ?? new Dictionary<string, IReadOnlyList<string>>();
        var leftItems = left.StartingItemIds ?? new Dictionary<string, string>();
        var rightItems = right.StartingItemIds ?? new Dictionary<string, string>();
        return leftChoices.Count == rightChoices.Count && leftChoices.All(pair =>
            rightChoices.TryGetValue(pair.Key, out var values) && pair.Value.SequenceEqual(values, StringComparer.Ordinal)) &&
            leftItems.Count == rightItems.Count && leftItems.All(pair =>
                rightItems.TryGetValue(pair.Key, out var value) && value == pair.Value);
    }

    private sealed class UnavailableContext : INativeLifeExperienceContextAuthority
    {
        public static readonly UnavailableContext Instance = new();
        public bool AuthorizesChoice(NativeLifeExperienceSource source,
            NativeLifeExperienceChoice choice, string optionId) => false;
        public NativeLifeExperienceItemProof? VerifyItem(NativeLifeExperienceSource source,
            NativeLifeExperienceItemIntent intent) => null;
    }
}
