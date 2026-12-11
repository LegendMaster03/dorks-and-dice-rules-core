namespace RulesCore.Mechanics;

public enum NativeCompanionAdvancementBindingOperation { Bind, Remove, Suspend, Restore }

/// <summary>Owner-loaded explicit application/disposition of an already
/// earned additive source. No new class level or choice is acquired here.
/// Character evidence must match the actual current roster acquisitions.
/// The existing owner verifies binding history, applicability and costs.
/// Restoration receives exactly the previously retained unused balances.</summary>
public sealed record NativeCompanionAdvancementBindingRequest(string RulesetId, string Fingerprint,
    string EventId, long ExpectedCharacterRevision, long ExpectedRelationshipRevision,
    NativeCompanionIndividualRevision Individual, NativeCompanionAdvancementBindingOperation Operation,
    string BindingOccurrenceId, NativeCreatureAdvancementCharacterEvidence Character,
    NativeCreatureAdvancementSource? Source = null,
    NativeCompanionNewEntitlementBalances? NewBalances = null,
    NativeCompanionEntitlementLoss? Loss = null,
    IReadOnlyList<NativeCompanionIndividualRevision>? OtherIndividualRevisions = null,
    IReadOnlyList<NativeCompanionRecipientSelection>? Selections = null,
    bool RetainFoundationAndCapabilities = false);
