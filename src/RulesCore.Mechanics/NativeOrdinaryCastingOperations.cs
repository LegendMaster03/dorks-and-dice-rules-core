using RulesCore.Content;

namespace RulesCore.Mechanics;

public enum NativeOrdinaryCastingOperation { Initialize, ExpendCompletedSpell }

/// <summary>The owning authority reconstructs this context from the owned
/// character, current catalog and exact persisted revision. HasManagedState is
/// verified independently, not inferred from absence of a projected balance.</summary>
public sealed record NativeOrdinaryCastingContext(string OwnerId, long Revision,
    NativeCharacterRequest Character, bool HasManagedState,
    NativeOrdinaryCastingProfile? Profile, int? HighTierMask);

/// <summary>One exact verified operation. No amount, maximum, caster level,
/// effective-tier override or source grant supplied by this command.</summary>
public sealed record NativeOrdinaryCastingCommand(string EventId, long ExpectedRevision,
    NativeOrdinaryCastingOperation Operation, string? OccurrenceId = null,
    string? SpellId = null, NativeCastingMethod? Method = null, int? ActualTier = null);

/// <summary>The producer must verify ownership, revision, non-replay, current
/// progression and selected policy. Initialization requires an actual approved
/// first-entitlement event with no prior managed or legacy casting balance.
/// Expenditure requires an independently completed, valid spellcasting event,
/// verified acquired spell where appropriate, exact source, actual tier,
/// direct method, components, action, target and all applicable costs/effects.
/// No permissive production authority is provided by this resolver.</summary>
public interface INativeOrdinaryCastingAuthority
{
    bool Authorizes(NativeOrdinaryCastingContext context, NativeOrdinaryCastingCommand command);
}

public sealed record NativeOrdinaryCastingOperationResult(string Status,
    string? EventId = null, long? ExpectedRevision = null,
    NativeOrdinaryCastingResources? Previous = null,
    NativeOrdinaryCastingResources? Next = null,
    NativeOrdinaryCastingResourcePlan? Expenditure = null,
    string? GrantId = null, string? Reason = null, bool Committed = false,
    string? OwnerId = null, string? RulesetId = null, string? Fingerprint = null,
    NativeOrdinaryCastingOperation? Operation = null);

public static class NativeOrdinaryCastingOperations
{
    private static bool Id(string? value) => value is { Length: > 0 and <= 160 } &&
        value == value.Trim() && !value.Any(char.IsControl);
    private static bool Ordinary(string key) =>
        key == NativeOrdinaryCastingResourceProjection.PointsId ||
        key.StartsWith("resource.spell-slot.", StringComparison.Ordinal);

    public static NativeOrdinaryCastingOperationResult Resolve(NativeCatalogSnapshot catalog,
        NativeOrdinaryCastingContext context, NativeOrdinaryCastingCommand command,
        INativeOrdinaryCastingAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        NativeOrdinaryCastingOperationResult Fail(string status, string reason) =>
            new(status, Reason: reason);

        if (!Id(context.OwnerId) || !Id(command.EventId) ||
            context.Revision is < 0 or long.MaxValue ||
            !Enum.IsDefined(command.Operation) || context.Character is null ||
            context.Character.RulesetId != catalog.RulesetId ||
            context.Character.Fingerprint != catalog.Fingerprint ||
            (context.Profile is { } selected && !Enum.IsDefined(selected)))
            return Fail("invalid-input", "Invalid casting owner, operation or content identity.");
        if (command.ExpectedRevision != context.Revision)
            return Fail("stale-revision", "Character revision changed.");

        // Source entitlements and all operation evidence must be independently
        // verified even when this arithmetic would otherwise succeed.
        if (!authority.Authorizes(context, command))
            return Fail("unauthorized", "The host did not verify the exact casting operation.");

        var input = context.Character;
        var character = new NativeCharacterProjector(catalog).Project(input);
        if (command.Operation == NativeOrdinaryCastingOperation.Initialize)
        {
            if (context.HasManagedState || context.HighTierMask is not null ||
                input.CurrentResources?.Keys.Any(Ordinary) == true ||
                command.OccurrenceId is not null || command.SpellId is not null ||
                command.Method is not null || command.ActualTier is not null)
                return Fail("initialization-conflict", "Existing balances or operation fields require separate migration.");

            var profile = context.Profile ?? NativeOrdinaryCastingResourceProjection.DefaultForNewProfile;
            var projection = NativeCharacterOrdinaryCasting.FromProjection(
                catalog, input, character, profile, null);
            // Missing balances are expected only on verified initial entitlement.
            // No other unresolved condition authorizes initialization.
            if (projection is not { Status: "unresolved", EffectiveLevel: > 0,
                    Ordinary: { Status: "unresolved", Reason: "ordinary-resource-state-incomplete" } ordinary } ||
                ordinary.Resources.Count == 0 || ordinary.Resources.Any(r => r.Current is not null))
                return Fail("initialization-unresolved", projection.Reason ?? "No standard casting entitlement.");
            var full = ordinary.Resources.ToDictionary(r => r.Id, r => r.Maximum, StringComparer.Ordinal);
            var next = NativeOrdinaryCastingResourceProjection.Project(ordinary.EffectiveLevel,
                profile, full, profile == NativeOrdinaryCastingProfile.SpellPoints ? 0 : null);
            return next.Status == "resolved"
                ? new("resolved", command.EventId, context.Revision, Next: next,
                    OwnerId: context.OwnerId, RulesetId: catalog.RulesetId,
                    Fingerprint: catalog.Fingerprint, Operation: command.Operation)
                : Fail("initialization-unresolved", next.Reason ?? "Initial profile is invalid.");
        }

        if (!context.HasManagedState || context.Profile is null ||
            !Id(command.OccurrenceId) || !Id(command.SpellId) ||
            command.Method is not { } method || !Enum.IsDefined(method) ||
            method == NativeCastingMethod.Ritual || command.ActualTier is not (>= 1 and <= 9))
            return Fail("expenditure-unresolved", "An actual paid direct spell and initialized ordinary profile are required.");

        var access = NativeCharacterSpellAccess.FromProjection(catalog, input, character, null);
        var repertoires = (access.ClassRepertoires ?? [])
            .Where(r => r.OccurrenceId == command.OccurrenceId && r.Status == "resolved").Take(2).ToArray();
        if (repertoires.Length != 1)
            return Fail("source-unresolved", "The exact class repertoire is not resolved.");
        var grants = repertoires[0].GrantedSpells
            .Where(s => s.SpellId == command.SpellId && s.Status == "eligible").Take(2).ToArray();
        if (grants.Length != 1 || grants[0].Facts is not { Level: >= 1 } facts ||
            facts.Level > command.ActualTier || !grants[0].CompatibleMethods.Contains(method))
            return Fail("spell-ineligible", "The source, spell, method or actual expenditure tier is not eligible.");

        // This bounded operation uses the ordinary class's own payment route.
        // Cross-payment, innate uses, item charges, temporary credits, metamagic
        // exchanges and below-base forms need their own authorized adapters.
        if (!catalog.TryGetById(repertoires[0].ClassId, out var source) || source is null ||
            !source.Definition.TryGetProperty("definition", out var definition) ||
            definition.ValueKind != System.Text.Json.JsonValueKind.Object ||
            !definition.TryGetProperty("standardCastingContribution", out var contribution) ||
            contribution.ValueKind != System.Text.Json.JsonValueKind.String ||
            contribution.GetString() is not ("full" or "half-up" or "half-down" or "third-down"))
            return Fail("payment-route-unresolved", "The source does not authorize ordinary class payment.");

        var current = NativeCharacterOrdinaryCasting.FromProjection(catalog, input, character,
            context.Profile, context.HighTierMask);
        if (current is not { Status: "resolved", Ordinary: { } before })
            return Fail("expenditure-unresolved", current.Reason ?? "Saved ordinary state is unresolved.");
        var spend = NativeOrdinaryCastingResourceProjection.Spend(before.EffectiveLevel,
            before.Profile, input.CurrentResources, before.HighTierMask, command.ActualTier.Value);
        if (spend.Status != "resolved") return Fail(spend.Status, spend.Reason ?? "Ordinary expenditure failed.");

        var balances = before.Resources.ToDictionary(r => r.Id, r => r.Current!.Value, StringComparer.Ordinal);
        foreach (var mutation in spend.Mutations)
            balances[mutation.ResourceId] = mutation.Next;
        var after = NativeOrdinaryCastingResourceProjection.Project(before.EffectiveLevel,
            before.Profile, balances, spend.TierUsage?.NextMask ?? before.HighTierMask);
        if (after.Status != "resolved")
            return Fail("expenditure-unresolved", after.Reason ?? "Resulting ordinary state is invalid.");
        return new("resolved", command.EventId, context.Revision, before, after, spend,
            grants[0].GrantId, OwnerId: context.OwnerId, RulesetId: catalog.RulesetId,
            Fingerprint: catalog.Fingerprint, Operation: command.Operation);
    }
}
