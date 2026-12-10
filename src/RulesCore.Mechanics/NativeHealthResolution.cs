using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Distinct earned pool, not an additional HP gain. The class occurrence
/// preserves mixed die sizes and the owner chooses the actual pool to spend.</summary>
public sealed record NativeHitDieEntitlement(string OccurrenceId, string SourceId, int Faces, int Maximum);
public sealed record NativeHitDieEntitlementResult(string Status,
    IReadOnlyList<NativeHitDieEntitlement> Pools, string? Reason = null);

public static class NativeHitDieEntitlements
{
    /// <summary>Read class-granted dice from verified native advancement inputs.
    /// Nonclass dice (creature/forms) require their own authorized source.</summary>
    public static NativeHitDieEntitlementResult Project(NativeCatalogSnapshot catalog,
        NativeCharacterRequest request)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        NativeHitDieEntitlementResult Fail(string reason) => new("unresolved", [], reason);
        if (request is null || request.Advancements is null ||
            request.RulesetId != catalog.RulesetId || request.Fingerprint != catalog.Fingerprint ||
            request.Advancements.Count > 100)
            return Fail("Invalid advancement input or catalog.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var classes = new HashSet<string>(StringComparer.Ordinal);
        var pools = new List<NativeHitDieEntitlement>();
        foreach (var a in request.Advancements)
        {
            if (a is null || string.IsNullOrWhiteSpace(a.OccurrenceId) || a.OccurrenceId.Length > 128 ||
                string.IsNullOrWhiteSpace(a.ClassId) || a.Level is < 1 or > 1000 ||
                !ids.Add(a.OccurrenceId) || !classes.Add(a.ClassId) ||
                !catalog.TryGetById(a.ClassId, out var entity) || entity?.Category != "class" ||
                entity.Definition.TryGetProperty("selectable", out var flag) && flag.ValueKind == JsonValueKind.False ||
                !Object(entity.Definition, "definition", out var body) ||
                !Object(body, "hitDie", out var die) || Number(die, "number") != 1 ||
                Number(die, "faces") is not int faces || faces is < 1 or > 1000 ||
                !body.TryGetProperty("progression", out var rows) || rows.ValueKind != JsonValueKind.Array)
                return Fail("Class occurrence or Hit Die profile is unavailable.");
            var levels = rows.EnumerateArray().Select(row => Number(row, "level")).ToArray();
            if (levels.Any(level => level is null or < 1) ||
                levels.Distinct().Count() != levels.Length ||
                Enumerable.Range(1, a.Level).Any(level => !levels.Contains(level)))
                return Fail("Class progression is incomplete or ambiguous.");
            pools.Add(new(a.OccurrenceId, a.ClassId, faces, a.Level));
        }
        return new("resolved", pools.AsReadOnly());
    }

    /// <summary>Project explicitly authored individual pools, including
    /// recorded or explicitly fixed base HP gains. Does not grant HP or
    /// initialize remaining dice. Both ordinary creature and character
    /// recipient projections use this validation and identity construction.</summary>
    internal static NativeHitDieEntitlementResult ProjectIndividualPools(string ownerId,
        IReadOnlyList<NativeCreatureDiePool> pools)
    {
        bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;
        if (!Id(ownerId) || pools.Count > 100 ||
            pools.Any(p => p is null || !Id(p.PoolId) || !Id(p.SourceId) ||
                !p.ValidGains ||
                ownerId.Length + p.PoolId.Length + 6 > 160) ||
            pools.Select(p => p.PoolId).Distinct(StringComparer.Ordinal).Count() != pools.Count)
            return new("unresolved", [], "Invalid or overlapping individual Hit Die pools.");
        return new("resolved", pools.Select(p => new NativeHitDieEntitlement(
            ownerId.Length + ":" + ownerId + ":" + p.PoolId, p.SourceId, p.Faces, p.Count)).ToArray());
    }

    private static bool Object(JsonElement parent, string key, out JsonElement value)
    {
        value = default;
        return parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(key, out value) &&
            value.ValueKind == JsonValueKind.Object;
    }

    private static int? Number(JsonElement parent, string key) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;
}

/// <summary>One exact HP owner (primary creature or authorized separate form).
/// Maxima and die entitlements are supplied by the verified owning host,
/// not derived from current HP. A snapshot is never a new character record.</summary>
public sealed record NativeHealthState(string OwnerId, long Revision, int MaximumHitPoints,
    int CurrentHitPoints, NativeTemporaryHitPoints? TemporaryHitPoints,
    bool Dead, bool StableAtZero, IReadOnlyList<NativeHitDiePool> HitDice,
    int DeathSaveSuccesses = 0, int DeathSaveFailures = 0);
public sealed record NativeTemporaryHitPoints(string GrantId, int Remaining);
public sealed record NativeHitDiePool(NativeHitDieEntitlement Entitlement, int Remaining);

public enum NativeHealthOperation
{
    Heal, SpendHitDie, GrantTemporaryHitPoints, ExpireTemporaryHitPoints,
    Stabilize, RecoverHitDice, ApplyDamage, DeathSave, RecordDamageAtZero, ReduceToZero, ResolveDmDefeat
}
public enum NativeTemporaryHitPointChoice { KeepExisting, AcceptNew }
public sealed record NativeHitDieRecovery(string OccurrenceId, int Amount);

/// <summary>Values are exact resolved event inputs. The authority verifies
/// healing source, applicability, roll, ability modifier and spend trigger;
/// for recovery it verifies the applicable rest policy and allocation.
/// No unrestricted generic heal or resource reset is exposed to clients.</summary>
public sealed record NativeHealthCommand(string EventId, long ExpectedRevision,
    NativeHealthOperation Operation, int Amount = 0,
    string? HitDieOccurrenceId = null, int? DieRoll = null,
    int? ConstitutionModifier = null, int? MinimumDieHealing = null,
    string? TemporaryGrantId = null, NativeTemporaryHitPointChoice? TemporaryChoice = null,
    IReadOnlyList<NativeHitDieRecovery>? HitDieRecovery = null,
    string? DeathSavePolicyId = null, int? DeathSaveNaturalFace = null,
    int? DeathSaveTotal = null, bool? CriticalDamageAtZero = null, int? DamageAtZeroExcess = null);

public interface INativeHealthAuthority
{
    /// <summary>Verify current owner, revision, entitlements and canonical
    /// event evidence, including non-replay. Commit state and all associated
    /// rest/action/resource/effect changes atomically at the owning host.</summary>
    bool Authorizes(NativeHealthState state, NativeHealthCommand command);
}

/// <summary>Candidate for one atomic commit; the host owns storage and
/// condition transitions. Death-save operations require explicit policy and verified evidence.</summary>
public sealed record NativeHealthResult(string Status, NativeHealthState? State = null,
    int? HitPointsRegained = null, bool RecoveredFromZero = false,
    string? Reason = null, int? TemporaryHitPointsLost = null,
    int? HitPointsLost = null, int? ExcessDamage = null,
    bool ReachedZero = false, bool DamagedAtZero = false);

public static class NativeHealthResolution
{
    public const string OrdinaryDeathSavePolicy = "five-e-style-v1";
    private const int Bound = 1_000_000;
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;
    private static NativeHealthResult Fail(string status, string reason) => new(status, Reason: reason);

    internal static bool Valid(NativeHealthState state) =>
        Id(state.OwnerId) && state.Revision >= 0 && state.Revision < long.MaxValue &&
        state.MaximumHitPoints is >= 1 and <= Bound && state.CurrentHitPoints >= 0 &&
        state.CurrentHitPoints <= state.MaximumHitPoints &&
        (!state.Dead || state.CurrentHitPoints == 0 && !state.StableAtZero) &&
        (!state.StableAtZero || state.CurrentHitPoints == 0) &&
        state.DeathSaveSuccesses is >= 0 and <= 2 && state.DeathSaveFailures is >= 0 and <= 3 &&
        (state.DeathSaveFailures < 3 || state.Dead) &&
        (state.CurrentHitPoints == 0 && !state.StableAtZero ||
            state.DeathSaveSuccesses == 0 && state.DeathSaveFailures == 0) &&
        (state.TemporaryHitPoints is null || Id(state.TemporaryHitPoints.GrantId) &&
            state.TemporaryHitPoints.Remaining is >= 1 and <= Bound) &&
        state.HitDice is not null && state.HitDice.Count <= 100 &&
        state.HitDice.All(p => p is not null && p.Entitlement is not null &&
            Id(p.Entitlement.OccurrenceId) && Id(p.Entitlement.SourceId) &&
            p.Entitlement.Faces is >= 1 and <= 1000 &&
            p.Entitlement.Maximum is >= 1 and <= Bound && p.Remaining >= 0 &&
            p.Remaining <= p.Entitlement.Maximum) &&
        state.HitDice.Select(p => p.Entitlement.OccurrenceId).Distinct(StringComparer.Ordinal).Count() == state.HitDice.Count;

    // Only the composed damage settlement calls this after verifying the
    // actual excess, initial HP, exact choice and source-specific entitlement.
    // No public generic death/revival command or survival resource is created.
    internal static NativeHealthState SettleAuthorizedDefeat(NativeHealthState state,
        NativeCombatDefeatKind kind) => kind switch
    {
        NativeCombatDefeatKind.MassiveDamage or NativeCombatDefeatKind.DmDefeat =>
            state with { Revision = state.Revision + 1, Dead = true, StableAtZero = false },
        NativeCombatDefeatKind.Knockout =>
            state with { Revision = state.Revision + 1, StableAtZero = true,
                DeathSaveSuccesses = 0, DeathSaveFailures = 0 },
        NativeCombatDefeatKind.RelentlessEndurance =>
            state with { Revision = state.Revision + 1, CurrentHitPoints = 1, StableAtZero = false,
                DeathSaveSuccesses = 0, DeathSaveFailures = 0 },
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    // Exact, independently authorized dispositions for decreased or removed
    // entitlements. Null pool balance means the pool ceases to exist. The
    // caller verifies source terms and receipts; this is not a public command.
    public sealed record EntitlementLoss(int? CurrentHitPoints,
        IReadOnlyDictionary<string, int?> HitDice);

    internal static NativeHealthResult ReceiveEntitlementIncrease(NativeHealthState state,
        int maximum, IReadOnlyList<NativeHitDieEntitlement> entitlements,
        IReadOnlyDictionary<string, int> newPoolBalances) =>
        ReceiveEntitlementChange(state, maximum, entitlements, newPoolBalances, null);

    // A changed maximum is neither healing nor damage. Preserve unrelated
    // balances and mortality, and require an exact disposition for every
    // decreasing/removed pool. No default clamp or resurrection.
    internal static NativeHealthResult ReceiveEntitlementChange(NativeHealthState state,
        int maximum, IReadOnlyList<NativeHitDieEntitlement> entitlements,
        IReadOnlyDictionary<string, int> newPoolBalances, EntitlementLoss? loss,
        IReadOnlyDictionary<string, int>? increasedPoolBalances = null)
    {
        const string unresolved = "entitlement-transition-unresolved";
        if (!Valid(state) || maximum is < 1 or > Bound ||
            entitlements.Count > 100 || entitlements.Any(p => p is null || !Id(p.OccurrenceId)) ||
            entitlements.Select(p => p.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != entitlements.Count)
            return Fail(unresolved, "Invalid health entitlements.");
        var previous = state.HitDice.ToDictionary(p => p.Entitlement.OccurrenceId, StringComparer.Ordinal);
        var proposed = entitlements.ToDictionary(p => p.OccurrenceId, StringComparer.Ordinal);
        var affected = previous.Values.Where(p => !proposed.TryGetValue(p.Entitlement.OccurrenceId, out var next) ||
            next.Maximum < p.Entitlement.Maximum).ToArray();
        if (previous.Values.Any(p => proposed.TryGetValue(p.Entitlement.OccurrenceId, out var next) &&
            (next.SourceId != p.Entitlement.SourceId || next.Faces != p.Entitlement.Faces)))
            return Fail(unresolved, "Changing an existing pool's identity or die faces requires its owning rule.");
        var increased = previous.Values.Where(p => proposed.TryGetValue(p.Entitlement.OccurrenceId, out var next) &&
            next.Maximum > p.Entitlement.Maximum).ToArray();
        // Ordinary callers do not supply this evidence. A verified
        // progression receiver must specify the balance increment for
        // each retained growing pool, bounded by newly earned dice.
        // Never refill previously spent dice or infer a default.
        if ((increasedPoolBalances?.Count ?? 0) != increased.Length ||
            increased.Any(p => increasedPoolBalances is null ||
                !increasedPoolBalances.TryGetValue(p.Entitlement.OccurrenceId, out var add) ||
                add < 0 || add > proposed[p.Entitlement.OccurrenceId].Maximum - p.Entitlement.Maximum))
            return Fail(unresolved, "Every increased retained pool needs its exact authorized balance increment.");
        bool hpDecrease = maximum < state.MaximumHitPoints;
        if (hpDecrease || affected.Length != 0)
        {
            if (loss is null || loss.HitDice is null || loss.HitDice.Count != affected.Length ||
                hpDecrease != loss.CurrentHitPoints.HasValue ||
                affected.Any(p => !loss.HitDice.TryGetValue(p.Entitlement.OccurrenceId, out var remaining) ||
                    (proposed.TryGetValue(p.Entitlement.OccurrenceId, out var next)
                        ? remaining is not int n || n < 0 || n > next.Maximum || n > p.Remaining
                        : remaining is not null)))
                return Fail(unresolved, "Every decreased or removed entitlement requires an exact authorized disposition.");
        }
        else if (loss is not null)
            return Fail(unresolved, "No entitlement loss to settle.");
        var current = loss?.CurrentHitPoints ?? state.CurrentHitPoints;
        if (current < 0 || current > maximum || current > state.CurrentHitPoints ||
            (current == 0) != (state.CurrentHitPoints == 0))
            return Fail(unresolved, "A health balance change may not heal, defeat or revive; use the existing health settlement.");
        var newPools = entitlements.Where(p => !previous.ContainsKey(p.OccurrenceId)).ToArray();
        if (newPoolBalances.Count != newPools.Length ||
            newPools.Any(p => !newPoolBalances.TryGetValue(p.OccurrenceId, out var balance) ||
                balance < 0 || balance > p.Maximum))
            return Fail("initial-balance-required", "Each actual new pool needs an explicitly authorized initial balance.");
        if (maximum == state.MaximumHitPoints && newPools.Length == 0 && affected.Length == 0 && increased.Length == 0)
            return new("resolved", state);
        var nextState = state with
        {
            Revision = state.Revision + 1, MaximumHitPoints = maximum, CurrentHitPoints = current,
            HitDice = entitlements.Select(p => previous.TryGetValue(p.OccurrenceId, out var old)
                ? new NativeHitDiePool(p, loss is not null && loss.HitDice.TryGetValue(p.OccurrenceId, out var remaining)
                    ? remaining!.Value : old.Remaining + (increasedPoolBalances?.GetValueOrDefault(p.OccurrenceId) ?? 0))
                : new NativeHitDiePool(p, newPoolBalances[p.OccurrenceId])).ToArray()
        };
        return Valid(nextState) ? new("resolved", nextState) :
            Fail(unresolved, "Proposed individual health entitlements invalid.");
    }

    public static NativeHealthResult Apply(NativeHealthState state, NativeHealthCommand command,
        INativeHealthAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!Valid(state) || !Id(command.EventId) || !Enum.IsDefined(command.Operation) ||
            command.Operation == NativeHealthOperation.ResolveDmDefeat ||
            command.Amount is < 0 or > Bound ||
            (command.DamageAtZeroExcess is not null && command.Operation != NativeHealthOperation.RecordDamageAtZero) ||
            (command.Operation is not (NativeHealthOperation.DeathSave or NativeHealthOperation.RecordDamageAtZero) &&
                (command.DeathSavePolicyId is not null || command.DeathSaveNaturalFace is not null ||
                    command.DeathSaveTotal is not null || command.CriticalDamageAtZero is not null)))
            return Fail("invalid-input", "Invalid health snapshot or event.");
        if (state.Revision != command.ExpectedRevision)
            return Fail("stale-revision", "The current health state changed.");
        if (!authority.Authorizes(state, command))
            return Fail("unauthorized", "The host did not verify the event and current health snapshot.");
        if (state.Dead && command.Operation != NativeHealthOperation.ExpireTemporaryHitPoints)
            return Fail("dead", "Ordinary health operations do not change a dead creature's state.");

        NativeHealthResult Commit(NativeHealthState next, int? healed = null) =>
            new("resolved", next with { Revision = state.Revision + 1,
                HitDice = Array.AsReadOnly(next.HitDice.ToArray()) }, healed,
                state.CurrentHitPoints == 0 && next.CurrentHitPoints > 0);
        NativeHealthResult Heal(NativeHealthState next, int amount)
        {
            var regained = Math.Min(amount, next.MaximumHitPoints - next.CurrentHitPoints);
            var current = next.CurrentHitPoints + regained;
            return Commit(next with { CurrentHitPoints = current,
                StableAtZero = current == 0 && next.StableAtZero,
                DeathSaveSuccesses = current > 0 ? 0 : next.DeathSaveSuccesses,
                DeathSaveFailures = current > 0 ? 0 : next.DeathSaveFailures }, regained);
        }

        bool HasUnrelatedInputs() => command.HitDieOccurrenceId is not null || command.DieRoll is not null ||
            command.ConstitutionModifier is not null || command.MinimumDieHealing is not null ||
            command.TemporaryGrantId is not null || command.TemporaryChoice is not null ||
            command.HitDieRecovery is not null;

        NativeHealthResult RecordFailures(int count)
        {
            int failures = Math.Min(3, state.DeathSaveFailures + count);
            return Commit(state with { DeathSaveFailures = failures,
                StableAtZero = false, Dead = failures == 3 });
        }

        switch (command.Operation)
        {
            case NativeHealthOperation.Heal:
                return Heal(state, command.Amount);
            case NativeHealthOperation.DeathSave:
            {
                if (command.DeathSavePolicyId != OrdinaryDeathSavePolicy)
                    return Fail("unsupported-policy", "An applicable verified ordinary death-save policy is required.");
                if (HasUnrelatedInputs() || command.Amount != 0 || command.CriticalDamageAtZero is not null ||
                    command.DeathSaveNaturalFace is not int face || face is < 1 or > 20 ||
                    command.DeathSaveTotal is not int total)
                    return Fail("invalid-input", "The exact selected death-save die and resolved total are required.");
                if (state.CurrentHitPoints != 0 || state.StableAtZero)
                    return Fail("ineligible", "Only a living, unstable creature at zero HP makes an ordinary death save.");
                // No universal BAB, ability, PM or critical escalation on a
                // death save. The authority verifies any applicable modifiers.
                if (face == 20) return Heal(state, 1);
                if (face == 1) return RecordFailures(2);
                if (total < 10) return RecordFailures(1);
                int successes = state.DeathSaveSuccesses + 1;
                return successes == 3
                    ? Commit(state with { StableAtZero = true, DeathSaveSuccesses = 0, DeathSaveFailures = 0 })
                    : Commit(state with { DeathSaveSuccesses = successes });
            }
            case NativeHealthOperation.RecordDamageAtZero:
            {
                if (command.DeathSavePolicyId != OrdinaryDeathSavePolicy)
                    return Fail("unsupported-policy", "An applicable verified ordinary death-save policy is required.");
                if (HasUnrelatedInputs() || command.Amount <= 0 ||
                    command.DeathSaveNaturalFace is not null || command.DeathSaveTotal is not null ||
                    command.CriticalDamageAtZero is not bool critical)
                    return Fail("invalid-input", "The exact prior qualifying damage and critical status are required.");
                if (state.CurrentHitPoints != 0)
                    return Fail("ineligible", "Damage-at-zero settlement requires a creature already at zero HP.");
                // The composed damage receiver supplies actual excess after
                // temporary HP absorption. Legacy standalone callers without
                // that evidence retain the conservative amount-based gate.
                if (command.DamageAtZeroExcess is int excess && (excess < 0 || excess > command.Amount))
                    return Fail("invalid-input", "Actual excess must be within the prior verified damage.");
                if ((command.DamageAtZeroExcess ?? command.Amount) >= state.MaximumHitPoints)
                    return Fail("adjudication-required", "Settle massive damage before ordinary death-save settlement.");
                // ApplyDamage is the damage mutation; this is the separately
                // authorized once-only consequence of that already staged event.
                return RecordFailures(critical ? 2 : 1);
            }
            case NativeHealthOperation.ReduceToZero:
            {
                if (HasUnrelatedInputs() || command.Amount != 0)
                    return Fail("invalid-input", "A direct zero-HP consequence is not an amount of damage.");
                // Only an independently authorized source-defined direct
                // reduction (e.g. a settled triple critical) can use this path.
                // It is not damage, massive damage, death or a defeat grant.
                // Preserve temporary HP: this operation changes ordinary HP only.
                return Commit(state with { CurrentHitPoints = 0 }) with
                {
                    HitPointsLost = state.CurrentHitPoints,
                    ReachedZero = state.CurrentHitPoints > 0
                };
            }
            case NativeHealthOperation.ApplyDamage:
            {
                if (HasUnrelatedInputs())
                    return Fail("invalid-input", "Damage cannot carry unrelated health operation inputs.");
                int absorbed = Math.Min(command.Amount, state.TemporaryHitPoints?.Remaining ?? 0);
                int remaining = command.Amount - absorbed;
                int lost = Math.Min(remaining, state.CurrentHitPoints);
                int current = state.CurrentHitPoints - lost;
                var temporary = state.TemporaryHitPoints;
                if (absorbed > 0 && temporary is not null)
                    temporary = absorbed == temporary.Remaining ? null :
                        temporary with { Remaining = temporary.Remaining - absorbed };
                // The owning zero-HP procedure settles death saves, stability,
                // defeat, form transitions and source-specific exceptions.
                return Commit(state with { CurrentHitPoints = current,
                    TemporaryHitPoints = temporary }) with
                {
                    TemporaryHitPointsLost = absorbed, HitPointsLost = lost,
                    ExcessDamage = remaining - lost,
                    ReachedZero = state.CurrentHitPoints > 0 && current == 0,
                    DamagedAtZero = state.CurrentHitPoints == 0 && command.Amount > 0
                };
            }
            case NativeHealthOperation.SpendHitDie:
            {
                var pool = state.HitDice.SingleOrDefault(p => p.Entitlement.OccurrenceId == command.HitDieOccurrenceId);
                if (pool is null) return Fail("hit-die-unavailable", "Select an earned Hit Die pool.");
                if (command.DieRoll is not int die || command.ConstitutionModifier is not int modifier ||
                    modifier is < -Bound or > Bound || command.MinimumDieHealing is not int minimum ||
                    minimum is < 0 or > 1 || command.Amount != 0)
                    return Fail("invalid-hit-die", "The verified roll, Constitution modifier and minimum healing policy are required.");
                var roll = NativeRolls.Resolve(NativeRollMode.Normal, die, sides: pool.Entitlement.Faces);
                if (roll.Status != "resolved")
                    return Fail("invalid-roll", "Roll the selected earned die.");
                var change = NativeResourceResolution.Spend(
                    new NativeResource(pool.Entitlement.OccurrenceId, pool.Entitlement.Maximum,
                        pool.Remaining, "unsupported"), pool.Remaining, 1);
                if (change.Status != "resolved" || change.Current is null)
                    return Fail(change.Status, "Hit Die expenditure failed.");
                var next = state with { HitDice = state.HitDice.Select(p =>
                    p == pool ? p with { Remaining = change.Current.Value } : p).ToArray() };
                return Heal(next, Math.Max(minimum, die + modifier));
            }
            case NativeHealthOperation.GrantTemporaryHitPoints:
            {
                if (!Id(command.TemporaryGrantId) || command.TemporaryChoice is { } choice && !Enum.IsDefined(choice))
                    return Fail("invalid-temporary-grant", "An exact temporary HP source and valid replacement choice are required.");
                if (command.Amount == 0) return Commit(state);
                if (state.TemporaryHitPoints is not null)
                {
                    if (command.TemporaryChoice is null)
                        return Fail("choice-required", "Keep existing temporary HP or accept the new grant; never add them.");
                    if (command.TemporaryChoice == NativeTemporaryHitPointChoice.KeepExisting)
                        return Commit(state);
                }
                return Commit(state with { TemporaryHitPoints = new(command.TemporaryGrantId!, command.Amount) });
            }
            case NativeHealthOperation.ExpireTemporaryHitPoints:
                if (!Id(command.TemporaryGrantId) ||
                    state.TemporaryHitPoints?.GrantId != command.TemporaryGrantId)
                    return Fail("temporary-grant-mismatch", "Only the exact active grant may expire.");
                return Commit(state with { TemporaryHitPoints = null });
            case NativeHealthOperation.Stabilize:
                if (state.CurrentHitPoints != 0)
                    return Fail("ineligible-stabilization", "Stabilization applies at zero HP only.");
                return Commit(state with { StableAtZero = true, DeathSaveSuccesses = 0, DeathSaveFailures = 0 });
            case NativeHealthOperation.RecoverHitDice:
            {
                // No universal rest-policy assumption: the authorized recovery
                // event supplies exact approved per-pool allocations.
                if (command.HitDieRecovery is null || command.HitDieRecovery.Count > state.HitDice.Count ||
                    command.HitDieRecovery.Any(p => p is null || !Id(p.OccurrenceId) || p.Amount <= 0) ||
                    command.HitDieRecovery.Select(p => p.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != command.HitDieRecovery.Count)
                    return Fail("invalid-recovery", "Distinct approved recovery allocations are required.");
                var next = state.HitDice.ToDictionary(p => p.Entitlement.OccurrenceId, StringComparer.Ordinal);
                foreach (var allocation in command.HitDieRecovery)
                {
                    if (!next.TryGetValue(allocation.OccurrenceId, out var p) ||
                        allocation.Amount > p.Entitlement.Maximum - p.Remaining)
                        return Fail("invalid-recovery", "Recovery exceeds an earned pool or references an unknown pool.");
                    next[allocation.OccurrenceId] = p with { Remaining = p.Remaining + allocation.Amount };
                }
                return Commit(state with { HitDice = state.HitDice.Select(p => next[p.Entitlement.OccurrenceId]).ToArray() });
            }
            default:
                return Fail("unsupported", "Unsupported health operation.");
        }
    }
}
