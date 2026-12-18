namespace RulesCore.Mechanics;

/// <summary>Explicitly granted per-combatant allowance. The encounter owner
/// initializes it from verified content, not a client-selected budget.</summary>
public sealed record NativeLegendaryActionPool(int Capacity, int Remaining,
    NativeEffectBoundary? LastUsedWindow = null);

/// <summary>A proposed cost and another combatant's logical End boundary.
/// Neither the proposal nor the presence of a budget grants an activity.</summary>
public sealed record NativeLegendaryActionSpend(int Cost, NativeEffectBoundary Window);

public interface INativeLegendaryActionAuthority : INativeCombatActivityAuthority
{
    /// <summary>Verify the actor's owned source, exact authored cost, eligibility
    /// (including conditions), and that this other combatant's End boundary
    /// is the current open window in this encounter. With Block Initiative use
    /// actual logical turn boundaries, not a fabricated extra turn. Verify
    /// occurrence non-replay and commit the spend, receipt and effects together.</summary>
    bool AuthorizesLegendaryAction(NativeCombatActivityState state,
        NativeCombatActivityCommand command, NativeLegendaryActionSpend spend);
}
