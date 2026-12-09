using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCompanionPermissionsTests
{
    private sealed class Authority(bool allowed = true) : INativeCompanionCommandAuthority
    {
        public bool Authorizes(NativeCombatActivityState state, NativeCombatActivityCommand command) => allowed;
        public bool AuthorizesUse(NativeCompanionRelationship relationship, NativeCompanionCreatureFacts facts,
            NativeCompanionEntitlement entitlement, NativeCompanionCommandDefinition definition,
            NativeCompanionAuthorization authorization, NativeCombatActivityState state,
            NativeCompanionActivityRequest request) => allowed;
    }

    private static readonly NativeCompanionRelationship Relationship = new("owner", "bond", "monster.owl",
        "individual.owl", NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Deployed, ["invocation"]);
    private static readonly NativeCompanionCreatureFacts Facts = new("monster.owl", "beast");
    private static readonly NativeCompanionEntitlement Entitlement = new("owner", "invocation", "feature.test",
        NativeCompanionIntegration.Specialized, new(Types: ["beast"]), true,
        AutonomousActivityIds: ["authorized-assistance"], CommandIds: ["command"],
        CooperativeCapabilityIds: ["shared-sense"]);
    private static NativeCompanionCommandDefinition Definition(NativeCompanionCommandWindow window) =>
        new("command", "invocation", "activity.attack", "source.attack", NativeCombatActivityKind.Action,
            [NativeCombatPayment.PrimaryAction], window, IssueCostProcedureId: "owner-issue");
    private static NativeCompanionAuthorization Authorization(NativeCompanionCommandWindow window) =>
        new("auth", "owner", "bond", "individual.owl", "encounter", "actor.owl", "invocation", "command",
            "activity.attack", window, IssueCostReceiptId: "issue-cost", RestrictedTargetId: "target");
    private static NativeCombatActivityState Start(string policy)
    {
        var initial = Assert.IsType<NativeCombatActivityState>(
            NativeCombatActivityResolution.Initialize("encounter", "actor.owl", policy).State);
        return Assert.IsType<NativeCombatActivityState>(NativeCombatActivityResolution.Plan(initial,
            new("start", initial.Revision, initial.EncounterId, initial.ActorId, "turn-1", "turn",
                NativeCombatActivityKind.StartTurn), new Authority()).State);
    }
    private static NativeCompanionActivityRequest Request(NativeCombatActivityState state, string eventId = "attack") =>
        new("activity.attack", "checkpoint", new(eventId, state.Revision, state.EncounterId, state.ActorId,
            state.TurnId, "source.attack", NativeCombatActivityKind.Action, NativeCombatPayment.PrimaryAction), "target");

    [Fact]
    public void RoutinePermissionIsNotUniversalOffensiveOrCooperativePermission()
    {
        Assert.True(NativeCompanionPermissions.AllowsDeployedAutonomy(Relationship, Facts, [Entitlement],
            "move", NativeCompanionAutonomyKind.OrdinaryMovement));
        Assert.False(NativeCompanionPermissions.AllowsDeployedAutonomy(Relationship, Facts, [Entitlement],
            "attack", NativeCompanionAutonomyKind.Offensive));
        Assert.True(NativeCompanionPermissions.AllowsDeployedAutonomy(Relationship, Facts, [Entitlement],
            "authorized-assistance", NativeCompanionAutonomyKind.TacticalAssistance));
        Assert.True(NativeCompanionPermissions.AllowsCooperation(Relationship, Facts, [Entitlement],
            "shared-sense", NativeCompanionCooperationKind.SharedPerception));
        Assert.False(NativeCompanionPermissions.AllowsCooperation(Relationship, Facts, [Entitlement],
            "spell-link", NativeCompanionCooperationKind.Magic));
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void SingleActivityConsumesPermissionAndOrdinaryActionWithoutExtraResources(string policy)
    {
        var state = Start(policy);
        var definition = Definition(NativeCompanionCommandWindow.SingleActivity);
        var authorization = Authorization(definition.Window);
        var result = NativeCompanionPermissions.PlanUse(Relationship, Facts, Entitlement, definition,
            authorization, state, Request(state), new Authority());
        Assert.Equal("resolved", result.Status);
        var next = Assert.IsType<NativeCombatActivityState>(result.Activity?.State);
        Assert.False(next.PrimaryActionAvailable);
        Assert.Equal(state.Budget, next.Budget);
        Assert.Equal(state.TurnId, next.TurnId);
        Assert.True(result.Authorization!.Consumed);
        Assert.Equal("expired-authorization", NativeCompanionPermissions.PlanUse(Relationship, Facts,
            Entitlement, definition, result.Authorization, next, Request(next, "again"), new Authority()).Status);
    }

    [Fact]
    public void ContinuingPermissionDoesNotWaiveRecurringCostOrRestoreAction()
    {
        var state = Start(NativeActionBudgetExperiment.Independent);
        var definition = Definition(NativeCompanionCommandWindow.Continuing) with { RecurringCostProcedureId = "owner-repeat" };
        var authorization = Authorization(definition.Window);
        var request = Request(state);
        Assert.Equal("missing-cost-evidence", NativeCompanionPermissions.PlanUse(Relationship, Facts,
            Entitlement, definition, authorization, state, request, new Authority()).Status);
        Assert.Equal("missing-cost-evidence", NativeCompanionPermissions.PlanUse(Relationship, Facts,
            Entitlement, definition, authorization, state, request with { RecurringCostReceiptId = "issue-cost" }, new Authority()).Status);
        var result = NativeCompanionPermissions.PlanUse(Relationship, Facts, Entitlement, definition,
            authorization, state, request with { RecurringCostReceiptId = "repeat-1" }, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.False(result.Authorization!.Consumed);
        var next = Assert.IsType<NativeCombatActivityState>(result.Activity?.State);
        var second = NativeCompanionPermissions.PlanUse(Relationship, Facts, Entitlement, definition,
            authorization, next, Request(next, "again") with { RecurringCostReceiptId = "repeat-2" }, new Authority());
        Assert.NotEqual("resolved", second.Status);
        Assert.Null(second.Activity);
    }

    [Fact]
    public void ScopeTimingAndOwnerAuthorityFailClosed()
    {
        var state = Start(NativeActionBudgetExperiment.Independent);
        var definition = Definition(NativeCompanionCommandWindow.TurnLimited);
        var authorization = Authorization(definition.Window) with { RequiredTurnId = "turn-1" };
        var request = Request(state);
        Assert.Equal("expired-authorization", NativeCompanionPermissions.PlanUse(Relationship, Facts, Entitlement,
            definition, authorization with { RequiredTurnId = "turn-old" }, state, request, new Authority()).Status);
        Assert.Equal("unauthorized", NativeCompanionPermissions.PlanUse(Relationship, Facts, Entitlement,
            definition, authorization, state, request with { TargetId = "other" }, new Authority()).Status);
        Assert.Equal("unauthorized", NativeCompanionPermissions.PlanUse(Relationship, Facts, Entitlement,
            definition, authorization, state, request, new Authority(false)).Status);
        Assert.Equal("unauthorized", NativeCompanionPermissions.PlanUse(Relationship, Facts, Entitlement,
            definition, authorization with { CreatureOccurrenceId = "another-creature" }, state, request, new Authority()).Status);
    }
}
