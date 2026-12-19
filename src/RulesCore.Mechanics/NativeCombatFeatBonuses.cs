namespace RulesCore.Mechanics;

/// <summary>Narrow modifiers restored from committed character-owned feats.
/// The normal attack or armor receiving path still checks the actual activity
/// profile or worn equipment. These are not encounter execution receipts.</summary>
internal sealed record NativeCombatFeatBonuses(int Initiative, int ProjectileAttack, int WornArmorProtection)
{
    internal static NativeCombatFeatBonuses Read(NativeRecipientGrantResolution resolved, string ownerId)
    {
        var contributions = resolved.Contributions
            .Where(c => c.Recipient == "character" && c.RecipientOccurrenceId == ownerId &&
                c.EffectKind == "combat-stat-adjustment").ToArray();
        int Amount(string id) => contributions.Where(c => c.EffectId == id).Sum(c => c.Amount ?? 0);
        return new(Amount("initiative"), Amount("projectile-attack"), Amount("worn-armor-protection"));
    }
}
