namespace RulesCore.Mechanics;

/// <summary>One recipient-owned die, not another Bard resource pool. Faces are fixed on grant.
/// Times use the host's authoritative game clock, not wall-clock time.
/// </summary>
public sealed record NativeHeldBardicInspiration(string GrantEventId, string BardId,
    string RecipientId, int Faces, long GrantedAtSeconds, long ExpiresAtSeconds);

public sealed record NativeBardInspirationGrantContext(string BardId, string RecipientId,
    int BardLevel, NativeCharacterProjection Bard, NativeHeldBardicInspiration? ExistingDie,
    long Revision, long GameTimeSeconds);
public sealed record NativeBardInspirationGrantCommand(string EventId, long ExpectedRevision,
    decimal DistanceFeet, bool EligibleRecipient, bool PerceivesExpression, bool MinorActionAvailable);

public sealed record NativeBardInspirationUseContext(string RecipientId,
    NativeHeldBardicInspiration? HeldDie, long Revision, long GameTimeSeconds);
public sealed record NativeBardInspirationUseCommand(string EventId, long ExpectedRevision,
    string FailedRollEventId, bool EligibleFailedD20Test, int OriginalTotal, int InspirationRoll);

public sealed record NativeBardInspirationRecoveryContext(string BardId, int BardLevel,
    NativeCharacterProjection Bard, long Revision);
public sealed record NativeBardInspirationRecoveryCommand(string EventId, long ExpectedRevision,
    NativeRecoveryEvent? Rest = null, bool GenuineEncounterInitiative = false);

/// <summary>
/// The host verifies exact current snapshots, source ownership, actual action,
/// perception, range, game clock, dice and event evidence. Authorization must
/// reject already committed event IDs and bind the failed roll to its recipient.
/// Grant checks the recipient's single global held-die slot across all Bards.
/// The host must commit pool, slot, action and event changes atomically using
/// the expected revision. No production authority or persistence is supplied.
/// </summary>
public interface INativeBardInspirationAuthority
{
    bool AuthorizesGrant(NativeBardInspirationGrantContext context, NativeBardInspirationGrantCommand command);
    bool AuthorizesUse(NativeBardInspirationUseContext context, NativeBardInspirationUseCommand command);
    bool AuthorizesRecovery(NativeBardInspirationRecoveryContext context, NativeBardInspirationRecoveryCommand command);
}

/// <summary>
/// Proposed transition only. Null HeldDie on a resolved use clears the recipient
/// slot; a recovery does not edit it. ResourceCurrent updates the existing
/// resource when present. AdjustedTotal is not a final success adjudication.
/// </summary>
public sealed record NativeBardInspirationResult(string Status, long? NextRevision = null,
    int? ResourceCurrent = null, NativeHeldBardicInspiration? HeldDie = null,
    int? AdjustedTotal = null, int? AppliedBonus = null, string? Reason = null);

public static class NativeBardInspiration
{
    public const string ResourceId = "resource.bardic-inspiration";
    private const string InspirationFeature = "class-feature.bard.bardic-inspiration-level-1";
    private const string FontFeature = "class-feature.bard.font-of-inspiration-level-5";
    private const string SuperiorFeature = "class-feature.bard.superior-inspiration-level-18";
    private const long DurationSeconds = 3600;

    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 160;
    private static bool Revision(long current, long expected) =>
        current >= 0 && current < long.MaxValue && expected == current;
    private static bool ValidDie(NativeHeldBardicInspiration die, string recipient) =>
        Id(die.GrantEventId) && Id(die.BardId) && die.RecipientId == recipient &&
        die.BardId != recipient && die.Faces is 6 or 8 or 10 or 12 &&
        die.GrantedAtSeconds >= 0 && die.GrantedAtSeconds <= long.MaxValue - DurationSeconds &&
        die.ExpiresAtSeconds == die.GrantedAtSeconds + DurationSeconds;

    private static NativeBardInspirationResult Fail(string status, string reason) =>
        new(status, Reason: reason);

    private static NativeResource? Pool(NativeCharacterProjection projection, int level)
    {
        if (projection is null || projection.Status == "invalid" || level is < 1 or > 20 ||
            !projection.FeatureIds.Contains(InspirationFeature, StringComparer.Ordinal) ||
            (level >= 5 && !projection.FeatureIds.Contains(FontFeature, StringComparer.Ordinal)))
            return null;
        var pools = projection.Resources.Where(resource => resource.Id == ResourceId).ToArray();
        if (pools.Length != 1) return null;
        var pool = pools[0];
        if (pool.Maximum < 1 || pool.Current is not int current || current < 0 ||
            current > pool.Maximum || pool.Recovery !=
            (NativeBardIndependentMechanics.InspirationRecoversOnShortRest(level)
                ? "short-or-long-rest" : "long-rest")) return null;
        return pool;
    }

    public static NativeBardInspirationResult Grant(NativeBardInspirationGrantContext context,
        NativeBardInspirationGrantCommand command, INativeBardInspirationAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!Revision(context.Revision, command.ExpectedRevision))
            return Fail("stale-revision", "The resource or recipient slot snapshot is stale.");
        if (!Id(command.EventId) || !Id(context.BardId) || !Id(context.RecipientId) ||
            context.GameTimeSeconds < 0 || context.GameTimeSeconds > long.MaxValue - DurationSeconds)
            return Fail("invalid-input", "Valid source, recipient, event and game time are required.");
        if (context.BardId == context.RecipientId || command.DistanceFeet is < 0 or > 60 ||
            !command.EligibleRecipient || !command.PerceivesExpression || !command.MinorActionAvailable)
            return Fail("ineligible-recipient", "Grant requires another eligible perceiving creature within range and a minor action.");
        var pool = Pool(context.Bard, context.BardLevel);
        if (pool is null) return Fail("resource-unresolved", "A current earned Inspiration pool is required.");
        if (context.ExistingDie is { } held)
        {
            if (!ValidDie(held, context.RecipientId) || held.GrantedAtSeconds > context.GameTimeSeconds)
                return Fail("invalid-held-die", "The recipient slot is invalid.");
            if (context.GameTimeSeconds < held.ExpiresAtSeconds)
                return Fail("already-inspired", "The recipient already holds an unexpired Inspiration die.");
        }
        if (!authority.AuthorizesGrant(context, command))
            return Fail("unauthorized", "The host did not verify the grant event and current snapshots.");
        var spend = NativeResourceResolution.Spend(pool, pool.Current!.Value, 1);
        if (spend.Status != "resolved") return Fail(spend.Status, "Inspiration expenditure failed.");
        return new("resolved", context.Revision + 1, spend.Current,
            new(command.EventId, context.BardId, context.RecipientId,
                NativeBardIndependentMechanics.InspirationDieFaces(context.BardLevel),
                context.GameTimeSeconds, context.GameTimeSeconds + DurationSeconds));
    }

    public static NativeBardInspirationResult Use(NativeBardInspirationUseContext context,
        NativeBardInspirationUseCommand command, INativeBardInspirationAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!Revision(context.Revision, command.ExpectedRevision))
            return Fail("stale-revision", "The recipient slot snapshot is stale.");
        if (!Id(context.RecipientId) || !Id(command.EventId) || !Id(command.FailedRollEventId) ||
            command.EventId == command.FailedRollEventId || context.GameTimeSeconds < 0)
            return Fail("invalid-input", "A recipient and distinct application and failed-roll events are required.");
        if (context.HeldDie is not { } die)
            return Fail("no-held-die", "The recipient has no Inspiration die.");
        if (!ValidDie(die, context.RecipientId) || context.GameTimeSeconds < die.GrantedAtSeconds)
            return Fail("invalid-held-die", "The held die is invalid.");
        if (context.GameTimeSeconds >= die.ExpiresAtSeconds)
            return Fail("expired", "The held die has expired.");
        if (!command.EligibleFailedD20Test)
            return Fail("ineligible-roll", "Inspiration applies only after an eligible failed d20 test.");
        var roll = NativeRolls.Resolve(NativeRollMode.Normal, command.InspirationRoll, sides: die.Faces);
        if (roll.Status != "resolved" || roll.Selected is not int bonus ||
            command.OriginalTotal > int.MaxValue - bonus)
            return Fail("invalid-roll", "A valid supplied Inspiration roll and bounded adjusted total are required.");
        if (!authority.AuthorizesUse(context, command))
            return Fail("unauthorized", "The host did not verify the roll, held die and event.");
        // The grant already paid the resource. Consumption never spends again,
        // even if the resulting total still fails the underlying test.
        return new("resolved", context.Revision + 1, AdjustedTotal: command.OriginalTotal + bonus,
            AppliedBonus: bonus);
    }

    public static NativeBardInspirationResult Recover(NativeBardInspirationRecoveryContext context,
        NativeBardInspirationRecoveryCommand command, INativeBardInspirationAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!Revision(context.Revision, command.ExpectedRevision))
            return Fail("stale-revision", "The resource snapshot is stale.");
        if (!Id(context.BardId) || !Id(command.EventId) ||
            (command.Rest is null) == !command.GenuineEncounterInitiative)
            return Fail("invalid-input", "Supply exactly one rest or genuine encounter initiative event.");
        var pool = Pool(context.Bard, context.BardLevel);
        if (pool is null) return Fail("resource-unresolved", "A current earned Inspiration pool is required.");
        if (command.GenuineEncounterInitiative && (context.BardLevel < 18 ||
            !context.Bard.FeatureIds.Contains(SuperiorFeature, StringComparer.Ordinal)))
            return Fail("ineligible-recovery", "Superior Inspiration is not earned.");
        if (!authority.AuthorizesRecovery(context, command))
            return Fail("unauthorized", "The host did not verify the unique recovery event.");
        if (command.Rest is NativeRecoveryEvent rest)
        {
            var change = NativeResourceResolution.Recover(pool, pool.Current!.Value, rest);
            return change.Status == "resolved"
                ? new("resolved", context.Revision + 1, change.Current)
                : Fail(change.Status, "Inspiration recovery failed.");
        }
        return new("resolved", context.Revision + 1,
            Math.Max(pool.Current!.Value, Math.Min(2, pool.Maximum)));
    }
}
