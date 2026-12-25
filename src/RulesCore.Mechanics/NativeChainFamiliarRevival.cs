namespace RulesCore.Mechanics;

public sealed record NativeChainFamiliarRevivalRequest(string WarlockId, string RelationshipId,
    string FamiliarOccurrenceId, NativeRecoveryEvent Rest, string RestReceiptId, long ExpectedFamiliarRevision);

/// <summary>Verifies the earned Pact, exact current bond, latest creature health,
/// completed Warlock rest, availability of this individual's soul, and non-replay.
/// The owner commits the returned health and all associated lifecycle effects
/// together. An ordinary heal or an arbitrary client declaration cannot revive.</summary>
public interface INativeChainFamiliarRevivalAuthority
{
    bool AuthorizesRevival(NativeHealthState familiar, NativeChainFamiliarRevivalRequest request);
}

public static class NativeChainFamiliarRevival
{
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;

    public static NativeHealthResult Plan(NativeHealthState familiar,
        NativeChainFamiliarRevivalRequest request, INativeChainFamiliarRevivalAuthority authority)
    {
        if (!NativeHealthResolution.Valid(familiar) || !Id(request.WarlockId) ||
            !Id(request.RelationshipId) || !Id(request.RestReceiptId) ||
            request.FamiliarOccurrenceId != familiar.OwnerId || request.WarlockId == familiar.OwnerId ||
            request.Rest != NativeRecoveryEvent.LongRest || !familiar.Dead)
            return new("invalid-input", Reason: "Revival requires the exact dead familiar and its Warlock’s Long Rest.");
        if (request.ExpectedFamiliarRevision != familiar.Revision)
            return new("stale-revision", Reason: "The familiar’s health changed.");
        if (!authority.AuthorizesRevival(familiar, request))
            return new("unauthorized", Reason: "The bond, available soul, or completed rest could not be verified.");

        var revived = familiar with { Revision = familiar.Revision + 1, Dead = false,
            CurrentHitPoints = familiar.MaximumHitPoints, StableAtZero = false,
            DeathSaveSuccesses = 0, DeathSaveFailures = 0 };
        return new("resolved", revived, familiar.MaximumHitPoints, RecoveredFromZero: true);
    }
}
