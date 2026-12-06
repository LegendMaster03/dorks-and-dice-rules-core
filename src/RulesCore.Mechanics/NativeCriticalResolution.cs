using RulesCore.Content;

namespace RulesCore.Mechanics;

public enum NativeCriticalDirection { Success, Failure }
public enum NativeCriticalRollScope { Attack, AbilityCheck, SavingThrow, Other }
public enum NativeCriticalOutcome { OrdinaryCritical, EscalationRollRequired, BaseDiceDamage,
    GmAdjudication, ReduceTargetToZero, ReduceActorToZero }

/// <summary>Exact natural dice for one roll occurrence. Selected initial face
/// is the real qualifying die, not a modified total. For an expanded attack
/// threat the actual attack must hit. Scope is explicitly selected by the table.</summary>
public sealed record NativeCriticalChainRequest(string EncounterId, string RollEventId,
    string ActorId, NativeCriticalRollScope Scope, bool Enabled, bool ScopeEnabled,
    int InitialNaturalFace, bool InitialQualifies, int CriticalThreatMinimum,
    IReadOnlyList<int> EscalationFaces, string? TargetId = null);

public interface INativeCriticalAuthority
{
    /// <summary>Verify table option and scope, exact original roll and
    /// qualification (including expanded attack hit), natural die provenance,
    /// source-specific threat range, actual straight escalation rolls, current
    /// participants and non-replay. No reroll or numerical substitution is
    /// implicitly authorized. Resolve special zero-HP defenses separately.</summary>
    bool Authorizes(NativeCriticalChainRequest request);
}

public sealed record NativeCriticalChainResult(string Status, NativeCriticalDirection? Direction = null,
    int? Tier = null, NativeCriticalOutcome? Outcome = null,
    string? ZeroHpOwnerId = null, string? Reason = null);

/// <summary>Eligible originating-attack damage dice (base and other eligible dice). Each set contains exactly the
/// individual natural faces for one additional roll of the base group.
/// Static modifiers and expressly non-escalating supplemental dice are composed separately.</summary>
public sealed record NativeCriticalBaseDice(int Count, int Faces,
    IReadOnlyList<IReadOnlyList<int>> AdditionalRolls);

public sealed record NativeCriticalBaseDamageResult(string Status, int? BaseDiceSubtotal = null,
    int? MaximizedBase = null, int? AdditionalDiceTotal = null, string? Reason = null);

public sealed record NativeCriticalDamageSubtotalResult(string Status, int? Subtotal = null,
    int? EligibleDiceSubtotal = null, int? StaticModifier = null, int? SupplementalDiceSubtotal = null,
    string? Reason = null);

public static class NativeCriticalResolution
{
    private const int Bound = 100_000;
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativeCriticalChainResult Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeCriticalChainResult Resolve(NativeCriticalChainRequest r, INativeCriticalAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(authority);
        if (!Id(r.EncounterId) || !Id(r.RollEventId) || !Id(r.ActorId) ||
            !Enum.IsDefined(r.Scope) || r.InitialNaturalFace is < 1 or > 20 ||
            r.CriticalThreatMinimum is < 2 or > 20 ||
            r.EscalationFaces is null || r.EscalationFaces.Count > 2 ||
            r.EscalationFaces.Any(x => x is < 1 or > 20) ||
            (r.TargetId is not null && !Id(r.TargetId)) ||
            (r.Scope == NativeCriticalRollScope.Attack && !Id(r.TargetId)))
            return Fail("invalid-input", "Invalid exact critical roll evidence.");
        if (!authority.Authorizes(r))
            return Fail("unauthorized", "The table policy and actual natural dice were not verified.");
        if (!r.InitialQualifies || (r.InitialNaturalFace != 1 && r.InitialNaturalFace < r.CriticalThreatMinimum))
            return Fail("not-critical", "No qualifying initial critical result.");

        var direction = r.InitialNaturalFace == 1 ? NativeCriticalDirection.Failure : NativeCriticalDirection.Success;
        if (!r.Enabled || !r.ScopeEnabled)
            return r.EscalationFaces.Count == 0
                ? new("resolved", direction, 1, NativeCriticalOutcome.OrdinaryCritical)
                : Fail("invalid-input", "Escalation is not enabled for this roll.");

        int tier = 1;
        bool allTwenties = r.InitialNaturalFace == 20;
        bool finished = false;
        foreach (int face in r.EscalationFaces)
        {
            if (finished)
                return Fail("unexpected-die", "The critical chain already ended.");
            bool qualifies = direction == NativeCriticalDirection.Success
                ? face >= r.CriticalThreatMinimum : face == 1;
            if (!qualifies)
            {
                finished = true;
                continue;
            }
            tier++;
            allTwenties &= face == 20;
            finished = tier == 3 || direction == NativeCriticalDirection.Success && tier == 2 && !allTwenties;
        }

        if (!finished)
            return new("roll-required", direction, tier, NativeCriticalOutcome.EscalationRollRequired);

        if (tier == 3)
        {
            if (r.Scope != NativeCriticalRollScope.Attack)
                return new("adjudication-required", direction, tier, NativeCriticalOutcome.GmAdjudication,
                    Reason: "Triple consequences outside the ordinary combat attack scope are not finalized.");
            return direction == NativeCriticalDirection.Success
                ? new("resolved", direction, tier, NativeCriticalOutcome.ReduceTargetToZero, r.TargetId)
                : new("resolved", direction, tier, NativeCriticalOutcome.ReduceActorToZero, r.ActorId);
        }

        return new("resolved", direction, tier,
            direction == NativeCriticalDirection.Success && r.Scope == NativeCriticalRollScope.Attack
                ? NativeCriticalOutcome.BaseDiceDamage : NativeCriticalOutcome.GmAdjudication);
    }

    /// <summary>Pure base-dice subtotal, not final damage and not evidence of
    /// critical entitlement. The verified chain/attack owner must supply the
    /// eligible base groups and exact independent dice. No static or rider
    /// treatment is inferred.</summary>
    public static NativeCriticalBaseDamageResult CalculateBaseDice(int tier,
        IReadOnlyList<NativeCriticalBaseDice> groups)
    {
        if (tier is < 1 or > 2 || groups is null || groups.Count is < 1 or > 100)
            return new("invalid-input", Reason: "Single or double critical and eligible base dice required.");
        long maximum = 0, extra = 0;
        foreach (var g in groups)
        {
            if (g is null || g.Count is < 1 or > Bound || g.Faces is < 2 or > Bound ||
                g.AdditionalRolls is null || g.AdditionalRolls.Count != tier ||
                g.AdditionalRolls.Any(set => set is null || set.Count != g.Count ||
                    set.Any(face => face < 1 || face > g.Faces)))
                return new("invalid-input", Reason: "Each base group needs the exact additional natural dice for its tier.");
            maximum += (long)g.Count * g.Faces;
            foreach (var set in g.AdditionalRolls)
                extra += set.Sum(x => (long)x);
            if (maximum + extra > int.MaxValue)
                return new("invalid-input", Reason: "Base damage exceeds the supported range.");
        }
        return new("resolved", (int)(maximum + extra), (int)maximum, (int)extra);
    }
    /// <summary>Pure subtotal for one owner-verified damage grouping. Eligible
    /// attack dice maximize and repeat; flat modifiers and already verified
    /// non-escalating supplemental rolls enter once. This does not select a
    /// grouping, verify entitlement or perform mitigation/health settlement.</summary>
    public static NativeCriticalDamageSubtotalResult CalculateDamageSubtotal(int tier,
        IReadOnlyList<NativeCriticalBaseDice> eligibleDice, int staticModifier,
        int supplementalDiceSubtotal)
    {
        if (tier is < 1 or > 2 || eligibleDice is null || supplementalDiceSubtotal < 0)
            return new("invalid-input", Reason: "Single or double critical and valid once-only damage required.");
        int diceSubtotal = 0;
        if (eligibleDice.Count != 0)
        {
            var dice = CalculateBaseDice(tier, eligibleDice);
            if (dice.Status != "resolved" || dice.BaseDiceSubtotal is not int resolved)
                return new(dice.Status, Reason: dice.Reason);
            diceSubtotal = resolved;
        }
        long total = (long)diceSubtotal + staticModifier + supplementalDiceSubtotal;
        if (total is < int.MinValue or > int.MaxValue)
            return new("invalid-input", Reason: "Damage subtotal exceeds supported range.");
        // Keep signed subtotal: grouping, nonnegative damage floor and
        // mitigation remain with the consuming damage procedure.
        return new("resolved", (int)total, diceSubtotal, staticModifier, supplementalDiceSubtotal);
    }
}


/// <summary>Exact once-only dice: critical-granted or expressly excluded
/// originating supplemental dice. Their source/eligibility is verified by the
/// attack/damage authority; no automatic eligibility or independent event merge.</summary>
public sealed record NativeCriticalOnceDice(int Faces, IReadOnlyList<int> Rolls);
public sealed record NativeTypedCriticalGroup(string DamageTypeId,
    IReadOnlyList<NativeCriticalBaseDice> EligibleDice, int StaticModifier,
    IReadOnlyList<NativeCriticalOnceDice> OnceDice);
public sealed record NativeTypedCriticalDamage(int Tier, IReadOnlyList<NativeTypedCriticalGroup> Groups);
public sealed record NativeTypedCriticalGroupResult(string DamageTypeId, int Subtotal);
public sealed record NativeTypedCriticalResult(string Status,
    IReadOnlyList<NativeTypedCriticalGroupResult>? Groups = null, string? Reason = null);

/// <summary>Historical critical evidence for a single actual attack/contact.
/// This contract does not grant an attack or apply a damage or health mutation.</summary>
public sealed record NativeVerifiedCriticalAttackRequest(NativeVerifiedCombatAttackRequest Attack,
    NativeCriticalChainRequest Chain, string CriticalEvidenceId);

public interface INativeCriticalAttackEvidenceAuthority : INativeCombatAttackAuthority, INativeCriticalAuthority
{
    // Load the exact settled critical evidence for this committed roll and
    // procedure, including the table option, follow-up dice and receipt.
    bool AuthorizesCriticalAttack(NativeCatalogSnapshot catalog, NativeVerifiedCriticalAttackRequest request);
}

public sealed record NativeVerifiedCriticalAttackPlan(string Status,
    NativeVerifiedCombatAttackResult? Attack = null, NativeCriticalChainResult? Consequence = null,
    string? Reason = null);

public static class NativeVerifiedCriticalAttack
{
    /// <summary>Shared critical receiving for physical contact, damaging
    /// attacks and direct-zero handoffs. The procedure owner still receives
    /// the consequence, including GM adjudication, atomically.</summary>
    public static NativeVerifiedCriticalAttackPlan Resolve(NativeCatalogSnapshot catalog,
        NativeVerifiedCriticalAttackRequest request, INativeCriticalAttackEvidenceAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        if (request.Attack is not { } a || request.Chain is not { } chain ||
            string.IsNullOrWhiteSpace(request.CriticalEvidenceId) || request.CriticalEvidenceId.Length > 160 ||
            request.CriticalEvidenceId == a.EventId || chain.Scope != NativeCriticalRollScope.Attack ||
            chain.EncounterId != a.EncounterId || chain.RollEventId != a.EventId ||
            chain.ActorId != a.AttackerId || chain.TargetId != a.DefenderId ||
            chain.CriticalThreatMinimum != a.CriticalThreatMinimum || !chain.InitialQualifies)
            return new("invalid-input", Reason: "Exact historical critical evidence and originating attack required.");
        var roll = NativeVerifiedCombatAttack.Resolve(catalog, a, authority);
        if (roll.Status != "critical-resolution-required" || roll.Attack?.NaturalDie != chain.InitialNaturalFace)
            return new("invalid-input", Reason: "The historical attack does not match the critical chain.");
        if (!authority.AuthorizesCriticalAttack(catalog, request))
            return new("unauthorized", Reason: "The actual historical critical receipt was not verified.");
        var consequence = NativeCriticalResolution.Resolve(chain, authority);
        return new(consequence.Status, roll, consequence, consequence.Reason);
    }
}

public static class NativeTypedCriticalResolution
{
    // The authority verifies actual historical dice, selected table policy and
    // receipt identity. This evaluator additionally binds the resulting tier
    // to the actual verified attack rather than a caller-selected multiplier.
    internal static bool MatchesAttackCritical(NativeVerifiedCombatAttackRequest attack,
        NativeVerifiedCombatAttackResult result, NativeCriticalChainRequest? chain,
        NativeTypedCriticalDamage composition, object authority)
    {
        if (result.Status != "critical-resolution-required" || result.Attack is not { Hit: true } roll ||
            chain is null || authority is not INativeCriticalAuthority criticalAuthority ||
            chain.Scope != NativeCriticalRollScope.Attack || chain.EncounterId != attack.EncounterId ||
            chain.RollEventId != attack.EventId || chain.ActorId != attack.AttackerId ||
            chain.TargetId != attack.DefenderId || chain.InitialNaturalFace != roll.NaturalDie ||
            chain.CriticalThreatMinimum != attack.CriticalThreatMinimum || !chain.InitialQualifies)
            return false;
        var resolved = NativeCriticalResolution.Resolve(chain, criticalAuthority);
        return resolved.Status == "resolved" && resolved.Direction == NativeCriticalDirection.Success &&
            resolved.Tier == composition.Tier && resolved.Outcome is
                NativeCriticalOutcome.OrdinaryCritical or NativeCriticalOutcome.BaseDiceDamage;
    }

    internal static bool MatchesDamageGroups(NativeTypedCriticalResult critical,
        IReadOnlyList<NativeCombatDamageGroup> groups) =>
        critical.Status == "resolved" && critical.Groups is { } typed &&
        typed.Count == groups.Count && groups.Count <= 100 &&
        groups.All(g => g is not null && g.Contributions is { Count: >= 1 and <= 100 } &&
            typed.Any(t => t.DamageTypeId == g.DamageTypeId &&
                t.Subtotal == g.Contributions.Sum(x => (long)x)));

    /// <summary>Pure typed composition of one originating damage event.
    /// Empty groups represent nondamaging contact, not weapon damage.
    /// Separate authorized damage events are not included.</summary>
    public static NativeTypedCriticalResult Resolve(NativeTypedCriticalDamage? request)
    {
        static NativeTypedCriticalResult Fail(string reason) => new("invalid-input", Reason: reason);
        if (request is null || request.Tier is < 1 or > 2 || request.Groups is null ||
            request.Groups.Count > 100)
            return Fail("Exact single or double critical damage groups required.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var results = new List<NativeTypedCriticalGroupResult>();
        foreach (var group in request.Groups)
        {
            if (group is null || string.IsNullOrWhiteSpace(group.DamageTypeId) ||
                group.DamageTypeId.Length > 160 || !seen.Add(group.DamageTypeId) ||
                group.EligibleDice is null || group.OnceDice is null || group.OnceDice.Count > 100)
                return Fail("Distinct typed groups and exact dice required.");
            long once = 0;
            foreach (var dice in group.OnceDice)
            {
                if (dice is null || dice.Faces is < 2 or > 100_000 || dice.Rolls is null ||
                    dice.Rolls.Count is < 1 or > 100_000 ||
                    dice.Rolls.Any(x => x < 1 || x > dice.Faces))
                    return Fail("Exact once-only die rolls required.");
                once += dice.Rolls.Sum(x => (long)x);
                if (once > int.MaxValue) return Fail("Once-only damage exceeds supported range.");
            }
            var subtotal = NativeCriticalResolution.CalculateDamageSubtotal(request.Tier,
                group.EligibleDice, group.StaticModifier, (int)once);
            if (subtotal.Status != "resolved" || subtotal.Subtotal is not int amount)
                return Fail(subtotal.Reason ?? "Critical dice unresolved.");
            results.Add(new(group.DamageTypeId, amount));
        }
        return new("resolved", results.AsReadOnly());
    }
}
