using System.Text.Json;
using RulesCore.Mechanics;
using Xunit;
using static RulesCore.Mechanics.NativeMagicLifecycleEventKind;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMagicalPersistenceTests
{
    // Isolated fixture only; production authority must verify every source,
    // event, role, action, effective level and selected policy independently.
    private sealed class FixtureAuthority(bool allow = true) : INativeMagicalLifecycleAuthority
    {
        public bool Authorizes(NativeMagicLifecycleSnapshot snapshot, NativeMagicLifecycleEvent command) => allow;
    }

    private static NativeMagicLifecycleSnapshot Empty() =>
        new("fixture-rules", "fixture-fingerprint", "scope", 0, 0, [], [new("area", 10)], []);

    private static NativeMagicEffectOccurrence Effect(string id = "effect", string creation = "create",
        long? expires = 10, IReadOnlyList<NativeMagicMaintenance>? maintenance = null,
        NativeMagicCapacity? reservation = null) =>
        new(id, "spell.fixture", "source.fixture", "grant", creation, "caster", ["recipient"],
            2, 4, NativeMagicEffectPhase.Active, 0, expires, maintenance ?? [], reservation, "source-key", []);

    private static NativeMagicLifecycleEvent Event(NativeMagicLifecycleSnapshot s,
        string id, NativeMagicLifecycleEventKind kind, string? target = "effect") =>
        new(id, s.Revision, kind, s.Tick, "caster", "fixture-policy", TargetId: target, EvidenceId: "evidence:" + id);

    private static NativeMagicLifecycleResult Plan(NativeMagicLifecycleSnapshot s, NativeMagicLifecycleEvent e) =>
        NativeMagicalPersistence.Plan(s, e, new FixtureAuthority());

    private static NativeMagicLifecycleSnapshot Apply(NativeMagicLifecycleSnapshot s, NativeMagicLifecycleEvent e)
    {
        var result = Plan(s, e);
        Assert.True(result.Status == "resolved", result.Status + ": " + result.Reason);
        return Assert.IsType<NativeMagicLifecycleSnapshot>(result.Snapshot);
    }

    private static NativeMagicLifecycleEvent Create(NativeMagicLifecycleSnapshot s, NativeMagicEffectOccurrence effect,
        NativeMagicCoexistence mode = NativeMagicCoexistence.Independent, IReadOnlyList<string>? replace = null) =>
        Event(s, effect.CreationEventId, Establish, null) with
        { Establishment = effect, Coexistence = mode, ReplaceOccurrenceIds = replace };

    private static NativeMagicLifecycleSnapshot Established(NativeMagicEffectOccurrence? effect = null)
    {
        var s = Empty();
        return Apply(s, Create(s, effect ?? Effect()));
    }

    private static NativeMagicEffectOccurrence Find(NativeMagicLifecycleSnapshot s, string id = "effect") =>
        Assert.Single(s.Occurrences.Where(x => x.Id == id));

    [Fact]
    public void EstablishmentAndExpirySurviveSerializationAndDuplicateReplay()
    {
        var start = Empty();
        var create = Create(start, Effect());
        var s = Apply(start, create);
        var restored = JsonSerializer.Deserialize<NativeMagicLifecycleSnapshot>(
            JsonSerializer.Serialize(s))!;
        Assert.Equal("duplicate", Plan(restored, create).Status);
        Assert.Equal("invalid-input", Plan(restored, create with { ActorId = "different" }).Status);
        Assert.Equal("stale-revision", Plan(restored, Event(start, "stale", VoluntaryEnd)).Status);
        Assert.Equal(2, Find(restored).PaidTier);
        Assert.Equal(4, Find(restored).EffectiveMagicalLevel);
        var expiry = Event(restored, "clock", AdvanceTime, null) with { Tick = 10 };
        var ended = Apply(restored, expiry);
        Assert.Equal(NativeMagicEffectPhase.Terminated, Find(ended).Phase);
        Assert.Equal("duration-expired", Find(ended).EndReason);
        Assert.Equal("duplicate", Plan(ended, expiry).Status);
        Assert.Equal("ineligible", Plan(ended, Event(ended, "end", VoluntaryEnd)).Status);
    }

    [Fact]
    public void ExactReplacementAndVoluntaryEndDoNotResurrectOldOccurrence()
    {
        var s = Established();
        var next = Effect("new", "create-new");
        Assert.Equal("ineligible", Plan(s, Create(s, next, NativeMagicCoexistence.RejectExactSource)).Status);
        Assert.Equal("invalid-input", Plan(s, Create(s, next, NativeMagicCoexistence.ReplaceExactSource)).Status);
        s = Apply(s, Create(s, next, NativeMagicCoexistence.ReplaceExactSource, ["effect"]));
        Assert.Equal("replaced", Find(s).EndReason);
        Assert.Equal(NativeMagicEffectPhase.Active, Find(s, "new").Phase);
        s = Apply(s, Event(s, "release", VoluntaryEnd, "new"));
        Assert.Equal("voluntary", Find(s, "new").EndReason);
        Assert.Equal(NativeMagicEffectPhase.Terminated, Find(s).Phase);
    }

    [Fact]
    public void LayeredSuppressionPreservesClockCapacityAndRestDoesNotReset()
    {
        NativeMagicMaintenance commitment = new("capacity", NativeMagicMaintenanceKind.ReservedCapacity, "caster", "fixture-capacity");
        var s = Established(Effect(maintenance: [commitment], reservation: new("area", 8)));
        s = Apply(s, Event(s, "s1", Suppress) with { SuppressionId = "field", SuppressionExpiresAt = 5 });
        s = Apply(s, Event(s, "s2", Suppress) with { SuppressionId = "other" });
        var extra = Effect("extra", "extra-create", maintenance: [commitment], reservation: new("area", 3));
        Assert.Equal("ineligible", Plan(s, Create(s, extra)).Status);
        s = Apply(s, Event(s, "rest", Rest, null) with { Tick = 4, Disposition = NativeMagicDisposition.Preserve });
        Assert.Equal(NativeMagicEffectPhase.Suppressed, Find(s).Phase);
        Assert.Equal(8, Find(s).Reservation!.Amount);
        Assert.Equal(10, Find(s).ExpiresAt);
        s = Apply(s, Event(s, "resume-other", Resume) with { SuppressionId = "other" });
        Assert.Equal(NativeMagicEffectPhase.Suppressed, Find(s).Phase);
        s = Apply(s, Event(s, "advance", AdvanceTurn, null) with { Tick = 5 });
        Assert.Equal(NativeMagicEffectPhase.Active, Find(s).Phase);
        s = Apply(s, Event(s, "expire", AdvanceTime, null) with { Tick = 10 });
        Assert.Equal(NativeMagicEffectPhase.Terminated, Find(s).Phase);
        var newOccurrence = extra with { CreatedAt = 10, ExpiresAt = 20 };
        s = Apply(s, Create(s, newOccurrence));
        Assert.Equal(NativeMagicEffectPhase.Active, Find(s, "extra").Phase);
    }

    [Fact]
    public void ActionSustainRequiresActualUniqueReceiptAndDeadline()
    {
        var action = new NativeMagicMaintenance("sustain", NativeMagicMaintenanceKind.ActionSustain,
            "caster", "fixture-sustain", 3, "action", NativeMagicDisposition.Terminate);
        var concentration = new NativeMagicMaintenance("concentration", NativeMagicMaintenanceKind.Concentration,
            "caster", "fixture-concentration");
        var s = Established(Effect(maintenance: [action, concentration]));
        var sustain = Event(s, "sustain-1", Sustain) with
        { MaintenanceId = "sustain", ActionType = "action", NextDeadline = 6 };
        Assert.Equal("ineligible", Plan(s, sustain).Status);
        sustain = sustain with { ActionReceiptId = "action-1" };
        Assert.Equal("ineligible", Plan(s, sustain with { ActorId = "other" }).Status);
        s = Apply(s, sustain);
        Assert.Equal("duplicate", Plan(s, sustain).Status);
        Assert.Equal("ineligible", Plan(s, sustain with { EventId = "sustain-2", ExpectedRevision = s.Revision, NextDeadline = 8 }).Status);
        s = Apply(s, Event(s, "turn", AdvanceTurn, null) with { Tick = 6 });
        Assert.Equal("maintenance-failed", Find(s).EndReason);
    }

    [Fact]
    public void DamageAndInterferenceRequireVerifiedApplicablePolicy()
    {
        var concentration = new NativeMagicMaintenance("concentration", NativeMagicMaintenanceKind.Concentration,
            "caster", "fixture-concentration");
        var s = Established(Effect(maintenance: [concentration]));
        var damage = Event(s, "damage", Damage);
        Assert.Equal("unsupported-policy", Plan(s, damage).Status);
        s = Apply(s, damage with { Disposition = NativeMagicDisposition.Preserve });
        Assert.Equal(NativeMagicEffectPhase.Active, Find(s).Phase);
        var dispel = Event(s, "dispel", Dispel) with
        { Disposition = NativeMagicDisposition.Terminate, OpposingEffectiveLevel = 4 };
        Assert.Equal("unauthorized", NativeMagicalPersistence.Plan(s, dispel, new FixtureAuthority(false)).Status);
        Assert.Equal("unsupported-policy", Plan(s, dispel with { Disposition = NativeMagicDisposition.Unsupported }).Status);
        s = Apply(s, dispel);
        Assert.Equal(NativeMagicEffectPhase.Terminated, Find(s).Phase);
        Assert.Equal("Dispel", Find(s).EndReason);
    }

    [Fact]
    public void ConcentrationDoesNotRequireRecurringActionAndConditionOutcomeIsExplicit()
    {
        var s = Established(Effect(maintenance: [new("concentration", NativeMagicMaintenanceKind.Concentration,
            "caster", "fixture-concentration")]));
        s = Apply(s, Event(s, "turn", AdvanceTurn, null) with { Tick = 5 });
        Assert.Equal(NativeMagicEffectPhase.Active, Find(s).Phase);
        Assert.Empty(s.Receipts.Where(x => x.ConsumedActionId is not null));
        s = Apply(s, Event(s, "dazed", Condition) with { Disposition = NativeMagicDisposition.Preserve });
        s = Apply(s, Event(s, "nauseated", Condition) with { Disposition = NativeMagicDisposition.Terminate });
        Assert.Equal(NativeMagicEffectPhase.Terminated, Find(s).Phase);
    }

    [Fact]
    public void DeferredConsumableIsOneUseAndRetainsOriginalParameters()
    {
        var pending = Effect() with { Phase = NativeMagicEffectPhase.Pending,
            CarrierId = "consumable-occurrence", Trigger = new("consume", "consumer", "payload", "action") };
        var s = Established(pending);
        var trigger = Event(s, "consume-1", Trigger) with { ObservableKind = "consume" };
        Assert.Equal("ineligible", Plan(s, trigger).Status);
        trigger = trigger with { ActorId = "consumer" };
        Assert.Equal("ineligible", Plan(s, trigger).Status);
        trigger = trigger with { ActionType = "action", ActionReceiptId = "consumption-action" };
        Assert.Equal("ineligible", Plan(s, trigger with { ObservableKind = "poll" }).Status);
        var result = Plan(s, trigger);
        Assert.Equal("resolved", result.Status);
        var activation = Assert.IsType<NativeMagicActivation>(result.Activation);
        Assert.Equal("caster", activation.OriginalCasterId);
        Assert.Equal("consumer", activation.ActivatorId);
        Assert.Equal(2, activation.PaidTier);
        Assert.Equal(4, activation.EffectiveMagicalLevel);
        s = Assert.IsType<NativeMagicLifecycleSnapshot>(result.Snapshot);
        Assert.Equal("trigger-consumed", Find(s).EndReason);
        var replay = Plan(s, trigger);
        Assert.Equal("duplicate", replay.Status);
        Assert.Null(replay.Activation);
        Assert.Equal("ineligible", Plan(s, trigger with { EventId = "consume-2", ExpectedRevision = s.Revision }).Status);
    }

    [Fact]
    public void ExpiredPendingPayloadCannotActivate()
    {
        var s = Established(Effect(expires: 3) with { Phase = NativeMagicEffectPhase.Pending,
            CarrierId = "item", Trigger = new("consume", "consumer", "payload") });
        s = Apply(s, Event(s, "clock", AdvanceTime, null) with { Tick = 3 });
        Assert.Equal("ineligible", Plan(s, Event(s, "consume", Trigger) with
        { ActorId = "consumer", ObservableKind = "consume" }).Status);
    }

    [Theory]
    [InlineData(NativeMagicMaintenanceKind.Activity, NativeMagicLifecycleEventKind.ActivityLost)]
    [InlineData(NativeMagicMaintenanceKind.Anchor, NativeMagicLifecycleEventKind.AnchorLost)]
    public void ActivityAndAnchorLossUseExplicitPolicy(NativeMagicMaintenanceKind kind, NativeMagicLifecycleEventKind eventKind)
    {
        var s = Established(Effect(maintenance: [new("maintain", kind, "caster", "fixture-maintain")]));
        Assert.Equal("ineligible", Plan(s, Event(s, "lost", eventKind) with
        { Disposition = NativeMagicDisposition.Terminate }).Status);
        s = Apply(s, Event(s, "lost", eventKind) with
        { MaintenanceId = "maintain", Disposition = NativeMagicDisposition.Terminate });
        Assert.Equal(NativeMagicEffectPhase.Terminated, Find(s).Phase);
    }
}
