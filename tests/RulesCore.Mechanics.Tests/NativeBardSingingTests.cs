using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeBardSingingTests
{
    private sealed class Authority(bool allowed = true) : INativeBardSingingAuthority
    {
        public bool AuthorizesStart(NativeBardSingingSource source, NativeSingingState state, NativeSongStart command) => allowed;
        public bool AuthorizesMaintenance(NativeBardSingingSource source, NativeSingingState state, NativeSongMaintenance command) => allowed;
        public bool AuthorizesEnd(NativeBardSingingSource source, NativeSingingState state, NativeSongEnd command) => allowed;
        public bool AuthorizesCourage(NativeBardSingingSource source, NativeSingingState state, NativeSongListener listener, long time) => allowed;
        public bool AuthorizesCountersong(NativeBardSingingSource source, NativeSingingState state, NativeCountersongSave save, long turn) => allowed;
        public bool AuthorizesCompetence(NativeBardSingingSource source, NativeSingingState state, NativeCompetenceCheck check) => allowed;
        public bool AuthorizesSuggestion(NativeBardSingingSource source, NativeSingingState state, NativeSuggestionCommand command) => allowed;
        public bool AuthorizesFreedomCompletion(NativeBardSingingSource source, NativeSingingState state, NativeFreedomCompletion command) => allowed;
        public bool AuthorizesLayer(NativeBardSingingSource source, NativeSingingState state, NativeSongStart command) => allowed;
        public bool AuthorizesLayerMaintenance(NativeBardSingingSource source, NativeSingingState state, NativeSongMaintenance command) => allowed;
    }
    private static NativeBardSingingSource Source(int level = 4, int current = 3) =>
        new("bard", level, new("resolved", new(1, "first-party-001", "fixture", "partial",
            new Dictionary<string, NativeNumeric> { ["skill.perform-sing.proficient"] = new("resolved", 1),
                ["skill.perform-sing.total"] = new("resolved", 6) },
            [], [new(NativeBardSinging.ResourceId, level, current, "long-rest")], [], []),
            NativeBardSinging.ExpressionId, [], []));
    private static NativeSingingState State() => new("bard", 2, null);
    private static NativeSongListener Listener(string id = "ally") => new(id, 30, true, true, true);
    private static NativeSongStart Start(NativeBardSong song) =>
        new("start", 2, song, 100, 1, true, true, []);

    private static NativeBardSingingSource WithTechnique(string id, int level = 4)
    {
        var source = Source(level);
        return source with { Binding = source.Binding with { TechniqueIds = [id] } };
    }

    [Fact]
    public void CompetenceSupportsOnlyOneExactOtherListenerAndTask()
    {
        var source = WithTechnique(NativeBardSingingTechniques.InspireCompetenceId);
        var cmd = Start(NativeBardSong.InspireCompetence) with
        { Focus = new("ally", "repair"), FocusEligible = true, Listeners = [Listener()] };
        var started = NativeBardSinging.Start(source, State(), cmd, new Authority());
        Assert.Equal("resolved", started.Status);
        Assert.Equal(2, started.InitiationsCurrent);
        Assert.Equal(220L, started.State!.Active!.ExpiresAtSeconds);
        var check = new NativeCompetenceCheck("ally", "repair", "check", 110, 1, true, true, 30, true);
        Assert.Equal(2, NativeBardSingingTechniques.Competence(source, started.State, check, new Authority())!.Bonus);
        Assert.Null(NativeBardSingingTechniques.Competence(source, started.State, check with { TaskId = "other" }, new Authority()));
        Assert.Null(NativeBardSingingTechniques.Competence(source, started.State, check with { GameTimeSeconds = 220 }, new Authority()));
        Assert.Equal("song-ineligible", NativeBardSinging.Start(Source(), State(), cmd, new Authority()).Status);
        Assert.Equal("song-ineligible", NativeBardSinging.Start(source, State(), cmd with
        { Focus = new("bard", "repair"), Listeners = [Listener("bard")] }, new Authority()).Status);
        var maintenance = new NativeSongMaintenance("maintain", 3, 106, 2, true, true, true, [Listener()],
            FocusStillEligible: true);
        Assert.NotNull(NativeBardSinging.Maintain(source, started.State, maintenance, new Authority()).State!.Active);
        Assert.Null(NativeBardSinging.Maintain(source, started.State, maintenance with
            { ActionAvailable = false }, new Authority()).State!.Active);
    }

    [Fact]
    public void SuggestionExtendsActualFascinationWithoutSpendingAgain()
    {
        var source = WithTechnique(NativeBardSingingTechniques.SuggestionId);
        var listener = Listener() with { SaveEventId = "fascinate-save" };
        var started = NativeBardSinging.Start(source, State(), Start(NativeBardSong.Fascinate) with
            { Listeners = [listener, Listener("other") with { SaveEventId = "other-save" }] }, new Authority());
        var cmd = new NativeSuggestionCommand("suggest", 3, 106, 2,
            listener with { SaveEventId = "suggest-save" }, "eligible-request", true, true, true, true);
        var result = NativeBardSingingTechniques.Suggest(source, started.State!, cmd, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Null(result.InitiationsCurrent);
        Assert.Equal(NativeBardSong.Fascinate, result.EndedSong!.Song);
        Assert.Equal(2, result.EndedSong.FascinatedRecipients.Count);
        Assert.Equal(NativeBardSong.Suggestion, result.State!.Active!.Song);
        Assert.Equal("ally", result.State.Active.Focus!.RecipientId);
        Assert.Equal(166L, result.State.Active.ExpiresAtSeconds);
        Assert.Equal("suggestion-ineligible", NativeBardSingingTechniques.Suggest(source, started.State!, cmd with
            { Listener = listener with { RecipientId = "unfascinated" } }, new Authority()).Status);
        var resisted = NativeBardSingingTechniques.Suggest(source, started.State!, cmd with
            { Listener = cmd.Listener with { WillSaveSucceeded = true } }, new Authority());
        Assert.Null(resisted.State!.Active);
        Assert.Null(resisted.InitiationsCurrent);
        var fulfilled = NativeBardSinging.Maintain(source, result.State!, new("fulfilled", 4, 112, 3,
            true, true, false, [listener], FocusStillEligible: true, SuggestionFulfilled: true), new Authority());
        Assert.Null(fulfilled.State!.Active);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FreedomRequiresOneMinuteAndRecordsExactEffectAttemptRegardlessOfSave(bool succeeds)
    {
        var source = WithTechnique(NativeBardSingingTechniques.SongOfFreedomId, 6);
        var cmd = Start(NativeBardSong.SongOfFreedom) with
        { Focus = new("ally", "fear-effect", "rest"), FocusEligible = true, Listeners = [Listener()] };
        var started = NativeBardSinging.Start(source, State(), cmd, new Authority());
        Assert.Equal("resolved", started.Status);
        Assert.Equal(2, started.InitiationsCurrent);
        Assert.Equal("song-ineligible", NativeBardSinging.Start(source, State(), cmd with
            { FreedomAlreadyAttemptedThisLongRest = true }, new Authority()).Status);
        Assert.Equal("song-ineligible", NativeBardSinging.Start(WithTechnique(NativeBardSingingTechniques.SongOfFreedomId, 5),
            State(), cmd, new Authority()).Status);
        var completion = new NativeFreedomCompletion("complete", 3, 160, 11,
            Listener() with { SaveEventId = "freedom-save", WillSaveSucceeded = succeeds }, "fear-effect",
            "rest", true, true, true, false, NativeRollMode.Advantage, succeeds);
        Assert.Equal("performance-incomplete", NativeBardSingingTechniques.CompleteFreedom(source, started.State!,
            completion with { GameTimeSeconds = 159 }, new Authority()).Status);
        Assert.Equal("freedom-ineligible", NativeBardSingingTechniques.CompleteFreedom(source, started.State!,
            completion with { EffectOccurrenceId = "another-effect" }, new Authority()).Status);
        Assert.Equal("freedom-ineligible", NativeBardSingingTechniques.CompleteFreedom(source, started.State!,
            completion with { SaveMode = NativeRollMode.Normal }, new Authority()).Status);
        var result = NativeBardSingingTechniques.CompleteFreedom(source, started.State!, completion, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Null(result.State!.Active);
        Assert.Null(result.InitiationsCurrent);
        Assert.Equal("fear-effect", result.FreedomAttempt!.EffectOccurrenceId);
        Assert.Equal("rest", result.FreedomAttempt.LongRestEventId);
        Assert.Equal(succeeds, result.FreedomAttempt.EndEffect);
    }

    [Fact]
    public void CourageCostsOneUseMaintainsWithoutActionAndEndsOnInterruption()
    {
        var source = Source();
        var started = NativeBardSinging.Start(source, State(), Start(NativeBardSong.InspireCourage), new Authority());
        Assert.Equal("resolved", started.Status);
        Assert.Equal(2, started.InitiationsCurrent);
        Assert.Equal(160L, started.State!.Active!.ExpiresAtSeconds);
        var benefit = NativeBardSinging.Courage(source, started.State, Listener(), 101, new Authority());
        Assert.Equal(1, benefit!.AttackBonus);
        Assert.Equal(1, benefit.WeaponDamageBonus);
        Assert.Equal(2, benefit.FearCharmSaveBonus);
        Assert.Null(NativeBardSinging.Courage(source, started.State, Listener() with { Hears = false }, 101, new Authority()));
        Assert.Null(NativeBardSinging.Courage(source, started.State, Listener(), 160, new Authority()));
        var maintain = new NativeSongMaintenance("maintain", 3, 106, 2, true, true, false, []);
        var ongoing = NativeBardSinging.Maintain(source, started.State, maintain, new Authority());
        Assert.Equal("resolved", ongoing.Status);
        Assert.NotNull(ongoing.State!.Active);
        Assert.Null(ongoing.InitiationsCurrent);
        var interrupted = NativeBardSinging.Maintain(source, ongoing.State, maintain with
            { EventId = "interrupt", ExpectedRevision = 4, BardTurn = 3, ContinuousVocalActivity = false }, new Authority());
        Assert.Null(interrupted.State!.Active);
        Assert.Equal(NativeBardSong.InspireCourage, interrupted.EndedSong!.Song);
    }

    [Fact]
    public void CountersongUsesFreshActualSkillCheckAndOnlyComparableQualifyingSave()
    {
        var source = Source();
        var started = NativeBardSinging.Start(source, State(), Start(NativeBardSong.Countersong) with
            { Check = new(NativeRollMode.Normal, 12) }, new Authority());
        Assert.Equal(18, started.State!.Active!.PerformanceTotal);
        var save = new NativeCountersongSave("ally", "save", 30, true, true, true, 10);
        Assert.Equal(18, NativeBardSinging.Countersong(source, started.State, save, 1, new Authority()));
        Assert.Equal(20, NativeBardSinging.Countersong(source, started.State, save with { OriginalTotal = 20 }, 1, new Authority()));
        Assert.Null(NativeBardSinging.Countersong(source, started.State, save with { ComparableSaveScale = false }, 1, new Authority()));
        Assert.Null(NativeBardSinging.Countersong(source, started.State, save with { ExistingEffect = true }, 1, new Authority()));
        Assert.Null(NativeBardSinging.Countersong(source, started.State, save, 2, new Authority()));
        var next = NativeBardSinging.Maintain(source, started.State, new("maintain", 3, 106, 2, true, true, true,
            [], new(NativeRollMode.Normal, 7)), new Authority());
        Assert.Equal(13, next.State!.Active!.PerformanceTotal);
        Assert.Equal(2, next.State.Active.RoundsPerformed);
        var exhausted = next.State with { Active = next.State.Active with { RoundsPerformed = 10 } };
        Assert.Null(NativeBardSinging.Maintain(source, exhausted,
            new("end", 4, 112, 3, true, true, true, []), new Authority()).State!.Active);
    }

    [Fact]
    public void FascinateSpendsEvenOnResistedSaveAndBlocksReattemptForOneDay()
    {
        var source = Source();
        var listener = Listener() with { SaveEventId = "will", WillSaveSucceeded = true };
        var command = Start(NativeBardSong.Fascinate) with { Listeners = [listener] };
        var resisted = NativeBardSinging.Start(source, State(), command, new Authority());
        Assert.Equal("resolved", resisted.Status);
        Assert.Equal(2, resisted.InitiationsCurrent);
        Assert.Null(resisted.State!.Active);
        Assert.Equal(86500L, Assert.Single(resisted.ReattemptRestrictions!).BlockedUntilSeconds);
        Assert.Equal("fascinate-target-ineligible", NativeBardSinging.Start(source, State(),
            command with { Listeners = [listener with { ReattemptBlockedUntilSeconds = 86500 }] }, new Authority()).Status);
        var ongoing = NativeBardSinging.Start(source, State(), command with
            { Listeners = [listener with { WillSaveSucceeded = false }] }, new Authority());
        Assert.Equal("ally", Assert.Single(ongoing.State!.Active!.FascinatedRecipients));
        Assert.Null(NativeBardSinging.Maintain(source, ongoing.State, new("danger", 3, 106, 2,
            true, true, true, [listener with { ImmediateDanger = true }]), new Authority()).State!.Active);
    }

    [Fact]
    public void SwitchingSongsEndsPreviousAndSpendsAgainWhileInvalidAttemptDoesNot()
    {
        var source = Source();
        var first = NativeBardSinging.Start(source, State(), Start(NativeBardSong.InspireCourage), new Authority());
        var second = Start(NativeBardSong.Countersong) with { EventId = "second", ExpectedRevision = 3,
            BardTurn = 2, GameTimeSeconds = 106, Check = new(NativeRollMode.Normal, 10) };
        var switched = NativeBardSinging.Start(Source(current: 2), first.State!, second, new Authority());
        Assert.Equal(1, switched.InitiationsCurrent);
        Assert.Equal(NativeBardSong.InspireCourage, switched.EndedSong!.Song);
        Assert.Equal(NativeBardSong.Countersong, switched.State!.Active!.Song);
        Assert.Null(NativeBardSinging.Start(source, first.State!, second with { CanSing = false }, new Authority()).InitiationsCurrent);
        Assert.Equal("unauthorized", NativeBardSinging.Start(source, first.State!, second, new Authority(false)).Status);
        Assert.Equal(2, NativeResourceResolution.Recover(new(NativeBardSinging.ResourceId, 4, 2, "long-rest"), 2, NativeRecoveryEvent.ShortRest).Current);
        Assert.Equal(4, NativeResourceResolution.Recover(new(NativeBardSinging.ResourceId, 4, 2, "long-rest"), 2, NativeRecoveryEvent.LongRest).Current);
    }

    private static NativeBardSingingSource WithSpecialization(string id, int level, string? feature = null, int current = 3)
    {
        var source = Source(level, current);
        return source with { Binding = source.Binding with { SpecializationId = id,
            Character = source.Binding.Character! with { FeatureIds = feature is null ? [] : [feature] } } };
    }

    [Theory]
    [InlineData(3, null, 1)]
    [InlineData(6, NativeBardSingingSpecializations.ChantingImprovementId, 2)]
    public void ChantingWaivesOnlyEarnedMaintenanceActions(int level, string? feature, int limit)
    {
        var source = WithSpecialization(NativeBardSingingSpecializations.ChantingId, level, feature);
        var started = NativeBardSinging.Start(source, State(), Start(NativeBardSong.Countersong) with
            { Check = new(NativeRollMode.Normal, 12) }, new Authority());
        var state = started.State!;
        for (int i = 0; i < limit; i++)
        {
            var cmd = new NativeSongMaintenance("waive-" + i, state.Revision, 106 + i * 6, 2 + i,
                true, true, false, [], new(NativeRollMode.Normal, 10), WaiveAction: true);
            var result = NativeBardSinging.Maintain(source, state, cmd, new Authority());
            Assert.Equal("resolved", result.Status);
            state = result.State!;
            Assert.Equal(i + 1, state.Active!.WaivedMaintenanceActions);
        }
        Assert.Equal("waiver-unavailable", NativeBardSinging.Maintain(source, state,
            new("extra", state.Revision, 106 + limit * 6, 2 + limit, true, true, false, [],
                new(NativeRollMode.Normal, 10), WaiveAction: true), new Authority()).Status);
        Assert.Null(NativeBardSinging.Maintain(source, state,
            new("silenced", state.Revision, 106 + limit * 6, 2 + limit, false, false, true, []), new Authority()).State!.Active);
    }

    [Theory]
    [InlineData(3, null, 1)]
    [InlineData(6, NativeBardSingingSpecializations.ResonanceImprovementId, 2)]
    public void ResonanceSpendsOnceAndProducesOnlyThreeAuthorizedPulses(int level, string? feature, int dice)
    {
        var source = WithSpecialization(NativeBardSingingSpecializations.ThroatSingingId, level, feature);
        var pulse = new NativeResonancePulse(Enumerable.Repeat(5, dice).ToArray(),
            [new("foe", "save1", true, false), new("ally", "save2", true, true)]);
        var start = Start(NativeBardSong.Resonance) with { Resonance = pulse };
        Assert.Equal("song-unavailable", NativeBardSinging.Start(Source(), State(), start, new Authority()).Status);
        var result = NativeBardSinging.Start(source, State(), start, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(2, result.InitiationsCurrent);
        Assert.Equal(5 * dice, result.ResonanceDamage![0].Amount);
        Assert.Equal(5 * dice / 2, result.ResonanceDamage[1].Amount);
        Assert.Equal("sonic", result.ResonanceDamage[0].DamageType);
        var state = result.State!;
        for (int i = 0; i < 2; i++)
        {
            var maintain = new NativeSongMaintenance("pulse-" + i, state.Revision, 106 + i * 6, 2 + i,
                true, true, true, [], Resonance: pulse);
            var next = NativeBardSinging.Maintain(source, state, maintain, new Authority());
            Assert.Equal("resolved", next.Status);
            Assert.Null(next.InitiationsCurrent);
            Assert.Equal(2, next.ResonanceDamage!.Count);
            state = next.State!;
        }
        var ended = NativeBardSinging.Maintain(source, state, new("fourth", state.Revision, 118, 4,
            true, true, true, [], Resonance: pulse), new Authority());
        Assert.Null(ended.State!.Active);
        Assert.Null(ended.ResonanceDamage);
    }

    [Theory]
    [InlineData(3, null, 1)]
    [InlineData(6, NativeBardSingingSpecializations.LayerImprovementId, 2)]
    public void ACappellaLayersDistinctSongsWithScopedRecipientsAndOneMaintenanceAction(int level, string? feature, int limit)
    {
        var source = WithSpecialization(NativeBardSingingSpecializations.ACappellaId, level, feature);
        var primary = NativeBardSinging.Start(source, State(), Start(NativeBardSong.InspireCourage), new Authority());
        source = WithSpecialization(NativeBardSingingSpecializations.ACappellaId, level, feature, 2);
        var command = Start(NativeBardSong.Countersong) with { EventId = "layer", ExpectedRevision = 3,
            GameTimeSeconds = 106, BardTurn = 2, Layer = true, Check = new(NativeRollMode.Normal, 12),
            Listeners = Enumerable.Range(1, limit).Select(i => Listener("ally" + i)).ToArray() };
        Assert.Equal("layer-ineligible", NativeBardSinging.Start(source, primary.State!, command with
            { Song = NativeBardSong.InspireCourage }, new Authority()).Status);
        var layered = NativeBardSinging.Start(source, primary.State!, command, new Authority());
        Assert.Equal("resolved", layered.Status);
        Assert.Equal(1, layered.InitiationsCurrent);
        var state = layered.State!;
        Assert.Equal(NativeBardSong.InspireCourage, state.Active!.Song);
        Assert.Equal(limit, state.Secondary!.RecipientScope!.Count);
        var save = new NativeCountersongSave("ally1", "save", 30, true, true, true, 10);
        Assert.Equal(18, NativeBardSinging.Countersong(source, state, save, 2, new Authority()));
        Assert.Null(NativeBardSinging.Countersong(source, state, save with { RecipientId = "outsider" }, 2, new Authority()));
        Assert.NotNull(NativeBardSinging.Courage(source, state, Listener("outsider"), 107, new Authority()));
        var second = new NativeSongMaintenance("maintain2", 4, 112, 3, true, true, true,
            command.Listeners, new(NativeRollMode.Normal, 10));
        var both = new NativeSongMaintenance("maintain1", 4, 112, 3, true, true, true, [], SecondaryMaintenance: second);
        var maintained = NativeBardSinging.Maintain(source, state, both, new Authority());
        Assert.Equal("resolved", maintained.Status);
        Assert.Equal(16, maintained.State!.Secondary!.PerformanceTotal);
        Assert.Equal(5L, maintained.State.Revision);
        var promoted = NativeBardSinging.End(source, maintained.State, new("end", 5, "start"), new Authority());
        Assert.Null(promoted.State!.Secondary);
        Assert.Equal(NativeBardSong.Countersong, promoted.State.Active!.Song);
        Assert.Null(NativeBardSinging.Countersong(source, promoted.State, save with { RecipientId = "outsider" }, 3, new Authority()));
    }
}
