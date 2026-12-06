using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeHandlingResolutionTests
{
    private sealed class Authority(bool allow = true) : INativeHandlingAuthority
    {
        public bool Authorizes(NativeCombatActivityState a, NativeHandlingRequest r) => allow;
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => allow;
    }
    private static NativeCombatActivityState Activity()
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", NativeActionBudgetExperiment.Independent).State!;
        return NativeCombatActivityResolution.Plan(a, new("start", a.Revision, a.EncounterId, a.ActorId,
            "turn", "initiative", NativeCombatActivityKind.StartTurn), new Authority()).State!;
    }
    private static NativeHandlingRequest Request(NativeCombatActivityState a, NativeHandlingOperation op, string id = "event") =>
        new(a.EncounterId, id, a.ActorId, "handling", a.Revision, "item", 7, op, true);
    private static NativeHandlingPlan Plan(NativeCombatActivityState a, NativeHandlingRequest r) =>
        NativeHandlingResolution.Plan(a, r, new Authority());

    [Fact]
    public void DrawingAndStowingAreSeparateInteractionsAndDroppingIsFree()
    {
        var a = Activity();
        var draw = Plan(a, Request(a, NativeHandlingOperation.Draw));
        Assert.Equal("resolved", draw.Status);
        Assert.Equal(NativeCombatPayment.ObjectInteraction, draw.Payment);
        Assert.False(draw.ActivityState!.ObjectInteractionAvailable);
        Assert.True(draw.ActivityState.PrimaryActionAvailable);
        a = draw.ActivityState;
        var stow = Plan(a, Request(a, NativeHandlingOperation.Stow, "stow"));
        Assert.Equal(NativeCombatPayment.PrimaryAction, stow.Payment);
        Assert.False(stow.ActivityState!.PrimaryActionAvailable);
        a = stow.ActivityState;
        Assert.Equal("unavailable", Plan(a, Request(a, NativeHandlingOperation.Draw, "another")).Status);
        var drop = Plan(a, Request(a, NativeHandlingOperation.Drop, "drop"));
        Assert.Equal("resolved", drop.Status);
        Assert.Equal(NativeCombatPayment.None, drop.Payment);
        Assert.Equal("item", drop.Handoff!.ItemOccurrenceId);
        Assert.Equal(7L, drop.Handoff.ExpectedItemRevision);
    }

    [Theory]
    [InlineData(NativeHandlingOperation.DonShield, true)]
    [InlineData(NativeHandlingOperation.DoffShield, true)]
    [InlineData(NativeHandlingOperation.Retrieve, false)]
    public void SubstantialHandlingUsesAnActionEvenWhenInteractionAvailable(NativeHandlingOperation op, bool accessible)
    {
        var a = Activity();
        var r = Plan(a, Request(a, op) with { Accessible = accessible });
        Assert.Equal("resolved", r.Status);
        Assert.Equal(NativeCombatPayment.PrimaryAction, r.Payment);
        Assert.True(r.ActivityState!.ObjectInteractionAvailable);
    }

    [Theory]
    [InlineData(NativeHandlingOperation.ChangeGrip)]
    [InlineData(NativeHandlingOperation.Reload)]
    [InlineData(NativeHandlingOperation.DrawAmmunition)]
    [InlineData(NativeHandlingOperation.ActivateItem)]
    public void SpecificHandlingNeverInfersAUniversalCost(NativeHandlingOperation op)
    {
        var a = Activity();
        var r = Request(a, op);
        Assert.Equal("procedure-required", Plan(a, r).Status);
        var resolved = Plan(a, r with { SpecificProcedureId = "verified-rule", VerifiedOverridePayment = NativeCombatPayment.BonusAction });
        Assert.Equal("resolved", resolved.Status);
        Assert.False(resolved.ActivityState!.Budget.BonusActionAvailable);
        Assert.True(resolved.ActivityState.PrimaryActionAvailable);
        var incorporated = Plan(a, r with { SpecificProcedureId = "verified-rule", IncorporatedActivityEventId = "paid-attack" });
        Assert.Equal("resolved", incorporated.Status);
        Assert.Equal(a, incorporated.ActivityState);
        Assert.Equal("paid-attack", incorporated.Handoff!.IncorporatedActivityEventId);
    }

    [Fact]
    public void TransferAndOverridesRequireExactIdentityAndAuthorization()
    {
        var a = Activity();
        var r = Request(a, NativeHandlingOperation.Transfer);
        Assert.Equal("invalid-input", Plan(a, r).Status);
        var transfer = Plan(a, r with { RecipientId = "receiver" });
        Assert.Equal("receiver", transfer.Handoff!.RecipientId);
        Assert.Equal("unauthorized", NativeHandlingResolution.Plan(a, r with { RecipientId = "receiver" }, new Authority(false)).Status);
        Assert.Equal("stale-revision", Plan(a, r with { RecipientId = "receiver", ExpectedActivityRevision = 0 }).Status);
        Assert.Equal("invalid-input", Plan(a, r with { RecipientId = "receiver", VerifiedOverridePayment = NativeCombatPayment.None }).Status);
    }

    [Fact]
    public void FullTurnRestrictionsApplyAndFreeDoesNotImplyOffTurnPermission()
    {
        var a = Activity();
        a = NativeCombatActivityResolution.Plan(a, new("full", a.Revision, a.EncounterId, a.ActorId,
            a.TurnId, "full-source", NativeCombatActivityKind.FullTurnAction, NativeCombatPayment.PrimaryAction,
            FullTurnAllowed: NativeCombatTurnActivity.None), new Authority()).State!;
        Assert.Equal("incompatible-activity", Plan(a, Request(a, NativeHandlingOperation.Drop)).Status);
        var off = NativeCombatActivityResolution.Plan(a, new("end", a.Revision, a.EncounterId, a.ActorId,
            a.TurnId, "initiative", NativeCombatActivityKind.EndTurn), new Authority()).State!;
        Assert.Equal("unauthorized", NativeHandlingResolution.Plan(off, Request(off, NativeHandlingOperation.Drop), new Authority(false)).Status);
    }
}
