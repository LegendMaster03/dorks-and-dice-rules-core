namespace RulesCore.Mechanics;

/// <summary>Exact recipient and independently verified task, suggestion or
/// removable effect occurrence. Only Freedom records a Long Rest generation.</summary>
public sealed record NativeSongFocus(string RecipientId, string SubjectId, string? LongRestEventId = null);
public sealed record NativeCompetenceCheck(string RecipientId, string TaskId, string CheckEventId,
    long GameTimeSeconds, long BardTurn, bool Willing, bool Hears, decimal DistanceFeet,
    bool EligibleTaskCheck);
public sealed record NativeCompetenceBenefit(string SourceEventId, string RecipientId,
    string TaskId, string CheckEventId, int Bonus = 2, string NonstackingKey = "bard-inspire-competence");

public sealed record NativeSuggestionCommand(string EventId, long ExpectedRevision,
    long GameTimeSeconds, long BardTurn, NativeSongListener Listener, string SuggestionId,
    bool ActionAvailable, bool CanSing, bool ContinuousVocalActivity, bool NativeSuggestionEligible);

public sealed record NativeFreedomCompletion(string EventId, long ExpectedRevision,
    long GameTimeSeconds, long BardTurn, NativeSongListener Listener, string EffectOccurrenceId,
    string LongRestEventId, bool CanSing, bool ContinuousVocalActivity,
    bool EligibleRemovableFearOrCharmEffect, bool AlreadyAttemptedThisLongRest,
    NativeRollMode SaveMode, bool SaveSucceeded);
public sealed record NativeFreedomAttempt(string BardId, string RecipientId,
    string EffectOccurrenceId, string LongRestEventId, string SaveEventId, bool EndEffect);

/// <summary>Elective extensions to the same maintained song and initiation
/// resource. Existing effect owners adjudicate native Suggestion restrictions,
/// applicable Will saves and exact removable fear/charm effect occurrences.
/// These are not conventional spell grants, autonomous cures or a second DC.</summary>
public static class NativeBardSingingTechniques
{
    public const string InspireCompetenceId = "artistic-technique.bard.inspire-competence";
    public const string SuggestionId = "artistic-technique.bard.suggestion";
    public const string SongOfFreedomId = "artistic-technique.bard.song-of-freedom";

    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;

    internal static bool ValidFocus(NativeBardSong song, NativeSongFocus? focus) =>
        song switch
        {
            NativeBardSong.InspireCompetence or NativeBardSong.Suggestion =>
                focus is not null && Id(focus.RecipientId) && Id(focus.SubjectId) && focus.LongRestEventId is null,
            NativeBardSong.SongOfFreedom => focus is not null && Id(focus.RecipientId) &&
                Id(focus.SubjectId) && Id(focus.LongRestEventId),
            _ => focus is null
        };

    private static bool Listener(NativeSongListener? listener, string recipient, decimal range, bool willing) =>
        listener is not null && listener.RecipientId == recipient && listener.Hears &&
        listener.DistanceFeet >= 0 && listener.DistanceFeet <= range && (!willing || listener.Willing);

    internal static bool EligibleStart(NativeBardSingingSource source, NativeSongStart command)
    {
        if (!ValidFocus(command.Song, command.Focus) || command.Focus is not { } focus ||
            focus.RecipientId == source.BardId || !command.FocusEligible ||
            command.Listeners.Count != 1 || !Listener(command.Listeners[0], focus.RecipientId, 30,
                command.Song == NativeBardSong.InspireCompetence))
            return false;
        return command.Song switch
        {
            NativeBardSong.InspireCompetence => !command.FreedomAlreadyAttemptedThisLongRest &&
                NativeBardSinging.Technique(source, InspireCompetenceId, 3),
            NativeBardSong.SongOfFreedom => !command.FreedomAlreadyAttemptedThisLongRest &&
                NativeBardSinging.Technique(source, SongOfFreedomId, 6),
            _ => false
        };
    }

    internal static bool EligibleMaintenance(NativeBardSingingSource source, NativeMaintainedSong active,
        NativeSongMaintenance command)
    {
        if (active.Focus is not { } focus || !command.FocusStillEligible || command.SuggestionFulfilled)
            return false;
        var listener = command.Listeners.SingleOrDefault(l => l.RecipientId == focus.RecipientId);
        return active.Song switch
        {
            NativeBardSong.InspireCompetence => NativeBardSinging.Technique(source, InspireCompetenceId, 3) &&
                Listener(listener, focus.RecipientId, 30, true),
            NativeBardSong.SongOfFreedom => NativeBardSinging.Technique(source, SongOfFreedomId, 6) &&
                Listener(listener, focus.RecipientId, 30, false),
            NativeBardSong.Suggestion => NativeBardSinging.Technique(source, SuggestionId, 3) &&
                Listener(listener, focus.RecipientId, 90, false),
            _ => false
        };
    }

    public static NativeCompetenceBenefit? Competence(NativeBardSingingSource source, NativeSingingState state,
        NativeCompetenceCheck check, INativeBardSingingAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(authority);
        if (!NativeBardSinging.Technique(source, InspireCompetenceId, 3) || state is null ||
            !NativeBardSinging.ValidState(source, state, state.Revision) ||
            !NativeBardSinging.LayerEntitled(source, state) || NativeBardSinging.FindSong(state, NativeBardSong.InspireCompetence) is not { Focus: { } focus,
                ExpiresAtSeconds: long expiry } active ||
            check is null || check.RecipientId == source.BardId || check.RecipientId != focus.RecipientId ||
            check.TaskId != focus.SubjectId || !Id(check.CheckEventId) ||
            check.GameTimeSeconds < active.StartedAtSeconds || check.GameTimeSeconds >= expiry ||
            check.BardTurn != active.LastMaintainedTurn || !check.EligibleTaskCheck ||
            !check.Willing || !check.Hears || check.DistanceFeet is < 0 or > 30 ||
            !authority.AuthorizesCompetence(source, state, check)) return null;
        return new(active.InitiationEventId, check.RecipientId, check.TaskId, check.CheckEventId);
    }

    public static NativeSongResult Suggest(NativeBardSingingSource source, NativeSingingState state,
        NativeSuggestionCommand command, INativeBardSingingAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!NativeBardSinging.Technique(source, SuggestionId, 3)) return new("technique-unavailable");
        if (!NativeBardSinging.ValidState(source, state, command.ExpectedRevision)) return new("stale-or-invalid-state");
        if (!NativeBardSinging.LayerEntitled(source, state) || NativeBardSinging.FindSong(state, NativeBardSong.Fascinate) is not { } active ||
            NativeBardSinging.FindSong(state, NativeBardSong.Suggestion) is not null) return new("fascination-required");
        var l = command.Listener;
        if (!Id(command.EventId) || command.EventId == active.InitiationEventId ||
            !Id(command.SuggestionId) || !command.ActionAvailable || !command.CanSing ||
            !command.ContinuousVocalActivity || !command.NativeSuggestionEligible ||
            command.GameTimeSeconds < active.StartedAtSeconds || command.GameTimeSeconds > long.MaxValue - 60 ||
            command.BardTurn < active.LastMaintainedTurn || command.BardTurn - active.LastMaintainedTurn > 1 ||
            l is null || !active.FascinatedRecipients.Contains(l.RecipientId, StringComparer.Ordinal) ||
            !Id(l.SaveEventId) || l.SaveEventId == command.EventId || !l.Hears || !l.Attends ||
            l.DistanceFeet is < 0 or > 90 || l.ImmediateDanger || l.HostileAct)
            return new("suggestion-ineligible");
        if (!authority.AuthorizesSuggestion(source, state, command)) return new("unauthorized");
        // Resolving the extension ends the original maintained Fascinate
        // (including its other targets). No additional initiation is spent.
        if (l.WillSaveSucceeded) return NativeBardSinging.ReplaceSong(state, active, null);
        var next = new NativeMaintainedSong(active.InitiationEventId, NativeBardSong.Suggestion,
            command.GameTimeSeconds, command.GameTimeSeconds + 60, null, 1, null, [],
            command.BardTurn, new(l.RecipientId, command.SuggestionId), active.WaivedMaintenanceActions, active.RecipientScope);
        return NativeBardSinging.ReplaceSong(state, active, next);
    }

    public static NativeSongResult CompleteFreedom(NativeBardSingingSource source, NativeSingingState state,
        NativeFreedomCompletion command, INativeBardSingingAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (!NativeBardSinging.Technique(source, SongOfFreedomId, 6)) return new("technique-unavailable");
        if (!NativeBardSinging.ValidState(source, state, command.ExpectedRevision)) return new("stale-or-invalid-state");
        if (!NativeBardSinging.LayerEntitled(source, state) || NativeBardSinging.FindSong(state, NativeBardSong.SongOfFreedom) is not { Focus: { } focus,
            ExpiresAtSeconds: long expiry } active) return new("freedom-required");
        if (command.GameTimeSeconds < expiry) return new("performance-incomplete");
        var l = command.Listener;
        if (!Id(command.EventId) || command.EventId == active.InitiationEventId ||
            command.BardTurn < active.LastMaintainedTurn || !command.CanSing ||
            !command.ContinuousVocalActivity || !command.EligibleRemovableFearOrCharmEffect ||
            command.AlreadyAttemptedThisLongRest || command.SaveMode != NativeRollMode.Advantage ||
            command.EffectOccurrenceId != focus.SubjectId || command.LongRestEventId != focus.LongRestEventId ||
            focus.RecipientId == source.BardId || !Listener(l, focus.RecipientId, 30, false) ||
            !Id(l.SaveEventId) || l.SaveEventId == command.EventId ||
            l.WillSaveSucceeded != command.SaveSucceeded)
            return new("freedom-ineligible");
        if (!authority.AuthorizesFreedomCompletion(source, state, command)) return new("unauthorized");
        // Successful or failed save consumes this source/effect/generation's
        // attempt. The effect owner ends exactly this occurrence on success,
        // not all fear/charm effects, and commits the receipt with termination.
        return NativeBardSinging.ReplaceSong(state, active, null) with
        {
            FreedomAttempt = new(source.BardId, focus.RecipientId, focus.SubjectId,
                focus.LongRestEventId!, l.SaveEventId!, command.SaveSucceeded)
        };
    }
}
