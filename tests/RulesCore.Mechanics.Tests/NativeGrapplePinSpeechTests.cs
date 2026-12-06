using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeGrapplePinSpeechTests
{
    private sealed class Authority(bool allow = true, bool cast = true) : INativePinCastingAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleBoundaryState s, NativePinSpeechRequest r) => allow;
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleBoundaryState s, NativePinCastingRequest r) => cast;
    }
    private static NativeCatalogSnapshot Catalog()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var root = Path.Combine(dir.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "conditions.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        throw new InvalidOperationException("Native catalog not found.");
    }

    [Fact]
    public void IndependentPinSpeechElectionsAreActivationSpecificAndComposeOnce()
    {
        var c = Catalog();
        var g = new NativeGrappleState("encounter", 2, [
            new("pin-a", "a", "held", "hand", true, Pin: new("activation-a", "grapple", 54)),
            new("pin-b", "b", "held", "hand", true, Pin: new("activation-b", "grapple", 55)),
            new("hold-c", "c", "held", "hand")]);
        var roots = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 3,
            [new("held", "condition.grappled", "pin-a"), new("held", "condition.pinned", "pin-a"),
             new("held", "condition.grappled", "pin-b"), new("held", "condition.pinned", "pin-b"),
             new("held", "condition.grappled", "hold-c")]);
        var state = new NativeGrappleBoundaryState(g, roots);
        var a = new NativePinSpeechElection("pin-a", "activation-a", "a", "held", true, "election-a");
        var b = new NativePinSpeechElection("pin-b", "activation-b", "b", "held", false, "election-b");
        var r = new NativePinSpeechRequest("encounter", "held", "speech", 2, 3, [a, b]);
        NativePinSpeechPlan Resolve(NativePinSpeechRequest q, Authority? auth = null, NativeGrappleBoundaryState? s = null) =>
            NativeGrapplePinSpeech.Resolve(c, s ?? state, q, auth ?? new());
        Assert.Equal("pin-a", Assert.Single(Resolve(r).SilencingHoldIds!));
        Assert.Empty(Resolve(r with { Elections = [a with { ElectsSilence = false }, b] }).SilencingHoldIds!);
        Assert.Equal("evidence-required", Resolve(r with { Elections = [a] }).Status);
        Assert.Equal("invalid-input", Resolve(r with { Elections = [a with { ActivationEventId = "old" }, b] }).Status);
        Assert.Equal("invalid-input", Resolve(r with { Elections = [a with { PinnerId = "b" }, b] }).Status);
        Assert.Equal("unauthorized", Resolve(r, new Authority(allow: false)).Status);
        Assert.Equal("stale-revision", Resolve(r with { ExpectedConditionRevision = 2 }).Status);
        Assert.Equal("inconsistent-hold-evidence", Resolve(r, s: state with { Conditions = roots with {
            Roots = roots.Roots.Where(o => o.SourceOccurrenceId != "pin-a").ToArray() } }).Status);

        // The same exact hold remains after expiry or escape, but its
        // previous activation's silence election must no longer apply.
        var expired = state with { Grapples = g with { Revision = 3, Holds =
            [g.Holds[0] with { Pinned = false, Pin = null }, g.Holds[1], g.Holds[2]] },
            Conditions = roots with { Revision = 4, Roots = roots.Roots.Where(o =>
                o != new NativeConditionOccurrence("held", "condition.pinned", "pin-a")).ToArray() } };
        var after = r with { ExpectedGrappleRevision = 3, ExpectedConditionRevision = 4, Elections = [b] };
        Assert.Empty(Resolve(after, s: expired).SilencingHoldIds!);
        Assert.Equal("evidence-required", Resolve(after with { Elections = [a, b] }, s: expired).Status);

        var cast = new NativePinCastingRequest(r with { ActivityId = "cast" },
            "spell.fire-bolt", 0, true, false, false, null);
        NativePinCastingPlan Casting(NativePinCastingRequest q, Authority? auth = null) =>
            NativeGrapplePinCasting.Plan(c, state, q, auth ?? new());
        Assert.Equal("ineligible", Casting(cast).Status);
        Assert.Equal("ineligible", Casting(cast with { RequiresVerbal = false, RequiresSomatic = true }).Status);
        var permitted = cast with { RequiresVerbal = false };
        var check = Casting(permitted);
        Assert.Equal("check-required", check.Status);
        Assert.Equal(20, check.Check!.Dc);
        Assert.Equal(new[] { "pin-a", "pin-b" }, check.Check.PinHoldIds);
        Assert.Equal("cast", check.Check.CastEventId);
        Assert.Equal("evidence-required", Casting(permitted with { RequiresMaterialOrFocus = true }).Status);
        Assert.Equal("ineligible", Casting(permitted with { RequiresMaterialOrFocus = true,
            RequiredMaterialOrFocusAlreadyInHand = false }).Status);
        Assert.Equal("invalid-input", Casting(permitted with { RequiresMaterialOrFocus = true,
            RequiredMaterialOrFocusAlreadyInHand = true }).Status);
        Assert.Equal("check-required", Casting(permitted with { RequiresMaterialOrFocus = true,
            RequiredMaterialOrFocusAlreadyInHand = true, HeldComponentEvidenceId = "held-before-cast" }).Status);
        Assert.Equal("unauthorized", Casting(permitted, new Authority(cast: false)).Status);
    }
}
