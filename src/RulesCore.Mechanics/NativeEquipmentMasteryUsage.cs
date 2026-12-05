namespace RulesCore.Mechanics;

// Use records are committed by the authoritative event/turn owner. This is a
// source-specific receipt check, not a new turn clock, resource or state store.
internal sealed record NativeEquipmentMasteryUse(
    Guid OperationId, string ActorId, string TurnRefreshId, string TraitId,
    string EventId, string HoldingId, long HoldingRevision,
    string? OriginatingAttackId = null, bool OptionalAttackRider = false,
    bool OncePerRefresh = false);

internal static class NativeEquipmentMasteryUsage
{
    internal static string Check(NativeEquipmentMasteryUse use,
        IReadOnlyList<NativeEquipmentMasteryUse>? committed)
    {
        if (committed is null || !Valid(use) || committed.Any(x => !Valid(x)))
            return "mastery-usage-evidence-required";
        if (committed.Any(x => x.OperationId == use.OperationId))
            return "mastery-operation-replayed";
        var actorUses = committed.Where(x => x.ActorId == use.ActorId);
        if (use.OncePerRefresh && actorUses.Any(x =>
            x.TurnRefreshId == use.TurnRefreshId && x.TraitId == use.TraitId))
            return "mastery-refresh-use-exhausted";
        if (use.OptionalAttackRider && actorUses.Any(x =>
            x.OptionalAttackRider && x.OriginatingAttackId == use.OriginatingAttackId))
            return "mastery-attack-rider-already-used";
        // Even unrestricted traits may not be activated twice for the exact
        // same source event. No separate per-holding refresh allowance.
        if (actorUses.Any(x => x.EventId == use.EventId && x.TraitId == use.TraitId))
            return "mastery-event-already-used";
        return "available";
    }

    private static bool Valid(NativeEquipmentMasteryUse? x) =>
        x is not null && x.OperationId != Guid.Empty && Id(x.ActorId) &&
        Id(x.TurnRefreshId) && Id(x.TraitId) && Id(x.EventId) && Id(x.HoldingId) &&
        x.HoldingRevision >= 0 && (!x.OptionalAttackRider || Id(x.OriginatingAttackId));

    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 160 && value == value.Trim();
}
