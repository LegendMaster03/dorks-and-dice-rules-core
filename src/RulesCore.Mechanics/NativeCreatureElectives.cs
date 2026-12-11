using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

internal static class NativeAcquisitionReceiptHistory
{
    internal static bool ValidKeys(IReadOnlyList<string>? keys) => keys is { Count: <= 16384 } &&
        keys.All(NativeCreatureAdvancement.Id) && keys.Distinct(StringComparer.Ordinal).Count() == keys.Count;
    internal static bool Consumed(IReadOnlyList<string> events, IReadOnlyList<string> opportunities,
        string eventId, string opportunityId) => events.Contains(eventId, StringComparer.Ordinal) ||
        opportunities.Contains(opportunityId, StringComparer.Ordinal);
}

// Authored local opportunities persist independently of the selected
// intrinsic row. No universal creature level, XP or default choice.
internal sealed record NativeCreatureElectiveOpportunity(string Id, int MinimumMilestone, IReadOnlyList<string> OptionIds);
internal sealed record NativeCreatureElectiveOption(string Id, NativeCreatureAdvancementRow Contribution,
    bool Repeatable = false, IReadOnlyList<string>? PrerequisiteOptionIds = null);
public sealed record NativeCreatureElectiveReceipt(string EventId, string OpportunityId, string OptionId, long AcceptedRevision,
    int? AcceptedMilestone = null);
// Balance state, not a second acquisition receipt. Only the exact previously
// earned choice may restore these otherwise unavailable entitlements.
public sealed record NativeCreatureInactiveElective(string AcquisitionEventId,
    IReadOnlyList<NativeHitDiePool> HitDice, IReadOnlyList<NativeResource> Resources);
public sealed record NativeCreatureElectiveOpportunityState(string DefinitionId, string BindingOccurrenceId,
    string OpportunityId, string AuthoredOpportunityId, int MinimumMilestone, IReadOnlyList<string> OptionIds,
    string Status, string? SelectedOptionId = null);
internal sealed record NativeCreatureElectiveContribution(string DefinitionId, string BindingOccurrenceId,
    NativeCreatureElectiveReceipt Receipt, NativeCreatureAdvancementRow Contribution);
internal sealed record NativeCreatureElectiveResolution(IReadOnlyList<NativeCreatureElectiveOpportunityState> Opportunities,
    IReadOnlyList<NativeCreatureElectiveContribution> Contributions);

internal static class NativeCreatureElectives
{
    private static bool Id(string? id) => NativeCreatureAdvancement.Id(id);
    private static bool Keys(IReadOnlyList<string>? keys) => keys is { Count: > 0 and <= 100 } &&
        keys.All(Id) && keys.Distinct(StringComparer.Ordinal).Count() == keys.Count;

    internal static bool ValidDefinition(NativeCreatureAdvancementDefinition d, Func<NativeCreatureAdvancementRow,bool> validRow)
    {
        if (d.ElectiveOpportunities is null && d.ElectiveOptions is null) return true;
        if (d.ElectiveOpportunities is not { Count: > 0 and <= 100 } opportunities ||
            d.ElectiveOptions is not { Count: > 0 and <= 100 } options ||
            opportunities.Any(o => o is null || !Id(o.Id) || o.MinimumMilestone is < 1 or > 1000 || !Keys(o.OptionIds)) ||
            options.Any(o => o is null || !Id(o.Id) || o.Contribution is not { Milestone: 1 } c || !validRow(c) ||
                c.Foundation is not null ||
                (c.AbilityAdditions is null && c.AbilityMinimums is null && c.DerivedAbilityScores is null &&
                    c.AdditionalHitPoints == 0 && c.DefenseContributions is null && c.SkillProficiencies is null &&
                    c.SkillModifiers is null && c.CompetencyRanks is null && c.AttackCapacity is null && c.CapabilityRules is null &&
                    c.AdditionalHitDice is null && c.Resources is null) ||
                o.Repeatable && (c.AbilityMinimums is not null || c.DerivedAbilityScores is not null ||
                    c.DefenseContributions is not null || c.SkillProficiencies is not null || c.SkillModifiers is not null ||
                    c.AttackCapacity is not null || c.CapabilityRules is not null || c.AdditionalHitDice is not null || c.Resources is not null) ||
                o.PrerequisiteOptionIds is not null && !Keys(o.PrerequisiteOptionIds)) ||
            opportunities.Select(o => o.Id).Distinct(StringComparer.Ordinal).Count() != opportunities.Count ||
            options.Select(o => o.Id).Distinct(StringComparer.Ordinal).Count() != options.Count) return false;
        var ids = options.Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
        return opportunities.All(o => o.OptionIds.All(ids.Contains)) &&
            options.All(o => (o.PrerequisiteOptionIds ?? []).All(id => id != o.Id && ids.Contains(id)));
    }
    internal static bool SameReceipts(IReadOnlyList<NativeCreatureElectiveReceipt>? a, IReadOnlyList<NativeCreatureElectiveReceipt>? b) =>
        (a ?? []).Count == (b ?? []).Count && (a ?? []).ToHashSet().SetEquals(b ?? []);
    internal static bool RetainsReceipts(IReadOnlyList<NativeCreatureAdvancementSource>? before,
        IReadOnlyList<NativeCreatureAdvancementSource>? after)
    {
        if (before is null || after is null || before.Any(s => s is null) || after.Any(s => s is null)) return false;
        return before.Where(s => s.ElectiveReceipts is { Count: > 0 }).All(s => after.Any(n =>
            n.DefinitionId == s.DefinitionId && n.OccurrenceId == s.OccurrenceId && SameReceipts(s.ElectiveReceipts,n.ElectiveReceipts))) &&
            after.Where(s => s.ElectiveReceipts is { Count: > 0 }).All(s => before.Any(n =>
            n.DefinitionId == s.DefinitionId && n.OccurrenceId == s.OccurrenceId && SameReceipts(s.ElectiveReceipts,n.ElectiveReceipts)));
    }
    internal static bool SameInactive(NativeCreatureInactiveElective a, NativeCreatureInactiveElective b) =>
        a.AcquisitionEventId == b.AcquisitionEventId && a.HitDice is not null && b.HitDice is not null &&
        a.Resources is not null && b.Resources is not null &&
        a.HitDice.ToHashSet().SetEquals(b.HitDice) && a.Resources.ToHashSet().SetEquals(b.Resources);

    internal static bool SameInactive(IReadOnlyList<NativeCreatureInactiveElective>? a,
        IReadOnlyList<NativeCreatureInactiveElective>? b) =>
        (a ?? []).Count == (b ?? []).Count && (a ?? []).All(old => old is not null &&
            (b ?? []).Any(next => next is not null && SameInactive(old, next)));

    internal static bool RetainsInactive(IReadOnlyList<NativeCreatureAdvancementSource> prior,
        IReadOnlyList<NativeCreatureAdvancementSource> next) =>
        prior.Where(s => s.InactiveElectives is { Count: > 0 }).All(s => next.Any(n =>
            n.DefinitionId == s.DefinitionId && n.OccurrenceId == s.OccurrenceId &&
            SameInactive(s.InactiveElectives, n.InactiveElectives))) &&
        next.Where(s => s.InactiveElectives is { Count: > 0 }).All(s => prior.Any(n =>
            n.DefinitionId == s.DefinitionId && n.OccurrenceId == s.OccurrenceId &&
            SameInactive(s.InactiveElectives, n.InactiveElectives)));

    // Canonical projections already validate every parked pool's identity,
    // terms and applicability. Here verify the actual balance transfer
    // against the existing owner's health and resource snapshots, not an
    // arbitrary caller value. Ordinary settlement still receives loss/gain.
    internal static bool ReconcilesInactive(NativeCreatureAdvancementEvidence? prior,
        NativeCreatureAdvancementEvidence? next, NativeHealthState health, IReadOnlyList<NativeResource> resources,
        IReadOnlyDictionary<string, int>? newDice, IReadOnlyDictionary<string, int>? newResources)
    {
        var old = (prior?.Sources ?? []).SelectMany(s => s.InactiveElectives ?? []).ToDictionary(p => p.AcquisitionEventId);
        var later = (next?.Sources ?? []).SelectMany(s => s.InactiveElectives ?? []).ToDictionary(p => p.AcquisitionEventId);
        foreach (var (id, retained) in old)
        {
            if (later.TryGetValue(id, out var still))
            {
                if (!SameInactive(retained, still)) return false;
                continue;
            }
            if (!(next?.Sources ?? []).Any(s => (s.ElectiveReceipts ?? []).Any(r => r.EventId == id) &&
                    s.Suspension is null && s.Retirement is null) ||
                retained.HitDice.Any(p => newDice is null ||
                    !newDice.TryGetValue(p.Entitlement.OccurrenceId, out int balance) || balance != p.Remaining) ||
                retained.Resources.Any(p => newResources is null ||
                    !newResources.TryGetValue(p.Id, out int balance) || balance != p.Current))
                return false;
        }
        foreach (var (id, retained) in later.Where(p => !old.ContainsKey(p.Key)))
        {
            if (!(prior?.Sources ?? []).Any(s => (s.ElectiveReceipts ?? []).Any(r => r.EventId == id) &&
                    s.Suspension is null && s.Retirement is null) ||
                retained.HitDice.Any(p => !health.HitDice.Contains(p)) ||
                retained.Resources.Any(p => !resources.Contains(p))) return false;
        }
        return true;
    }

    internal static string OpportunityId(NativeCreatureFoundationScope scope, NativeCreatureAdvancementSource source, string id) =>
        "creature-choice:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new[] { scope.OccurrenceId, source.DefinitionId, source.OccurrenceId, id }))));

    internal static NativeCreatureElectiveResolution? Resolve(NativeCatalogSnapshot catalog, NativeCreatureFoundationScope scope,
        IReadOnlyList<NativeCreatureAdvancementSource> sources, IReadOnlyList<NativeCreatureResolvedAdvancement> resolved,
        int? inheritedFaces)
    {
        var states = new List<NativeCreatureElectiveOpportunityState>();
        var contributions = new List<NativeCreatureElectiveContribution>();
        var events = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            var def = NativeCreatureAdvancement.Read(catalog, source.DefinitionId);
            var progression = resolved.Single(s => s.OccurrenceId == source.OccurrenceId);
            if (def is null) return null;
            var receipts = source.ElectiveReceipts ?? [];
            if (receipts.Count > 100 || receipts.Any(r => r is null || !Id(r.EventId) || !Id(r.OpportunityId) ||
                !Id(r.OptionId) || r.EventId == r.OpportunityId || r.AcceptedRevision < 0 ||
                r.AcceptedRevision > scope.StateRevision || r.AcceptedMilestone is < 1 or > 1000 || !events.Add(r.EventId)) ||
                receipts.Select(r => r.OpportunityId).Distinct(StringComparer.Ordinal).Count() != receipts.Count) return null;
            var inactive = source.InactiveElectives ?? [];
            if (inactive.Count > 100 || inactive.Any(p => p is null || !Id(p.AcquisitionEventId) ||
                p.HitDice is null || p.Resources is null ||
                !receipts.Any(r => r.EventId == p.AcquisitionEventId)) ||
                inactive.Select(p => p.AcquisitionEventId).Distinct(StringComparer.Ordinal).Count() != inactive.Count ||
                inactive.Count != 0 && progression.Suspended) return null;
            if (def.ElectiveOpportunities is not { } opportunities)
            {
                if (receipts.Count != 0) return null;
                continue;
            }
            // No extra choices through equivalent peer bindings.
            if (sources.Count(s => s.DefinitionId == source.DefinitionId) != 1) return null;
            var options = def.ElectiveOptions!.ToDictionary(o => o.Id,StringComparer.Ordinal);
            var authored = opportunities.ToDictionary(o => OpportunityId(scope,source,o.Id),StringComparer.Ordinal);
            var used = new Dictionary<string,long>(StringComparer.Ordinal);
            foreach (var receipt in receipts.OrderBy(r => r.AcceptedRevision).ThenBy(r => r.EventId,StringComparer.Ordinal))
            {
                if (!authored.TryGetValue(receipt.OpportunityId,out var opportunity) ||
                    (receipt.AcceptedMilestone ?? (progression.Retirement?.LastEarnedMilestone ??
                        progression.CurrentMilestone)) < opportunity.MinimumMilestone ||
                    !opportunity.OptionIds.Contains(receipt.OptionId,StringComparer.Ordinal) ||
                    !options.TryGetValue(receipt.OptionId,out var option) ||
                    !option.Repeatable && used.ContainsKey(option.Id) ||
                    (option.PrerequisiteOptionIds ?? []).Any(id => !used.TryGetValue(id,out long prior) || prior >= receipt.AcceptedRevision))
                    return null;
                used.TryAdd(option.Id,receipt.AcceptedRevision);
                bool currentlyEarned = progression.CurrentMilestone >= opportunity.MinimumMilestone;
                // A historical receipt remains consumed. For an inactive
                // balance-bearing choice, require exact authored parked terms.
                // Whole-source suspension and capability disposition are
                // separate; do not implicitly unlock a capability restriction.
                var parked = inactive.SingleOrDefault(p => p.AcquisitionEventId == receipt.EventId);
                bool needsParking = !currentlyEarned && !progression.Suspended &&
                    (option.Contribution.AdditionalHitDice is not null || option.Contribution.Resources is not null);
                if ((parked is not null) != needsParking ||
                    !currentlyEarned && progression.Retirement is null && option.Contribution.CapabilityRules is not null ||
                    !currentlyEarned && progression.Suspended && progression.Retirement is null &&
                        (option.Contribution.AdditionalHitDice is not null || option.Contribution.Resources is not null))
                    return null;
                if (parked is not null)
                {
                    var expectedDice = NativeCreatureAdvancement.ElectiveDice(scope, source.DefinitionId, receipt,
                        option.Contribution, inheritedFaces);
                    var expectedResources = option.Contribution.Resources ?? [];
                    if (expectedDice is null || parked.HitDice.Count != expectedDice.Count ||
                        parked.Resources.Count != expectedResources.Count ||
                        parked.HitDice.Any(p => p is null || p.Entitlement is null ||
                            p.Remaining < 0 || p.Remaining > p.Entitlement.Maximum) ||
                        parked.Resources.Any(p => p is null || p.Current is not int balance || balance < 0 || balance > p.Maximum) ||
                        !expectedDice.ToHashSet().SetEquals(parked.HitDice.Select(p => p.Entitlement)) ||
                        !expectedResources.ToHashSet().SetEquals(parked.Resources.Select(p => p with { Current = null })))
                        return null;
                }
                if (currentlyEarned && !progression.Suspended)
                    contributions.Add(new(source.DefinitionId,source.OccurrenceId,receipt,option.Contribution));
            }
            foreach (var (id, opportunity) in authored)
            {
                var receipt = receipts.SingleOrDefault(r => r.OpportunityId == id);
                var status = progression.Retirement is not null ? "retired" :
                    progression.CurrentMilestone < opportunity.MinimumMilestone ? (receipt is null ? "not-earned" : "inactive") :
                    progression.Suspended ? "suspended" : receipt is null ? "unspent" : "selected";
                states.Add(new(source.DefinitionId,source.OccurrenceId,id,opportunity.Id,opportunity.MinimumMilestone,
                    opportunity.OptionIds,status,receipt?.OptionId));
            }
        }
        return new(states.AsReadOnly(),contributions.AsReadOnly());
    }

    internal static NativeCreatureAdvancementEvidence? Stage(NativeCatalogSnapshot catalog, NativeCreatureAdvancementEvidence current,
        NativeCreatureElectiveSelection selection, IReadOnlyList<string> acceptedEvents, IReadOnlyList<string> consumedOpportunities,
        out string status)
    {
        status = "unresolved-elective-history";
        if (selection is null || !Id(selection.EventId) || !Id(selection.OpportunityId) || !Id(selection.OptionId) ||
            !Id(selection.BindingOccurrenceId) || selection.EventId == selection.OpportunityId ||
            current.Scope.StateRevision is < 0 or >= long.MaxValue - 1 ||
            !NativeAcquisitionReceiptHistory.ValidKeys(acceptedEvents) || !NativeAcquisitionReceiptHistory.ValidKeys(consumedOpportunities)) return null;
        var before = NativeCreatureAdvancement.ProjectEvidence(catalog,current.Scope,current);
        if (before.Status != "partial" || before.ElectiveOpportunities is null ||
            current.Sources.SelectMany(s => s.ElectiveReceipts ?? []).Any(r =>
                !acceptedEvents.Contains(r.EventId,StringComparer.Ordinal) ||
                !consumedOpportunities.Contains(r.OpportunityId,StringComparer.Ordinal))) return null;
        status = "duplicate-acquisition";
        if (NativeAcquisitionReceiptHistory.Consumed(acceptedEvents,consumedOpportunities,selection.EventId,selection.OpportunityId)) return null;
        status = "ineligible";
        if (!before.ElectiveOpportunities.Any(o => o.BindingOccurrenceId == selection.BindingOccurrenceId &&
            o.OpportunityId == selection.OpportunityId && o.Status == "unspent" &&
            o.OptionIds.Contains(selection.OptionId,StringComparer.Ordinal))) return null;
        var revision = current.Scope.StateRevision + 1;
        var appliedSource = before.Sources?.SingleOrDefault(s => s.OccurrenceId == selection.BindingOccurrenceId);
        if (appliedSource is null || appliedSource.Suspended) return null;
        var receipt = new NativeCreatureElectiveReceipt(selection.EventId,selection.OpportunityId,selection.OptionId,revision,
            appliedSource.CurrentMilestone);
        var next = current with { Scope = current.Scope with { StateRevision = revision },
            Sources = current.Sources.Select(s =>
            {
                var updated = NativeCreatureAdvancement.Read(catalog, s.DefinitionId)?.Authority ==
                    NativeCreatureAdvancementAuthorityKind.IndependentCreature &&
                    s.Milestone is { } m && m.SubjectId == current.Scope.OccurrenceId &&
                    m.Revision == current.Scope.StateRevision ? s with { Milestone = m with { Revision = revision } } : s;
                return s.OccurrenceId == selection.BindingOccurrenceId ?
                    updated with { ElectiveReceipts = (updated.ElectiveReceipts ?? []).Append(receipt).ToArray() } : updated;
            }).ToArray() };
        if (NativeCreatureAdvancement.ProjectEvidence(catalog,next.Scope,next).Status != "partial") return null;
        status = "resolved";
        return next;
    }
}
