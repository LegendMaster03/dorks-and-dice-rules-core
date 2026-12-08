using RulesCore.Host;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Host.Tests;

public sealed class NativeMagicPlannerTests
{
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Character = Guid.NewGuid();
    private const string Ruleset = "first-party-001";
    private static readonly string Fingerprint = new('a', 64);

    private static NativeMagicPlanRequest Payload()
    {
        var snapshot = new NativeMagicLifecycleSnapshot(Ruleset, Fingerprint, Character.ToString("D"),
            0, 10, [], [], []);
        return new(Actor, Character, 7, Ruleset, Fingerprint,
            "clock-event", "lifecycle", Lifecycle: snapshot,
            LifecycleCommand: new("clock-event", 0, NativeMagicLifecycleEventKind.AdvanceTime,
                20, Character.ToString("D"), "verified-clock", EvidenceId: "actual-clock-event"));
    }
    private static NativeMagicPlanRequest? Verify(NativeMagicPlanRequest request, Guid? actor = null) =>
        NativeMagicPlanner.Validate(actor ?? Actor, request, Ruleset, Fingerprint);

    [Fact]
    public void ValidatesOwnerAndOperationContextWithoutSigning()
    {
        var payload = Payload();
        var request = payload;
        Assert.NotNull(Verify(request));
        Assert.Null(Verify(request, Guid.NewGuid()));
        Assert.Null(Verify(request with { CharacterRevision = -1 }));
        Assert.Null(Verify(request with { EventId = "other" }));
        Assert.Null(Verify(request with { Operation = "casting" }));
        Assert.Null(Verify(request with { Fingerprint = "wrong" }));
        Assert.Null(Verify(payload with { Lifecycle = payload.Lifecycle! with { ScopeId = "other" } }));
        Assert.Null(Verify(payload with { LifecycleCommand = payload.LifecycleCommand! with { ExpectedRevision = 1 } }));
        Assert.Null(Verify(payload with { LifecycleCommand = payload.LifecycleCommand! with
            { Kind = NativeMagicLifecycleEventKind.Trigger, ActionReceiptId = "external" } }));
    }
}
