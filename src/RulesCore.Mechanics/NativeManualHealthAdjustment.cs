namespace RulesCore.Mechanics;

/// <summary>
/// A recorder for already-adjudicated health changes, not an attack, mitigation,
/// condition, or concentration resolver. The character owner saves the result.
/// </summary>
public static class NativeManualHealthAdjustment
{
    public static NativeHealthResult Plan(NativeHealthState before, NativeHealthCommand command,
        bool critical, INativeHealthAuthority authority)
    {
        if (command.ExpectedRevision >= long.MaxValue - 2)
            return new("invalid-input", Reason: "The health revision is out of range.");
        if (command.Operation == NativeHealthOperation.Stabilize)
        {
            if (command.Amount != 0 || critical)
                return new("invalid-input", Reason: "Stabilization does not deal damage or restore HP.");
            if (before.StableAtZero)
                return new("ineligible-stabilization", Reason: "The creature is already stable.");
            return NativeHealthResolution.Apply(before, command, authority);
        }
        if (command.Amount is <= 0 or > 1_000_000 ||
            command.Operation is not (NativeHealthOperation.ApplyDamage or NativeHealthOperation.Heal) ||
            (critical && command.Operation != NativeHealthOperation.ApplyDamage))
            return new("invalid-input", Reason: "A positive, adjudicated damage or healing amount is required.");

        var applied = NativeHealthResolution.Apply(before, command, authority);
        if (command.Operation == NativeHealthOperation.Heal || applied is not { State: { } after, Status: "resolved" })
            return applied;
        if (applied.ExcessDamage >= before.MaximumHitPoints)
            return new("adjudication-required", Reason: "This hit can cause massive-damage death. Adjudicate it before recording HP and death saves.");
        if (!applied.DamagedAtZero) return applied;

        // Derive this follow-on exclusively from the authorized initial damage.
        // It is one owner operation under the same event and saved revision.
        var staged = after with { Revision = before.Revision };
        var consequence = command with
        {
            Operation = NativeHealthOperation.RecordDamageAtZero,
            DeathSavePolicyId = NativeHealthResolution.OrdinaryDeathSavePolicy,
            CriticalDamageAtZero = critical,
            DamageAtZeroExcess = applied.ExcessDamage
        };
        var settled = NativeHealthResolution.Apply(staged, consequence, new ExactHealthAuthority(staged, consequence));
        return settled.Status == "resolved" ? applied with { State = settled.State } : settled;
    }

    private sealed class ExactHealthAuthority(NativeHealthState before, NativeHealthCommand command)
        : INativeHealthAuthority
    {
        public bool Authorizes(NativeHealthState candidate, NativeHealthCommand requested) =>
            ReferenceEquals(before, candidate) && ReferenceEquals(command, requested);
    }
}
