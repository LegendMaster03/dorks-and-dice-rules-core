using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Consumer-owned immutable C payload bound to the corresponding D
/// occurrence. The owner must load all active occurrences and their verified
/// payloads, never accept the payload from a roller.</summary>
public sealed record NativeMagicPersistentBinding(string OccurrenceId, string GrantId,
    string SourceId, string SourceRelease, int SourcePage, string FormId, NativeMagicPersistentPlan Plan);
public sealed record NativeMagicModifierCommand(string EventId, long ScopeRevision, string TargetId,
    string PropertyId, IReadOnlyList<int>? Rolls = null, string? RollTargetId = null);
public sealed record NativeMagicModifierQuote(string OccurrenceId, string DefinitionId,
    string ComponentId, int DiceCount, int Faces, int Flat);
public sealed record NativeMagicModifierResult(string Status, NativeMagicModifierQuote? Quote = null,
    int? Addition = null, IReadOnlyList<int>? Rolls = null, string? Reason = null);

/// <summary>Exact scope, source, roll context and rolled facts are verified by
/// the owning application. Definition approval includes property applicability
/// (for example, the exact save system); it is not implied by candidate existence.</summary>
public interface INativeOngoingMagicModifierAuthority
{
    bool Authorizes(NativeMagicLifecycleSnapshot snapshot, IReadOnlyList<NativeMagicPersistentBinding> bindings,
        NativeMagicModifierCommand command);
    bool ApprovesDefinition(NativeMagicDefinition definition, string propertyId);
}

/// <summary>Initial bounded additive roll consumer. Never reruns the original
/// cast or expires effects by wall time. Ambiguous stacking, unsupported
/// components and missing payloads are unresolved, not a zero bonus.</summary>
public static class NativeOngoingMagicModifiers
{
    private static bool Id(string? value) => value is { Length: > 0 and <= 256 } &&
        value == value.Trim() && !value.Any(char.IsControl);
    private static bool Frozen(NativeMagicValue? value) => value is not null &&
        value.Base is >= -1_000_000 and <= 1_000_000 && value.PerActualTier == 0 &&
        (value.Steps is null || value.Steps.Count == 0) && !value.AddCastingAbility &&
        value.CasterLevelRationale is null;
    // Optional retained C payload for an explicitly authored fixed defense.
    // The existing authority still verifies actual cast/grant identity,
    // creation receipt and clock mapping. This checks canonical shape and
    // occurrence correspondence; it does not re-establish or pay the effect.
    private static bool MatchesFixedTraitBinding(NativeCatalogSnapshot catalog,
        NativeMagicEffectOccurrence occurrence, NativeMagicPersistentBinding binding)
    {
        if (binding.Plan is not { } plan || !Id(binding.GrantId) || !Id(plan.CastId) ||
            binding.OccurrenceId != occurrence.Id || binding.SourceId != occurrence.SourceId ||
            plan.SpellId != occurrence.SourceId || plan.SourceOccurrenceId != occurrence.SourceOccurrenceId ||
            plan.CasterId != occurrence.CasterId || plan.TargetId != occurrence.RecipientIds[0] ||
            plan.ActualTier != occurrence.PaidTier || plan.EffectiveTier != occurrence.EffectiveMagicalLevel ||
            plan.Components is not { Count: 1 } ||
            NativeMagicTraitSpellDefinition.Read(catalog, plan.SpellId, plan.DefinitionId) is not { } definition ||
            (definition.TargetKind == NativeMagicTargetKind.Self && plan.CasterId != plan.TargetId) ||
            (plan.Concentration && plan.CasterId != plan.TargetId) ||
            binding.FormId != definition.FormId || binding.SourceRelease != definition.SourceRelease ||
            binding.SourcePage != definition.SourcePage ||
            plan.ActualTier < definition.MinimumActualTier || plan.ActualTier > definition.MaximumActualTier ||
            definition.Duration is not { } duration ||
            plan.DurationSeconds != duration.Seconds.Base || plan.Concentration != duration.Concentration ||
            plan.Concentration != occurrence.Maintenance.Any(m => m.Kind == NativeMagicMaintenanceKind.Concentration) ||
            definition.Components[0].PropertyId != occurrence.EffectId)
            return false;
        return plan.Components.SequenceEqual(definition.Components);
    }

    public static NativeMagicModifierResult Evaluate(NativeCatalogSnapshot catalog,
        NativeMagicLifecycleSnapshot snapshot, IReadOnlyList<NativeMagicPersistentBinding> bindings,
        NativeMagicModifierCommand command, INativeOngoingMagicModifierAuthority authority)
    {
        NativeMagicModifierResult Fail(string reason, string status = "unresolved") => new(status, Reason: reason);
        if (snapshot is null || command is null || bindings is null ||
            !NativeMagicalPersistence.Valid(snapshot) || snapshot.RulesetId != catalog.RulesetId ||
            snapshot.Fingerprint != catalog.Fingerprint || snapshot.ScopeId != command.TargetId ||
            command.ScopeRevision != snapshot.Revision || !Id(command.EventId) ||
            command.PropertyId is not ("attack-roll" or "saving-throw" or "ability-check") ||
            bindings.Count > snapshot.Occurrences.Count ||
            bindings.Any(b => b is null || !Id(b.OccurrenceId)) ||
            bindings.Select(b => b.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != bindings.Count ||
            command.Rolls is { Count: > 100 })
            return Fail("modifier-context-invalid", "invalid-input");
        if (!authority.Authorizes(snapshot, bindings, command)) return Fail("modifier-authority-unavailable", "unauthorized");
        var occurrences = snapshot.Occurrences.ToDictionary(o => o.Id, StringComparer.Ordinal);
        if (bindings.Any(b => !occurrences.ContainsKey(b.OccurrenceId))) return Fail("modifier-binding-unmatched");
        var byOccurrence = bindings.ToDictionary(b => b.OccurrenceId, StringComparer.Ordinal);
        var quotes = new List<NativeMagicModifierQuote>();
        foreach (var occurrence in snapshot.Occurrences.Where(o => o.Phase == NativeMagicEffectPhase.Active &&
                     o.RecipientIds.Contains(command.TargetId, StringComparer.Ordinal)))
        {
            // A fully decoded fixed damage defense has no attack/save/check
            // bonus. Do not demand a separate roll modifier payload for it.
            // Unknown trait effects still fail closed below.
            if (occurrence.EffectId.StartsWith("trait.", StringComparison.Ordinal) &&
                NativeMagicTraitDamageReceiving.ReadActiveDefense(catalog, snapshot, occurrence, command.TargetId) is not null)
            {
                if (byOccurrence.TryGetValue(occurrence.Id, out var traitBinding) &&
                    !MatchesFixedTraitBinding(catalog, occurrence, traitBinding))
                    return Fail("active-effect-component-unresolved");
                continue;
            }
            if (!byOccurrence.TryGetValue(occurrence.Id, out var binding) || binding.Plan is not { } plan ||
                occurrence.CasterId != command.TargetId || occurrence.RecipientIds.Count != 1 ||
                !Id(binding.GrantId) || binding.SourceId != occurrence.SourceId ||
                plan.DefinitionId != occurrence.EffectId || plan.SourceOccurrenceId != occurrence.SourceOccurrenceId ||
                plan.CasterId != occurrence.CasterId || plan.TargetId != command.TargetId ||
                plan.ActualTier != occurrence.PaidTier || plan.EffectiveTier != occurrence.EffectiveMagicalLevel ||
                plan.DurationSeconds <= 0 || occurrence.ExpiresAt is null ||
                plan.Concentration != occurrence.Maintenance.Any(m => m.Kind == NativeMagicMaintenanceKind.Concentration) ||
                !snapshot.Receipts.Any(r => r.EventId == occurrence.CreationEventId))
                return Fail("active-effect-payload-unavailable");
            var definition = NativeMagicEffectCandidates.Find(plan.DefinitionId);
            if (definition is null || definition.SpellId != plan.SpellId ||
                binding.SourceRelease != definition.SourceRelease || binding.SourcePage != definition.SourcePage ||
                !NativeMagicEffectResolution.MatchesSource(catalog, definition) ||
                !authority.ApprovesDefinition(definition, command.PropertyId) ||
                plan.Components is not { Count: >= 1 and <= 100 } ||
                plan.Components.Any(c => c is null) ||
                plan.Components.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() != plan.Components.Count)
                return Fail("active-effect-review-unavailable");
            var authored = definition.Components.Where(c => c.Timing == NativeMagicTiming.Persistent)
                .ToDictionary(c => c.Id, StringComparer.Ordinal);
            // All active persistent components must be understood. Do not
            // silently omit an unknown condition or modifier from a roll.
            if (authored.Count != plan.Components.Count) return Fail("active-effect-component-unresolved");
            foreach (var component in plan.Components)
            {
                if (component is null || !authored.TryGetValue(component.Id, out var source) ||
                    component.Kind != NativeMagicOutcomeKind.Modifier || source.Kind != component.Kind ||
                    component.Timing != NativeMagicTiming.Persistent ||
                    component.Trigger != source.Trigger || component.PropertyId != source.PropertyId ||
                    component.ModifierOperation != NativeMagicModifierOperation.Add ||
                    source.ModifierOperation != component.ModifierOperation ||
                    component.Magnitude is not { } magnitude || !Frozen(magnitude.Dice) || !Frozen(magnitude.Flat) ||
                    magnitude.Dice.Base is < 0 or > 100 || magnitude.Faces is < 1 or > 1000 ||
                    magnitude.Faces != source.Magnitude?.Faces)
                    return Fail("active-effect-component-unresolved");
                if (component.PropertyId == command.PropertyId)
                    quotes.Add(new(occurrence.Id, definition.DefinitionId, component.Id,
                        magnitude.Dice.Base, magnitude.Faces, magnitude.Flat.Base));
            }
        }
        if (quotes.Count > 1) return Fail("modifier-stacking-policy-unresolved");
        if (quotes.Count == 0)
            return command.Rolls is null or { Count: 0 } ? new("resolved", Addition: 0, Rolls: []) :
                Fail("unexpected-modifier-rolls", "invalid-input");
        var quote = quotes[0];
        if (command.Rolls is null) return new("resolved", quote);
        if (command.Rolls.Count != quote.DiceCount ||
            command.Rolls.Any(r => NativeRolls.Resolve(NativeRollMode.Normal, r, sides: quote.Faces).Status != "resolved"))
            return Fail("modifier-rolls-invalid", "invalid-input");
        var total = (long)command.Rolls.Sum() + quote.Flat;
        return total is < -1_000_000 or > 1_000_000 ? Fail("modifier-amount-invalid") :
            new("resolved", quote, (int)total, command.Rolls.ToArray());
    }
}
