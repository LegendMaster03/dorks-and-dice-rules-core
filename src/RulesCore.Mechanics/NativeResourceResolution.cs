namespace RulesCore.Mechanics;

public enum NativeRecoveryEvent { ShortRest, LongRest }
public sealed record NativeResourceChange(string Status, string ResourceId, int? Current,
    int? Maximum, string? Reason = null);

/// <summary>Resource transitions are calculated, never persisted by Rules Core.</summary>
internal sealed record NativeResourceEntitlementChange(string Status,
    IReadOnlyList<NativeResource>? Resources = null, string? Reason = null);

public static class NativeResourceResolution
{
    // Reuse the existing resource snapshot contract; changing an entitlement
    // maximum is not recovery. An explicit source-specific initial value is
    // required for a new resource. Existing balances remain unchanged.
    internal static NativeResourceEntitlementChange ReceiveEntitlementIncrease(
        IReadOnlyList<NativeResource> current, IReadOnlyList<NativeResource> entitlements,
        IReadOnlyDictionary<string, int> newBalances)
    {
        bool Valid(NativeResource r) => r is not null && !string.IsNullOrWhiteSpace(r.Id) &&
            r.Id.Length <= 160 && r.Maximum is >= 0 and <= 1000000 &&
            r.Recovery is "long-rest" or "short-or-long-rest" or "unsupported";
        if (current.Count > 100 || entitlements.Count > 100 ||
            current.Any(r => !Valid(r) || r.Current is not int value || value < 0 || value > r.Maximum) ||
            entitlements.Any(r => !Valid(r) || r.Current is not null) ||
            current.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != current.Count ||
            entitlements.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != entitlements.Count)
            return new("entitlement-transition-unresolved", Reason: "Invalid resource entitlement or balance coverage.");
        var previous = current.ToDictionary(r => r.Id, StringComparer.Ordinal);
        if (current.Any(r => !entitlements.Any(e => e.Id == r.Id && e.Maximum >= r.Maximum &&
                e.Recovery == r.Recovery && e.SpellLevel == r.SpellLevel)))
            return new("entitlement-transition-unresolved", Reason: "Decreasing, removed or changed resource terms require their owning rule.");
        var added = entitlements.Where(r => !previous.ContainsKey(r.Id)).ToArray();
        if (newBalances.Count != added.Length || added.Any(r => !newBalances.TryGetValue(r.Id, out var balance) ||
                balance < 0 || balance > r.Maximum))
            return new("initial-balance-required", Reason: "Each actual new resource needs an explicitly authorized initial balance.");
        return new("resolved", entitlements.Select(r => r with { Current = previous.TryGetValue(r.Id, out var old)
            ? old.Current : newBalances[r.Id] }).ToArray());
    }

    public static NativeResourceChange Spend(NativeResource resource, int current, int amount)
    {
        if (resource.Maximum < 0 || current < 0 || current > resource.Maximum || amount <= 0)
            return new("invalid-input", resource.Id, null, null);
        if (amount > current) return new("insufficient-resource", resource.Id, current, resource.Maximum);
        return new("resolved", resource.Id, current - amount, resource.Maximum);
    }

    public static NativeResourceChange Recover(NativeResource resource, int current, NativeRecoveryEvent rest)
    {
        if (resource.Maximum < 0 || current < 0 || current > resource.Maximum ||
            rest is not (NativeRecoveryEvent.ShortRest or NativeRecoveryEvent.LongRest))
            return new("invalid-input", resource.Id, null, null);
        if (resource.Recovery == "unsupported")
            return new("unsupported", resource.Id, current, resource.Maximum, "No native recovery rule.");
        if (resource.Recovery == "long-rest" && rest == NativeRecoveryEvent.ShortRest)
            return new("resolved", resource.Id, current, resource.Maximum);
        if (resource.Recovery is "long-rest" or "short-or-long-rest")
            return new("resolved", resource.Id, resource.Maximum, resource.Maximum);
        return new("unsupported", resource.Id, current, resource.Maximum, "Unknown recovery schedule.");
    }
}
