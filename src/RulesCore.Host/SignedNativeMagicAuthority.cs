using System.Security.Cryptography;
using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

public sealed record NativeMagicSignedEvidence(string Payload, string Signature);
public sealed record NativeMagicPlanRequest(Guid ActorId, Guid CharacterId,
    long CharacterRevision, string RulesetId, string Fingerprint, string EventId,
    string Operation,
    NativeSpellAcquisitionContext? Acquisition = null, NativeSpellAcquisitionCommand? AcquisitionCommand = null,
    NativeOrdinaryCastingContext? Ordinary = null, NativeOrdinaryCastingCommand? OrdinaryCommand = null,
    NativeCastingEvidence? Casting = null, NativeLocalMagicEffectEvidence? Effect = null,
    NativeMagicLifecycleSnapshot? Lifecycle = null, NativeMagicLifecycleEvent? LifecycleCommand = null,
    string? ReviewedDefinitionId = null,
    IReadOnlyList<NativeMagicPersistentBinding>? ModifierBindings = null,
    NativeMagicModifierCommand? ModifierCommand = null);

/// <summary>Native magic planning over the existing Site-delegated mechanics
/// ingress. The owner service loads persisted inputs and validates gameplay
/// evidence; Core resolves the exact operation without committing state.</summary>
public static class NativeMagicPlanner
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static bool Id(string? value) => value is { Length: > 0 and <= 160 } &&
        value == value.Trim() && !value.Any(char.IsControl);

    public static NativeMagicPlanRequest? Validate(Guid actor, NativeMagicPlanRequest p,
        string ruleset, string fingerprint)
    {
        if (p is null || actor == Guid.Empty || p.ActorId != actor || p.CharacterId == Guid.Empty ||
            p.CharacterRevision is < 0 or long.MaxValue || p.RulesetId != ruleset ||
            p.Fingerprint != fingerprint || !Id(p.EventId) ||
            p.Operation is not ("access" or "acquisition" or "ordinary" or "table-payment" or "ordinary-rest" or "casting" or "lifecycle" or "modifier"))
            return null;
        var owner = actor.ToString("D");
        var character = p.CharacterId.ToString("D");
        bool CharacterMatches(NativeCharacterRequest? input) => input is not null &&
            input.RulesetId == ruleset && input.Fingerprint == fingerprint;
        bool AcquisitionMatches() => p.Acquisition is { } a && a.OwnerId == owner &&
            a.CharacterId == character && a.Revision == p.CharacterRevision && CharacterMatches(a.Character);
        bool noOrdinary = p.Ordinary is null && p.OrdinaryCommand is null;
        bool noCast = p.Casting is null && p.Effect is null && p.ReviewedDefinitionId is null;
        bool noLifecycle = p.Lifecycle is null && p.LifecycleCommand is null;
        bool noAcquisition = p.Acquisition is null && p.AcquisitionCommand is null;
        bool noModifier = p.ModifierBindings is null && p.ModifierCommand is null;
        if (p.Operation != "modifier" && !noModifier) return null;
        return p.Operation switch
        {
            "access" when AcquisitionMatches() && p.AcquisitionCommand is null && noOrdinary && noCast && noLifecycle => p,
            "acquisition" when AcquisitionMatches() && p.AcquisitionCommand is { } ac &&
                ac.EventId == p.EventId && ac.ExpectedRevision == p.CharacterRevision &&
                noOrdinary && noCast && noLifecycle => p,
            "ordinary" or "table-payment" or "ordinary-rest" when noAcquisition && noCast && noLifecycle && p.Ordinary is { } o &&
                o.OwnerId == owner && o.CharacterId == character && o.Revision == p.CharacterRevision &&
                CharacterMatches(o.Character) && (o.PriorCharacter is null || CharacterMatches(o.PriorCharacter)) &&
                (o.NextCharacter is null || CharacterMatches(o.NextCharacter)) &&
                p.OrdinaryCommand is { } oc && oc.EventId == p.EventId &&
                oc.ExpectedRevision == p.CharacterRevision &&
                (p.Operation switch
                {
                    "table-payment" => oc.Operation == NativeOrdinaryCastingOperation.ExpendCompletedSpell && Id(oc.GrantId),
                    "ordinary-rest" => oc.Operation == NativeOrdinaryCastingOperation.RecoverCompletedLongRest,
                    _ => oc.Operation is NativeOrdinaryCastingOperation.Initialize or NativeOrdinaryCastingOperation.Advance
                }) => p,
            "casting" when AcquisitionMatches() && p.AcquisitionCommand is null && noOrdinary && noLifecycle &&
                p.Casting is { Request: { Identity: { } id } cr } c &&
                id.CasterId == character && id.TargetRef == character && id.EncounterId is null &&
                id.EventId == p.EventId && id.RulesetId == ruleset && id.Fingerprint == fingerprint &&
                cr.ExpectedRevision == p.CharacterRevision && c.CurrentRevision == p.CharacterRevision &&
                (cr.Phase == NativeCastingPhase.Complete
                    ? p.Effect is { Target: { } target } && target.TargetId == character &&
                        target.Health is { } health && health.OwnerId == character && health.Revision == p.CharacterRevision
                    : p.Effect is null) && (p.ReviewedDefinitionId is null || Id(p.ReviewedDefinitionId)) &&
                (p.Effect is null || p.ReviewedDefinitionId is null || p.Effect.DefinitionId == p.ReviewedDefinitionId) => p,
            "lifecycle" when noAcquisition && noOrdinary && noCast && p.Lifecycle is { } s &&
                s.ScopeId == character && s.RulesetId == ruleset && s.Fingerprint == fingerprint &&
                p.LifecycleCommand is { } lc && lc.EventId == p.EventId &&
                lc.ExpectedRevision == s.Revision && lc.ActorId == character &&
                lc.Kind is not (NativeMagicLifecycleEventKind.Trigger or NativeMagicLifecycleEventKind.Sustain) &&
                lc.ActionReceiptId is null && lc.ActionType is null => p,
            "modifier" when noAcquisition && noOrdinary && noCast &&
                p.LifecycleCommand is null && p.Lifecycle is { } scope &&
                scope.ScopeId == character && scope.RulesetId == ruleset && scope.Fingerprint == fingerprint &&
                p.ModifierBindings is not null && p.ModifierCommand is { } mc &&
                mc.EventId == p.EventId && mc.ScopeRevision == scope.Revision && mc.TargetId == character &&
                Id(mc.RollTargetId) && (mc.PropertyId == "saving-throw" && mc.RollTargetId!.StartsWith("save:", StringComparison.Ordinal) ||
                    mc.PropertyId == "ability-check" && (mc.RollTargetId!.StartsWith("ability:", StringComparison.Ordinal) ||
                        mc.RollTargetId.StartsWith("training:", StringComparison.Ordinal) || mc.RollTargetId == "initiative") ||
                    mc.PropertyId == "attack-roll" && mc.RollTargetId!.StartsWith("attack:", StringComparison.Ordinal)) => p,
            _ => null
        };
    }

    // Only called after verification; no separate arbitrary health/damage/
    // effect endpoint. C constructs the exact health command from the signed
    // target, approved definition and component dice in the staged procedure.
    public static object Resolve(NativeCatalogSnapshot catalog, NativeMagicPlanRequest verified,
        IReadOnlySet<string>? reviewedModifierTargets = null)
    {
        var authority = new ExactAuthority(verified, reviewedModifierTargets);
        return verified.Operation switch
        {
            "access" => NativeSpellAcquisition.ResolveAccess(catalog, verified.Acquisition!, authority),
            "acquisition" => NativeSpellAcquisition.Resolve(catalog, verified.Acquisition!, verified.AcquisitionCommand!, authority),
            "ordinary" or "table-payment" or "ordinary-rest" => NativeOrdinaryCastingOperations.Resolve(catalog, verified.Ordinary!, verified.OrdinaryCommand!, authority),
            "casting" => ResolveCasting(catalog, verified, authority),
            "lifecycle" => NativeMagicalPersistence.Plan(verified.Lifecycle!, verified.LifecycleCommand!, authority),
            "modifier" => NativeOngoingMagicModifiers.Evaluate(catalog, verified.Lifecycle!,
                verified.ModifierBindings!, verified.ModifierCommand!, authority),
            _ => throw new InvalidOperationException("Unsupported verified magic operation.")
        };
    }

    private static NativeLocalMagicCastPlan ResolveCasting(NativeCatalogSnapshot catalog,
        NativeMagicPlanRequest verified, ExactAuthority authority)
    {
        var plan = NativeLocalMagicCastingComposition.Resolve(catalog, verified.Acquisition!,
            verified.Casting!.Request, authority, authority, verified.Effect, authority, authority);
        if (plan.Status != "resolved" || verified.ReviewedDefinitionId is not { } definitionId ||
            verified.Casting.Request.Phase == NativeCastingPhase.Interrupt) return plan;
        var preview = plan.Casting?.Context is { } context
            ? NativeLocalMagicCastingComposition.PreviewLocalImmediateRoll(catalog, verified.Acquisition!, context, definitionId)
            : null;
        return preview is null ? new("unresolved", Reason: "reviewed-local-effect-unavailable")
            : plan with { RollPreview = preview };
    }

    private sealed class ExactAuthority(NativeMagicPlanRequest p, IReadOnlySet<string>? reviewedModifierTargets = null) : INativeSpellAcquisitionAuthority,
        INativeOrdinaryCastingAuthority, INativeCastingAuthority, INativeMagicEffectAuthority,
        INativeHealthAuthority, INativeMagicalLifecycleAuthority, INativeOngoingMagicModifierAuthority
    {
        public bool Authorizes(NativeMagicLifecycleSnapshot snapshot, IReadOnlyList<NativeMagicPersistentBinding> bindings,
            NativeMagicModifierCommand command) => ReferenceEquals(snapshot, p.Lifecycle) &&
            ReferenceEquals(bindings, p.ModifierBindings) && ReferenceEquals(command, p.ModifierCommand);
        public bool ApprovesDefinition(NativeMagicDefinition definition, string propertyId) =>
            p.ModifierCommand is { RollTargetId: { } target } command && command.PropertyId == propertyId &&
            reviewedModifierTargets?.Contains(definition.DefinitionId + "|" + target) == true;
        public bool AuthorizesState(NativeSpellAcquisitionContext context) => ReferenceEquals(context, p.Acquisition);
        public bool AuthorizesOperation(NativeSpellAcquisitionContext context, NativeSpellAcquisitionCommand command) =>
            AuthorizesState(context) && ReferenceEquals(command, p.AcquisitionCommand);
        public bool Authorizes(NativeOrdinaryCastingContext context, NativeOrdinaryCastingCommand command) =>
            ReferenceEquals(context, p.Ordinary) && ReferenceEquals(command, p.OrdinaryCommand);
        public NativeCastingEvidence? Load(NativeCastingRequest request) =>
            ReferenceEquals(request, p.Casting?.Request) ? p.Casting : null;
        public bool Authorizes(NativeMagicLifecycleSnapshot snapshot, NativeMagicLifecycleEvent command) =>
            ReferenceEquals(snapshot, p.Lifecycle) && ReferenceEquals(command, p.LifecycleCommand);
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeCompletedMagicCast cast,
            NativeMagicDefinition definition, IReadOnlyList<NativeMagicTarget> targets) =>
            p.Effect is { } effect && p.Casting is { Request.Identity: { } id } &&
            catalog.RulesetId == p.RulesetId && catalog.Fingerprint == p.Fingerprint &&
            cast.CastId == id.EventId && cast.CasterId == id.CasterId && cast.GrantId == id.GrantId &&
            cast.SourceOccurrenceId == id.OccurrenceId && cast.SpellId == id.SpellId &&
            cast.ActualTier == id.ActualTier && cast.DefinitionId == effect.DefinitionId &&
            definition.DefinitionId == effect.DefinitionId &&
            cast.AttackBonus == effect.AttackBonus && cast.BaseSaveDc == effect.BaseSaveDc &&
            targets.Count == 1 && ReferenceEquals(targets[0], effect.Target);
        public bool Authorizes(NativeHealthState state, NativeHealthCommand command)
        {
            if (p.Effect is not { Target: { Health: { } health } target } effect ||
                !ReferenceEquals(state, health) || command.ExpectedRevision != p.CharacterRevision ||
                command.Operation is not (NativeHealthOperation.Heal or NativeHealthOperation.GrantTemporaryHitPoints))
                return false;
            var definition = NativeMagicEffectCandidates.Find(effect.DefinitionId);
            return definition is not null && definition.Components.Any(c =>
                (c.Kind == NativeMagicOutcomeKind.Heal && command.Operation == NativeHealthOperation.Heal ||
                 c.Kind == NativeMagicOutcomeKind.TemporaryHitPoints && command.Operation == NativeHealthOperation.GrantTemporaryHitPoints) &&
                command.EventId == Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                    new[] { p.EventId, target.TargetId, c.Id }))) &&
                (command.Operation == NativeHealthOperation.Heal ||
                    command.TemporaryChoice == target.TemporaryChoice && command.TemporaryGrantId == command.EventId));
        }
    }
}
