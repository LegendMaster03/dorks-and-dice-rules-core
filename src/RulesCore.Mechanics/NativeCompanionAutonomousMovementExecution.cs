using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeCompanionAutonomousMovementState(NativeCompanionCooperativeSkillState Current,
    NativeMountedState Mounted, NativeGrappleState Grapples, NativeConditionOccurrenceSnapshot Conditions,
    IReadOnlyList<NativeCombatActivityState> Activities, long PositionRevision);

public sealed record NativeCompanionAutonomousMovementRequest(NativeCompanionCommandExecutionScope Scope,
    long ExpectedCharacterRevision, long ExpectedCreatureStateRevision, string MovementModeId,
    NativeMovementSpatialRequest Movement);

public interface INativeCompanionAutonomousMovementAuthority : INativeMovementSpatialAuthority, INativeMovementSpeedAuthority
{
    // The existing scheduler/position/effect owner establishes that the
    // activity is actual ordinary autonomous movement, not a tactical attack
    // or other restricted activity disguised as movement. Verify canonical
    // owner/creature/actor mapping, complete current projection inputs,
    // actual movement cause, all source modifiers and historical receipts.
    bool AuthorizesAutonomousMovement(NativeCatalogSnapshot catalog, NativeCompanionAutonomousMovementState state,
        NativeCompanionAutonomousMovementRequest request);
    bool CanReceiveAutonomousMovementAtomically(NativeCatalogSnapshot catalog, NativeCompanionAutonomousMovementState state,
        NativeCompanionAutonomousMovementRequest request, NativeMovementSpatialPlan candidate);
}

/// <summary>Ordinary independent movement needs no owner command or cost.
/// Reuse actual creature base Speed and the existing structured Speed,
/// terrain, position, effect and movement-receiving systems. Never generate
/// another turn, action, movement allowance, attack, or movement formula.</summary>
internal static class NativeCompanionAutonomousMovementExecution
{
    internal static NativeMovementSpatialPlan Plan(NativeCatalogSnapshot catalog, NativeCompanionAutonomousMovementState state,
        NativeCompanionAutonomousMovementRequest r, INativeCompanionAutonomousMovementAuthority authority)
    {
        NativeMovementSpatialPlan Fail(string status, string reason) => new(status, Reason: reason);
        var s = state.Current;
        var command = s.Command;
        if (r.Scope.RulesetId != catalog.RulesetId || r.Scope.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (s.CharacterRevision != r.ExpectedCharacterRevision || s.CreatureStateRevision != r.ExpectedCreatureStateRevision)
            return Fail("stale-revision", "Character or individual state changed.");
        var bound = NativeCompanionCooperativeBinding.ProjectTarget(catalog, s, r.Scope.RelationshipId);
        if (bound.Status != "partial" || bound.Creature is not { } effective || bound.Entitlements is not { } entitlements)
            return Fail(bound.Status, "Exact complete native recipient roster required.");
        var canonical = command with { Facts = NativeCompanionRecipientBinding.Facts(effective), Entitlements = entitlements };
        var invalid = NativeCompanionCommandExecution.ValidateRelationshipScope(catalog, canonical, r.Scope,
            false, out var relationship);
        if (invalid is not null) return Fail(invalid, "Actual deployed relationship and scheduler required.");
        var movement = r.Movement;
        var timed = movement.TimedMovement;
        if (timed.Movement.Kind != NativeCombatActivityKind.Move || timed.Movement.Payment != NativeCombatPayment.None ||
            timed.Departure.Cause != NativeCombatMovementCause.OwnMovementOrAction ||
            timed.StructuredSpeed is not { } speed || speed.MovementModeId != r.MovementModeId ||
            r.MovementModeId is not ("movement.walk" or "movement.fly" or "movement.swim" or "movement.climb" or "movement.burrow") ||
            effective.Values.GetValueOrDefault(r.MovementModeId + ".base") is not { Status: "resolved", Value: int basis } ||
            speed.BaseSpeed != basis || timed.ApplicableSpeed != basis ||
            effective.SizeId != movement.MoverSizeId ||
            !s.Creature.ConditionIds.ToHashSet(StringComparer.Ordinal).SetEquals(speed.EffectiveConditionIds) ||
            state.Activities.Count(a => a == command.OwnerActivity) != 1)
            return Fail("invalid-movement-evidence", "Exact projected native base Speed, size, current conditions and ordinary own movement required.");
        if (!NativeCompanionPermissions.AllowsDeployedAutonomy(relationship!, canonical.Facts, entitlements,
                timed.Movement.SourceId, NativeCompanionAutonomyKind.OrdinaryMovement) ||
            !authority.AuthorizesAutonomousMovement(catalog, state, r))
            return Fail("unauthorized", "Actual ordinary independent movement not authorized.");
        var plan = NativeMovementSpatialExecution.Plan(catalog, command.CompanionActivity, command.Events,
            state.Mounted, state.Grapples, state.Conditions, state.Activities, state.PositionRevision,
            s.EffectRevision, movement, authority);
        if (plan.Status != "ready-for-owner-commit" || plan.Envelope is not { } envelope)
            return Fail(plan.Status, plan.Reason ?? "Ordinary movement receiver rejected the activity.");
        var candidate = plan with { Envelope = envelope with {
            Revisions = Array.AsReadOnly(envelope.Revisions.Concat(
                NativeCompanionCooperativeBinding.Dependencies(catalog, s, relationship!, effective, false)).ToArray())
        }};
        return authority.CanReceiveAutonomousMovementAtomically(catalog, state, r, candidate)
            ? candidate : Fail("owner-transaction-unavailable", "Movement and exact relationship/individual dependencies require atomic receiving.");
    }
}
