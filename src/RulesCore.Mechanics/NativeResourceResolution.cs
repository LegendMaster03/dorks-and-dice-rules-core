namespace RulesCore.Mechanics;

public enum NativeRecoveryEvent { ShortRest, LongRest }
public sealed record NativeResourceChange(string Status, string ResourceId, int? Current,
    int? Maximum, string? Reason = null);

/// <summary>Resource transitions are calculated, never persisted by Rules Core.</summary>
internal sealed record NativeResourceEntitlementChange(string Status,
    IReadOnlyList<NativeResource>? Resources = null, string? Reason = null);

public static class NativeResourceResolution
{
    internal static NativeResourceEntitlementChange ReceiveEntitlementIncrease(
        IReadOnlyList<NativeResource> current, IReadOnlyList<NativeResource> entitlements,
        IReadOnlyDictionary<string, int> newBalances) =>
        ReceiveEntitlementChange(current, entitlements, newBalances, null);

    // The existing owner verifies the exact disposition of each lost
    // entitlement. A null disposition denotes removal, not a zero balance.
    // No automatic clamp, replenishment or change of recovery terms.
    internal static NativeResourceEntitlementChange ReceiveEntitlementChange(
        IReadOnlyList<NativeResource> current, IReadOnlyList<NativeResource> entitlements,
        IReadOnlyDictionary<string, int> newBalances, IReadOnlyDictionary<string, int?>? loss)
    {
        bool Valid(NativeResource r) => r is not null && !string.IsNullOrWhiteSpace(r.Id) &&
            r.Id.Length <= 160 && r.Maximum is >= 0 and <= 1000000 &&
            r.Recovery is "long-rest" or "short-or-long-rest" or "unsupported";
        const string unresolved = "entitlement-transition-unresolved";
        if (current.Count > 100 || entitlements.Count > 100 ||
            current.Any(r => !Valid(r) || r.Current is not int value || value < 0 || value > r.Maximum) ||
            entitlements.Any(r => !Valid(r) || r.Current is not null) ||
            current.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != current.Count ||
            entitlements.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != entitlements.Count)
            return new(unresolved, Reason: "Invalid resource entitlement or balance coverage.");
        var previous = current.ToDictionary(r => r.Id, StringComparer.Ordinal);
        var proposed = entitlements.ToDictionary(r => r.Id, StringComparer.Ordinal);
        if (current.Any(r => proposed.TryGetValue(r.Id, out var next) &&
                (next.Recovery != r.Recovery || next.SpellLevel != r.SpellLevel)))
            return new(unresolved, Reason: "Changed resource terms require their owning rule.");
        var affected = current.Where(r => !proposed.TryGetValue(r.Id, out var next) ||
            next.Maximum < r.Maximum).ToArray();
        if (affected.Length != 0)
        {
            if (loss is null || loss.Count != affected.Length ||
                affected.Any(r => !loss.TryGetValue(r.Id, out var remaining) ||
                    (proposed.TryGetValue(r.Id, out var next)
                        ? remaining is not int n || n < 0 || n > next.Maximum || n > r.Current!.Value
                        : remaining is not null)))
                return new(unresolved, Reason: "Every decreased or removed resource requires an exact authorized disposition.");
        }
        else if (loss is not null)
            return new(unresolved, Reason: "No resource entitlement loss to settle.");
        var added = entitlements.Where(r => !previous.ContainsKey(r.Id)).ToArray();
        if (newBalances.Count != added.Length || added.Any(r => !newBalances.TryGetValue(r.Id, out var balance) ||
                balance < 0 || balance > r.Maximum))
            return new("initial-balance-required", Reason: "Each actual new resource needs an explicitly authorized initial balance.");
        return new("resolved", entitlements.Select(r => r with { Current = previous.TryGetValue(r.Id, out var old)
            ? loss is not null && loss.TryGetValue(r.Id, out var remaining) ? remaining : old.Current
            : newBalances[r.Id] }).ToArray());
    }

    public static NativeResourceChange Spend(NativeResource resource, int current, int amount)
    {
        if (resource.Maximum < 0 || current < 0 || current > resource.Maximum || amount <= 0)
            return new("invalid-input", resource.Id, null, null);
        if (amount > current) return new("insufficient-resource", resource.Id, current, resource.Maximum);
        return new("resolved", resource.Id, current - amount, resource.Maximum);
    }

    // Source-specific owner supplies the actual authored d6 threshold and
    // actual original start-of-turn roll; no new resource or rest is created.
    internal static NativeResourceChange RecoverOnD6(NativeResource resource, int minimum, int roll)
    {
        if (resource is not { Maximum: 1, Current: 0, Recovery: "short-or-long-rest", SpellLevel: null } ||
            minimum is < 1 or > 6 || roll is < 1 or > 6)
            return new("invalid-input", resource.Id, null, null, "Exact expended recharge pool and d6 required.");
        return new("resolved", resource.Id, roll >= minimum ? 1 : 0, 1);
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
