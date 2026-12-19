namespace RulesCore.Mechanics;

/// <summary>One actual die expenditure. The enclosing rest verifies the
/// occurrence, roll and governing Constitution input before any change.</summary>
public sealed record NativeRestHitDieSpend(string EventId, string PoolOccurrenceId, int Roll);

/// <summary>Verified effect contribution, not an additional rest or Hit Die.
/// The source procedure must establish the amount and eligibility; the
/// rest authority verifies that exact evidence and nonstacking group.</summary>
public sealed record NativeRestHealingContribution(string EventId, string SourceId,
    string NonstackingGroup, int Amount, int MinimumHitDiceSpent);

/// <summary>Explicit resolved rest policy; not a claim that one source
/// edition's Long Rest defaults are approved for all campaigns.</summary>
public sealed record NativeRestHealthPolicy(string RuleId, int MinimumDieHealing,
    bool RestoreFullHitPoints, IReadOnlyList<NativeHitDieRecovery> RecoverHitDice,
    string? ExpireTemporaryGrantId = null);

/// <summary>Exact canonical ordinary projection, supplied by the verified
/// owner authority from current saved profile, progression and usage history.
/// No caller-authored caster level or public mutation is authorized.</summary>
public sealed record NativeRestContext(string RestEventId, NativeRecoveryEvent Rest,
    NativeHealthState Health, NativeCharacterProjection Character,
    NativeOrdinaryCastingResources? OrdinaryCasting = null);
public sealed record NativeRestCommand(long ExpectedRevision, NativeRestHealthPolicy Policy,
    IReadOnlyList<NativeRestHitDieSpend> HitDieSpends,
    IReadOnlyList<NativeRestHealingContribution> HealingContributions);

/// <summary>The owning host verifies completion of the actual rest, current
/// owner/root revision, effective physiology and projection (including the
/// exact class die entitlements), active policy, every ordered roll and
/// contributed benefit, and event non-replay. The entire result is committed
/// with all affected pools and event records or none. No permissive authority
/// or public client execution endpoint is supplied.</summary>
public interface INativeRestAuthority
{
    bool Authorizes(NativeRestContext context, NativeRestCommand command);
}

public sealed record NativeRestResult(string Status, NativeHealthState? Health = null,
    IReadOnlyList<NativeResourceChange>? Resources = null,
    int? HitDiceSpent = null, int? HitPointsRegained = null,
    IReadOnlyList<string>? UnresolvedResourceIds = null, string? Reason = null,
    bool RecoveredFromZero = false,
    NativeOrdinaryCastingResourcePlan? OrdinaryCasting = null);

public static class NativeRestResolution
{
    public const string FirstPartyLongRestPolicyId = "native-long-rest-full-hp-half-hit-dice";
    private const int Limit = 1_000_000;
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;

    public static NativeRestResult Resolve(NativeRestContext context, NativeRestCommand command,
        INativeRestAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        NativeRestResult Fail(string status, string reason) => new(status, Reason: reason);
        if (context.Health is not { } initial || !NativeHealthResolution.Valid(initial) ||
            initial.Dead || !Id(context.RestEventId) || !Enum.IsDefined(context.Rest) ||
            command.Policy is not { } policy || !Id(policy.RuleId) ||
            policy.MinimumDieHealing is < 0 or > 1 || policy.RecoverHitDice is null ||
            command.HitDieSpends is null || command.HitDieSpends.Count > 1000 ||
            command.HealingContributions is null || command.HealingContributions.Count > 100)
            return Fail("invalid-input", "A valid living health owner, actual rest and explicit policy are required.");
        if (initial.Revision != command.ExpectedRevision)
            return Fail("stale-revision", "The health snapshot changed.");
        if (context.Character is not { } character || character.Status == "invalid" ||
            character.HitDieEntitlements is not { Status: "resolved" } entitlements ||
            entitlements.Pools.Count != initial.HitDice.Count ||
            !entitlements.Pools.All(e => initial.HitDice.Any(p => p.Entitlement == e)) ||
            character.Values.GetValueOrDefault("hit-points.maximum") is not { Status: "resolved", Value: int maximum } ||
            maximum != initial.MaximumHitPoints)
            return Fail("health-projection-unresolved", "Current maximum HP and exact earned class Hit Dice must match the saved state.");

        var firstPartyLongRest = policy.RuleId == FirstPartyLongRestPolicyId;
        if (firstPartyLongRest && (context.Rest != NativeRecoveryEvent.LongRest ||
            !policy.RestoreFullHitPoints || policy.RecoverHitDice.Count != 0))
            return Fail("rest-policy-unresolved", "Native Long Rest Hit Die recovery is calculated by Rules Core.");

        if (context.Rest == NativeRecoveryEvent.ShortRest &&
            (policy.RestoreFullHitPoints || policy.RecoverHitDice.Count != 0) ||
            context.Rest == NativeRecoveryEvent.LongRest && command.HitDieSpends.Count != 0)
            return Fail("rest-policy-unresolved", "This native class rest slice does not authorize automatic Short Rest healing/recovery or Long Rest Hit Die expenditure.");

        var events = new HashSet<string>(StringComparer.Ordinal) { context.RestEventId };
        if (command.HitDieSpends.Any(s => s is null || !Id(s.EventId) ||
                !Id(s.PoolOccurrenceId) || !events.Add(s.EventId)) ||
            command.HealingContributions.Any(c => c is null || !Id(c.EventId) ||
                !Id(c.SourceId) || !Id(c.NonstackingGroup) || !events.Add(c.EventId) ||
                c.Amount is < 0 or > Limit || c.MinimumHitDiceSpent < 0 ||
                c.MinimumHitDiceSpent > command.HitDieSpends.Count) ||
            command.HealingContributions.Select(c => c.NonstackingGroup)
                .Distinct(StringComparer.Ordinal).Count() != command.HealingContributions.Count)
            return Fail("invalid-rest-effects", "Each exact benefit and die event must be distinct and satisfy its requirements.");

        int? constitution = null;
        if (command.HitDieSpends.Count > 0)
        {
            if (character.Values.GetValueOrDefault("ability.constitution.modifier") is not
                { Status: "resolved", Value: int modifier })
                return Fail("constitution-unresolved", "An effective Constitution modifier is required.");
            constitution = modifier;
        }

        if (character.Resources is null || character.Resources.Count > 200 ||
            character.Resources.Any(p => p is null || !Id(p.Id) || p.Maximum < 0 ||
                p.Current is int value && (value < 0 || value > p.Maximum)) ||
            character.Resources.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != character.Resources.Count)
            return Fail("resource-projection-unresolved", "Projected ordinary resources are invalid.");

        if (!authority.Authorizes(context, command))
            return Fail("unauthorized", "The host did not verify the rest, policy and exact event evidence.");

        // The entire authorized rest is staged locally. Internal revisions
        // stay at the original root revision; only the final combined state
        // advances it once. No intermediate result is returned on failure.
        var staged = initial;
        NativeHealthResult ApplyChild(NativeHealthCommand child)
        {
            var result = NativeHealthResolution.Apply(staged, child,
                new ExactChildAuthority(staged, child));
            if (result.Status == "resolved" && result.State is { } next)
                staged = next with { Revision = initial.Revision };
            return result;
        }

        foreach (var spend in command.HitDieSpends)
        {
            var result = ApplyChild(new(spend.EventId, initial.Revision,
                NativeHealthOperation.SpendHitDie, HitDieOccurrenceId: spend.PoolOccurrenceId,
                DieRoll: spend.Roll, ConstitutionModifier: constitution,
                MinimumDieHealing: policy.MinimumDieHealing));
            if (result.Status != "resolved") return Fail(result.Status, result.Reason ?? "Hit Die expenditure failed.");
        }
        foreach (var contribution in command.HealingContributions)
        {
            var result = ApplyChild(new(contribution.EventId, initial.Revision,
                NativeHealthOperation.Heal, contribution.Amount));
            if (result.Status != "resolved") return Fail(result.Status, result.Reason ?? "Rest healing failed.");
        }
        if (policy.RestoreFullHitPoints)
        {
            var result = ApplyChild(new(context.RestEventId, initial.Revision,
                NativeHealthOperation.Heal, initial.MaximumHitPoints));
            if (result.Status != "resolved") return Fail(result.Status, result.Reason ?? "Rest healing failed.");
        }
        var recovery = firstPartyLongRest ? FirstPartyLongRestDice(staged.HitDice) : policy.RecoverHitDice;
        if (recovery.Count > 0)
        {
            var result = ApplyChild(new(context.RestEventId, initial.Revision,
                NativeHealthOperation.RecoverHitDice, HitDieRecovery: recovery));
            if (result.Status != "resolved") return Fail(result.Status, result.Reason ?? "Hit Die recovery failed.");
        }
        if (policy.ExpireTemporaryGrantId is not null)
        {
            var result = ApplyChild(new(context.RestEventId, initial.Revision,
                NativeHealthOperation.ExpireTemporaryHitPoints, TemporaryGrantId: policy.ExpireTemporaryGrantId));
            if (result.Status != "resolved") return Fail(result.Status, result.Reason ?? "Temporary HP expiration failed.");
        }

        NativeOrdinaryCastingResourcePlan? ordinaryPlan = null;
        bool IsOrdinary(string id) => id == NativeOrdinaryCastingResourceProjection.PointsId ||
            id.StartsWith("resource.spell-slot.", StringComparison.Ordinal);
        if (context.OrdinaryCasting is { } ordinary)
        {
            if (ordinary.Status != "resolved" || ordinary.EffectiveLevel <= 0 ||
                ordinary.Resources is null || ordinary.Resources.Count is < 1 or > 9 ||
                ordinary.Resources.Any(r => r is null || !Id(r.Id) || !IsOrdinary(r.Id) ||
                    r.Current is null) ||
                ordinary.Resources.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != ordinary.Resources.Count)
                return Fail("ordinary-casting-unresolved", "Verified ordinary casting state is incomplete.");
            var saved = ordinary.Resources.ToDictionary(r => r.Id, r => r.Current!.Value,
                StringComparer.Ordinal);
            var canonical = NativeOrdinaryCastingResourceProjection.Project(
                ordinary.EffectiveLevel, ordinary.Profile, saved, ordinary.HighTierMask);
            if (canonical.Status != "resolved" || canonical.MaximumTier != ordinary.MaximumTier ||
                !canonical.Resources.SequenceEqual(ordinary.Resources))
                return Fail("ordinary-casting-unresolved", "Ordinary casting projection does not match the saved profile.");
            ordinaryPlan = NativeOrdinaryCastingResourceProjection.Recover(
                ordinary.EffectiveLevel, ordinary.Profile, saved, ordinary.HighTierMask, context.Rest);
            if (ordinaryPlan.Status != "resolved")
                return Fail("ordinary-casting-unresolved", ordinaryPlan.Reason ?? "Ordinary recovery failed.");
        }
        else if (character.Resources.Any(r => IsOrdinary(r.Id)))
            return Fail("ordinary-casting-unresolved", "Ordinary recovery requires a verified profile and usage history.");

        var changes = new List<NativeResourceChange>();
        var unresolved = new List<string>();
        foreach (var resource in character.Resources)
        {
            // The verified ordinary projection supersedes old generic slot
            // projections. Never recover the same ordinary pool twice.
            if (IsOrdinary(resource.Id)) continue;
            if (resource.Current is not int current)
            {
                unresolved.Add(resource.Id);
                continue;
            }
            var result = NativeResourceResolution.Recover(resource, current, context.Rest);
            if (result.Status != "resolved")
            {
                unresolved.Add(resource.Id);
                continue;
            }
            changes.Add(result);
        }
        // Unresolved ordinary pools are never silently reset. The caller
        // receives no committable state until those dependent resources are
        // resolved or a separate approved applicability policy is provided.
        if (unresolved.Count > 0)
            return new("resource-recovery-unresolved", UnresolvedResourceIds: unresolved.AsReadOnly(),
                Reason: "One or more projected resources have unresolved recovery.");
        return new("resolved", staged with { Revision = initial.Revision + 1 },
            changes.AsReadOnly(), command.HitDieSpends.Count,
            staged.CurrentHitPoints - initial.CurrentHitPoints, [],
            RecoveredFromZero: initial.CurrentHitPoints == 0 && staged.CurrentHitPoints > 0,
            OrdinaryCasting: ordinaryPlan);
    }

    private static IReadOnlyList<NativeHitDieRecovery> FirstPartyLongRestDice(
        IReadOnlyList<NativeHitDiePool> pools)
    {
        // Count earned dice across all classes before rounding. Spend recovery
        // on larger dice first, with a canonical tie-break across class pools.
        var budget = Math.Max(1L, pools.Sum(p => (long)p.Entitlement.Maximum) / 2);
        var recovery = new List<NativeHitDieRecovery>();
        foreach (var pool in pools.OrderByDescending(p => p.Entitlement.Faces)
                     .ThenBy(p => p.Entitlement.OccurrenceId, StringComparer.Ordinal))
        {
            var recovered = (int)Math.Min(budget, pool.Entitlement.Maximum - pool.Remaining);
            if (recovered > 0) recovery.Add(new(pool.Entitlement.OccurrenceId, recovered));
            budget -= recovered;
            if (budget == 0) break;
        }
        return recovery;
    }

    // Private, exact, nonreusable authorization for an internally constructed
    // child operation of a previously authorized root rest. It is not a host
    // authority and cannot accept arbitrary caller-provided health commands.
    private sealed class ExactChildAuthority(NativeHealthState expectedState,
        NativeHealthCommand expectedCommand) : INativeHealthAuthority
    {
        public bool Authorizes(NativeHealthState state, NativeHealthCommand command) =>
            ReferenceEquals(state, expectedState) && ReferenceEquals(command, expectedCommand);
    }
}
