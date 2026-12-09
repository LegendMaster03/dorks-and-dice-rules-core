using RulesCore.Content;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCompanionCommandExecutionTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "companion-command-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot catalog;

    public NativeCompanionCommandExecutionTests()
    {
        var package = Path.Combine(root, "first-party-001");
        Directory.CreateDirectory(Path.Combine(package, "native"));
        File.WriteAllText(Path.Combine(package, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(package, "native", "fixture.json"),
            """{"id":"skill.fixture","name":"Fixture","kind":"skill","defaultAbility":"strength"}""");
        catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
    }

    // Test-only receiving simulation. The real owner must independently load
    // its snapshots and persist all revisions and claims in one transaction.
    private sealed class Authority : INativeCompanionCommandExecutionAuthority
    {
        internal HashSet<string> Claims { get; } = new(StringComparer.Ordinal);
        internal bool AllowReceive = true;
        internal bool AllowIssue = true;
        internal bool AllowExecution = true;
        public bool Authorizes(NativeCombatActivityState state, NativeCombatActivityCommand command) => true;
        public bool Authorizes(NativeCombatEventState state, NativeCombatEventCommand command) => true;
        public bool AuthorizesUse(NativeCompanionRelationship relationship, NativeCompanionCreatureFacts facts,
            NativeCompanionEntitlement entitlement, NativeCompanionCommandDefinition definition,
            NativeCompanionAuthorization authorization, NativeCombatActivityState state, NativeCompanionActivityRequest request) => true;
        public bool AuthorizesIssue(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState current,
            NativeCompanionCommandIssueRequest request) => AllowIssue;
        public bool AuthorizesExecution(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState current,
            NativeCompanionCommandExecutionRequest request, NativeCompanionAuthorization authorization) =>
            AllowExecution && Claims.Contains(authorization.Id) &&
            (authorization.IssueCostReceiptId is null || Claims.Contains(authorization.IssueCostReceiptId));
        public bool CanClaimReceipts(NativeCompanionCommandExecutionState current, IReadOnlyList<string> receipts) =>
            receipts.All(r => !Claims.Contains(r));
        public bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState current,
            NativeCompanionCommandIssueRequest request, NativeCompanionCommandExecutionPlan candidate) => AllowReceive;
        public bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCompanionCommandExecutionState current,
            NativeCompanionCommandExecutionRequest request, NativeCompanionCommandExecutionPlan candidate) => AllowReceive;
    }

    private static NativeCombatActivityState Boundary(NativeCombatActivityState activity, string turn, bool start, Authority authority) =>
        Assert.IsType<NativeCombatActivityState>(NativeCombatActivityResolution.Plan(activity,
            new(turn + (start ? "-start" : "-end"), activity.Revision, activity.EncounterId, activity.ActorId, turn, "turn",
                start ? NativeCombatActivityKind.StartTurn : NativeCombatActivityKind.EndTurn), authority).State);

    private static NativeCombatActivityState Init(string actor, string policy) =>
        Assert.IsType<NativeCombatActivityState>(NativeCombatActivityResolution.Initialize("encounter", actor, policy).State);

    private static NativeCombatEventState Open(NativeCombatEventState state, NativeCombatActivityCommand activity, Authority authority)
    {
        var kind = activity.Payment == NativeCombatPayment.Reaction ? NativeCombatEventKind.Reaction : NativeCombatEventKind.Activity;
        var opening = new NativeCombatEventOpening(activity.EventId, activity.ActorId, activity.SourceId, kind,
            activity.EventId + "-opening", kind == NativeCombatEventKind.Reaction ? NativeCombatTriggerKind.Discretionary : null,
            TriggerEvidenceId: kind == NativeCombatEventKind.Reaction ? activity.EventId + "-trigger" : null,
            ResourceAuthorizationId: kind == NativeCombatEventKind.Reaction ? activity.EventId + "-reaction" : null);
        return Assert.IsType<NativeCombatEventState>(NativeCombatEventResolution.Plan(state,
            new(activity.EventId + "-open", state.Revision, state.EncounterId,
                NativeCombatEventOperation.Open, activity.EventId, opening), authority).State);
    }

    private static NativeCombatEventCommand Checkpoint(NativeCombatEventState state, NativeCombatActivityCommand activity) =>
        new(activity.EventId + "-commit", state.Revision, state.EncounterId,
            NativeCombatEventOperation.Provisional, activity.EventId, EvidenceId: activity.EventId + "-evidence");

    private static NativeCombatEventState Close(NativeCombatEventState state, Authority authority)
    {
        var id = state.Stack[^1].Opening.ActivityId;
        var after = Assert.IsType<NativeCombatEventState>(NativeCombatEventResolution.Plan(state,
            new(id + "-resolve", state.Revision, state.EncounterId, NativeCombatEventOperation.Resolve, id,
                EvidenceId: id + "-resolution", Outcome: NativeCombatEventOutcome.Completed), authority).State);
        return Assert.IsType<NativeCombatEventState>(NativeCombatEventResolution.Plan(after,
            new(id + "-close", after.Revision, after.EncounterId, NativeCombatEventOperation.Close, id,
                EvidenceId: id + "-closed"), authority).State);
    }

    private NativeCompanionCommandExecutionScope Scope(NativeCompanionCommandExecutionState s) =>
        new(catalog.RulesetId, catalog.Fingerprint, "bond", s.Relationships.Revision,
            s.OwnerActivity.Revision, s.CompanionActivity.Revision, s.ScheduleRevision, s.InitiativeMode);

    private static NativeCompanionCommandDefinition Definition(NativeCompanionCommandWindow window, bool recurring) =>
        new("command", "invocation", "attack", "attack-source", NativeCombatActivityKind.Action,
            [NativeCombatPayment.PrimaryAction], window, "issue-source", recurring ? "repeat-source" : null);

    private static NativeCombatActivityCommand Pay(NativeCombatActivityState state, string id, string source,
        NativeCombatActivityKind kind = NativeCombatActivityKind.Action, NativeCombatPayment payment = NativeCombatPayment.PrimaryAction) =>
        new(id, state.Revision, state.EncounterId, state.ActorId, state.TurnId, source, kind, payment);

    private static NativeCompanionCommandExecutionState Apply(NativeCompanionCommandExecutionState s,
        NativeCompanionCommandExecutionPlan p, Authority authority)
    {
        Assert.Equal("ready-for-owner-commit", p.Status);
        foreach (var receipt in p.Envelope!.NewReceiptIds) Assert.True(authority.Claims.Add(receipt));
        return s with { Relationships = p.Relationships!, Authorizations = p.Authorizations!,
            OwnerActivity = p.OwnerActivity!, CompanionActivity = p.CompanionActivity!, Events = p.Events! };
    }

    private NativeCompanionCommandExecutionState Setup(string policy, NativeDelayInitiativeMode mode, Authority authority)
    {
        var rel = new NativeCompanionRelationship("owner", "bond", "monster.owl", "individual",
            NativeCompanionPersistence.Bonded, NativeCompanionDeployment.Deployed, ["invocation"]);
        var entitlement = new NativeCompanionEntitlement("owner", "invocation", "feature.source",
            NativeCompanionIntegration.Specialized, new(DefinitionIds: ["monster.owl"]), true, CommandIds: ["command"]);
        return new(new("owner", 0, [rel]), [], Boundary(Init("owner-actor", policy), "owner-turn", true, authority),
            Init("companion-actor", policy), NativeCombatEventResolution.Initialize("encounter").State!,
            "schedule", 1, mode, new("monster.owl"), [entitlement], []);
    }

    private (NativeCompanionCommandExecutionState State, NativeCompanionCommandExecutionRequest Request)
        PrepareUse(NativeCompanionCommandExecutionState s, NativeCompanionCommandDefinition d, Authority authority,
            string id = "attack-1", string costId = "repeat-1")
    {
        var pay = Pay(s.CompanionActivity, id, d.ActivitySourceId);
        s = s with { Events = Open(s.Events, pay, authority) };
        var cp = Checkpoint(s.Events, pay);
        var cost = d.RecurringCostProcedureId is { } procedure
            ? Pay(s.OwnerActivity, costId, procedure, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction) : null;
        return (s, new(Scope(s), d, "auth", new(d.ActivityId, cp.EvidenceId!, pay, "target", cost?.EventId), cp, cost));
    }

    private NativeCompanionCommandExecutionState Issue(NativeCompanionCommandExecutionState s,
        NativeCompanionCommandDefinition d, Authority authority)
    {
        var payment = Pay(s.OwnerActivity, "issue", "issue-source");
        s = s with { Events = Open(s.Events, payment, authority) };
        var request = new NativeCompanionCommandIssueRequest(Scope(s), d, "auth", payment,
            Checkpoint(s.Events, payment), RestrictedTargetId: "target");
        authority.AllowReceive = false;
        var denied = NativeCompanionCommandExecution.Issue(catalog, s, request, authority);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Envelope);
        Assert.Null(denied.OwnerActivity);
        Assert.Empty(authority.Claims);
        authority.AllowReceive = true;
        var plan = NativeCompanionCommandExecution.Issue(catalog, s, request, authority);
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.False(plan.OwnerActivity!.PrimaryActionAvailable);
        Assert.Equal(s.CompanionActivity, plan.CompanionActivity);
        Assert.Equal("issue", Assert.Single(plan.Authorizations!).IssueCostReceiptId);
        Assert.Equal(s.ScheduleRevision, Assert.Single(plan.Envelope!.Revisions, r => r.Domain == "schedule").CandidateRevision);
        s = Apply(s, plan, authority);
        Assert.Equal("stale-revision", NativeCompanionCommandExecution.Issue(catalog, s, request, authority).Status);
        s = s with { Events = Close(s.Events, authority) };
        // The test independently supplies the ordinary scheduler boundaries;
        // the companion planner cannot create or refresh either turn.
        return s with { OwnerActivity = Boundary(s.OwnerActivity, "owner-turn", false, authority),
            CompanionActivity = Boundary(s.CompanionActivity, "companion-turn", true, authority), ScheduleRevision = 2 };
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Standard)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Block)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeDelayInitiativeMode.Standard)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeDelayInitiativeMode.Block)]
    public void IssueAndSingleUseStageIndependentCostsAndConsumePermission(string policy, NativeDelayInitiativeMode mode)
    {
        var authority = new Authority();
        var definition = Definition(NativeCompanionCommandWindow.SingleActivity, true);
        var s = Issue(Setup(policy, mode, authority), definition, authority);
        var prepared = PrepareUse(s, definition, authority);
        s = prepared.State;
        var request = prepared.Request;
        Assert.Equal("missing-cost-evidence", NativeCompanionCommandExecution.Use(catalog, s,
            request with { RecurringOwnerCost = null }, authority).Status);
        Assert.Equal("stale-revision", NativeCompanionCommandExecution.Use(catalog, s,
            request with { Scope = request.Scope with { ExpectedScheduleRevision = 1 } }, authority).Status);
        authority.AllowReceive = false;
        var denied = NativeCompanionCommandExecution.Use(catalog, s, request, authority);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.OwnerActivity);
        Assert.Null(denied.CompanionActivity);
        Assert.Null(denied.Authorizations);
        Assert.True(s.OwnerActivity.Budget.ReactionAvailable);
        Assert.True(s.CompanionActivity.PrimaryActionAvailable);
        Assert.False(Assert.Single(s.Authorizations).Consumed);
        authority.AllowReceive = true;
        var plan = NativeCompanionCommandExecution.Use(catalog, s, request, authority);
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.False(plan.OwnerActivity!.Budget.ReactionAvailable);
        Assert.False(plan.CompanionActivity!.PrimaryActionAvailable);
        Assert.Equal(s.CompanionActivity.Budget, plan.CompanionActivity.Budget);
        Assert.Equal(s.CompanionActivity.TurnId, plan.CompanionActivity.TurnId);
        Assert.True(Assert.Single(plan.Authorizations!).Consumed);
        Assert.Contains("repeat-1", plan.Envelope!.NewReceiptIds);
        Assert.DoesNotContain("issue", plan.Envelope.NewReceiptIds);
        Assert.DoesNotContain("auth", plan.Envelope.NewReceiptIds);
        Assert.Equal(NativeCombatEventPhase.During, plan.Events!.Stack[^1].Phase);
        s = Apply(s, plan, authority);
        Assert.Equal("stale-revision", NativeCompanionCommandExecution.Use(catalog, s, request, authority).Status);
        s = s with { Events = Close(s.Events, authority) };
        var again = PrepareUse(s, definition, authority, "attack-2", "repeat-2");
        Assert.Equal("expired-authorization", NativeCompanionCommandExecution.Use(catalog, again.State, again.Request, authority).Status);
    }

    [Fact]
    public void ContinuingPermissionRequiresFreshCostAndAvailableOrdinaryBudget()
    {
        var authority = new Authority();
        var definition = Definition(NativeCompanionCommandWindow.Continuing, true);
        var s = Issue(Setup(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Standard, authority), definition, authority);
        var first = PrepareUse(s, definition, authority);
        var plan = NativeCompanionCommandExecution.Use(catalog, first.State, first.Request, authority);
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.False(Assert.Single(plan.Authorizations!).Consumed);
        s = Apply(first.State, plan, authority);
        s = s with { Events = Close(s.Events, authority) };
        // A new scheduler cycle restores only the ordinary actor budgets.
        var ended = Boundary(s.CompanionActivity, "companion-turn", false, authority);
        var ownerTurn = Boundary(s.OwnerActivity, "owner-next", true, authority);
        s = s with { OwnerActivity = Boundary(ownerTurn, "owner-next", false, authority),
            CompanionActivity = Boundary(ended, "companion-next", true, authority), ScheduleRevision = 3 };
        var replay = PrepareUse(s, definition, authority, "attack-2", "repeat-1");
        Assert.Equal("duplicate-event", NativeCompanionCommandExecution.Use(catalog, replay.State, replay.Request, authority).Status);
        var legitimate = PrepareUse(s, definition, authority, "attack-3", "repeat-3");
        Assert.Equal("ready-for-owner-commit", NativeCompanionCommandExecution.Use(catalog, legitimate.State, legitimate.Request, authority).Status);
        authority.Claims.Remove("issue");
        Assert.Equal("unauthorized", NativeCompanionCommandExecution.Use(catalog, legitimate.State, legitimate.Request, authority).Status);
    }

    public void Dispose() { if (Directory.Exists(root)) Directory.Delete(root, true); }
}
