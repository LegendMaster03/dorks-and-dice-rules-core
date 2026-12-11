using System.Text.Json;
using System.Text.Json.Serialization;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Explicitly authored fixed creature area-damage trait. Unlike
/// configured Origin Breath Weapon, it uses its own Action and fixed terms.
/// This is not a parser for legacy monster action text.</summary>
public sealed record NativeCreatureBreathTerms(string Activation, NativeBreathArea Area,
    NativeSaveDamageProfile Damage, string ResourceId, int RechargeMinimum);

public sealed record NativeCreatureBreathBasis(string CreatureOccurrenceId, string DefinitionId, long StateRevision,
    string TraitId, string ResourceOwnerId, long ResourceRevision, NativeResource Resource,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions, NativeEffectiveCreatureProjection? Effective = null);

public interface INativeCreatureBreathActivationAuthority : INativeCombatActivityAuthority, INativeCombatEventAuthority
{
    // The actual individual owner restores its canonical source, complete
    // current applicability (including form, capability gates and suppression),
    // and bound existing resource; no caller-supplied trait grants.
    NativeCreatureBreathBasis? LoadCreatureBreath(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events, NativeBreathWeaponActivationRequest request);
    bool AuthorizesCreatureBreathActivation(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeBreathWeaponActivationRequest request,
        NativeCreatureBreathBasis basis, NativeCreatureBreathTerms terms);
    bool CanReceiveCreatureBreathActivationAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeBreathWeaponActivationRequest request, NativeBreathWeaponActivationPlan candidate);
}

public static class NativeCreatureBreathExecution
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private static bool Id(string? s) => NativeCreatureAdvancement.Id(s);

    // This first bounded inherent grant reader admits exactly one direct
    // unconditional non-Origin trait grant of this identity. Other grant
    // routes retain their actual owners and require explicit integration.
    internal static NativeCreatureBreathTerms? ReadTerms(NativeCatalogSnapshot catalog, NativeCreatureBreathBasis basis)
    {
        if (basis is null || !Id(basis.CreatureOccurrenceId) || !Id(basis.DefinitionId) || !Id(basis.TraitId) ||
            basis.StateRevision is < 0 or long.MaxValue || !Id(basis.ResourceOwnerId) ||
            basis.ResourceRevision is < 0 or >= long.MaxValue - 1 ||
            basis.Resource is not { Maximum: 1, Current: >= 0 and <= 1, Recovery: "short-or-long-rest", SpellLevel: null } ||
            basis.ReadRevisions is not { Count: > 0 and <= 100 } reads ||
            reads.Any(x => x is null || !Id(x.Domain) || !Id(x.OwnerId) || x.ExpectedRevision < 0 ||
                x.CandidateRevision != x.ExpectedRevision) ||
            reads.Select(x => (x.Domain, x.OwnerId)).Distinct().Count() != reads.Count ||
            !reads.Any(x => x.Domain == "creature-state" && x.OwnerId == basis.CreatureOccurrenceId &&
                x.ExpectedRevision == basis.StateRevision) ||
            basis.Effective is not { Status: "partial", CapabilityFacts: { } facts } effective ||
            effective.RulesetId != catalog.RulesetId || effective.Fingerprint != catalog.Fingerprint ||
            effective.DefinitionId != basis.DefinitionId || effective.OccurrenceId != basis.CreatureOccurrenceId ||
            facts.States.Count(s => s.Kind == NativeCreatureCapabilityKind.ActivatedTrait && s.TargetId == basis.TraitId) != 1 ||
            facts.States.Single(s => s.Kind == NativeCreatureCapabilityKind.ActivatedTrait && s.TargetId == basis.TraitId)
                .Possession != NativeCreatureCapabilityPossession.Possessed ||
            !effective.Resources.Contains(basis.Resource with { Current = null }))
            return null;
        var grants = effective.ActivatedTraitGrants?.Where(g => g.TraitId == basis.TraitId).ToArray();
        if (grants is not { Length: > 0 and <= 100 } ||
            grants.Select(g => g.Acquisition).Distinct().Count() != grants.Length ||
            grants.Any(g => g.RecipientOccurrenceId != basis.CreatureOccurrenceId ||
                (g.Acquisition is { } acquisition
                    ? !NativeAcquiredPassiveTraits.VerifiedSource(catalog, acquisition, g.TraitId, g.GrantId, "companion")
                    : g.GrantId != g.TraitId || !HasDirectGrant(catalog, basis.DefinitionId, g.TraitId))) ||
            grants.Any(g => g.Acquisition is not null) &&
                !reads.Any(r => r.Domain == "companion-relationship" &&
                    reads.Any(c => c.Domain == "character" && c.OwnerId == r.OwnerId)))
            return null;
        var terms = ReadAuthoredTerms(catalog, basis.TraitId, effective.Resources);
        return terms?.ResourceId == basis.Resource.Id ? terms : null;
    }

    // One canonical source reader for projection and execution. Resource
    // entitlement is the actual effective pool, not a synthesized grant.
    internal static bool HasDirectGrant(NativeCatalogSnapshot catalog, string definitionId, string traitId) =>
        catalog.TryGetById(definitionId, out var creature) && creature.Category == "monster" &&
        NativeTraitGrantCatalog.TryReadGrants(creature.Definition, out var grants) &&
        grants.Count(g => g.TraitId == traitId) == 1 &&
        grants.Any(g => g.TraitId == traitId && g.RequiredTrainingLevel == 0 &&
            g.RequiredFactIds is not { Count: > 0 });

    internal static NativeCreatureBreathTerms? ReadAuthoredTerms(NativeCatalogSnapshot catalog,
        string traitId, IReadOnlyList<NativeResource> resources)
    {
        var terms = Decode(catalog, traitId);
        if (terms is null || resources.Count(r => r.Id == terms.ResourceId) != 1 ||
            resources.Single(r => r.Id == terms.ResourceId) is not
                { Maximum: 1, Current: null, Recovery: "short-or-long-rest", SpellLevel: null })
            return null;
        return terms;
    }

    internal static NativeCreatureBreathTerms? Decode(NativeCatalogSnapshot catalog, string traitId)
    {
        if (!catalog.TryGetById(traitId, out var trait) || !NativeTraitDefinitionCatalog.SupportsDirectGrants(trait) ||
            !trait.Definition.TryGetProperty("trait", out var payload) || payload.ValueKind != JsonValueKind.Object ||
            payload.EnumerateObject().Any(p => p.Name is not ("id" or "name" or "description" or "areaDamage")) ||
            !Unique(payload) || !payload.TryGetProperty("areaDamage", out var raw) ||
            raw.ValueKind != JsonValueKind.Object || !Unique(raw))
            return null;
        try
        {
            var terms = raw.Deserialize<NativeCreatureBreathTerms>(Json);
            if (terms is not { Activation: "action", RechargeMinimum: >= 1 and <= 6 } ||
                !Id(terms.ResourceId) ||
                !NativeSaveDamageReceiving.Valid(terms.Damage) ||
                terms.Area is not { LengthFeet: > 0 and <= 1000 } area ||
                !(area.Shape == "cone" && area.WidthFeet is null ||
                    area.Shape == "line" && area.WidthFeet is > 0 and <= 1000))
                return null;
            return terms;
        }
        catch (JsonException) { return null; }
    }

    private static bool Unique(JsonElement value) =>
        value.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() == value.EnumerateObject().Count() &&
        value.EnumerateObject().All(p => p.Value.ValueKind != JsonValueKind.Object || Unique(p.Value));

    public static NativeBreathWeaponActivationPlan PlanActivation(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events, NativeBreathWeaponActivationRequest request,
        INativeCreatureBreathActivationAuthority authority)
    {
        NativeBreathWeaponActivationPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (request is not { Payment: { Kind: NativeCombatActivityKind.Action,
                Payment: NativeCombatPayment.PrimaryAction } payment,
            Checkpoint: { Operation: NativeCombatEventOperation.Provisional } cp } ||
            payment.AttackSequenceId is not null || payment.AttackOpportunityIds is not null ||
            payment.GrantedActionId is not null || payment.GrantedReactionId is not null ||
            payment.OffensiveProcedureId is not null ||
            !Id(payment.EventId) || !Id(payment.SourceId) || !Id(cp.CommandId) || !Id(cp.EvidenceId) ||
            new[] { payment.EventId, cp.CommandId, cp.EvidenceId! }.Distinct(StringComparer.Ordinal).Count() != 3 ||
            cp.ActivityId != payment.EventId || payment.ActorId != actor.ActorId ||
            events.Stack is not { Count: 1 } stack ||
            stack[0] is not { Phase: NativeCombatEventPhase.Before, NeedsReevaluation: false } frame ||
            frame.Opening.ActivityId != payment.EventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != payment.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity ||
            !actor.Budget.OnTurn || actor.TurnId != payment.TurnId)
            return Fail("invalid-input", "Exact independent on-turn primary Action required.");
        if (payment.ExpectedRevision != actor.Revision || cp.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Current activity and event required.");
        if (authority.LoadCreatureBreath(catalog, actor, events, request) is not { } basis ||
            basis.TraitId != payment.SourceId || ReadTerms(catalog, basis) is not { } terms ||
            basis.Effective?.ActivatedTraits?.SingleOrDefault(t => t.TraitId == basis.TraitId)?.Terms != terms ||
            basis.Effective.CapabilityFacts?.States.Single(s => s.Kind == NativeCreatureCapabilityKind.ActivatedTrait &&
                s.TargetId == basis.TraitId).Availability != NativeCreatureCapabilityAvailability.Available ||
            !authority.AuthorizesCreatureBreathActivation(catalog, actor, events, request, basis, terms))
            return Fail("unauthorized", "Exact inherent creature trait and bound current use required.");
        var profile = new NativeBreathWeaponProfile(basis.TraitId, terms.Area, terms.Damage, 1);
        var candidate = NativeBreathWeaponExecution.StageActivation(catalog, actor, events, request, profile,
            basis.Resource, basis.ResourceOwnerId, basis.ResourceRevision, basis.ReadRevisions, authority, authority,
            basis.DefinitionId);
        if (candidate.Status != "ready-for-owner-commit") return candidate;
        return authority.CanReceiveCreatureBreathActivationAtomically(catalog, actor, events, request, candidate)
            ? candidate : Fail("owner-transaction-unavailable", "Action, use and activation receipt require one owner transaction.");
    }
}

public sealed record NativeCreatureBreathRechargeDecision(string TraitId, string EventId, int Roll);
public sealed record NativeCreatureBreathRechargeRequest(string BoundaryOccurrenceId,
    IReadOnlyList<NativeCreatureBreathRechargeDecision> Decisions);
public sealed record NativeCreatureBreathRechargeOutcome(string TraitId, string EventId,
    string ResourceOwnerId, NativeResource Before, NativeResourceChange Change);

public interface INativeCreatureBreathRechargeAuthority : INativeCombatBoundaryExecutionAuthority
{
    // Complete current recharge coverage even if the request omits it.
    // Actual source and resource mapping, original boundary, dice and
    // non-replay remain the existing scheduler/resource owners' obligations.
    bool RequiresCreatureBreathRecharge(NativeCatalogSnapshot catalog, NativeCombatBoundaryExecutionState state,
        NativeCombatBoundaryExecutionRequest request);
    IReadOnlyList<NativeCreatureBreathBasis>? LoadCreatureBreathRecharge(NativeCatalogSnapshot catalog,
        NativeCombatBoundaryExecutionState state, NativeCombatBoundaryExecutionRequest request);
    bool AuthorizesCreatureBreathRecharge(NativeCatalogSnapshot catalog, NativeCombatBoundaryExecutionState state,
        NativeCombatBoundaryExecutionRequest request, NativeCreatureBreathBasis basis,
        NativeCreatureBreathRechargeDecision decision);
}

internal sealed record NativeCreatureBreathRechargeResult(string Status,
    IReadOnlyList<NativeCreatureBreathRechargeOutcome>? Outcomes = null,
    IReadOnlyList<string>? ReceiptIds = null,
    IReadOnlyList<NativeCombatExecutionRevision>? Revisions = null, string? Reason = null);

internal static class NativeCreatureBreathRechargeReceiving
{
    internal static NativeCreatureBreathRechargeResult Receive(NativeCatalogSnapshot catalog,
        NativeCombatBoundaryExecutionState state, NativeCombatBoundaryExecutionRequest request,
        INativeCombatBoundaryExecutionAuthority authority)
    {
        NativeCreatureBreathRechargeResult Fail(string status, string reason) => new(status, Reason: reason);
        var owner = authority as INativeCreatureBreathRechargeAuthority;
        bool required = owner?.RequiresCreatureBreathRecharge(catalog, state, request) == true;
        if (!required && request.BreathRecharge is null) return new("resolved");
        if (!required || owner is null)
            return Fail("unauthorized", "Existing scheduler did not verify creature recharge receiving.");
        var b = request.Boundary.Boundary;
        if (request.BreathRecharge is not { Decisions: { Count: <= 100 } decisions } submitted ||
            submitted.BoundaryOccurrenceId != b.OccurrenceId ||
            decisions.Any(d => d is null || !NativeCreatureAdvancement.Id(d.TraitId) ||
                !NativeCreatureAdvancement.Id(d.EventId) || d.Roll is < 1 or > 6) ||
            decisions.Select(d => d.TraitId).Distinct(StringComparer.Ordinal).Count() != decisions.Count ||
            decisions.Select(d => d.EventId).Distinct(StringComparer.Ordinal).Count() != decisions.Count ||
            owner.LoadCreatureBreathRecharge(catalog, state, request) is not { Count: <= 100 } bases ||
            bases.Any(x => x is null) ||
            bases.Select(x => x.TraitId).Distinct(StringComparer.Ordinal).Count() != bases.Count ||
            bases.Select(x => (x.ResourceOwnerId, x.Resource.Id)).Distinct().Count() != bases.Count)
            return Fail("recharge-evidence-required", "Complete exact original boundary and resource coverage required.");
        var terms = bases.Select(x => (Basis: x, Terms: NativeCreatureBreathExecution.ReadTerms(catalog, x))).ToArray();
        if (terms.Any(x => x.Terms is null))
            return Fail("recharge-evidence-required", "Exact canonical recharge source and current balance required.");

        bool originalStart = b.Phase == NativeEffectBoundaryPhase.Start &&
            request.Boundary.DelayOperation != NativeDelayOperation.DestinationStart;
        var due = terms.Where(x => originalStart && x.Basis.Resource.Current == 0).ToArray();
        if (!due.Select(x => x.Basis.TraitId).ToHashSet(StringComparer.Ordinal).SetEquals(decisions.Select(d => d.TraitId)))
            return Fail("recharge-evidence-required", "Each expended pool needs one actual original-start roll, and no other pool does.");
        var outcomes = new List<NativeCreatureBreathRechargeOutcome>();
        var revisions = new List<NativeCombatExecutionRevision>();
        bool Merge(NativeCombatExecutionRevision next)
        {
            var index = revisions.FindIndex(x => x.Domain == next.Domain && x.OwnerId == next.OwnerId);
            if (index < 0) { revisions.Add(next); return true; }
            var old = revisions[index];
            if (old.ExpectedRevision != next.ExpectedRevision) return false;
            revisions[index] = old with { CandidateRevision = Math.Max(old.CandidateRevision, next.CandidateRevision) };
            return true;
        }
        foreach (var item in terms)
        {
            var basis = item.Basis;
            foreach (var read in basis.ReadRevisions)
                if (!Merge(read)) return Fail("stale-revision", "Conflicting recharge source dependencies.");
            var decision = decisions.SingleOrDefault(d => d.TraitId == basis.TraitId);
            bool changed = false;
            if (decision is not null)
            {
                if (!owner.AuthorizesCreatureBreathRecharge(catalog, state, request, basis, decision))
                    return Fail("unauthorized", "Actual unclaimed roll and source binding required.");
                var change = NativeResourceResolution.RecoverOnD6(basis.Resource, item.Terms!.RechargeMinimum, decision.Roll);
                if (change.Status != "resolved") return Fail(change.Status, "Recharge roll rejected.");
                changed = change.Current != basis.Resource.Current;
                outcomes.Add(new(basis.TraitId, decision.EventId, basis.ResourceOwnerId, basis.Resource, change));
            }
            if (!Merge(new("resource", basis.ResourceOwnerId, basis.ResourceRevision,
                basis.ResourceRevision + (changed ? 1 : 0))))
                return Fail("stale-revision", "Conflicting recharge resource revisions.");
        }
        return new("resolved", outcomes.AsReadOnly(), Array.AsReadOnly(outcomes.Select(x => x.EventId).ToArray()),
            revisions.AsReadOnly());
    }
}
