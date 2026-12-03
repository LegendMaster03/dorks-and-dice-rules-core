using System.Text.Json;

namespace RulesCore.Mechanics;

public enum NativeBardFlavor { Bitter, Salty, Sour, Sweet, Umami }
public enum NativeBardRefreshmentAction { OrdinaryConsumption, DeliveryReaction, NextTurnMinorAction }

/// <summary>Verified artistic binding from actual class progression; no new
/// training or independently selected technique is granted here.</summary>
public sealed record NativeBardCulinarySource(string BardId, int BardLevel,
    NativeBardCharacterProjection Binding);

/// <summary>Infusion metadata on the exact existing meal batch. RestEventId
/// is the creator's completed rest generation, not the recipient's rest.
/// The original product remains the single owner of portion properties.</summary>
public sealed record NativeBardRefreshmentBatch(string BatchId, string CreatorId,
    string RestEventId, int DieFaces, int CharismaModifier, string Fingerprint);

public sealed record NativeBardRefreshmentPreparation(NativeBardCulinarySource Source,
    string CompletedRestEventId, NativeRecoveryEvent Rest, NativeCraftingProduct PreparedProduct,
    bool IngredientsAndToolsAuthorized, bool RestPreparationCompleted,
    bool AlreadyPreparedThisRest, IReadOnlyList<NativeBardFlavor> Flavors);

public sealed record NativeBardRefreshmentPreparationResult(string Status,
    NativeBardRefreshmentBatch? Infusion = null, NativeCraftingProduct? Product = null,
    NativeMealPortionRange? InitialRange = null, string? Reason = null);

public sealed record NativeBardCulinaryDelivery(string RecipientId, long PortionIndex,
    decimal DistanceFeet, bool Willing, bool Visible);
public sealed record NativeBardCulinaryServiceContext(NativeBardCulinarySource Source,
    NativeBardRefreshmentBatch Infusion, NativeCraftingProduct Product,
    string LatestCreatorRestEventId, IReadOnlyList<NativeMealPortionRange> Available,
    long Revision);
public sealed record NativeBardCulinaryServiceCommand(string EventId, long ExpectedRevision,
    bool MinorActionAvailable, IReadOnlyList<NativeBardCulinaryDelivery> Deliveries);
public sealed record NativeBardCulinaryServiceResult(string Status, int? InspirationCurrent = null,
    long? NextRevision = null, IReadOnlyList<NativeBardCulinaryDelivery>? Deliveries = null,
    IReadOnlyList<NativeMealPortionRange>? Remaining = null, string? Reason = null);

public sealed record NativeBardRefreshmentConsumption(NativeBardRefreshmentBatch Infusion,
    NativeCraftingProduct Product, string LatestCreatorRestEventId, string RecipientId,
    IReadOnlyList<NativeMealPortionRange> Available, long Revision);
public sealed record NativeBardRefreshmentConsumeCommand(string EventId, long ExpectedRevision,
    long PortionIndex, NativeBardRefreshmentAction Action, bool ActionAvailable,
    bool EligibleIngestion, int? SweetRoll = null);

/// <summary>Effect grant for the ordinary effect/health owner. Each
/// non-Sweet grant expires at the end of the recipient's next turn;
/// Sweet expires after one hour or depletion/replacement. Same-flavor
/// grants share a nonstacking key across all Bards. Acid is rolled per hit.</summary>
public sealed record NativeBardCulinaryEffect(string EventId, string CreatorId, string RecipientId,
    NativeBardFlavor Flavor, string NonstackingKey, string Duration,
    int? PoisonResistancePercent = null, bool AdvantageAgainstPoisoned = false,
    bool AdvantageOnWisdomSaves = false, bool CharmImmunity = false,
    int? AcidDieFaces = null, int? TemporaryHitPoints = null, int? ArmorClassBonus = null);

/// <summary>Pure flavor magnitudes shared by consumption and hypothetical reference reads.
/// </summary>
public sealed record NativeBardFlavorEffect(string Duration, int? PoisonResistancePercent = null,
    bool AdvantageAgainstPoisoned = false, bool AdvantageOnWisdomSaves = false,
    bool CharmImmunity = false, int? AcidDieFaces = null, int? TemporaryHitPoints = null,
    int? ArmorClassBonus = null);

public sealed record NativeBardRefreshmentConsumeResult(string Status,
    NativeBardCulinaryEffect? Effect = null, long? NextRevision = null,
    IReadOnlyList<NativeMealPortionRange>? Remaining = null, string? Reason = null);

/// <summary>The existing host verifies actual earned Expression, ingredients,
/// exact product/holding revisions, latest creator rest, events, actions,
/// delivery opportunity and ingestion. Commit the product/portion debit,
/// existing Inspiration spend and effect once, with the normal state owners.
/// No parallel food inventory or health/effect ledger.</summary>
public interface INativeBardCulinaryAuthority
{
    bool AuthorizesPreparation(NativeBardRefreshmentPreparation preparation);
    bool AuthorizesService(NativeBardCulinaryServiceContext context, NativeBardCulinaryServiceCommand command);
    bool AuthorizesConsumption(NativeBardRefreshmentConsumption context, NativeBardRefreshmentConsumeCommand command);
}

public static class NativeBardCulinary
{
    public const string ExpressionId = "artistic-expression.bard.cooking";
    public const string FusionId = "artistic-technique.bard.fusion-cuisine";
    public const string DegustationId = "artistic-technique.bard.degustation";
    public const string ChefId = "artistic-technique.bard.chef-de-cuisine";
    private const string FlavorPropertyPrefix = "bard-refreshment-flavor:";
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;
    private static bool Revision(long current, long expected) => current >= 0 && current < long.MaxValue && current == expected;
    internal static bool Source(NativeBardCulinarySource source) => source is not null &&
        Id(source.BardId) && source.BardLevel is >= 1 and <= 20 &&
        source.Binding is { Status: "resolved", ExpressionId: ExpressionId, Character: { } character } &&
        character.Status != "invalid" && character.FeatureIds.Contains("class-feature.bard.bardic-inspiration-level-1");
    internal static bool Technique(NativeBardCulinarySource source, string id, int level) =>
        Source(source) && source.BardLevel >= level && source.Binding.TechniqueIds.Contains(id, StringComparer.Ordinal);

    private static NativeCraftingReference FlavorReference(string fingerprint) =>
        new(ExpressionId, "first-party-001", fingerprint);

    public static NativeBardRefreshmentPreparationResult Prepare(NativeBardRefreshmentPreparation preparation,
        INativeBardCulinaryAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(preparation);
        ArgumentNullException.ThrowIfNull(authority);
        NativeBardRefreshmentPreparationResult Fail(string status, string reason) => new(status, Reason: reason);
        if (!Source(preparation.Source))
            return Fail("expression-unavailable", "Cooking Expression is not earned.");
        var character = preparation.Source.Binding.Character!;
        if (!Id(preparation.CompletedRestEventId) || !Enum.IsDefined(preparation.Rest) ||
            !preparation.RestPreparationCompleted || !preparation.IngredientsAndToolsAuthorized)
            return Fail("ineligible-preparation", "A qualifying completed rest and actual ordinary ingredients/tools are required.");
        if (preparation.AlreadyPreparedThisRest)
            return Fail("batch-already-prepared", "Only one refreshment batch may be prepared per completed creator rest.");
        if (character.Values.GetValueOrDefault("ability.charisma.modifier") is not
            { Status: "resolved", Value: int charisma } || charisma is < -100 or > 100 ||
            character.RulesetId != "first-party-001" || !Id(character.Fingerprint))
            return Fail("charisma-unresolved", "Current resolved Charisma and catalog are required.");
        var product = preparation.PreparedProduct;
        if (product is null || NativeMealPortions.Initial(product) is null || !Id(product.ProductId) ||
            product.Quantity > NativeBardIndependentMechanics.RefreshmentBatchMaximum(charisma) ||
            preparation.Flavors is null || preparation.Flavors.Count != product.Quantity ||
            preparation.Flavors.Any(f => !Enum.IsDefined(f)) ||
            product.Properties.Any(p => p.Definition.DefinitionId == ExpressionId ||
                p.PropertyId.StartsWith(FlavorPropertyPrefix, StringComparison.Ordinal)))
            return Fail("invalid-batch", "Prepare one eligible batch with one known flavor per actual portion.");
        if (preparation.Flavors.Distinct().Count() > 1 && !Technique(preparation.Source, FusionId, 3))
            return Fail("fusion-required", "Mixed flavors require earned Fusion Cuisine.");
        if (!authority.AuthorizesPreparation(preparation))
            return Fail("unauthorized", "Preparation, ingredients and product evidence were not verified.");

        // Use the shared immutable per-portion property encoding. No second
        // crafting product or additional portion is created. The host
        // publishes this final batch instead of the uninfused candidate.
        var properties = product.Properties.ToList();
        for (var i = 0; i < preparation.Flavors.Count; i++)
            properties.Add(new(FlavorPropertyPrefix + i, FlavorReference(character.Fingerprint),
                product.ProductId, NativeMealPortions.EncodeIndividual(i,
                    JsonSerializer.SerializeToElement(new { flavor = preparation.Flavors[i].ToString() }))));
        var infused = product with { Properties = Array.AsReadOnly(properties.ToArray()) };
        var range = NativeMealPortions.Initial(infused);
        if (range is null || Enumerable.Range(0, preparation.Flavors.Count)
            .Any(i => NativeMealPortions.PropertiesFor(infused, i) is null))
            return Fail("invalid-batch", "The prepared portion properties are incompatible with the shared batch.");
        return new("resolved", new(product.ProductId, preparation.Source.BardId,
            preparation.CompletedRestEventId, NativeBardIndependentMechanics.InspirationDieFaces(preparation.Source.BardLevel),
            charisma, character.Fingerprint), infused, range);
    }

    // Expiration is keyed to the actual creator's next completed rest,
    // including a rest where no new batch is prepared. Transferring the
    // holding never changes its creator or rest generation.
    public static bool IsActive(NativeBardRefreshmentBatch infusion, NativeCraftingProduct product,
        string latestCreatorRestEventId) => infusion is not null && product is not null &&
        Id(infusion.CreatorId) && Id(infusion.BatchId) && infusion.BatchId == product.ProductId &&
        Id(infusion.RestEventId) && infusion.RestEventId == latestCreatorRestEventId &&
        infusion.DieFaces is 6 or 8 or 10 or 12 && infusion.CharismaModifier is >= -100 and <= 100 &&
        Id(infusion.Fingerprint) && NativeMealPortions.Initial(product) is not null;

    private static NativeBardFlavor? Flavor(NativeBardRefreshmentBatch infusion, NativeCraftingProduct product, long index)
    {
        var properties = NativeMealPortions.PropertiesFor(product, index);
        if (properties is null || properties.Shared.Any(p => p.Definition.DefinitionId == ExpressionId)) return null;
        var entries = properties.Individual.Where(p => p.Definition.DefinitionId == ExpressionId).ToArray();
        if (entries.Length != 1 || entries[0].Definition != FlavorReference(infusion.Fingerprint) ||
            entries[0].PropertyId != FlavorPropertyPrefix + index ||
            entries[0].Value is not { ValueKind: JsonValueKind.Object } value ||
            !value.TryGetProperty("flavor", out var flavor) || flavor.ValueKind != JsonValueKind.String ||
            !Enum.TryParse<NativeBardFlavor>(flavor.GetString(), out var result) ||
            !Enum.IsDefined(result) || result.ToString() != flavor.GetString()) return null;
        return result;
    }

    public static NativeBardCulinaryServiceResult Serve(NativeBardCulinaryServiceContext context,
        NativeBardCulinaryServiceCommand command, INativeBardCulinaryAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        NativeBardCulinaryServiceResult Fail(string status, string reason) => new(status, Reason: reason);
        if (!Revision(context.Revision, command.ExpectedRevision)) return Fail("stale-revision", "Current holding or resource revision changed.");
        if (!Source(context.Source) || !IsActive(context.Infusion, context.Product, context.LatestCreatorRestEventId) ||
            context.Infusion.CreatorId != context.Source.BardId)
            return Fail("refreshment-unavailable", "Only the Bard's own unexpired refreshments may be served.");
        if (!Id(command.EventId) || !command.MinorActionAvailable ||
            command.Deliveries is not { Count: > 0 and <= 100 } deliveries ||
            deliveries.Any(d => d is null || !Id(d.RecipientId) || !d.Willing || !d.Visible ||
                d.DistanceFeet is < 0 or > 60 || Flavor(context.Infusion, context.Product, d.PortionIndex) is null) ||
            deliveries.Select(d => d.RecipientId).Distinct(StringComparer.Ordinal).Count() != deliveries.Count ||
            deliveries.Select(d => d.PortionIndex).Distinct().Count() != deliveries.Count)
            return Fail("invalid-delivery", "One existing portion per willing visible recipient within 60 feet and a minor action are required.");
        var selected = NativeMealPortions.Select(context.Product, context.Available,
            deliveries.Select(d => new NativeMealPortionRange(context.Product.ProductId,
                context.Product.Definition, d.PortionIndex, 1)).ToArray());
        if (selected is null) return Fail("portion-unavailable", "Requested portions are not available.");
        var pools = context.Source.Binding.Character!.Resources.Where(r => r.Id == NativeBardInspiration.ResourceId).ToArray();
        if (pools.Length != 1 || pools[0].Current is not int current)
            return Fail("resource-unresolved", "The existing Bardic Inspiration balance is required.");
        if (!authority.AuthorizesService(context, command))
            return Fail("unauthorized", "The delivery event, recipient actions and holdings were not verified.");
        var spent = NativeResourceResolution.Spend(pools[0], current, 1);
        if (spent.Status != "resolved") return Fail(spent.Status, "One Inspiration use is required.");
        // Transfers, not consumption; no recipient Inspiration die is granted.
        // The existing holding owner creates delivery opportunities and later
        // drops uneaten portions at recipient locations if those lapse.
        return new("resolved", spent.Current, context.Revision + 1,
            Array.AsReadOnly(deliveries.ToArray()), selected.Remaining);
    }

    // Resolve magnitudes only. This is not an effect grant or consumption authorization.
    public static NativeBardFlavorEffect? EvaluateFlavor(NativeBardFlavor flavor, int dieFaces,
        int charismaModifier, int? sweetRoll = null)
    {
        if (!Enum.IsDefined(flavor) || dieFaces is not (6 or 8 or 10 or 12) ||
            charismaModifier is < -100 or > 100) return null;
        int? temporary = null;
        if (flavor == NativeBardFlavor.Sweet)
        {
            if (sweetRoll is not int roll || roll < 1 || roll > dieFaces) return null;
            temporary = Math.Max(0, roll + charismaModifier);
        }
        else if (sweetRoll is not null) return null;
        return new(flavor == NativeBardFlavor.Sweet ? "one-hour-or-depletion-or-replacement" : "end-of-recipient-next-turn",
            PoisonResistancePercent: flavor == NativeBardFlavor.Bitter ? 50 : null,
            AdvantageAgainstPoisoned: flavor == NativeBardFlavor.Bitter,
            AdvantageOnWisdomSaves: flavor == NativeBardFlavor.Salty,
            CharmImmunity: flavor == NativeBardFlavor.Salty,
            AcidDieFaces: flavor == NativeBardFlavor.Sour ? dieFaces : null,
            TemporaryHitPoints: temporary,
            ArmorClassBonus: flavor == NativeBardFlavor.Umami ? 2 : null);
    }

    public static NativeBardRefreshmentConsumeResult Consume(NativeBardRefreshmentConsumption context,
        NativeBardRefreshmentConsumeCommand command, INativeBardCulinaryAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        NativeBardRefreshmentConsumeResult Fail(string status, string reason) => new(status, Reason: reason);
        if (!Revision(context.Revision, command.ExpectedRevision)) return Fail("stale-revision", "Current holding revision changed.");
        if (!IsActive(context.Infusion, context.Product, context.LatestCreatorRestEventId))
            return Fail("expired-or-invalid", "The original creator rest generation is no longer active.");
        if (!Id(command.EventId) || !Id(context.RecipientId) || !Enum.IsDefined(command.Action) ||
            !command.ActionAvailable || !command.EligibleIngestion)
            return Fail("ineligible-consumption", "Actual eligible ingestion and consumption action are required.");
        var flavor = Flavor(context.Infusion, context.Product, command.PortionIndex);
        var selected = NativeMealPortions.Select(context.Product, context.Available,
            [new(context.Product.ProductId, context.Product.Definition, command.PortionIndex, 1)]);
        if (flavor is null || selected is null) return Fail("portion-unavailable", "The exact flavored portion is unavailable.");
        var magnitudes = EvaluateFlavor(flavor.Value, context.Infusion.DieFaces,
            context.Infusion.CharismaModifier, command.SweetRoll);
        if (magnitudes is null)
            return Fail("invalid-roll", flavor == NativeBardFlavor.Sweet
                ? "Sweet requires one valid Inspiration-size die roll." : "Only Sweet rolls at consumption.");
        if (!authority.AuthorizesConsumption(context, command))
            return Fail("unauthorized", "The exact consumption, action, recipient and portion evidence were not verified.");

        var effect = new NativeBardCulinaryEffect(command.EventId, context.Infusion.CreatorId,
            context.RecipientId, flavor.Value, "bard-refreshment:" + flavor.Value.ToString().ToLowerInvariant(),
            magnitudes.Duration, magnitudes.PoisonResistancePercent, magnitudes.AdvantageAgainstPoisoned,
            magnitudes.AdvantageOnWisdomSaves, magnitudes.CharmImmunity, magnitudes.AcidDieFaces,
            magnitudes.TemporaryHitPoints, magnitudes.ArmorClassBonus);
        return new("resolved", effect, context.Revision + 1, selected.Remaining);
    }

    /// <summary>Adapt Sweet to the shared health reducer, using the existing
    /// nonstacking replacement choice. The health owner verifies the effect
    /// grant and atomically commits it with the consumption event.</summary>
    public static NativeHealthCommand? SweetHealthCommand(NativeBardCulinaryEffect effect,
        long expectedHealthRevision, NativeTemporaryHitPointChoice? choice = null) =>
        effect is { Flavor: NativeBardFlavor.Sweet, TemporaryHitPoints: int amount } && amount >= 0
            ? new(effect.EventId, expectedHealthRevision, NativeHealthOperation.GrantTemporaryHitPoints,
                amount, TemporaryGrantId: effect.EventId, TemporaryChoice: choice)
            : null;

    /// <summary>Resolve Sour on each separately verified qualifying weapon
    /// hit, including off-turn hits. The existing damage owner handles acid
    /// resistance and nonstacking, never a second independent damage engine.</summary>
    public static int? SourDamage(NativeBardCulinaryEffect effect, bool active,
        bool qualifyingSuccessfulWeaponHit, int roll) =>
        effect is { Flavor: NativeBardFlavor.Sour, AcidDieFaces: int faces } &&
        active && qualifyingSuccessfulWeaponHit && roll >= 1 && roll <= faces ? roll : null;
}
