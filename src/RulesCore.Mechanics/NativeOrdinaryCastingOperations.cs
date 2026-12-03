using RulesCore.Content;

namespace RulesCore.Mechanics;

public enum NativeOrdinaryCastingOperation { Initialize, ExpendCompletedSpell, Advance, RecoverCompletedLongRest }

// Neither policy is implied by a level change. The owning authority must
// establish the selected rule; null means unresolved.
public enum NativeOrdinaryAdvancementBalancePolicy { PreserveRemaining, PreserveExpenditure }

/// <summary>The owning authority reconstructs this context from the owned
/// character, current catalog and exact persisted revision. HasManagedState is
/// verified independently, not inferred from absence of a projected balance.</summary>
public sealed record NativeOrdinaryCastingContext(string OwnerId, long Revision,
    NativeCharacterRequest Character, bool HasManagedState,
    NativeOrdinaryCastingProfile? Profile, int? HighTierMask,
    NativeCharacterRequest? NextCharacter = null,
    NativeVerifiedSpellState? SpellState = null,
    NativeCharacterRequest? PriorCharacter = null,
    IReadOnlyList<string>? AcceptedEventIds = null,
    string? CharacterId = null,
    NativeVerifiedSpellState? NextSpellState = null);

/// <summary>One exact verified operation. No amount, maximum, caster level,
/// effective-tier override or source grant supplied by this command.</summary>
public sealed record NativeOrdinaryCastingCommand(string EventId, long ExpectedRevision,
    NativeOrdinaryCastingOperation Operation, string? OccurrenceId = null,
    string? SpellId = null, NativeCastingMethod? Method = null, int? ActualTier = null,
    NativeOrdinaryAdvancementBalancePolicy? AdvancementBalancePolicy = null, string? GrantId = null);

/// <summary>The producer must verify ownership, revision, non-replay, current
/// progression, receipt history, and selected policy. Initialization requires an actual approved
/// first-entitlement event with no prior managed or legacy casting balance,
/// and the exact zero-entitlement prior character and earned advancement.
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
    NativeOrdinaryCastingOperation? Operation = null,
    string? AcquisitionEventId = null,
    IReadOnlyList<NativeSpellAcquisitionOpportunity>? NextAcquisitionOpportunities = null,
    string? CharacterId = null,
    NativeSpellAcquisitionOpportunity? AcquisitionOpportunity = null,
    NativeResourceChange? IndependentPayment = null, int? PreviousIndependentBalance = null,
    NativeOrdinaryCastingResourcePlan? Recovery = null);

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

        if (!Id(context.OwnerId) || !Id(context.CharacterId) || !Id(command.EventId) ||
            context.Revision is < 0 or long.MaxValue ||
            !Enum.IsDefined(command.Operation) || context.Character is null ||
            context.Character.RulesetId != catalog.RulesetId ||
            context.Character.Fingerprint != catalog.Fingerprint ||
            (context.Profile is { } selected && !Enum.IsDefined(selected)))
            return Fail("invalid-input", "Invalid casting owner, operation or content identity.");
        if (command.Operation != NativeOrdinaryCastingOperation.Advance &&
            (context.NextCharacter is not null || context.NextSpellState is not null || command.AdvancementBalancePolicy is not null))
            return Fail("invalid-input", "Advancement evidence belongs only to advancement.");
        if (command.Operation != NativeOrdinaryCastingOperation.Initialize && context.PriorCharacter is not null)
            return Fail("invalid-input", "PriorCharacter belongs only to first-entitlement initialization.");
        if (command.ExpectedRevision != context.Revision)
            return Fail("stale-revision", "Character revision changed.");
        if (context.AcceptedEventIds is { } events &&
            (events.Any(x => !Id(x)) || events.Distinct(StringComparer.Ordinal).Count() != events.Count))
            return Fail("invalid-input", "Invalid accepted event history.");
        if (context.AcceptedEventIds?.Contains(command.EventId, StringComparer.Ordinal) == true ||
            context.SpellState?.AcceptedEventIds?.Contains(command.EventId, StringComparer.Ordinal) == true)
            return Fail("duplicate-event", "Operation event already accepted.");

        // Source entitlements and all operation evidence must be independently
        // verified even when this arithmetic would otherwise succeed.
        if (!authority.Authorizes(context, command))
            return Fail("unauthorized", "The host did not verify the exact casting operation.");

        var input = context.Character;
        var character = new NativeCharacterProjector(catalog).Project(input);
        if (command.Operation == NativeOrdinaryCastingOperation.Advance)
            return Advance(catalog, context, command, character);
        if (command.Operation == NativeOrdinaryCastingOperation.Initialize)
        {
            if (context.HasManagedState || context.HighTierMask is not null ||
                input.CurrentResources?.Keys.Any(Ordinary) == true ||
                command.SpellId is not null ||
                command.Method is not null || command.ActualTier is not null)
                return Fail("initialization-conflict", "Existing balances or operation fields require separate migration.");

            var profile = context.Profile ?? NativeOrdinaryCastingResourceProjection.DefaultForNewProfile;
            if (context.PriorCharacter is not { } priorInput || !Id(command.OccurrenceId) ||
                priorInput.RulesetId != catalog.RulesetId || priorInput.Fingerprint != catalog.Fingerprint ||
                !IsOneAdvancement(priorInput.Advancements, input.Advancements, command.OccurrenceId!) ||
                priorInput.CurrentResources?.Keys.Any(Ordinary) == true ||
                !SameBalances(priorInput.CurrentResources, input.CurrentResources) ||
                !(priorInput.LearnedSpellSelections ?? []).SequenceEqual(input.LearnedSpellSelections ?? []))
                return Fail("initialization-unresolved", "Exact first-entitlement advancement and prior state required.");
            var prior = NativeCharacterOrdinaryCasting.Project(catalog, priorInput, profile);
            if (prior is not { Status: "resolved", EffectiveLevel: 0 })
                return Fail("initialization-conflict", "Previous ordinary entitlement exists or is unresolved.");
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
            if (next.Status != "resolved")
                return Fail("initialization-unresolved", next.Reason ?? "Initial profile is invalid.");
            IReadOnlyList<NativeSpellAcquisitionOpportunity>? opportunities = null;
            if (context.SpellState is { } spellState)
            {
                var initialAccess = NativeSpellAcquisition.EvaluateVerifiedState(catalog,
                    new(context.OwnerId, context.Revision, input, spellState, context.CharacterId));
                if (initialAccess.Status != "resolved")
                    return Fail("initialization-unresolved", initialAccess.Reason ?? "Initial acquisition state unresolved.");
                opportunities = initialAccess.Opportunities;
            }
            return new("resolved", command.EventId, context.Revision, Next: next,
                OwnerId: context.OwnerId, RulesetId: catalog.RulesetId,
                Fingerprint: catalog.Fingerprint, Operation: command.Operation,
                NextAcquisitionOpportunities: opportunities, CharacterId: context.CharacterId);
        }

        if (command.Operation == NativeOrdinaryCastingOperation.RecoverCompletedLongRest)
        {
            if (!context.HasManagedState || context.Profile is not { } recoveryProfile ||
                command.OccurrenceId is not null || command.GrantId is not null || command.SpellId is not null ||
                command.Method is not null || command.ActualTier is not null)
                return Fail("recovery-unresolved", "An initialized ordinary profile and an exact completed Long Rest are required.");
            var previous = NativeCharacterOrdinaryCasting.FromProjection(catalog, input, character,
                recoveryProfile, context.HighTierMask);
            if (previous is not { Status: "resolved", Ordinary: { } snapshot })
                return Fail("recovery-unresolved", previous.Reason ?? "Saved ordinary state is unresolved.");
            var recovery = NativeOrdinaryCastingResourceProjection.Recover(snapshot.EffectiveLevel,
                snapshot.Profile, input.CurrentResources, snapshot.HighTierMask, NativeRecoveryEvent.LongRest);
            return recovery.Status == "resolved"
                ? new("resolved", command.EventId, context.Revision, Previous: snapshot, OwnerId: context.OwnerId,
                    RulesetId: catalog.RulesetId, Fingerprint: catalog.Fingerprint, Operation: command.Operation,
                    CharacterId: context.CharacterId, Recovery: recovery)
                : Fail(recovery.Status, recovery.Reason ?? "Ordinary recovery failed.");
        }

        if (!Id(command.OccurrenceId) || !Id(command.SpellId) ||
            command.Method is not { } method || !Enum.IsDefined(method) ||
            method == NativeCastingMethod.Ritual || command.ActualTier is not (>= 1 and <= 9))
            return Fail("expenditure-unresolved", "An actual paid direct spell and initialized ordinary profile are required.");

        // The operation authority verifies the exact persisted acquisition
        // history and campaign policy, as well as the actual completed cast.
        // A provisional source-scoped decision alone is no longer enough.
        if (context.SpellState is null)
            return Fail("source-unresolved", "Verified spell entitlement evidence is required.");
        var access = NativeSpellAcquisition.EvaluateVerifiedState(catalog,
            new(context.OwnerId, context.Revision, input, context.SpellState, context.CharacterId));
        if (access.Status != "resolved")
            return Fail("source-unresolved", access.Reason ?? "Verified repertoire unresolved.");
        var grants = access.Entitlements.Where(e => e.Access.OccurrenceId == command.OccurrenceId &&
            e.Access.SpellId == command.SpellId &&
            (command.GrantId is null || e.Access.GrantId == command.GrantId)).Take(2).ToArray();
        if (grants.Length != 1 || grants[0].Access is not { Status: "eligible", Facts: { Level: >= 1 } } ||
            grants[0].Access.Facts!.Level > command.ActualTier ||
            !grants[0].Access.CompatibleMethods.Contains(method))
        {
            var knownSource = input.Advancements.Any(a => a.OccurrenceId == command.OccurrenceId);
            return Fail(knownSource ? "spell-ineligible" : "source-unresolved",
                "The exact source, acquired spell, method or actual expenditure tier is not eligible.");
        }
        if (grants[0].PaymentRoute is "pact-magic" or "mystic-arcanum" && command.GrantId is not null)
        {
            var pact = grants[0].PaymentRoute == "pact-magic";
            var tier = grants[0].Access.Facts!.Level;
            var resourceId = pact ? "resource.pact-magic" : NativeMysticArcanum.ResourceId(tier);
            var independent = character.Resources.Where(resource => resource.Id == resourceId).Take(2).ToArray();
            if (independent.Length != 1 || independent[0].Current is not int balance ||
                independent[0].SpellLevel != command.ActualTier ||
                !input.Advancements.Any(track => track.ClassId == "class.warlock" &&
                    track.OccurrenceId == command.OccurrenceId))
                return Fail("payment-route-unresolved", "The spell requires its initialized independent pool and exact payment level.");
            var payment = NativeResourceResolution.Spend(independent[0], balance, 1);
            if (payment.Status != "resolved") return Fail(payment.Status, "Independent spell expenditure failed.");
            return new("resolved", command.EventId, context.Revision, GrantId: grants[0].Access.GrantId,
                OwnerId: context.OwnerId, RulesetId: catalog.RulesetId, Fingerprint: catalog.Fingerprint,
                Operation: command.Operation, AcquisitionEventId: grants[0].AcquisitionEventId,
                CharacterId: context.CharacterId, IndependentPayment: payment, PreviousIndependentBalance: balance);
        }
        if (!context.HasManagedState || context.Profile is null || grants[0].PaymentRoute != "ordinary")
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
            grants[0].Access.GrantId, OwnerId: context.OwnerId, RulesetId: catalog.RulesetId,
            Fingerprint: catalog.Fingerprint, Operation: command.Operation,
            AcquisitionEventId: grants[0].AcquisitionEventId,
            CharacterId: context.CharacterId, AcquisitionOpportunity: grants[0].AcquisitionOpportunity);
    }
    private static NativeOrdinaryCastingOperationResult Advance(NativeCatalogSnapshot catalog,
        NativeOrdinaryCastingContext context, NativeOrdinaryCastingCommand command,
        NativeCharacterProjection character)
    {
        NativeOrdinaryCastingOperationResult Fail(string status, string reason) =>
            new(status, Reason: reason);
        if (!context.HasManagedState || context.Profile is not { } profile ||
            context.NextCharacter is not { } nextInput ||
            !Id(command.OccurrenceId) || command.SpellId is not null ||
            command.Method is not null || command.ActualTier is not null ||
            nextInput.RulesetId != catalog.RulesetId || nextInput.Fingerprint != catalog.Fingerprint)
            return Fail("advancement-unresolved", "Exact prior and next advancement evidence is required.");
        var policy = command.AdvancementBalancePolicy;
        if (policy is not null && !Enum.IsDefined(policy.Value))
            return Fail("invalid-input", "Invalid advancement balance policy.");
        var input = context.Character;
        if (!IsOneAdvancement(input.Advancements, nextInput.Advancements, command.OccurrenceId!))
            return Fail("advancement-invalid", "Only one earned class level or new level-one occurrence is supported.");
        // Advancement is not a resource mutation supplied by the caller. The
        // next input must preserve prior saved resources and selections; other
        // character transitions are independently verified by the host.
        if (!SameBalances(input.CurrentResources, nextInput.CurrentResources) ||
            !(input.LearnedSpellSelections ?? []).SequenceEqual(nextInput.LearnedSpellSelections ?? []))
            return Fail("advancement-invalid", "Prior resources and spell decisions must be preserved.");
        var previous = NativeCharacterOrdinaryCasting.FromProjection(catalog, input, character,
            profile, context.HighTierMask);
        if (previous is not { Status: "resolved", EffectiveLevel: > 0, Ordinary: { } before })
            return Fail("advancement-unresolved", previous.Reason ?? "Prior ordinary state is unresolved.");
        var independent = (input.CurrentResources ?? new Dictionary<string, int>())
            .Where(x => !Ordinary(x.Key)).ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
        var nextProjection = NativeCharacterOrdinaryCasting.Project(catalog,
            nextInput with { CurrentResources = independent }, profile, null);
        if (nextProjection is not { Ordinary: { Status: "unresolved",
                Reason: "ordinary-resource-state-incomplete" } schedule } ||
            schedule.EffectiveLevel < before.EffectiveLevel)
            return Fail("advancement-unresolved", nextProjection.Reason ?? "Next schedule is unsupported.");
        var transition = NativeOrdinaryCastingAdvancement.Project(before, schedule.EffectiveLevel, policy);
        if (transition.Status != "resolved")
            return Fail(transition.Status, transition.Reason ?? "Advancement balance transition failed.");
        // Verify both snapshots: a stale acquisition must not become valid
        // merely because a later level happens to authorize the spell.
        IReadOnlyList<NativeSpellAcquisitionOpportunity>? nextOpportunities = null;
        if (context.NextSpellState is not null && context.SpellState is null)
            return Fail("advancement-unresolved", "Next spell state requires exact prior verified state.");
        if (context.SpellState is { } spellState)
        {
            var priorAccess = NativeSpellAcquisition.EvaluateVerifiedState(catalog,
                new(context.OwnerId, context.Revision, input, spellState, context.CharacterId));
            if (priorAccess.Status != "resolved")
                return Fail("advancement-unresolved", priorAccess.Reason ?? "Prior acquired repertoire is unresolved.");
            var nextState = context.NextSpellState ?? spellState;
            if (!PreservesSpellState(spellState, nextState))
                return Fail("advancement-invalid", "Advancement cannot replace spell decisions or receipt history.");
            var nextAccess = NativeSpellAcquisition.EvaluateVerifiedState(catalog,
                new(context.OwnerId, context.Revision, nextInput, nextState, context.CharacterId));
            if (nextAccess.Status != "resolved")
                return Fail("advancement-unresolved", nextAccess.Reason ?? "Next acquired repertoire is unresolved.");
            nextOpportunities = nextAccess.Opportunities;
        }
        return new("resolved", command.EventId, context.Revision, before, transition,
            OwnerId: context.OwnerId, RulesetId: catalog.RulesetId,
            Fingerprint: catalog.Fingerprint, Operation: command.Operation,
            NextAcquisitionOpportunities: nextOpportunities, CharacterId: context.CharacterId);
    }

    // New independently verified source occurrences may be earned as part of
    // advancement. This operation never acquires/removes spells, consumes
    // opportunities, switches campaign policy or discards event evidence.
    private static bool PreservesSpellState(NativeVerifiedSpellState before, NativeVerifiedSpellState after)
    {
        if (after.Acquired is null || after.ConsumedOpportunityIds is null || after.AcceptedEventIds is null ||
            before.OpenSpellAccess != after.OpenSpellAccess ||
            !before.Acquired.SequenceEqual(after.Acquired) ||
            !before.ConsumedOpportunityIds.SequenceEqual(after.ConsumedOpportunityIds) ||
            !before.AcceptedEventIds.SequenceEqual(after.AcceptedEventIds))
            return false;
        return (before.AdditionalGrants ?? []).All(g => (after.AdditionalGrants ?? []).Contains(g)) &&
            (before.MethodGrants ?? []).All(g => (after.MethodGrants ?? []).Contains(g));
    }

    private static bool SameBalances(IReadOnlyDictionary<string, int>? a,
        IReadOnlyDictionary<string, int>? b)
    {
        if (a is null || b is null) return a is null && b is null;
        return a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out int value) && value == x.Value);
    }

    private static bool IsOneAdvancement(IReadOnlyList<NativeAdvancement> before,
        IReadOnlyList<NativeAdvancement> after, string occurrence)
    {
        if (before is null || after is null ||
            before.Any(x => x is null || !Id(x.OccurrenceId) || x.Level is < 1 or > 20) ||
            after.Any(x => x is null || !Id(x.OccurrenceId) || x.Level is < 1 or > 20) ||
            before.Select(x => x.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != before.Count ||
            after.Select(x => x.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != after.Count)
            return false;
        var old = before.SingleOrDefault(x => x.OccurrenceId == occurrence);
        var next = after.SingleOrDefault(x => x.OccurrenceId == occurrence);
        if (next is null || (old is null
                ? next.Level != 1 || after.Count != before.Count + 1
                : next.ClassId != old.ClassId || next.Level != old.Level + 1 || after.Count != before.Count))
            return false;
        return before.Where(x => x.OccurrenceId != occurrence)
            .SequenceEqual(after.Where(x => x.OccurrenceId != occurrence));
    }
}
