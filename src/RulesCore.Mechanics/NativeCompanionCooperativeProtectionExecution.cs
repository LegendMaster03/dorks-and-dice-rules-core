using RulesCore.Content;

namespace RulesCore.Mechanics;

// Existing paid companion Reaction and the exact incoming attack window.
// The source owner independently verifies magnitude and any other costs.
public sealed record NativeCompanionCooperativeProtectionRequest(NativeCompanionCommandExecutionScope Scope,
    NativeCompanionCommandDefinition Definition, string AuthorizationId, string CapabilityId,
    string CommitmentEvidenceId, long ExpectedCharacterRevision, long ExpectedCreatureStateRevision,
    NativeDefensiveResponseRequest Response, NativeDefensiveResponseSettlement Settlement,
    string? RelationshipCapabilityOccurrenceKey = null);

public sealed record NativeCompanionCooperativeProtectionPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeDefensiveResponsePlan? Response = null,
    string? Reason = null);

public interface INativeCompanionCooperativeProtectionAuthority : INativeDefensiveResponseAuthority
{
    // Verify the actual already committed command/reaction, opening history,
    // protected participant, source, geometry, conditions and magnitude.
    // No additional reaction, generic defense entitlement or cost policy.
    bool AuthorizesProtection(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState current,
        NativeCompanionCooperativeProtectionRequest request, NativeCompanionAuthorization authorization,
        NativeApplicableRecipientGrant? capability);
    bool CanReceiveProtectionAtomically(NativeCatalogSnapshot catalog, NativeCompanionCooperativeSkillState current,
        NativeCompanionCooperativeProtectionRequest request, NativeCompanionCooperativeProtectionPlan candidate,
        NativeApplicableRecipientGrant? capability);
}

internal static class NativeCompanionCooperativeProtectionExecution
{
    internal static NativeCompanionCooperativeProtectionPlan Plan(NativeCatalogSnapshot catalog,
        NativeCompanionCooperativeSkillState s, NativeCompanionCooperativeProtectionRequest r,
        INativeCompanionCooperativeProtectionAuthority authority)
    {
        NativeCompanionCooperativeProtectionPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (r.Scope.RulesetId != catalog.RulesetId || r.Scope.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (s.CharacterRevision != r.ExpectedCharacterRevision || s.CreatureStateRevision != r.ExpectedCreatureStateRevision ||
            s.Command.Events.Revision != r.Settlement.ExpectedEventRevision)
            return Fail("stale-revision", "Character, individual or event state changed.");
        var response = r.Response;
        var settlement = r.Settlement;
        var actor = s.Command.CompanionActivity;
        var events = s.Command.Events;
        if (r.Definition.ActivityKind != NativeCombatActivityKind.Reaction ||
            !r.Definition.AllowedCompanionPayments.Contains(NativeCombatPayment.Reaction) ||
            response.ReactorId != actor.ActorId || response.EncounterId != actor.EncounterId ||
            response.ExpectedActivityRevision < 0 || response.ExpectedActivityRevision >= actor.Revision ||
            response.ExpectedEventRevision < 0 || response.ExpectedEventRevision >= events.Revision ||
            actor.Budget.ReactionAvailable || response.EquipmentOccurrenceId is not null ||
            response.GrantOccurrenceId != (r.RelationshipCapabilityOccurrenceKey ?? r.Definition.InvocationOccurrenceId) ||
            events.Stack is not { Count: >= 2 } || events.Stack[^2] is not { } parent ||
            events.Stack[^1].Opening is not { Kind: NativeCombatEventKind.Reaction, Trigger: NativeCombatTriggerKind.Event })
            return Fail("invalid-input", "Exact already-paid ordinary protection Reaction and incoming attack required.");
        var bound = NativeCompanionCooperativeBinding.Resolve(catalog, s, r.Scope, r.Definition,
            r.AuthorizationId, r.CapabilityId, r.RelationshipCapabilityOccurrenceKey, NativeCompanionCooperationKind.Protection,
            r.CommitmentEvidenceId, response.ResponseEventId, response.SourceId, settlement.EvidenceId, settlement.CommandId);
        if (bound.Status != "resolved" || bound.Creature is not { } effective ||
            bound.Relationship is not { } relationship || bound.Authorization is not { } auth)
            return Fail(bound.Status, bound.Reason ?? "Current paid protection scope unresolved.");
        if (auth.RestrictedTargetId is { } target && target != response.ProtectedTargetId)
            return Fail("unauthorized", "Protection is outside the actual command target.");
        if (!NativeCombatEventResolution.FreshCheckpointReceipts(events, settlement.CommandId, settlement.EvidenceId) ||
            new[] { settlement.CommandId, settlement.EvidenceId }.Contains(response.OpenCommandId, StringComparer.Ordinal) ||
            !authority.AuthorizesProtection(catalog, s, r, auth, bound.RelationshipCapability))
            return Fail("unauthorized", "Actual paid reaction, parent attack and source magnitude not verified.");

        // The shared defensive receiver checks the parent and child exactly.
        // Begin would charge another Reaction; the already paid command
        // supplies the pending response instead. No new defensive arithmetic.
        var settled = NativeDefensiveResponseResolution.Settle(events, new(response, parent.Phase), settlement, authority);
        if (settled.Status != "resolved" || settled.Events is not { } next || settled.Grant is null)
            return Fail(settled.Status, settled.Reason ?? "Ordinary defensive settlement rejected.");
        var revisions = NativeCompanionCooperativeBinding.Dependencies(catalog, s, relationship, effective)
            .Concat(new NativeCombatExecutionRevision[] {
                new("activity", actor.ActorId, actor.Revision, actor.Revision),
                new("events", events.EncounterId, events.Revision, next.Revision)
            }).ToArray();
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            events.EncounterId, actor.ActorId, response.ProtectedTargetId, response.SourceId,
            response.ResponseEventId, settlement.EvidenceId, settlement.CommandId,
            Array.AsReadOnly(new[] { settlement.CommandId, settlement.EvidenceId }), Array.AsReadOnly(revisions));
        var candidate = new NativeCompanionCooperativeProtectionPlan("ready-for-owner-commit", envelope, settled);
        return authority.CanReceiveProtectionAtomically(catalog, s, r, candidate, bound.RelationshipCapability)
            ? candidate : Fail("owner-transaction-unavailable", "Exact paid protective response and its grant require atomic receiving.");
    }
}
