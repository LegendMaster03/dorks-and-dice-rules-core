namespace RulesCore.Mechanics;

public enum NativePhysicalContestKind { Grapple, EscapeArtist, Trip, Shove, BullRush, Drag, Reposition, Overrun }

/// <summary>Independently verified selected natural d20 and applicable
/// scoped modifiers, after any roll selection. OtherModifiers excludes
/// the explicit ability, BAB and relative-size terms below.</summary>
public sealed record NativePhysicalContestParticipant(string ActorId, string SizeId,
    int NaturalFace, int StrengthModifier, int DexterityModifier, int OtherModifiers,
    int? BaseAttackBonus = null, int? EscapeArtistTrainingModifier = null);

public sealed record NativePhysicalContestRequest(string EncounterId, string EventId, string SourceId,
    NativePhysicalContestKind Kind, NativePhysicalContestParticipant Initiator,
    NativePhysicalContestParticipant Opponent);

public interface INativePhysicalContestAuthority
{
    /// <summary>Verify exact source/procedure, actual participants and
    /// applicable sizes, all dice/roll modes and modifiers, actual BAB or
    /// skill training, and physical prerequisites. No permission to spend
    /// resources, apply effects, or replay a previously resolved event.</summary>
    bool Authorizes(NativePhysicalContestRequest request);
}

public sealed record NativePhysicalContestResult(string Status,
    int? InitiatorTotal = null, int? OpponentTotal = null,
    int? InitiatorSizeBonus = null, int? OpponentSizeBonus = null,
    long? Margin = null, bool? Succeeded = null, string? Reason = null);

/// <summary>Shared check arithmetic only, with procedure-specific size and
/// training terms. Does not establish a hold, perform contact attack,
/// authorize payment, or choose unresolved tie or physical eligibility rules.</summary>
public static class NativePhysicalContests
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static bool Valid(NativePhysicalContestParticipant? p, bool bab, bool escape) =>
        p is not null && Id(p.ActorId) && NativeCombatSize.Index(p.SizeId) is not null &&
        p.NaturalFace is >= 1 and <= 20 &&
        (bab ? p.BaseAttackBonus is >= 0 : p.BaseAttackBonus is null) &&
        (escape ? p.EscapeArtistTrainingModifier.HasValue : p.EscapeArtistTrainingModifier is null);

    public static NativePhysicalContestResult Resolve(NativePhysicalContestRequest r,
        INativePhysicalContestAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(authority);
        bool grapple = r.Kind == NativePhysicalContestKind.Grapple;
        bool escape = r.Kind == NativePhysicalContestKind.EscapeArtist;
        if (!Id(r.EncounterId) || !Id(r.EventId) || !Id(r.SourceId) || !Enum.IsDefined(r.Kind) ||
            !Valid(r.Initiator, grapple, escape) || !Valid(r.Opponent, grapple || escape, false) ||
            r.Initiator.ActorId == r.Opponent.ActorId)
            return new("invalid-input", Reason: "Exact contest participants, sizes, dice and applicable modifiers required.");
        if (!authority.Authorizes(r))
            return new("unauthorized", Reason: "The exact contest and its current evidence were not verified.");
        var a = r.Initiator; var b = r.Opponent;
        if (NativeCombatSize.Difference(a.SizeId, b.SizeId) is not int difference)
            return new("invalid-input", Reason: "Relative Size exceeds supported range.");
        long aBonus = escape ? 0 : Math.Max(0L, difference) * 4;
        long bBonus = Math.Max(0L, -(long)difference) * 4;
        if (aBonus > int.MaxValue || bBonus > int.MaxValue)
            return new("invalid-input", Reason: "Size bonus exceeds supported range.");
        int aSize = (int)aBonus;
        int bSize = (int)bBonus;
        long aTotal = (long)a.NaturalFace + (escape ? a.DexterityModifier : a.StrengthModifier) +
            (a.BaseAttackBonus ?? 0) + (a.EscapeArtistTrainingModifier ?? 0) + a.OtherModifiers + aSize;
        long bTotal = (long)b.NaturalFace + (r.Kind == NativePhysicalContestKind.Trip
            ? Math.Max(b.StrengthModifier, b.DexterityModifier) : b.StrengthModifier) +
            (b.BaseAttackBonus ?? 0) + b.OtherModifiers + bSize;
        if (aTotal is < int.MinValue or > int.MaxValue || bTotal is < int.MinValue or > int.MaxValue)
            return new("invalid-input", Reason: "Contest total exceeds supported range.");
        long margin = aTotal - bTotal;
        // Trip tie policy is still pending. Other named contests here
        // explicitly require the initiator to exceed the opposing total.
        if (margin == 0 && r.Kind == NativePhysicalContestKind.Trip)
            return new("adjudication-required", (int)aTotal, (int)bTotal, aSize, bSize, margin,
                Reason: "Trip tie policy is not finalized.");
        return new("resolved", (int)aTotal, (int)bTotal, aSize, bSize, margin, margin > 0);
    }

    /// <summary>Approved distance before actual path/terrain/movement limits.
    /// No distance grant for failure or for a different procedure.</summary>
    public static decimal? DisplacementAllowance(NativePhysicalContestKind kind, long margin)
    {
        if (kind is not (NativePhysicalContestKind.Shove or NativePhysicalContestKind.Reposition or
            NativePhysicalContestKind.BullRush or NativePhysicalContestKind.Drag) ||
            margin is < -4294967295L or > 4294967295L)
            return null;
        if (margin <= 0) return 0;
        return kind is NativePhysicalContestKind.Shove or NativePhysicalContestKind.Reposition
            ? 5 : 5 + 5 * (margin / 5);
    }

    public static decimal? GrappleMovementCost(string holderSize, string heldSize, decimal ordinaryCost)
    {
        if (NativeCombatSize.Difference(holderSize, heldSize) is not int difference ||
            ordinaryCost is < 0 or > 1_000_000m) return null;
        return ordinaryCost * (difference >= 2 ? 1 : 2);
    }

    /// <summary>Already verified Dexterity-based Tumble total and target
    /// Reflex modifier. No size or BAB contribution added here.</summary>
    public static NativePhysicalContestResult Tumble(int tumbleTotal, int reflexModifier)
    {
        long dc = 10L + reflexModifier;
        if (dc is < int.MinValue or > int.MaxValue)
            return new("invalid-input", Reason: "Tumble DC exceeds supported range.");
        long margin = tumbleTotal - dc;
        return new("resolved", tumbleTotal, (int)dc, Margin: margin, Succeeded: margin >= 0);
    }
}
