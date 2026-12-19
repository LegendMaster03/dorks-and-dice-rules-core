using RulesCore.Content;

namespace RulesCore.Mechanics;

public interface INativeGrapplerFeatAuthority : INativeRecipientFeatAcquisitionAuthority
{
    // Verify the actual encounter actor, the current exact hold and the
    // character that owns the receipt. The ordinary combat owner still
    // verifies and settles the attempt, contest, activity and displacement.
    bool AuthorizesGrapplerThrow(NativeRecipientFeatScope scope, NativeGrappleState state,
        NativeCombatActivityState activity, NativeGrappleCommand command, NativeGrappleHold hold);
}

public static class NativeGrapplerFeat
{
    public static NativeGrappleCapabilityGrant? LoadThrowCapability(NativeCatalogSnapshot catalog,
        NativeRecipientFeatScope scope, NativeGrappleState state, NativeCombatActivityState activity,
        NativeGrappleCommand command, INativeGrapplerFeatAuthority authority)
    {
        if (command.Operation != NativeGrappleOperation.Throw || command.SourceId != "feat.grappler" ||
            !NativeGrappleResolution.Valid(state) || !NativeCombatActivityResolution.Valid(activity) ||
            state.EncounterId != activity.EncounterId || command.ActorId != activity.ActorId ||
            command.ExpectedRevision != state.Revision || command.ExpectedActivityRevision != activity.Revision ||
            state.Holds.SingleOrDefault(h => h.Id == command.HoldId) is not { Weapon: null, LimbId: not null } hold ||
            hold.HolderId != command.ActorId || hold.HeldId != command.TargetId ||
            NativeRecipientFeatAcquisition.Restore(catalog, scope, authority).Restored is not { } restored)
            return null;
        var grants = restored.Scopes.SelectMany(s => s.Acquisitions).SelectMany(a => a.Grants)
            .Where(g => g.Identity.Acquisition.FeatureId == "feat.grappler" &&
                g.Identity.Acquisition.NonClass is { Kind: "feat" } && g.Identity.GrantId == "throw" &&
                g.Recipient == "character" && g.EffectKind == "grapple-capability" && g.EffectId == "throw" &&
                g.Persistence == "entitlement" && !g.Repeatable).ToArray();
        if (grants.Length != 1 || !authority.AuthorizesGrapplerThrow(scope, state, activity, command, hold))
            return null;
        return new(grants[0].Identity.Acquisition.NonClass!.OccurrenceId, state.EncounterId,
            command.ActorId, command.TargetId, command.SourceId, command.EventId, command.HoldId,
            command.Operation, state.Revision, activity.Revision);
    }
}
