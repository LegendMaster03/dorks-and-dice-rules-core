namespace RulesCore.Mechanics;

public enum NativeBardSong { InspireCourage, Countersong, Fascinate, InspireCompetence, Suggestion, SongOfFreedom, Resonance }
/// <summary>Deterministic foundational performance parameters, not a song initiation.</summary>
public sealed record NativeBardSongProfile(decimal RangeFeet, int? MaximumSeconds, int? MaximumRounds,
    bool RequiresMaintenanceAction, bool RequiresPerformanceCheck, int? MaximumTargets = null,
    int? AttackBonus = null, int? WeaponDamageBonus = null, int? FearCharmSaveBonus = null);
public sealed record NativeBardSingingSource(string BardId, int BardLevel, NativeBardCharacterProjection Binding);
public sealed record NativeSingingCheck(NativeRollMode Mode, int First, int? Second = null, int SituationalModifier = 0);

/// <summary>Actual listener evidence supplied by the normal perception,
/// targeting and save owners. A native Will-save outcome is independently
/// adjudicated, not calculated using a second class-specific DC formula.</summary>
public sealed record NativeSongListener(string RecipientId, decimal DistanceFeet,
    bool Hears, bool Attends, bool Willing, bool ImmediateDanger = false,
    bool HostileAct = false, bool WillSaveSucceeded = false, string? SaveEventId = null,
    long? ReattemptBlockedUntilSeconds = null);

public sealed record NativeMaintainedSong(string InitiationEventId, NativeBardSong Song,
    long StartedAtSeconds, long? ExpiresAtSeconds, int? MaximumRounds, int RoundsPerformed,
    int? PerformanceTotal, IReadOnlyList<string> FascinatedRecipients,
    long LastMaintainedTurn, NativeSongFocus? Focus = null, int WaivedMaintenanceActions = 0,
    IReadOnlyList<string>? RecipientScope = null);

public sealed record NativeSingingState(string BardId, long Revision, NativeMaintainedSong? Active, NativeMaintainedSong? Secondary = null);
public sealed record NativeSongStart(string EventId, long ExpectedRevision, NativeBardSong Song,
    long GameTimeSeconds, long BardTurn, bool ActionAvailable, bool CanSing,
    IReadOnlyList<NativeSongListener> Listeners, NativeSingingCheck? Check = null,
    NativeSongFocus? Focus = null, bool FocusEligible = false, bool FreedomAlreadyAttemptedThisLongRest = false,
    bool Layer = false, NativeResonancePulse? Resonance = null);
public sealed record NativeSongMaintenance(string EventId, long ExpectedRevision,
    long GameTimeSeconds, long BardTurn, bool CanSing, bool ContinuousVocalActivity,
    bool ActionAvailable, IReadOnlyList<NativeSongListener> Listeners, NativeSingingCheck? Check = null,
    bool FocusStillEligible = false, bool SuggestionFulfilled = false,
    bool WaiveAction = false, NativeResonancePulse? Resonance = null,
    NativeSongMaintenance? SecondaryMaintenance = null);
public sealed record NativeSongEnd(string EventId, long ExpectedRevision, string? InitiationEventId = null);
public sealed record NativeFascinateReattempt(string RecipientId, long BlockedUntilSeconds);
public sealed record NativeSongResult(string Status, NativeSingingState? State = null,
    int? InitiationsCurrent = null, NativeMaintainedSong? EndedSong = null,
    IReadOnlyList<NativeFascinateReattempt>? ReattemptRestrictions = null,
    NativeFreedomAttempt? FreedomAttempt = null,
    IReadOnlyList<NativeMaintainedSong>? AdditionalEndedSongs = null,
    IReadOnlyList<NativeResonanceDamage>? ResonanceDamage = null);

/// <summary>Effect owner applies the ordinary stacking rules. Loss of this
/// song's support gives the recipient the approved next-turn residual;
/// no second additive Inspire Courage instance is granted.</summary>
public sealed record NativeCourageBenefit(string SourceEventId, string RecipientId,
    int AttackBonus, int WeaponDamageBonus, int FearCharmSaveBonus,
    string NonstackingKey = "bard-inspire-courage",
    string ResidualDuration = "end-of-recipient-next-turn-after-loss");

public sealed record NativeCountersongSave(string RecipientId, string SaveEventId,
    decimal DistanceFeet, bool Hears, bool QualifyingSonicOrLanguageDependentSupernaturalEffect,
    bool ComparableSaveScale, int OriginalTotal, bool ExistingEffect = false,
    bool EffectPermitsNewSave = false);

/// <summary>Host binds current projection, earned level, clock/turn, action,
/// continuous singing, exact listener/perception/save evidence and durable
/// 24-hour reattempt restrictions. It commits initiation spend, song switch,
/// end events and residual effects atomically. No general concentration or
/// hearing subsystem is introduced.</summary>
public interface INativeBardSingingAuthority
{
    bool AuthorizesStart(NativeBardSingingSource source, NativeSingingState state, NativeSongStart command);
    bool AuthorizesMaintenance(NativeBardSingingSource source, NativeSingingState state, NativeSongMaintenance command);
    bool AuthorizesEnd(NativeBardSingingSource source, NativeSingingState state, NativeSongEnd command);
    bool AuthorizesCourage(NativeBardSingingSource source, NativeSingingState state, NativeSongListener listener, long gameTimeSeconds);
    bool AuthorizesCountersong(NativeBardSingingSource source, NativeSingingState state, NativeCountersongSave save, long bardTurn);
    bool AuthorizesCompetence(NativeBardSingingSource source, NativeSingingState state, NativeCompetenceCheck check) => false;
    bool AuthorizesSuggestion(NativeBardSingingSource source, NativeSingingState state, NativeSuggestionCommand command) => false;
    bool AuthorizesFreedomCompletion(NativeBardSingingSource source, NativeSingingState state, NativeFreedomCompletion command) => false;
    bool AuthorizesLayer(NativeBardSingingSource source, NativeSingingState state, NativeSongStart command) => false;
    bool AuthorizesLayerMaintenance(NativeBardSingingSource source, NativeSingingState state, NativeSongMaintenance command) => false;
}

public static class NativeBardSinging
{
    public const string ExpressionId = "artistic-expression.bard.singing";
    public const string ResourceId = "resource.bard.singing-initiations";
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;
    internal static bool Source(NativeBardSingingSource source) => source is not null &&
        Id(source.BardId) && source.BardLevel is >= 1 and <= 20 &&
        source.Binding is { Status: "resolved", ExpressionId: ExpressionId, Character: { } character } &&
        character.Status != "invalid" && character.Values.GetValueOrDefault("skill.perform-sing.proficient")
            is { Status: "resolved", Value: 1 };
    internal static bool Technique(NativeBardSingingSource source, string id, int level) =>
        Source(source) && source.BardLevel >= level && source.Binding.TechniqueIds.Contains(id, StringComparer.Ordinal);

    internal static bool Specialization(NativeBardSingingSource source, string id) =>
        Source(source) && source.BardLevel >= 3 && source.Binding.SpecializationId == id;
    internal static bool Improved(NativeBardSingingSource source, string id, string feature) =>
        Specialization(source, id) && source.BardLevel >= 6 && source.Binding.Character!.FeatureIds.Contains(feature, StringComparer.Ordinal);
    internal static NativeMaintainedSong? FindSong(NativeSingingState state, NativeBardSong song) =>
        state.Active?.Song == song ? state.Active : state.Secondary?.Song == song ? state.Secondary : null;
    internal static bool AllowsRecipient(NativeMaintainedSong song, string recipient) =>
        song.RecipientScope is null || song.RecipientScope.Contains(recipient, StringComparer.Ordinal);
    internal static bool LayerEntitled(NativeBardSingingSource source, NativeSingingState state) =>
        state.Secondary is null && state.Active?.RecipientScope is null ||
        Specialization(source, NativeBardSingingSpecializations.ACappellaId) &&
        new[] { state.Active, state.Secondary }.All(s => s?.RecipientScope is null ||
            s.RecipientScope.Count <= NativeBardSingingSpecializations.LayerRecipientLimit(source));
    internal static NativeResource? Pool(NativeBardSingingSource source)
    {
        if (!Source(source)) return null;
        var pools = source.Binding.Character!.Resources.Where(r => r.Id == ResourceId).ToArray();
        return pools.Length == 1 && pools[0].Maximum == source.BardLevel &&
            pools[0].Current is int current && current >= 0 && current <= pools[0].Maximum &&
            pools[0].Recovery == "long-rest" ? pools[0] : null;
    }

    internal static bool ValidState(NativeBardSingingSource source, NativeSingingState state, long expected) =>
        source is not null && Id(source.BardId) && state is not null && state.BardId == source.BardId &&
        state.Revision >= 0 && state.Revision < long.MaxValue && state.Revision == expected &&
        (state.Active is null || ValidActive(state.Active)) &&
        (state.Secondary is null || state.Active is not null && ValidActive(state.Secondary) &&
            state.Secondary.RecipientScope is not null && state.Active.RecipientScope is null &&
            state.Secondary.Song != state.Active.Song && state.Secondary.InitiationEventId != state.Active.InitiationEventId);

    private static bool ValidActive(NativeMaintainedSong song) => Id(song.InitiationEventId) &&
        Enum.IsDefined(song.Song) && song.StartedAtSeconds >= 0 && song.LastMaintainedTurn >= 0 &&
        song.RoundsPerformed >= 1 && (song.MaximumRounds is null ||
            song.MaximumRounds is >= 1 and <= 20 && song.RoundsPerformed <= song.MaximumRounds) &&
        (song.ExpiresAtSeconds is null || song.ExpiresAtSeconds > song.StartedAtSeconds) &&
        song.FascinatedRecipients is { Count: <= 20 } &&
        song.FascinatedRecipients.All(Id) &&
        song.FascinatedRecipients.Distinct(StringComparer.Ordinal).Count() == song.FascinatedRecipients.Count &&
        song.WaivedMaintenanceActions is >= 0 and <= 2 &&
        (song.RecipientScope is null || song.RecipientScope.Count is >= 1 and <= 2 &&
            song.RecipientScope.All(Id) && song.RecipientScope.Distinct(StringComparer.Ordinal).Count() == song.RecipientScope.Count &&
            song.FascinatedRecipients.All(r => AllowsRecipient(song, r)) &&
            (song.Focus is null || AllowsRecipient(song, song.Focus.RecipientId))) &&
        (song.Song != NativeBardSong.Resonance || song.MaximumRounds == 3 && song.RecipientScope is null) &&
        NativeBardSingingTechniques.ValidFocus(song.Song, song.Focus);

    private static bool Listeners(IReadOnlyList<NativeSongListener>? listeners) =>
        listeners is { Count: <= 200 } && listeners.All(l => l is not null && Id(l.RecipientId) &&
            l.DistanceFeet >= 0 && (l.ReattemptBlockedUntilSeconds is null or >= 0)) &&
        listeners.Select(l => l.RecipientId).Distinct(StringComparer.Ordinal).Count() == listeners.Count;

    public static NativeBardSongProfile? FoundationalProfile(NativeBardSong song, int bardLevel)
    {
        if (bardLevel is < 1 or > 20) return null;
        return song switch
        {
            NativeBardSong.InspireCourage => new(30, 60, null, false, false,
                AttackBonus: 1, WeaponDamageBonus: 1, FearCharmSaveBonus: 2),
            NativeBardSong.Countersong => new(30, null, 10, true, true),
            NativeBardSong.Fascinate => new(90, null, bardLevel, true, false,
                MaximumTargets: bardLevel >= 4 ? 2 : 1),
            _ => null
        };
    }

    private static bool FascinationEligible(NativeSongListener l, int bardLevel) =>
        l.Hears && l.Attends && l.DistanceFeet <= FoundationalProfile(NativeBardSong.Fascinate, bardLevel)!.RangeFeet &&
        !l.ImmediateDanger && !l.HostileAct;

    // Resolve the actual native Skill modifier exactly once. The authority
    // verifies roll mode, dice and independently applicable situational bonus.
    private static int? Performance(NativeBardSingingSource source, NativeSingingCheck? check)
    {
        if (check is null || !Enum.IsDefined(check.Mode) ||
            source.Binding.Character!.Values.GetValueOrDefault("skill.perform-sing.total") is not
                { Status: "resolved", Value: int modifier }) return null;
        var result = NativeRolls.Resolve(check.Mode, check.First, check.Second);
        if (result.Status != "resolved" || result.Selected is not int die) return null;
        long total = (long)die + modifier + check.SituationalModifier;
        return total is >= int.MinValue and <= int.MaxValue ? (int)total : null;
    }

    internal static bool RequiresAction(NativeBardSong song) =>
        FoundationalProfile(song, 1)?.RequiresMaintenanceAction ??
        (song is NativeBardSong.InspireCompetence or NativeBardSong.Resonance);

    public static NativeSongResult Start(NativeBardSingingSource source, NativeSingingState state,
        NativeSongStart command, INativeBardSingingAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!ValidState(source, state, command.ExpectedRevision)) return new("stale-or-invalid-state");
        if (command.Layer)
        {
            if (!Specialization(source, NativeBardSingingSpecializations.ACappellaId) ||
                state.Active is not { RecipientScope: null } primary || state.Secondary is not null ||
                primary.Song == command.Song || primary.InitiationEventId == command.EventId ||
                command.GameTimeSeconds < primary.StartedAtSeconds || command.BardTurn < primary.LastMaintainedTurn ||
                command.Song == NativeBardSong.Resonance ||
                primary.ExpiresAtSeconds is long expiry && command.GameTimeSeconds >= expiry ||
                RequiresAction(primary.Song) && primary.LastMaintainedTurn != command.BardTurn ||
                !Listeners(command.Listeners) || command.Listeners.Count < 1 ||
                command.Listeners.Count > NativeBardSingingSpecializations.LayerRecipientLimit(source) ||
                command.Listeners.Any(l => !l.Hears || l.DistanceFeet >
                    (FoundationalProfile(command.Song, source.BardLevel)?.RangeFeet ?? 30)))
                return new("layer-ineligible");
            if (!authority.AuthorizesLayer(source, state, command)) return new("unauthorized");
            var next = StartSingle(source, state with { Active = null }, command with { Layer = false }, authority, state, command);
            if (next.Status != "resolved") return next;
            return next with { State = state with { Revision = next.State!.Revision,
                Secondary = next.State.Active is { } added ? added with
                { RecipientScope = Array.AsReadOnly(command.Listeners.Select(l => l.RecipientId).ToArray()) } : null } };
        }
        if (state.Secondary is { } existing && (command.EventId == existing.InitiationEventId ||
            command.BardTurn < existing.LastMaintainedTurn || command.GameTimeSeconds < existing.StartedAtSeconds))
            return new("initiation-ineligible");
        var result = StartSingle(source, state with { Secondary = null }, command, authority, state, command);
        return result.Status == "resolved" && state.Secondary is not null
            ? result with { AdditionalEndedSongs = [state.Secondary] } : result;
    }

    private static NativeSongResult StartSingle(NativeBardSingingSource source, NativeSingingState state,
        NativeSongStart command, INativeBardSingingAuthority authority,
        NativeSingingState authorityState, NativeSongStart authorityCommand)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!ValidState(source, state, command.ExpectedRevision)) return new("stale-or-invalid-state");
        var pool = Pool(source);
        if (pool is null) return new("song-resource-unresolved");
        if (!Id(command.EventId) || command.GameTimeSeconds < 0 ||
            command.GameTimeSeconds > long.MaxValue - 86400 || command.BardTurn < 0 ||
            !command.ActionAvailable || !command.CanSing || !Listeners(command.Listeners) ||
            state.Active is { } prior && (command.GameTimeSeconds < prior.StartedAtSeconds ||
                command.BardTurn < prior.LastMaintainedTurn || command.EventId == prior.InitiationEventId))
            return new("initiation-ineligible");
        if (command.Song == NativeBardSong.Resonance)
        {
            if (!Specialization(source, NativeBardSingingSpecializations.ThroatSingingId) || command.Focus is not null ||
                command.FocusEligible || command.FreedomAlreadyAttemptedThisLongRest || command.Listeners.Count != 0)
                return new("song-unavailable");
        }
        else if (command.Song is NativeBardSong.InspireCompetence or NativeBardSong.SongOfFreedom)
        {
            if (!NativeBardSingingTechniques.EligibleStart(source, command)) return new("song-ineligible");
        }
        else if (command.Song is not (NativeBardSong.InspireCourage or NativeBardSong.Countersong or NativeBardSong.Fascinate) ||
            command.Focus is not null || command.FocusEligible || command.FreedomAlreadyAttemptedThisLongRest)
            return new("song-unavailable");
        int? performance = null;
        if (command.Song == NativeBardSong.Countersong)
        {
            performance = Performance(source, command.Check);
            if (performance is null) return new("performance-check-unresolved");
        }
        else if (command.Check is not null) return new("unexpected-performance-check");
        var recipients = new List<string>();
        var restrictions = new List<NativeFascinateReattempt>();
        if (command.Song == NativeBardSong.Fascinate)
        {
            // Approved early progression is 1 at levels 1–3 and 2 at 4–6.
            // Retain that initial target ceiling pending advanced balance.
            int limit = FoundationalProfile(command.Song, source.BardLevel)!.MaximumTargets!.Value;
            if (command.Listeners.Count < 1 || command.Listeners.Count > limit ||
                command.Listeners.Any(l => l.RecipientId == source.BardId || !FascinationEligible(l, source.BardLevel) ||
                    !Id(l.SaveEventId) || l.ReattemptBlockedUntilSeconds > command.GameTimeSeconds) ||
                command.Listeners.Select(l => l.SaveEventId).Distinct(StringComparer.Ordinal).Count() != command.Listeners.Count)
                return new("fascinate-target-ineligible");
            foreach (var listener in command.Listeners)
                if (listener.WillSaveSucceeded)
                    restrictions.Add(new(listener.RecipientId, command.GameTimeSeconds + 86400));
                else recipients.Add(listener.RecipientId);
        }
        var damage = NativeBardSingingSpecializations.ResolvePulse(source, command.Song, command.Resonance);
        if (damage is null) return new("resonance-unresolved");
        if (!authority.AuthorizesStart(source, authorityState, authorityCommand)) return new("unauthorized");
        var spent = NativeResourceResolution.Spend(pool, pool.Current!.Value, 1);
        if (spent.Status != "resolved") return new(spent.Status);
        var profile = FoundationalProfile(command.Song, source.BardLevel);
        var active = command.Song == NativeBardSong.Fascinate && recipients.Count == 0 ? null :
            new NativeMaintainedSong(command.EventId, command.Song, command.GameTimeSeconds,
                profile?.MaximumSeconds is int seconds ? command.GameTimeSeconds + seconds :
                    command.Song switch
                    {
                        NativeBardSong.SongOfFreedom => command.GameTimeSeconds + 60,
                        NativeBardSong.InspireCompetence => command.GameTimeSeconds + 120,
                        _ => null
                    },
                command.Song == NativeBardSong.Resonance
                    ? NativeBardSingingSpecializations.ResonanceMaximumRounds : profile?.MaximumRounds,
                1, performance, recipients.AsReadOnly(), command.BardTurn, command.Focus);
        return new("resolved", state with { Revision = state.Revision + 1, Active = active },
            spent.Current, state.Active, restrictions.AsReadOnly(), ResonanceDamage: damage);
    }

    public static NativeSongResult Maintain(NativeBardSingingSource source, NativeSingingState state,
        NativeSongMaintenance command, INativeBardSingingAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!ValidState(source, state, command.ExpectedRevision)) return new("stale-or-invalid-state");
        if (state.Secondary is null)
        {
            if (command.SecondaryMaintenance is not null) return new("maintenance-ineligible");
            return MaintainSingle(source, state, command, authority);
        }
        if (state.Active is not { } primary || command.SecondaryMaintenance is not { } second ||
            second.SecondaryMaintenance is not null || second.ExpectedRevision != command.ExpectedRevision ||
            second.EventId == command.EventId || second.EventId == primary.InitiationEventId ||
            command.EventId == state.Secondary.InitiationEventId || second.BardTurn != command.BardTurn ||
            second.GameTimeSeconds != command.GameTimeSeconds || second.ActionAvailable != command.ActionAvailable ||
            second.CanSing != command.CanSing || second.ContinuousVocalActivity != command.ContinuousVocalActivity)
            return new("layer-maintenance-ineligible");
        if (!authority.AuthorizesLayerMaintenance(source, state, command)) return new("unauthorized");
        if (!LayerEntitled(source, state)) return Terminate(state);
        var a = MaintainSingle(source, state with { Secondary = null }, command with { SecondaryMaintenance = null }, authority, state, command);
        if (a.Status != "resolved") return a;
        var b = MaintainSingle(source, state with { Active = state.Secondary, Secondary = null }, second, authority, state, second);
        if (b.Status != "resolved") return b;
        return new("resolved", state with { Revision = state.Revision + 1,
            Active = a.State!.Active ?? b.State!.Active, Secondary = a.State.Active is null ? null : b.State!.Active },
            EndedSong: a.EndedSong ?? b.EndedSong,
            AdditionalEndedSongs: a.EndedSong is not null && b.EndedSong is not null ? [b.EndedSong] : null);
    }

    private static NativeSongResult MaintainSingle(NativeBardSingingSource source, NativeSingingState state,
        NativeSongMaintenance command, INativeBardSingingAuthority authority,
        NativeSingingState? authorityState = null, NativeSongMaintenance? authorityCommand = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!ValidState(source, state, command.ExpectedRevision)) return new("stale-or-invalid-state");
        if (state.Active is not { } active) return new("no-active-song");
        if (!Id(command.EventId) || command.EventId == active.InitiationEventId ||
            command.GameTimeSeconds < active.StartedAtSeconds || command.BardTurn <= active.LastMaintainedTurn ||
            !Listeners(command.Listeners)) return new("maintenance-ineligible");
        if (!authority.AuthorizesMaintenance(source, authorityState ?? state, authorityCommand ?? command)) return new("unauthorized");
        var requiresAction = RequiresAction(active.Song);
        if (command.WaiveAction && (!requiresAction || command.ActionAvailable ||
            !Specialization(source, NativeBardSingingSpecializations.ChantingId) ||
            active.WaivedMaintenanceActions >= NativeBardSingingSpecializations.WaiverLimit(source)))
            return new("waiver-unavailable");
        if (!Source(source) || !LayerEntitled(source, state) ||
            active.Song == NativeBardSong.Resonance && !Specialization(source, NativeBardSingingSpecializations.ThroatSingingId) ||
            !command.CanSing || !command.ContinuousVocalActivity ||
            active.MaximumRounds is int maximum && active.RoundsPerformed >= maximum ||
            requiresAction && ((!command.ActionAvailable && !command.WaiveAction) || command.BardTurn != active.LastMaintainedTurn + 1))
            return Terminate(state);
        if (active.RecipientScope is not null && command.Listeners.Any(l => !AllowsRecipient(active, l.RecipientId)))
            return new("layer-recipient-ineligible");
        if (active.Focus is not null && !NativeBardSingingTechniques.EligibleMaintenance(source, active, command))
            return Terminate(state);
        if (active.ExpiresAtSeconds is long expiry && command.GameTimeSeconds >= expiry)
            return active.Song == NativeBardSong.SongOfFreedom
                ? new("freedom-completion-required") : Terminate(state);
        int? performance = null;
        if (active.Song == NativeBardSong.Countersong)
        {
            performance = Performance(source, command.Check);
            if (performance is null) return new("performance-check-unresolved");
        }
        else if (command.Check is not null) return new("unexpected-performance-check");
        var damage = NativeBardSingingSpecializations.ResolvePulse(source, active.Song, command.Resonance);
        if (damage is null) return new("resonance-unresolved");
        var recipients = active.Song == NativeBardSong.Fascinate
            ? active.FascinatedRecipients.Where(id => command.Listeners.Any(l =>
                l.RecipientId == id && FascinationEligible(l, source.BardLevel))).ToArray()
            : Array.Empty<string>();
        if (active.Song == NativeBardSong.Fascinate && recipients.Length == 0) return Terminate(state);
        return new("resolved", state with { Revision = state.Revision + 1, Active = active with
        {
            LastMaintainedTurn = command.BardTurn,
            RoundsPerformed = active.MaximumRounds is null ? 1 : active.RoundsPerformed + 1,
            PerformanceTotal = performance, FascinatedRecipients = Array.AsReadOnly(recipients),
            WaivedMaintenanceActions = active.WaivedMaintenanceActions + (command.WaiveAction ? 1 : 0)
        } }, ResonanceDamage: damage);
    }

    public static NativeSongResult End(NativeBardSingingSource source, NativeSingingState state,
        NativeSongEnd command, INativeBardSingingAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!ValidState(source, state, command.ExpectedRevision)) return new("stale-or-invalid-state");
        if (state.Active is null) return new("no-active-song");
        if (!Id(command.EventId) || command.EventId == state.Active.InitiationEventId || command.EventId == state.Secondary?.InitiationEventId) return new("invalid-event");
        if (command.InitiationEventId is not null && state.Active.InitiationEventId != command.InitiationEventId &&
            state.Secondary?.InitiationEventId != command.InitiationEventId) return new("song-unavailable");
        if (!authority.AuthorizesEnd(source, state, command)) return new("unauthorized");
        return command.InitiationEventId is null ? Terminate(state) : ReplaceSong(state,
            state.Active.InitiationEventId == command.InitiationEventId ? state.Active : state.Secondary!, null);
    }

    internal static NativeSongResult Terminate(NativeSingingState state) =>
        new("resolved", state with { Revision = state.Revision + 1, Active = null, Secondary = null },
            EndedSong: state.Active, AdditionalEndedSongs: state.Secondary is null ? null : [state.Secondary]);

    internal static NativeSongResult ReplaceSong(NativeSingingState state, NativeMaintainedSong previous, NativeMaintainedSong? next) =>
        new("resolved", state.Active?.InitiationEventId == previous.InitiationEventId
            ? state with { Revision = state.Revision + 1, Active = next ?? state.Secondary,
                Secondary = next is null ? null : state.Secondary }
            : state with { Revision = state.Revision + 1, Secondary = next }, EndedSong: previous);

    public static NativeCourageBenefit? Courage(NativeBardSingingSource source, NativeSingingState state,
        NativeSongListener listener, long gameTimeSeconds, INativeBardSingingAuthority authority)
    {
        if (!Source(source) || state is null || !ValidState(source, state, state.Revision) ||
            !LayerEntitled(source, state) || FindSong(state, NativeBardSong.InspireCourage) is not { ExpiresAtSeconds: long expiry } active ||
            gameTimeSeconds < active.StartedAtSeconds || gameTimeSeconds >= expiry ||
            listener is null || !Id(listener.RecipientId) || !AllowsRecipient(active, listener.RecipientId) || !listener.Hears || !listener.Willing ||
            listener.DistanceFeet < 0 || listener.DistanceFeet > FoundationalProfile(NativeBardSong.InspireCourage, source.BardLevel)!.RangeFeet ||
            !authority.AuthorizesCourage(source, state, listener, gameTimeSeconds)) return null;
        // Fixed initial test magnitudes. Advanced historical scaling is not approved.
        var profile = FoundationalProfile(NativeBardSong.InspireCourage, source.BardLevel)!;
        return new(active.InitiationEventId, listener.RecipientId, profile.AttackBonus!.Value,
            profile.WeaponDamageBonus!.Value, profile.FearCharmSaveBonus!.Value);
    }

    public static int? Countersong(NativeBardSingingSource source, NativeSingingState state,
        NativeCountersongSave save, long bardTurn, INativeBardSingingAuthority authority)
    {
        if (!Source(source) || state is null || !ValidState(source, state, state.Revision) ||
            !LayerEntitled(source, state) || FindSong(state, NativeBardSong.Countersong) is not { PerformanceTotal: int total } active ||
            bardTurn != active.LastMaintainedTurn || save is null || !Id(save.RecipientId) ||
            !Id(save.SaveEventId) || !AllowsRecipient(active, save.RecipientId) || save.DistanceFeet < 0 ||
            save.DistanceFeet > FoundationalProfile(NativeBardSong.Countersong, source.BardLevel)!.RangeFeet || !save.Hears ||
            !save.QualifyingSonicOrLanguageDependentSupernaturalEffect || !save.ComparableSaveScale ||
            save.ExistingEffect && !save.EffectPermitsNewSave ||
            !authority.AuthorizesCountersong(source, state, save, bardTurn)) return null;
        // Optional replacement of a lower comparable result, not an additive
        // bonus, generic counterspell or automatic removal of a condition.
        return Math.Max(save.OriginalTotal, total);
    }
}
