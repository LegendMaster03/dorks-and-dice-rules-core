using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Exact relationship and condition-owner read dependencies for an
/// attack. The owning authority verifies the actual revisions, complete
/// current effective condition coverage and all applicable holds. These
/// snapshots do not authorize an attack or create a separate condition store.</summary>
public sealed record NativeGrappleAttackScope(NativeGrappleState Grapples,
    NativeConditionOccurrenceSnapshot Conditions);

internal sealed record NativeGrappleAttackFacts(string Status,
    NativeEffectContext? AttackerFacts = null, NativeEffectContext? DefenderFacts = null,
    string? Reason = null);

internal static class NativeGrappleAttackEffects
{
    private const string Grappled = "condition.grappled";
    private const string Pinned = "condition.pinned";
    private static bool IsHoldCondition(string id) => id is Grappled or Pinned;
    private static NativeGrappleAttackFacts Fail(string status, string reason) => new(status, Reason: reason);

    internal static NativeGrappleAttackFacts Resolve(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest attack)
    {
        var attackerIds = attack.AttackerConditionIds ?? [];
        var defenderIds = attack.DefenderConditionIds ?? [];
        if (attack.GrappleScope is null)
            return attackerIds.Any(IsHoldCondition) || defenderIds.Any(IsHoldCondition)
                ? Fail("evidence-required", "Grappled and Pinned attacks require exact independent hold and condition roots.")
                : new("resolved", attack.AttackerFacts, attack.DefenderFacts);

        var scope = attack.GrappleScope;
        if (scope.Grapples is not { } grapples || scope.Conditions is not { } conditions ||
            !NativeGrappleResolution.Valid(grapples) || grapples.EncounterId != attack.EncounterId ||
            conditions.ScopeId != attack.EncounterId || conditions.Revision is < 0 or long.MaxValue ||
            conditions.Roots is null || conditions.Roots.Count > 10000 ||
            conditions.Roots.Any(x => x is null || string.IsNullOrWhiteSpace(x.TargetId) ||
                string.IsNullOrWhiteSpace(x.ConditionId) || string.IsNullOrWhiteSpace(x.SourceOccurrenceId)) ||
            conditions.Roots.Distinct().Count() != conditions.Roots.Count)
            return Fail("invalid-input", "Exact current hold and condition owner snapshots required.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native condition catalog required.");

        // Each independent hold contributes a Grappled root and, if pinned,
        // a linked Pinned root. Compare only the affected attack participants.
        // Inherited Grappled from Pin is not a second independent holder.
        NativeGrappleHold[] Held(string id) => grapples.Holds.Where(h => h.HeldId == id).ToArray();
        var attackerHolds = Held(attack.AttackerId);
        var defenderHolds = Held(attack.DefenderId);
        bool Matches(string actorId, NativeGrappleHold[] holds, IReadOnlyList<string> effectiveIds)
        {
            var expected = holds.SelectMany(h => h.Pinned
                ? new NativeConditionOccurrence[] { new(actorId, Grappled, h.Id), new(actorId, Pinned, h.Id) }
                : new NativeConditionOccurrence[] { new(actorId, Grappled, h.Id) }).ToHashSet();
            var actual = conditions.Roots.Where(o => o.TargetId == actorId && IsHoldCondition(o.ConditionId));
            return expected.SetEquals(actual) &&
                effectiveIds.Contains(Grappled, StringComparer.Ordinal) == (holds.Length != 0) &&
                effectiveIds.Contains(Pinned, StringComparer.Ordinal) == holds.Any(h => h.Pinned);
        }
        if (!Matches(attack.AttackerId, attackerHolds, attackerIds) ||
            !Matches(attack.DefenderId, defenderHolds, defenderIds))
            return Fail("inconsistent-hold-evidence", "Hold records, exact linked roots and effective conditions must agree.");

        // Existing native predicates represent the union of applicable
        // restrictions. If ANY source regards the other actor as an outsider,
        // its restriction applies. The shared condition evaluator evaluates
        // each condition identity once, so identical penalties never stack.
        NativeEffectContext? Compose(NativeEffectContext? original, NativeGrappleHold[] holds,
            string other, bool outgoing, out bool valid)
        {
            var qualifiers = original?.Qualifiers is null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(original.Qualifiers, StringComparer.Ordinal);
            bool matches = true;
            void Set(string key, string value)
            {
                if (qualifiers.TryGetValue(key, out var old) && old != value) matches = false;
                qualifiers[key] = value;
            }
            if (holds.Length != 0)
                Set(outgoing ? "targetRelationToGrappler" : "attackerRelationToGrappler",
                    holds.Any(h => h.HolderId != other) ? "other-than-grappler" : "grappler");
            if (!outgoing && holds.Any(h => h.Pinned))
                Set("attackerRelationToPinner",
                    holds.Any(h => h.Pinned && h.HolderId != other) ? "other-than-pinner" : "pinner");
            valid = matches;
            return new(original?.Flags, qualifiers, original?.SourceDamageTypes);
        }
        var by = Compose(attack.AttackerFacts, attackerHolds, attack.DefenderId, true, out bool validBy);
        var against = Compose(attack.DefenderFacts, defenderHolds, attack.AttackerId, false, out bool validAgainst);
        return validBy && validAgainst ? new("resolved", by, against) :
            Fail("invalid-input", "Supplied relationship qualifiers contradict the independent hold sources.");
    }
}
