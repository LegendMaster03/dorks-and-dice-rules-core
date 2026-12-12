namespace RulesCore.Mechanics;

/// <summary>Source-pinned review candidates, not a production spell catalog.
/// No inferred spell availability, class grant, or full-source execution coverage.
/// The authority must approve the exact definition and bounded target scope.</summary>
public static class NativeMagicEffectCandidates
{
    private static NativeMagicValue CantripDice() => new(1, Steps: Array.AsReadOnly(new NativeMagicStep[]
    {
        new(NativeMagicScalingAxis.CharacterLevel, 5, 1),
        new(NativeMagicScalingAxis.CharacterLevel, 11, 1),
        new(NativeMagicScalingAxis.CharacterLevel, 17, 1)
    }));

    private static NativeMagicDefinition? Build(string id) => id switch
    {
        "effect.fire-bolt.srd52.creature.v1" => new(id, "spell.fire-bolt", "creature", "srd-5.2.1", 132,
            0, 0, 0, NativeMagicDelivery.Attack, NativeMagicTargetKind.Creature, new(1),
            [new("damage", NativeMagicOutcomeKind.Damage, NativeMagicTiming.Immediate,
                NativeMagicTrigger.Full, new(CantripDice(), 10, new(0)), "fire")],
            AttackProfile: NativeDefenseProfile.Normal,
            ScopeLimitation: "Creature-only; object damage and ignition are unsupported. Normal AC is a review candidate."),
        "effect.sacred-flame.srd52.v1" => new(id, "spell.sacred-flame", "ordinary", "srd-5.2.1", 159,
            0, 0, 0, NativeMagicDelivery.Save, NativeMagicTargetKind.Creature, new(1),
            [new("damage", NativeMagicOutcomeKind.Damage, NativeMagicTiming.Immediate,
                NativeMagicTrigger.Full, new(CantripDice(), 8, new(0)), "radiant")],
            Save: NativeMagicSave.Dexterity, IgnorePartialCoverForSave: true),
        "effect.cure-wounds.srd52.v1" => new(id, "spell.cure-wounds", "ordinary", "srd-5.2.1", 121,
            1, 1, 9, NativeMagicDelivery.Automatic, NativeMagicTargetKind.Creature, new(1),
            [new("heal", NativeMagicOutcomeKind.Heal, NativeMagicTiming.Immediate,
                NativeMagicTrigger.Full, new(new(2, 2), 8, new(0, AddCastingAbility: true)))],
            ScopeLimitation: "Ordinary living creature healing only; touch evidence and any disputed creature eligibility must be verified."),
        "effect.false-life.srd52.v1" => new(id, "spell.false-life", "ordinary", "srd-5.2.1", 129,
            1, 1, 9, NativeMagicDelivery.Automatic, NativeMagicTargetKind.Self, new(1),
            [new("temporary-hp", NativeMagicOutcomeKind.TemporaryHitPoints, NativeMagicTiming.Immediate,
                NativeMagicTrigger.Full, new(new(2), 4, new(4, 5)))]),
        "effect.bless.srd52.v1" => new(id, "spell.bless", "ordinary", "srd-5.2.1", 113,
            1, 1, 9, NativeMagicDelivery.Automatic, NativeMagicTargetKind.Creature, new(3, 1),
            [new("attack-bonus", NativeMagicOutcomeKind.Modifier, NativeMagicTiming.Persistent,
                NativeMagicTrigger.Full, new(new(1), 4, new(0)), "attack-roll", NativeMagicModifierOperation.Add),
             new("save-bonus", NativeMagicOutcomeKind.Modifier, NativeMagicTiming.Persistent,
                NativeMagicTrigger.Full, new(new(1), 4, new(0)), "saving-throw", NativeMagicModifierOperation.Add)],
            Duration: new(new(60), true),
            ScopeLimitation: "D owns concentration and expiration; dice roll per affected future roll, never on initial cast. Nine-save scope requires review."),
        _ => null
    };

    internal static NativeMagicDefinition? Find(RulesCore.Content.NativeCatalogSnapshot catalog,
        string spellId, string definitionId) =>
        Find(definitionId) ?? NativeMagicTraitSpellDefinition.Read(catalog, spellId, definitionId);

    public static NativeMagicDefinition? Find(string definitionId)
    {
        var d = Build(definitionId);
        return d is null ? null : d with { Components = Array.AsReadOnly(d.Components.ToArray()) };
    }
}
