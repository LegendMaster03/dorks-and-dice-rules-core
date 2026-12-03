using System.Security.Cryptography;
using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

public sealed record NativeMagicSignedEvidence(string Payload, string Signature);
public sealed record NativeMagicPlanRequest(Guid CharacterId, long CharacterRevision,
    string RulesetId, string Fingerprint, string EventId, string Operation,
    NativeMagicSignedEvidence? AuthorityEvidence);
public sealed record NativeMagicEvidencePayload(string Purpose, Guid ActorId, Guid CharacterId,
    long CharacterRevision, string RulesetId, string Fingerprint, string EventId,
    string Operation, long IssuedAt, long ExpiresAt,
    NativeSpellAcquisitionContext? Acquisition = null, NativeSpellAcquisitionCommand? AcquisitionCommand = null,
    NativeOrdinaryCastingContext? Ordinary = null, NativeOrdinaryCastingCommand? OrdinaryCommand = null,
    NativeCastingEvidence? Casting = null, NativeLocalMagicEffectEvidence? Effect = null,
    NativeMagicLifecycleSnapshot? Lifecycle = null, NativeMagicLifecycleEvent? LifecycleCommand = null,
    string? ReviewedDefinitionId = null,
    IReadOnlyList<NativeMagicPersistentBinding>? ModifierBindings = null,
    NativeMagicModifierCommand? ModifierCommand = null);

/// <summary>Server-to-server attestation verifier, not an issuer or a
/// player-facing adjudicator. The separate key holder verifies all source,
/// action, target, roll, clock and policy evidence before signing. The only
/// authority constructed here is confined to this signed operation.</summary>
public sealed class SignedNativeMagicAuthority(byte[] key, TimeProvider clock)
{
    public const string Purpose = "dorks-and-dice:native-magic-plan:v1";
    public const int MaxPayloadBytes = 1_048_576;
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static bool Id(string? value) => value is { Length: > 0 and <= 160 } &&
        value == value.Trim() && !value.Any(char.IsControl);

    public static byte[] DecodeKey(string configured)
    {
        byte[] bytes;
        try { bytes = Convert.FromBase64String(configured); }
        catch (FormatException) { throw new InvalidOperationException("Invalid magic authority key configuration."); }
        if (bytes.Length != 32) throw new InvalidOperationException("Magic authority key must contain 32 bytes.");
        return bytes;
    }

    public NativeMagicEvidencePayload? Verify(Guid actor, NativeMagicPlanRequest request,
        NativeCatalogSnapshot catalog) => VerifyEvidence(actor, request, catalog.RulesetId,
            catalog.Fingerprint, key, clock.GetUtcNow().ToUnixTimeSeconds());

    public static NativeMagicEvidencePayload? VerifyEvidence(Guid actor, NativeMagicPlanRequest request,
        string ruleset, string fingerprint, byte[] key, long now)
    {
        if (request is null || actor == Guid.Empty || request.CharacterId == Guid.Empty ||
            request.CharacterRevision is < 0 or long.MaxValue || request.RulesetId != ruleset ||
            request.Fingerprint != fingerprint || !Id(request.EventId) ||
            request.Operation is not ("access" or "acquisition" or "ordinary" or "table-payment" or "ordinary-rest" or "casting" or "lifecycle" or "modifier") ||
            key.Length != 32 || request.AuthorityEvidence is not { } evidence ||
            evidence.Payload is not { Length: > 0 and <= 1_398_104 } ||
            evidence.Signature is not { Length: 64 }) return null;
        NativeMagicEvidencePayload? p;
        try
        {
            var bytes = Convert.FromBase64String(evidence.Payload);
            var signature = Convert.FromHexString(evidence.Signature);
            if (bytes.Length is 0 or > MaxPayloadBytes ||
                !CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(key, bytes), signature)) return null;
            p = JsonSerializer.Deserialize<NativeMagicEvidencePayload>(bytes, Wire);
        }
        catch (Exception e) when (e is ArgumentException or FormatException or JsonException or NotSupportedException)
        { return null; }
        if (p is null || p.Purpose != Purpose || p.ActorId != actor ||
            p.CharacterId != request.CharacterId || p.CharacterRevision != request.CharacterRevision ||
            p.RulesetId != ruleset || p.Fingerprint != fingerprint || p.EventId != request.EventId ||
            p.Operation != request.Operation || p.IssuedAt < now - 120 || p.IssuedAt > now + 5 ||
            p.ExpiresAt < now || p.ExpiresAt <= p.IssuedAt || p.ExpiresAt > p.IssuedAt + 120)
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
    public static object Resolve(NativeCatalogSnapshot catalog, NativeMagicEvidencePayload verified,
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
        NativeMagicEvidencePayload verified, ExactAuthority authority)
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

    private sealed class ExactAuthority(NativeMagicEvidencePayload p, IReadOnlySet<string>? reviewedModifierTargets = null) : INativeSpellAcquisitionAuthority,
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
