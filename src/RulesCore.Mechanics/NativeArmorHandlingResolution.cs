using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

public enum NativeArmorHandlingOperation { Don, Remove }

// A saved owner snapshot for one accessible suit, not an item grant.
// Actual manufactured dimensions, anatomy, fit, custody and properties
// must be established independently; the reference definition is not fit.
public sealed record NativeArmorHandlingHolding(string HoldingId, long Revision,
    NativeCraftingReference Definition, int ManufacturedSizeIndex, int WearerSizeIndex,
    bool Equipped, bool FitVerified, bool UnchangedOrdinaryStatisticsVerified);

public sealed record NativeArmorHandlingState(string CharacterId, long Revision,
    NativeArmorHandlingHolding Holding, string? OtherEquippedArmorHoldingId = null);

public sealed record NativeArmorHandlingDuration(int Value, string Unit)
{
    public decimal? WorldSeconds => Unit switch { "minute" => Value * 60m, "second" => Value, _ => null };
}

public sealed record NativeArmorHandlingReference(NativeArmorHandlingDuration Donning,
    NativeArmorHandlingDuration AssistedDonning, NativeArmorHandlingDuration Removal,
    NativeArmorHandlingDuration AssistedRemoval);

public sealed record NativeArmorHandlingRequest(string RulesetId, string Fingerprint,
    string CharacterId, long ExpectedCharacterRevision, string HoldingId, long ExpectedHoldingRevision,
    string EventId, NativeArmorHandlingOperation Operation, string? AssistantId = null);

// Completion evidence is supplied by the activity/clock owner. Elapsed
// work excludes interruptions; it is not a wall-clock difference.
// A short procedure consumes an exact settled Action receipt instead of
// deriving the duration of an Action from the length of a combat round.
public sealed record NativeArmorHandlingWork(string EventId, decimal VerifiedWorkSeconds,
    string? SettledActionReceiptId = null);

public sealed record NativeArmorHandlingPlan(string Status,
    NativeArmorHandlingDuration? Duration = null, NativeArmorHandlingState? Next = null,
    string? CompletionReceiptId = null, string? Reason = null);

public interface INativeArmorHandlingAuthority
{
    // Verify complete current character and inventory revisions, one suit,
    // exact item identity, ownership, accessibility, functional anatomy and
    // fit for donning, current restrictions, and actual helper availability.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeArmorHandlingState state,
        NativeArmorHandlingRequest request);
    // Verify the actual continuous work or paid Action, applicable assistance
    // throughout, and unused exact event/receipt. No caller boolean or
    // elapsed seconds assertion alone grants a completed activity.
    bool AuthorizesCompletion(NativeCatalogSnapshot catalog, NativeArmorHandlingState state,
        NativeArmorHandlingRequest request, NativeArmorHandlingWork work);
    // The inventory owner must compare revisions and consume receipts in
    // the same transaction as setting IsEquipped; no mutation occurs here.
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeArmorHandlingState state,
        NativeArmorHandlingRequest request, NativeArmorHandlingWork work, NativeArmorHandlingPlan candidate);
}

public static class NativeArmorHandlingResolution
{
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 160;
    private static NativeArmorHandlingPlan Fail(string status, string reason) => new(status, Reason: reason);
    private static string? Text(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static NativeArmorHandlingDuration? ReadDuration(JsonElement statistics,
        string key, bool assisted)
    {
        if (statistics.ValueKind != JsonValueKind.Object ||
            !statistics.TryGetProperty(key, out var duration) || duration.ValueKind != JsonValueKind.Object ||
            !duration.TryGetProperty("value", out var raw) || raw.ValueKind != JsonValueKind.Number ||
            !raw.TryGetInt32(out var value) || value is < 1 or > 1000000 ||
            Text(duration, "unit") is not ("action" or "minute") ||
            Text(duration, "unit") == "action" && value != 1)
            return null;
        var unit = Text(duration, "unit")!;
        return assisted && unit == "minute" ? new(value * 30, "second") : new(value, unit);
    }

    // Catalog-only reference facts. This does not establish actual fit,
    // unchanged instance statistics, assistance, work or action expenditure.
    internal static NativeArmorHandlingReference? ReadReference(
        NativeCatalogSnapshot catalog, string definitionId)
    {
        if (!catalog.TryGetById(definitionId, out var item) || item?.Category != "item" ||
            Text(item.Definition, "inventoryCategory") != "armor" ||
            Text(item.Definition, "status") != "ordinary-armor-reference" ||
            Text(item.Definition, "equipmentTypeId") is not { } typeId ||
            !catalog.TryGetById(typeId, out var type) || type?.Category != "equipment-type" ||
            Text(type.Definition, "equipmentCategory") != "armor" ||
            !type.Definition.TryGetProperty("armorStatistics", out var statistics) ||
            ReadDuration(statistics, "donning", false) is not { } don ||
            ReadDuration(statistics, "donning", true) is not { } helpedDon ||
            ReadDuration(statistics, "removal", false) is not { } remove ||
            ReadDuration(statistics, "removal", true) is not { } helpedRemove)
            return null;
        return new(don, helpedDon, remove, helpedRemove);
    }

    public static NativeArmorHandlingPlan Describe(NativeCatalogSnapshot catalog, NativeArmorHandlingState state,
        NativeArmorHandlingRequest request, INativeArmorHandlingAuthority authority)
    {
        if (state is null || request is null || authority is null ||
            state.Holding is not { } h || h.Definition is not { } reference ||
            !Id(state.CharacterId) || !Id(h.HoldingId) || !Id(request.EventId) ||
            !Enum.IsDefined(request.Operation) ||
            state.Revision is < 0 or long.MaxValue || h.Revision is < 0 or long.MaxValue ||
            (request.AssistantId is not null && (!Id(request.AssistantId) || request.AssistantId == state.CharacterId)))
            return Fail("invalid-input", "Exact armor, wearer, operation and event required.");
        if (request.RulesetId != catalog.RulesetId || request.Fingerprint != catalog.Fingerprint ||
            reference.Revision != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (state.CharacterId != request.CharacterId || h.HoldingId != request.HoldingId ||
            state.Revision != request.ExpectedCharacterRevision || h.Revision != request.ExpectedHoldingRevision)
            return Fail("stale-revision", "Armor or character revision changed.");
        if (!catalog.TryGetById(reference.DefinitionId, out var item) || item?.Category != "item" ||
            (reference.SourceId != item.RulesetId && reference.SourceId != item.RulesetId + ":" + item.SourcePath) ||
            Text(item.Definition, "inventoryCategory") != "armor" ||
            Text(item.Definition, "status") != "ordinary-armor-reference" ||
            !h.UnchangedOrdinaryStatisticsVerified ||
            Text(item.Definition, "equipmentTypeId") is not { } typeId ||
            !catalog.TryGetById(typeId, out var type) || type?.Category != "equipment-type" ||
            Text(type.Definition, "equipmentCategory") != "armor" ||
            !type.Definition.TryGetProperty("armorStatistics", out var statistics) ||
            statistics.ValueKind != JsonValueKind.Object)
            return Fail("unresolved-armor", "Exact current ordinary armor composition required.");
        if (state.OtherEquippedArmorHoldingId is not null ||
            (request.Operation == NativeArmorHandlingOperation.Don
                ? h.Equipped || !h.FitVerified || Math.Abs((long)h.ManufacturedSizeIndex - h.WearerSizeIndex) > 1
                : !h.Equipped))
            return Fail("ineligible", "Armor fit, current equipped state or single-suit restriction prevents this operation.");

        var key = request.Operation == NativeArmorHandlingOperation.Don ? "donning" : "removal";
        if (ReadDuration(statistics, key, request.AssistantId is not null) is not { } duration)
            return Fail("unresolved-duration", "Authored armor handling duration required.");
        if (!authority.Authorizes(catalog, state, request))
            return Fail("unauthorized", "Actual armor access, physical eligibility and assistance not verified.");
        // Keep half-minute precision without approximating Actions as seconds.
        // A one-Action procedure never becomes free through assistance.
        return new("resolved", duration);
    }

    public static NativeArmorHandlingPlan Complete(NativeCatalogSnapshot catalog, NativeArmorHandlingState state,
        NativeArmorHandlingRequest request, NativeArmorHandlingWork work, INativeArmorHandlingAuthority authority)
    {
        var described = Describe(catalog, state, request, authority);
        if (described.Status != "resolved" || described.Duration is not { } duration) return described;
        if (work is null || work.EventId != request.EventId ||
            work.VerifiedWorkSeconds < 0 || work.VerifiedWorkSeconds > 60000000m)
            return Fail("invalid-input", "Exact completion work evidence required.");
        if (!authority.AuthorizesCompletion(catalog, state, request, work))
            return Fail("unauthorized", "Actual work, Action receipt or event freshness not verified.");
        if (duration.Unit == "action")
        {
            if (!Id(work.SettledActionReceiptId) || work.VerifiedWorkSeconds != 0)
                return Fail("incomplete", "A settled Action receipt is required.");
        }
        else
        {
            var seconds = duration.WorldSeconds!.Value;
            if (work.SettledActionReceiptId is not null || work.VerifiedWorkSeconds < seconds)
                return Fail("incomplete", "Required game-world work time has not been completed.");
        }

        var next = state with { Revision = state.Revision + 1, Holding = state.Holding with
        {
            Revision = state.Holding.Revision + 1,
            Equipped = request.Operation == NativeArmorHandlingOperation.Don
        }};
        var candidate = new NativeArmorHandlingPlan("ready-for-owner-commit", duration, next, request.EventId);
        return authority.CanReceiveAtomically(catalog, state, request, work, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Equipment transition and activity receipt require atomic receiving.");
    }
}
