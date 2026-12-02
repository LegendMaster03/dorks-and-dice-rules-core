using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Trusted local effect inputs, independently established by the
/// owner. Definition approval, target facts and rolls are still checked by
/// the effect and health authorities. No public deserialization of evidence.</summary>
public sealed record NativeLocalMagicEffectEvidence(string DefinitionId,
    int AttackBonus, int BaseSaveDc, NativeMagicTarget Target);

/// <summary>One staged local cast, not a committed effect or resource debit.
/// Persistent plans require D establishment in the same owning transaction;
/// unsupported damage/conditions/modifiers require their own state authority.</summary>
public sealed record NativeLocalMagicCastPlan(string Status,
    NativeCastingTransition? Casting = null, NativeMagicEffectResult? Effect = null,
    string? AcquisitionEventId = null, string? Reason = null, bool Committed = false);

/// <summary>Initial class-derived, same-character integration seam. Uses A's
/// actual verified entitlement and canonical ordinary progression, B's exact
/// lifecycle, and C's effect resolution. Never executes payment twice. The
/// owning application stages D and all state/event/action changes before
/// committing; this resolver supplies no production authority or endpoint.</summary>
public static class NativeLocalMagicCastingComposition
{
    public static NativeLocalMagicCastPlan Resolve(NativeCatalogSnapshot catalog,
        NativeSpellAcquisitionContext acquisition, NativeCastingRequest request,
        INativeSpellAcquisitionAuthority acquisitionAuthority, INativeCastingAuthority castingAuthority,
        NativeLocalMagicEffectEvidence? effect = null,
        INativeMagicEffectAuthority? effectAuthority = null, INativeHealthAuthority? healthAuthority = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(acquisition);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(acquisitionAuthority);
        ArgumentNullException.ThrowIfNull(castingAuthority);
        NativeLocalMagicCastPlan Fail(string reason, string status = "unresolved") =>
            new(status, Reason: reason);
        var id = request.Identity;
        if (id is null || id.CasterId != acquisition.CharacterId ||
            request.ExpectedRevision != acquisition.Revision ||
            id.RulesetId != catalog.RulesetId || id.Fingerprint != catalog.Fingerprint ||
            id.TargetRef != id.CasterId || id.EncounterId is not null)
            return Fail("local-casting-scope-unresolved");
        // Interruption can remain possible even after loss of entitlement.
        if (request.Phase == NativeCastingPhase.Interrupt)
        {
            var interrupted = NativeCastingLifecycle.Resolve(catalog, request, castingAuthority);
            return interrupted.Status == "resolved" ? new("resolved", interrupted) :
                Fail(interrupted.Reason ?? "casting-interruption-unresolved", interrupted.Status);
        }
        var access = NativeSpellAcquisition.ResolveAccess(catalog, acquisition, acquisitionAuthority);
        if (access.Status != "resolved")
            return Fail(access.Reason ?? "acquisition-unresolved");
        var matches = access.Entitlements.Where(e => e.Grant is { } grant &&
            grant.GrantId == id.GrantId && grant.OccurrenceId == id.OccurrenceId &&
            e.Access.SpellId == id.SpellId &&
            (id.PaymentRoute == NativeCastingPaymentRoute.Ordinary && e.PaymentRoute == "ordinary" ||
             id.PaymentRoute == NativeCastingPaymentRoute.AtWill && e.PaymentRoute == "at-will")).Take(2).ToArray();
        if (matches.Length != 1)
            return Fail("verified-spell-entitlement-unavailable", "unauthorized");
        var entitlement = matches[0];
        var evidence = castingAuthority.Load(request);
        if (evidence is null || evidence.Request != request ||
            evidence.Grant is not { } claimed || claimed.GrantId != entitlement.Grant!.GrantId ||
            claimed.OccurrenceId != entitlement.Grant.OccurrenceId ||
            claimed.SourceId != entitlement.Grant.SourceId ||
            claimed.CastingAbility != entitlement.Grant.CastingAbility)
            return Fail("casting-evidence-entitlement-mismatch", "unauthorized");
        if (evidence.Adjustment is not null)
            return Fail("modified-local-casting-not-supported");
        if (id.PaymentRoute == NativeCastingPaymentRoute.Ordinary)
        {
            if (evidence.Ordinary is not { Status: "resolved" } ordinary)
                return Fail("ordinary-payment-state-unresolved");
            var actual = NativeCharacterOrdinaryCasting.Project(catalog, acquisition.Character,
                ordinary.Profile, ordinary.HighTierMask);
            if (actual.Status != "resolved" || actual.Ordinary is not { } canonical ||
                canonical.EffectiveLevel != ordinary.EffectiveLevel ||
                canonical.MaximumTier != ordinary.MaximumTier ||
                !canonical.Resources.SequenceEqual(ordinary.Resources))
                return Fail("ordinary-payment-projection-mismatch");
            evidence = evidence with { Ordinary = canonical };
        }
        // Reuse the actual A grant, never a broader asserted B grant.
        var transition = NativeCastingLifecycle.Resolve(catalog, request,
            new ExactEvidence(evidence with { Grant = entitlement.Grant }));
        if (transition.Status != "resolved")
            return Fail(transition.Reason ?? "casting-unresolved", transition.Status);
        if (request.Phase != NativeCastingPhase.Complete)
            return new("resolved", transition, AcquisitionEventId: entitlement.AcquisitionEventId);

        if (transition.CompletionHandoff is not { } handoff ||
            effect is null || effect.Target is not { } target ||
            target.TargetId != id.CasterId || target.Health is { } hp &&
                (hp.OwnerId != id.CasterId || hp.Revision != request.ExpectedRevision) ||
            effectAuthority is null || healthAuthority is null)
            return Fail("local-effect-evidence-unavailable");
        var definition = NativeMagicEffectCandidates.Find(effect.DefinitionId);
        if (definition is null || definition.SpellId != id.SpellId ||
            definition.BaseTier != handoff.Context.MinimumAccessTier)
            return Fail("local-effect-definition-unavailable");
        var projected = new NativeCharacterProjector(catalog).Project(acquisition.Character);
        if (projected.Status == "invalid" ||
            projected.Values.GetValueOrDefault("advancement.total-level") is not { Status: "resolved", Value: int level } ||
            projected.Values.GetValueOrDefault("ability." + handoff.Context.CastingAbility + ".modifier")
                is not { Status: "resolved", Value: int ability })
            return Fail("casting-statistics-unresolved");
        var cast = new NativeCompletedMagicCast(id.RulesetId, id.Fingerprint, id.EventId,
            id.CasterId, id.GrantId, id.OccurrenceId, id.SpellId, effect.DefinitionId,
            id.ActualTier, handoff.Context.EffectiveTier, level, null, ability,
            effect.AttackBonus, effect.BaseSaveDc);
        // Stage C before committing B. The actual effect authority verifies the
        // exact completed procedure, candidate approval and resolved target.
        // Do not return a spendable transition if C cannot resolve it.
        var resolved = NativeMagicEffectResolution.Resolve(catalog, cast, [target],
            effectAuthority, healthAuthority);
        if (resolved.Status != "resolved")
            return Fail(resolved.Reason ?? "effect-unresolved", resolved.Status);
        return new("resolved", transition, resolved, entitlement.AcquisitionEventId);
    }

    private sealed class ExactEvidence(NativeCastingEvidence evidence) : INativeCastingAuthority
    {
        public NativeCastingEvidence? Load(NativeCastingRequest request) =>
            request == evidence.Request ? evidence : null;
    }
}
