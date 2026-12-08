using System.Security.Cryptography;
using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

/// <summary>Separate, read-only owner attestation for the complete ordinary
/// equipment source set. Never consumes caller-provided qualification totals.
/// Reuses the existing service signing key with an independent purpose.</summary>
public sealed class SignedOrdinaryArmorTrainingAuthority(byte[] key, TimeProvider clock)
{
    public const string Purpose = "dorks-and-dice:ordinary-armor-training:v1";
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    public sealed record Evidence(string Purpose, Guid ActorId, Guid CharacterId,
        long CharacterRevision, long OriginRevision, string RulesetId, string Fingerprint,
        NativeCharacterRequest Primary, JsonElement OriginProfile,
        IReadOnlyList<NativeEarnedDecisionHistory> History, long IssuedAt, long ExpiresAt,
        bool AttackInputsComplete = false);

    public Evidence? Verify(Guid actor, NativeCharacterTrainingEndpoints.Request request, NativeCatalogSnapshot catalog)
    {
        if (actor == Guid.Empty || request.CharacterId == Guid.Empty || request.OriginRevision < 1 ||
            request.CharacterRevision < 0 || request.AdvancementEventId is not null ||
            request.InnateLedgerRevision is not null || request.RulesetId != catalog.RulesetId ||
            request.Fingerprint != catalog.Fingerprint || key.Length != 32 ||
            request.OrdinaryArmorEvidence is not { Payload.Length: > 0 and <= 1_398_104, Signature.Length: 64 } signed)
            return null;
        Evidence? p;
        try
        {
            var bytes = Convert.FromBase64String(signed.Payload);
            if (bytes.Length is 0 or > 1_048_576 ||
                !CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(key, bytes), Convert.FromHexString(signed.Signature)))
                return null;
            p = JsonSerializer.Deserialize<Evidence>(bytes, Wire);
        }
        catch (Exception e) when (e is FormatException or JsonException or ArgumentException or NotSupportedException)
        { return null; }
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        if (p is null || p.Purpose != Purpose || p.ActorId != actor || p.CharacterId != request.CharacterId ||
            p.CharacterRevision != request.CharacterRevision || p.OriginRevision != request.OriginRevision ||
            p.RulesetId != request.RulesetId || p.Fingerprint != request.Fingerprint ||
            p.IssuedAt < now - 120 || p.IssuedAt > now + 5 || p.ExpiresAt < now ||
            p.ExpiresAt <= p.IssuedAt || p.ExpiresAt > p.IssuedAt + 120 ||
            p.Primary is null || p.Primary.RulesetId != p.RulesetId || p.Primary.Fingerprint != p.Fingerprint ||
            p.Primary.Advancements is not { Count: 1 } || p.Primary.Advancements[0] is not { Level: >= 1 and <= 20 } track ||
            !Guid.TryParseExact(track.OccurrenceId, "D", out var occurrence) || occurrence == Guid.Empty ||
            p.Primary.ArmorPreview is null || p.OriginProfile.ValueKind != JsonValueKind.Object ||
            p.History is null || p.History.Count > 20 ||
            p.History.Any(h => h is null || h.Decisions is not { Count: > 0 and <= 64 } ||
                h.Decisions.Any(d => d is null || string.IsNullOrWhiteSpace(d.DecisionId) || d.Outcome.ValueKind != JsonValueKind.Object) ||
                h.Decisions.Select(d => d.DecisionId).Distinct(StringComparer.Ordinal).Count() != h.Decisions.Count))
            return null;
        return p;
    }

    public NativeCharacterProjection? Project(NativeCatalogSnapshot catalog, Evidence evidence, CancellationToken token)
    {
        var primary = evidence.Primary;
        var track = primary.Advancements.Single();
        var projection = new NativeCharacterProjector(catalog).Project(primary, token);
        if (projection.Status == "invalid") return null;
        if (projection.ClassDecisionTracks is { Count: 1 } tracks)
        {
            if (tracks[0].ClassId != track.ClassId || tracks[0].OccurrenceId != track.OccurrenceId ||
                tracks[0].ClassLevel != track.Level || !Guid.TryParseExact(track.OccurrenceId, "D", out var occurrence) ||
                !evidence.History.Select(h => h.ClassLevel).SequenceEqual(Enumerable.Range(1, track.Level)))
                return null;
            var restored = SignedNativeClassDecisionAuthority.Resolve(catalog,
                new(SignedNativeClassDecisionAuthority.Purpose, evidence.ActorId, evidence.CharacterId,
                    evidence.CharacterRevision, evidence.OriginRevision, evidence.RulesetId, evidence.Fingerprint,
                    track.ClassId, occurrence, occurrence, track.Level, new Dictionary<string, string>(),
                    primary, evidence.History, evidence.IssuedAt, evidence.ExpiresAt, "project"), token);
            if (restored is not { Status: "resolved", Projection: { } bound }) return null;
            projection = bound;
        }
        else if (projection.ClassDecisionTracks is { Count: > 0 } || evidence.History.Count != 0)
            return null;
        return NativeOrdinaryArmorOwnerProjection.Complete(catalog, primary, projection, evidence.OriginProfile,
            evidence.AttackInputsComplete);
    }
}
