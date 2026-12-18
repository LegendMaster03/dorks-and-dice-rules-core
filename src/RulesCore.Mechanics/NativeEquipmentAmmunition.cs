using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

// These are revision-pinned equipment candidates, not an encounter resource
// pool or a new inventory service. The owner must verify the exact actor,
// holding, ammunition supply, turn interval and activity/event receipts.
internal enum NativeEquipmentAmmunitionOperation : byte { Fire, Reload, SpeedLoadAndFire }

internal sealed record NativeEquipmentLoadedState(
    string HoldingId, long HoldingRevision, NativeCraftingReference WeaponDefinition,
    NativeCraftingReference? LoadedDefinition, int LoadedQuantity,
    bool StandardInterchangeableUnitsVerified = false);

internal sealed record NativeEquipmentAmmunitionSupply(
    string HoldingId, long Revision, NativeCraftingReference Definition,
    long AvailableQuantity, bool StandardInterchangeableUnitsVerified);

internal sealed record NativeEquipmentAmmunitionContext(
    string ActorId, string TurnRefreshId, Guid OperationId,
    NativeEquipmentLoadedState Loaded,
    NativeEquipmentAmmunitionSupply? Supply = null,
    bool OperationAlreadyCommitted = false,
    IReadOnlyList<NativeEquipmentMasteryUse>? CommittedMasteryUses = null,
    string? AttackEventId = null);

internal sealed record NativeEquipmentAmmunitionCandidate(
    string Status, Guid OperationId,
    string? ActorId = null, string? TurnRefreshId = null,
    NativeEquipmentLoadedState? Before = null,
    NativeEquipmentLoadedState? After = null,
    NativeEquipmentAmmunitionSupply? SupplyBefore = null,
    long SupplyConsumed = 0, int ProjectilesExpended = 0,
    string? ReloadCost = null, bool RequiresAttackCommitment = false,
    string? ConsumedTraitId = null,
    NativeEquipmentMasteryUse? MasteryUse = null, bool SteadyLoaderApplied = false,
    string? AttackEventId = null, string? ProfileId = null);

public sealed partial class NativeEquipmentQualifications
{
    /// <summary>Stage one standard ammunition transfer/attack expenditure.
    /// The authoritative owner loads current state, checks the requested
    /// attack, validates exact source and activity payment, and commits all
    /// changes atomically with revisions and non-replay receipts. A candidate
    /// never consumes inventory or pays an Action by itself. Modified
    /// ammunition with distinct effects/provenance is deliberately unresolved.
    /// </summary>
    internal NativeEquipmentAmmunitionCandidate StageAmmunition(
        NativeEquipmentQualificationProjection training,
        NativeVerifiedEquipmentItem item, NativeStandardEquipmentAttackRequest request,
        NativeEquipmentAmmunitionContext context, NativeEquipmentAmmunitionOperation operation,
        bool useRapidReload = false, bool useSteadyLoader = false)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(request);
        NativeEquipmentAmmunitionCandidate Fail(string status) => new(status, context.OperationId);
        if (!Enum.IsDefined(operation) || !ValidId(context.ActorId) ||
            !ValidId(context.TurnRefreshId) || context.OperationId == Guid.Empty ||
            context.OperationAlreadyCommitted || context.Loaded is not { } loaded ||
            loaded.HoldingId != item.HoldingId || loaded.HoldingRevision != item.Revision ||
            loaded.WeaponDefinition != item.Definition || loaded.LoadedQuantity < 0 ||
            (loaded.LoadedQuantity == 0) != (loaded.LoadedDefinition is null))
            return Fail("invalid-ammunition-context");

        if (operation != NativeEquipmentAmmunitionOperation.Reload && !ValidId(context.AttackEventId))
            return Fail("ammunition-attack-evidence-required");

        // Reload does not require a target or a chosen attack outcome. It
        // still needs an actual usable projectile configuration.
        var selected = ResolveVerifiedItemAttackProfile(training, item,
            operation == NativeEquipmentAmmunitionOperation.Reload
                ? request with { DistanceFeet = null } : request);
        if (selected.Status != "resolved" || selected.Profile is not { } profile)
            return Fail(selected.Status);
        if (profile.Delivery != "projectile" || profile.Ammunition is not JsonElement ammo ||
            !TryObject(ammo, "replenishment", out var reload) ||
            Text(ammo, "itemId") is not { } ammoId ||
            Number(ammo, "perAttack") is not int perAttack || perAttack < 1 ||
            Number(reload, "minimumHands") is not int preparationHands || preparationHands < 1 ||
            Text(reload, "cost") is not { } baseline)
            return Fail("unresolved-ammunition-procedure");

        var expectedAmmo = new NativeCraftingReference(ammoId, catalog.RulesetId, catalog.Fingerprint);
        bool Compatible(NativeCraftingReference reference) =>
            reference.DefinitionId == ammoId && TryNativeReference(reference, out var entity) &&
            entity.Category == "item";
        bool Available(string trait) => profile.Training?.Traits.Traits.Any(t =>
            t.TraitId == trait && t.Status == "available") == true;

        const string speedLoader = "trait.equipment.speed-loader";
        const string rapidReload = "trait.equipment.rapid-reload";
        bool integrated = baseline == "integrated";
        int capacity = integrated ? 0 : Number(reload, "capacity") ?? -1;
        int quantity = integrated ? 0 : Number(reload, "quantity") ?? -1;
        if ((!integrated && (capacity < perAttack || quantity < 1 || quantity > capacity)) ||
            loaded.LoadedQuantity > capacity ||
            (loaded.LoadedDefinition is { } reference &&
                (!Compatible(reference) || !loaded.StandardInterchangeableUnitsVerified)))
            return Fail("invalid-loaded-ammunition");

        int transfer = 0, spent = 0;
        int nextLoaded = loaded.LoadedQuantity;
        string? cost = null, consumedTrait = null;
        NativeEquipmentMasteryUse? masteryUse = null;
        bool attack = operation != NativeEquipmentAmmunitionOperation.Reload;
        string? rapidCost = null;
        if (useRapidReload)
        {
            if (operation != NativeEquipmentAmmunitionOperation.Reload || !Available(rapidReload) ||
                NativeActivityCostTraits.ReadPayment(baseline) is not { } original ||
                NativeActivityCostTraits.Resolve(catalog, rapidReload, NativeActivityCostTraits.Reload, original)
                    is not { } resolved ||
                resolved is not (NativeCombatPayment.PrimaryAction or NativeCombatPayment.ObjectInteraction))
                return Fail("rapid-reload-inapplicable");
            rapidCost = NativeActivityCostTraits.PaymentId(resolved);
        }

        // An available authored mastery grant itself authorizes the
        // one-handed reload. Actual weapon handling and occupation still apply.
        if (useSteadyLoader)
        {
            if (operation == NativeEquipmentAmmunitionOperation.Fire || integrated ||
                !Available("trait.equipment.steady-loader") ||
                profile.Handling?.RequiredHands != 1 || preparationHands != 2)
                return Fail("steady-loader-inapplicable");
            preparationHands = 1;
        }

        switch (operation)
        {
            case NativeEquipmentAmmunitionOperation.Fire:
                if (integrated) transfer = perAttack;
                else
                {
                    if (nextLoaded < perAttack) return Fail("ammunition-not-loaded");
                    nextLoaded -= perAttack;
                }
                spent = perAttack;
                break;
            case NativeEquipmentAmmunitionOperation.Reload:
                if (integrated) return Fail("separate-reload-inapplicable");
                if (request.HandsUsed < preparationHands)
                    return Fail("insufficient-reload-hands");
                transfer = Math.Min(quantity, capacity - nextLoaded);
                if (transfer == 0) return Fail("ammunition-capacity-full");
                // A partial reload may use the remaining compatible units.
                if (context.Supply is { AvailableQuantity: > 0 } supply)
                    transfer = (int)Math.Min(transfer, supply.AvailableQuantity);
                nextLoaded += transfer;
                cost = rapidCost ?? baseline;
                break;
            case NativeEquipmentAmmunitionOperation.SpeedLoadAndFire:
                // Compare to the authored baseline, not a Rapid Reload
                // discounted cost. No chaining or refresh by weapon swap.
                if (baseline != "object-interaction" || !Available(speedLoader))
                    return Fail("speed-loader-inapplicable");
                masteryUse = new(context.OperationId, context.ActorId, context.TurnRefreshId,
                    speedLoader, context.AttackEventId!, item.HoldingId, item.Revision,
                    context.AttackEventId, OncePerRefresh: true, ProfileId: profile.ProfileId);
                var usage = NativeEquipmentMasteryUsage.Check(masteryUse, context.CommittedMasteryUses);
                if (usage != "available") return Fail(usage);
                if (request.HandsUsed < preparationHands)
                    return Fail("insufficient-reload-hands");
                if (nextLoaded >= perAttack) return Fail("speed-loader-not-required");
                transfer = Math.Min(quantity, capacity - nextLoaded);
                if (context.Supply is { AvailableQuantity: > 0 } remaining)
                    transfer = (int)Math.Min(transfer, remaining.AvailableQuantity);
                if (nextLoaded + transfer < perAttack)
                    return Fail("insufficient-replenishment");
                nextLoaded += transfer - perAttack;
                spent = perAttack;
                cost = "integrated";
                consumedTrait = speedLoader;
                break;
        }

        if (transfer > 0)
        {
            if (context.Supply is not { } supply ||
                !ValidId(supply.HoldingId) || supply.HoldingId == item.HoldingId ||
                supply.Revision < 0 || supply.AvailableQuantity < transfer ||
                supply.Definition is null || !Compatible(supply.Definition) ||
                !supply.StandardInterchangeableUnitsVerified)
                return Fail("unresolved-ammunition-supply");
        }
        var after = loaded with
        {
            LoadedQuantity = nextLoaded,
            LoadedDefinition = nextLoaded > 0 ? expectedAmmo : null,
            StandardInterchangeableUnitsVerified = nextLoaded > 0
        };
        // Before and after share the expected revision: the state owner
        // assigns the next revision only on successful atomic commitment.
        return new("staged", context.OperationId, context.ActorId, context.TurnRefreshId,
            loaded, after, transfer > 0 ? context.Supply : null, transfer, spent,
            cost, attack, consumedTrait, masteryUse, useSteadyLoader,
            attack ? context.AttackEventId : null, profile.ProfileId);
    }
}
