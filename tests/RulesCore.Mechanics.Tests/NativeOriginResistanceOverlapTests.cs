using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

/// <summary>
/// Real-catalog permanent resistance reconciliation. A same-damage overlap
/// cannot silently double-count percentages, duplicate whole traits or erase
/// unrelated saving-throw benefits and activation restrictions.
/// </summary>
public sealed class NativeOriginResistanceOverlapTests
{
    private static NativeCatalogSnapshot Catalog()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            var root = Path.Combine(current.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native",
                    "rules", "creature-origination.json")))
                return NativeCatalogLoader.Load(
                    NativeRulesetLayout.Resolve(root, "first-party-001"));
            current = current.Parent;
        }
        throw new InvalidOperationException("The native catalog is missing.");
    }

    private static NativeOriginContributor Parent(string id, string source) =>
        new(id, new(NativeOriginInputKind.BiologicalParent),
            new(NativeOriginSourceKind.Native, source));

    private static NativeOriginConstructionResult Evaluate(
        NativeOriginProposal proposal, INativeOriginAuthority? authority = null) =>
        new NativeOriginConstructionEngine(Catalog()).Evaluate(
            new(proposal, authority is null ? null : new("campaign", "resistance-test"),
                AutoManifestDirectDefaults: false), authority);

    private static NativeTableRuleDecision Decision(string id, string kind,
        string target, object outcome) =>
        new(id, new("dm", "verified-resistance"),
            new("campaign", "resistance-test"), new(kind, target),
            JsonSerializer.SerializeToElement(outcome));

    private sealed class TestAuthority : INativeOriginAuthority
    {
        public bool Authorizes(NativeTableRuleDecision d,
            NativeTableDecisionScope scope) =>
            scope.Kind == "campaign" && scope.Id == "resistance-test" &&
            d.Authority.ActorId == "dm" &&
            d.Authority.AuthorizationEvidenceId == "verified-resistance";

        public bool AuthorizesCatalogChoice(string catalog, string option,
            string evidence) => false;
    }

    private static (NativeOriginProposal Proposal, NativeOriginCandidate First,
        NativeOriginCandidate Second, IReadOnlyList<NativeTableRuleDecision> Permissions)
        Select(string donorA, string traitA, string donorB, string traitB)
    {
        var proposal = new NativeOriginProposal("two-resistances",
            NativeOriginIntent.Mixed,
            new("rule.creature-origination", "biological"),
            [Parent("a", donorA), Parent("b", donorB)], [], []);
        var candidates = Evaluate(proposal).EvaluatedProposal.Candidates;
        var a = Assert.Single(candidates, x => x.ContributorId == "a" &&
            x.Identity.MechanicalDefinitionId == traitA);
        var b = Assert.Single(candidates, x => x.ContributorId == "b" &&
            x.Identity.MechanicalDefinitionId == traitB);
        var physical = candidates.Where(x => x.ContributorId == "a" &&
            x.Identity.IntrinsicSlotId is "creatureType" or "size" or "walkingSpeedFeet")
            .ToArray();
        Assert.Equal(3, physical.Length);
        var selected = physical.Select((x, i) =>
            x.Identity.IntrinsicSlotId == "size" && x.OfferedValue is null
                ? new NativeOriginManifestation("physical-" + i, x.Id,
                    Choices: [new NativeOriginChoiceSelection("size", ["medium"])])
                : new NativeOriginManifestation("physical-" + i, x.Id,
                    SelectedValue: x.OfferedValue)).Concat(
            [
                new("first-resistance", a.Id),
                new("second-resistance", b.Id)
            ]).ToArray();
        var permits = new[]
        {
            Decision("permit-a", "candidate", a.Id, new { eligibility = "eligible" }),
            Decision("permit-b", "candidate", b.Id, new { eligibility = "eligible" })
        };
        return (proposal with
        {
            Manifestations = selected,
            TableDecisions = permits
        }, a, b, permits);
    }

    [Fact]
    public void DwarfAndAbyssalPoisonOverlapRequiresWholeTraitDisposition()
    {
        var (proposal, dwarf, tiefling, permits) = Select("species.dwarf",
            "trait.poison-resilience", "ancestry.tiefling.abyssal",
            "trait.damage-type-resistance");
        var unresolved = Evaluate(proposal, new TestAuthority());
        Assert.Equal(NativeOriginConstructionStatus.Unresolved, unresolved.Status);
        Assert.Contains(unresolved.Issues, x =>
            x.Code == "same-damage-resistance-reconciliation-required" &&
            x.Path == "poison");
        Assert.DoesNotContain(unresolved.Profile?.Underlying.InherentGrants ?? [], x =>
            x.Identity.MechanicalDefinitionId is
                "trait.poison-resilience" or
                "trait.damage-type-resistance");

        // The selected Dwarf option retains its full poison-resistance
        // *and* poison-saving-throw benefits. A type overlap does not
        // turn a composite authored trait into separate free fragments.
        var disposition = Decision("keep-dwarf", "relationship", "poison-overlap",
            new { action = "retain-first" });
        var result = Evaluate(proposal with
        {
            TableDecisions = permits.Append(disposition).ToArray(),
            Relationships =
            [
                new("poison-overlap", NativeOriginRelationshipKind.Substitution,
                    [dwarf.Id, tiefling.Id])
            ],
            Resolutions =
            [
                new("poison-overlap", NativeOriginResolutionAction.RetainFirst,
                    new(NativeOriginAdjudication.DmAuthorized,
                        TableDecisionId: disposition.Id))
            ]
        }, new TestAuthority());
        Assert.Equal(NativeOriginConstructionStatus.Authorized, result.Status);
        Assert.Equal(4, result.Profile!.Underlying.InherentGrants.Count);
        var inherited = Assert.Single(result.Profile.Underlying.InherentGrants,
            x => x.Identity.MechanicalDefinitionId ==
                "trait.poison-resilience");
        var value = inherited.EffectiveValue!.Value;
        Assert.Equal(50, value.GetProperty("damageResistance")
            .GetProperty("poison").GetInt32());
        Assert.Equal("poison-effects", value.GetProperty("savingThrows")
            .GetProperty("advantageAgainst")[0].GetString());
        Assert.DoesNotContain(result.Profile.Underlying.InherentGrants, x =>
            x.Identity.MechanicalDefinitionId ==
                "trait.damage-type-resistance");
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void TwoPermanentFireResistancesRequireExplicitDisposition()
    {
        var (proposal, infernal, goliath, decisions) = Select(
            "ancestry.tiefling.infernal",
            "trait.damage-type-resistance",
            "ancestry.goliath.fire", "trait.born-of-flame");
        var unresolved = Evaluate(proposal, new TestAuthority());
        Assert.Equal(NativeOriginConstructionStatus.Unresolved, unresolved.Status);
        Assert.Contains(unresolved.Issues, x =>
            x.Code == "same-damage-resistance-reconciliation-required" &&
            x.Path == "fire");

        var dm = Decision("keep-goliath", "relationship", "fire-overlap",
            new { action = "retain-second" });
        var result = Evaluate(proposal with
        {
            TableDecisions = decisions.Append(dm).ToArray(),
            Relationships =
            [
                new("fire-overlap", NativeOriginRelationshipKind.Substitution,
                    [infernal.Id, goliath.Id])
            ],
            Resolutions =
            [
                new("fire-overlap", NativeOriginResolutionAction.RetainSecond,
                    new(NativeOriginAdjudication.DmAuthorized, TableDecisionId: dm.Id))
            ]
        }, new TestAuthority());
        Assert.Equal(NativeOriginConstructionStatus.Authorized, result.Status);
        var resistance = Assert.Single(result.Profile!.Underlying.InherentGrants, x =>
            x.Identity.MechanicalDefinitionId == "trait.born-of-flame");
        Assert.Equal(50, resistance.EffectiveValue!.Value.GetProperty("damageResistance")
            .GetProperty("percent").GetInt32());
        Assert.DoesNotContain(result.Profile.Underlying.InherentGrants, x =>
            x.Identity.MechanicalDefinitionId ==
                "trait.damage-type-resistance");
    }

    [Fact]
    public void BoundDragonbornDamageTypeIsIncludedInResistanceOverlap()
    {
        var (proposal, dragonborn, infernal, _) = Select(
            "ancestry.dragonborn.red", "trait.damage-type-resistance",
            "ancestry.tiefling.infernal",
            "trait.damage-type-resistance");
        var result = Evaluate(proposal, new TestAuthority());
        Assert.Equal(NativeOriginConstructionStatus.Unresolved, result.Status);
        Assert.Contains(result.Issues, x =>
            x.Code == "shared-definition-reconciliation-required" &&
            x.Path == "trait.damage-type-resistance");
        Assert.Equal("fire", Assert.Single(result.EvaluatedProposal.Candidates, x =>
            x.Id == dragonborn.Id).OfferedParameters!["damageType"].GetString());
        Assert.Equal("fire", Assert.Single(result.EvaluatedProposal.Candidates, x =>
            x.Id == infernal.Id).OfferedParameters!["damageType"].GetString());
        Assert.Equal(dragonborn.Identity.MechanicalDefinitionId,
            infernal.Identity.MechanicalDefinitionId);
    }

    [Fact]
    public void DifferentDamageTypesAndTemporaryReactionDefenseRemainIndependent()
    {
        var (proposal, chthonic, goliath, _) = Select(
            "ancestry.tiefling.chthonic",
            "trait.damage-type-resistance",
            "ancestry.goliath.fire", "trait.born-of-flame");
        var distinct = Evaluate(proposal, new TestAuthority());
        Assert.Equal(NativeOriginConstructionStatus.Authorized, distinct.Status);
        Assert.Contains(distinct.Profile!.Underlying.InherentGrants,
            x => x.Identity.MechanicalDefinitionId == chthonic.Identity.MechanicalDefinitionId);
        Assert.Contains(distinct.Profile.Underlying.InherentGrants,
            x => x.Identity.MechanicalDefinitionId == goliath.Identity.MechanicalDefinitionId);
        Assert.DoesNotContain(distinct.Issues,
            x => x.Code == "same-damage-resistance-reconciliation-required");

        // Cloudy Escape has a reaction-scoped 50-percent defense but no
        // permanent type-based resistance. It does not compete with Fire.
        var (reactionProposal, fire, cloudy, _) = Select(
            "ancestry.tiefling.infernal",
            "trait.damage-type-resistance",
            "ancestry.goliath.cloud", "trait.cloudy-escape");
        var reaction = Evaluate(reactionProposal, new TestAuthority());
        Assert.Equal(NativeOriginConstructionStatus.Authorized, reaction.Status);
        Assert.Contains(reaction.Profile!.Underlying.InherentGrants,
            x => x.Identity.MechanicalDefinitionId == fire.Identity.MechanicalDefinitionId);
        Assert.Contains(reaction.Profile.Underlying.InherentGrants,
            x => x.Identity.MechanicalDefinitionId == cloudy.Identity.MechanicalDefinitionId);
        Assert.DoesNotContain(reaction.Issues,
            x => x.Code == "same-damage-resistance-reconciliation-required");
    }

    [Theory]
    [InlineData("ancestry.tiefling.abyssal", "poison")]
    [InlineData("ancestry.tiefling.chthonic", "necrotic")]
    [InlineData("ancestry.tiefling.infernal", "fire")]
    [InlineData("ancestry.dragonborn.red", "fire")]
    public void AncestriesBindOneCanonicalResistanceGeneToTheirOwnDamageType(
        string source, string damageType)
    {
        var proposal = new NativeOriginProposal("resistance-source-" + source,
            NativeOriginIntent.Mixed, new("rule.creature-origination", "biological"),
            [Parent("owner", source)], [], []);
        var offered = Evaluate(proposal).EvaluatedProposal.Candidates;
        var grant = Assert.Single(offered, x =>
            x.Identity.MechanicalDefinitionId == "trait.damage-type-resistance");
        Assert.Equal(damageType, grant.OfferedParameters!["damageType"].GetString());
        var value = grant.OfferedValue!.Value;
        Assert.Equal(50, value.GetProperty("damageResistance")
            .GetProperty("percent").GetInt32());
        Assert.Equal("nearest", value.GetProperty("originBindings")
            .GetProperty("damageType").GetProperty("lookup").GetString());
    }

    private sealed class ConfiguredDamageOwner(NativePersonalTraitDamageEvidence evidence)
        : INativePersonalTimedDamageDefenseAuthority, INativeTemporaryImmunityActivationAuthority,
        INativeOutgoingTraitDamageAuthority
    {
        public NativeOutgoingTraitDamageEvidence? Outgoing { get; set; }
        public bool RequireOutgoing { get; set; }
        public string? VerifiedOutgoingCharacterId { get; set; }
        public NativeOriginProfile? VerifiedOutgoingOrigin { get; set; }
        public bool RequiresOutgoingTraitDamage(NativeCatalogSnapshot catalog, NativeHealthState health,
            NativeVerifiedDamageRequest request) => RequireOutgoing;
        public NativeOutgoingTraitDamageEvidence? LoadOutgoingTraitDamage(NativeCatalogSnapshot catalog,
            NativeHealthState health, NativeVerifiedDamageRequest request) => Outgoing;
        public NativeTemporaryImmunityBasis? ImmunityBasis { get; set; }
        public NativeTimedDamageImmunity? CommittedImmunity { get; set; }
        public NativeTimedDamageDefenseRead? TimedRead { get; set; }
        public bool RequireTimedRead { get; set; }
        public bool AllowCommit { get; set; } = true;
        public HashSet<string> Claimed { get; } = [];
        public bool Authorizes(NativeCombatActivityState actor, NativeCombatActivityCommand command) => true;
        public bool Authorizes(NativeCombatEventState events, NativeCombatEventCommand command) => true;
        public bool Authorizes(NativeEffectTimingOccurrence occurrence, NativeEffectTimingObservation observation) =>
            occurrence == CommittedImmunity?.Timing;
        public NativeTemporaryImmunityBasis? LoadTemporaryImmunity(NativeCatalogSnapshot catalog,
            NativeCombatActivityState actor, NativeCombatEventState events, NativeTemporaryImmunityActivationRequest request) =>
            ImmunityBasis;
        public bool AuthorizesTemporaryImmunityActivation(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
            NativeCombatEventState events, NativeTemporaryImmunityActivationRequest request, NativeTemporaryImmunityBasis basis) =>
            basis == ImmunityBasis;
        public bool CanReceiveTemporaryImmunityAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
            NativeCombatEventState events, NativeTemporaryImmunityActivationRequest request, NativeTemporaryImmunityActivationPlan candidate) =>
            AllowCommit && candidate.Envelope!.NewReceiptIds.All(id => !Claimed.Contains(id));
        public bool RequiresTimedDamageDefense(NativeCatalogSnapshot catalog, NativeHealthState health,
            NativeVerifiedDamageRequest request) => RequireTimedRead;
        public NativeTimedDamageDefenseRead? LoadTimedDamageDefense(NativeCatalogSnapshot catalog,
            NativePersonalTraitDamageEvidence evidence) => TimedRead;
        public bool AuthorizesTimedDamageDefense(NativeCatalogSnapshot catalog, NativePersonalTraitDamageEvidence evidence,
            NativeTimedDamageDefenseRead read, NativeTimedDamageImmunityEvidence occurrence) =>
            read == TimedRead && occurrence.Occurrence == CommittedImmunity &&
            Claimed.Contains(occurrence.Occurrence.Timing.ActivationEventId);
        public NativeOriginProfile? VerifiedOrigin { get; set; }
        public string? VerifiedCharacterId { get; set; }
        public bool AuthorizesBaseline(string characterId, NativeOriginProfile profile) =>
            Baseline(characterId, profile) is { } expected &&
            JsonElement.DeepEquals(JsonSerializer.SerializeToElement(expected),
                JsonSerializer.SerializeToElement(profile));
        private NativeOriginProfile? Baseline(string characterId, NativeOriginProfile profile) =>
            characterId == VerifiedCharacterId ? VerifiedOrigin :
            characterId == VerifiedOutgoingCharacterId ? VerifiedOutgoingOrigin : null;
        public bool AuthorizesGrant(string characterId, NativeOriginProfile profile,
            NativeOriginEffectiveGrant grant) => AuthorizesBaseline(characterId, profile) &&
            Baseline(characterId, profile)!.Underlying.InherentGrants.Any(g =>
                JsonElement.DeepEquals(JsonSerializer.SerializeToElement(g),
                    JsonSerializer.SerializeToElement(grant)));
        public NativePersonalTraitDamageEvidence Current { get; set; } = evidence;
        public bool RequiresPersonalTraitDamage(NativeCatalogSnapshot catalog, NativeHealthState health,
            NativeVerifiedDamageRequest request) => true;
        public NativePersonalTraitDamageEvidence? LoadPersonalTraitDamage(NativeCatalogSnapshot catalog,
            NativeHealthState health, NativeVerifiedDamageRequest request) => Current;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeHealthState health,
            NativeVerifiedDamageRequest request) => true;
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeVerifiedCombatAttackRequest request) => true;
        public bool Authorizes(NativeHealthState health, NativeHealthCommand command) => true;
        public bool AuthorizesGroupedDamage(NativeCatalogSnapshot catalog, NativeHealthState health,
            NativeVerifiedDamageRequest request, NativeGroupedCombatDamageResult mitigation,
            NativeTypedCriticalResult? critical) => true;
    }

    [Theory]
    [InlineData("ancestry.dragonborn.red", "fire", "cold")]
    [InlineData("ancestry.dragonborn.white", "cold", "fire")]
    public void VerifiedDirectLineageResistanceReceivesActualGroupedDamage(string ancestry,
        string type, string otherType)
    {
        var catalog = Catalog();
        var origin = new NativeOriginConstructionEngine(catalog).Evaluate(
            new(new NativeOriginProposal("direct-" + ancestry, NativeOriginIntent.Direct,
                new("rule.creature-origination", "biological"), [], [], [], SelectedAncestryId: ancestry),
                AutoManifestDirectDefaults: true));
        Assert.Equal(NativeOriginConstructionStatus.Authorized, origin.Status);
        var selected = Assert.Single(origin.Profile!.Current.InherentGrants,
            g => g.Identity.MechanicalDefinitionId == "trait.damage-type-resistance");
        var configured = new NativePersonalConfiguredResistanceEvidence(origin, [selected.Id]);
        Assert.True(NativeConfiguredResistanceTrait.TryReadDirect(catalog, configured, out var bound));
        Assert.Equal(type, Assert.Single(bound).DamageTypeId);

        var character = Guid.NewGuid();
        var id = character.ToString("D");
        var projection = new NativeCharacterProjection(1, catalog.RulesetId, catalog.Fingerprint,
            "partial", new Dictionary<string, NativeNumeric>(), [], [], [], []);
        var health = new NativeHealthState(id, 3, 11, 10, new("temp", 2), false, false, []);
        var request = new NativeVerifiedDamageRequest("encounter", "configured-damage", "source", "actor",
            id, 3, catalog.RulesetId, catalog.Fingerprint, NativeDamageOriginKind.Other, 10,
            DamageGroups: [new(type, [8]), new(otherType, [2])]);
        var dependency = new NativeCombatExecutionRevision("character", id, 7, 7);
        var evidence = new NativePersonalTraitDamageEvidence(request, health, character, 7,
            projection, [], [dependency], configured);
        var owner = new ConfiguredDamageOwner(evidence);
        NativeVerifiedDamagePlan Receive() => NativeVerifiedCombatDamage.Plan(catalog, health, request, owner);
        var plan = Receive();
        Assert.Equal("resolved", plan.Status);
        Assert.Equal(6, plan.Mitigation!.FinalDamage);
        Assert.Equal(6, plan.Health!.State!.CurrentHitPoints);
        Assert.Equal(dependency, Assert.Single(plan.DefenseReadRevisions!));
        owner.Current = evidence with { ConfiguredResistance = configured with { ApplicableGrantIds = [] } };
        Assert.Equal(10, Receive().Mitigation!.FinalDamage);
        owner.Current = evidence with { ConfiguredResistance = configured with { ApplicableGrantIds = ["unknown"] } };
        Assert.Equal("personal-trait-defense-required", Receive().Status);

        // Alter both the stored grant and the saved offer. Fresh native
        // deconstruction must still reject the substituted damage type.
        var wrong = JsonSerializer.SerializeToElement(otherType);
        var configuration = origin.Profile.Current with {
            InherentGrants = origin.Profile.Current.InherentGrants.Select(g => g.Id == selected.Id
                ? g with { Parameters = new Dictionary<string, JsonElement> { ["damageType"] = wrong } } : g).ToArray()
        };
        var altered = origin with {
            Profile = origin.Profile with { Current = configuration, Underlying = configuration },
            EvaluatedProposal = origin.EvaluatedProposal with {
                Candidates = origin.EvaluatedProposal.Candidates.Select(c => selected.SourceCandidateIds.Contains(c.Id)
                    ? c with { OfferedParameters = new Dictionary<string, JsonElement> { ["damageType"] = wrong } } : c).ToArray()
            }
        };
        owner.Current = evidence with { ConfiguredResistance = configured with { Origin = altered } };
        Assert.Equal("personal-trait-defense-required", Receive().Status);
        owner.Current = evidence with { ReadRevisions = [] };
        Assert.Equal("personal-trait-defense-required", Receive().Status);
    }

    [Fact]
    public void CommittedMixedResistanceUsesExactSelectedLineageAndExistingDamageOwner()
    {
        var (proposal, _, _, _) = Select("ancestry.tiefling.chthonic",
            "trait.damage-type-resistance", "ancestry.goliath.fire", "trait.born-of-flame");
        var result = Evaluate(proposal, new TestAuthority());
        Assert.Equal(NativeOriginConstructionStatus.Authorized, result.Status);
        AssertCommittedDamage(result, "necrotic", "fire");
    }

    [Fact]
    public void CommittedRecombinedResistanceUsesAuthorizedParameterSourceNotRootLineage()
    {
        var (proposal, fire, necrotic, permits) = Select(
            "ancestry.tiefling.infernal", "trait.damage-type-resistance",
            "ancestry.tiefling.chthonic", "trait.damage-type-resistance");
        var values = new Dictionary<string, JsonElement> { ["damageType"] = necrotic.OfferedParameters!["damageType"] };
        var sources = new Dictionary<string, string> { ["damageType"] = necrotic.Id };
        var ruling = Decision("resistance-replacement", "relationship", "replace-resistance",
            new { action = "replace", resultCandidateId = fire.Id, parameters = values, parameterSources = sources });
        var result = Evaluate(proposal with
        {
            TableDecisions = permits.Append(ruling).ToArray(),
            Relationships = [new("replace-resistance", NativeOriginRelationshipKind.Substitution, [fire.Id, necrotic.Id])],
            Resolutions = [new("replace-resistance", NativeOriginResolutionAction.Replace,
                new(NativeOriginAdjudication.DmAuthorized, TableDecisionId: ruling.Id),
                fire.Id, values, sources)]
        }, new TestAuthority());
        Assert.True(result.Status == NativeOriginConstructionStatus.Authorized,
            string.Join("; ", result.Issues.Select(x => x.Code + ":" + x.Path)));
        var grant = Assert.Single(result.Profile!.Underlying.InherentGrants,
            g => g.Identity.MechanicalDefinitionId == "trait.damage-type-resistance");
        Assert.Equal(fire.Identity, grant.Identity);
        Assert.Equal(necrotic.Id, grant.ParameterSources!["damageType"]);
        AssertCommittedDamage(result, "necrotic", "fire");
    }

    private sealed class ParentAuthority(NativeOriginProfile parent) : INativeOriginManifestedContributorAuthority
    {
        public NativeOriginVerifiedManifestedContributor? ResolveCurrent(
            NativeOriginSourceReference source, NativeTableDecisionScope scope) =>
            source.Id == parent.Id && scope.Kind == "campaign" && scope.Id == "resistance-test"
                ? new(parent, "parent-revision-1") : null;
    }

    [Fact]
    public void CommittedInheritedResistanceNeedsNoLiveParentAtDamageTime()
    {
        var catalog = Catalog();
        var parent = new NativeOriginConstructionEngine(catalog).Evaluate(
            new(new NativeOriginProposal("parent-red", NativeOriginIntent.Direct,
                new("rule.creature-origination", "biological"), [], [], [],
                SelectedAncestryId: "ancestry.dragonborn.red"), AutoManifestDirectDefaults: true));
        Assert.Equal(NativeOriginConstructionStatus.Authorized, parent.Status);
        var proposal = new NativeOriginProposal("inherited-resistance", NativeOriginIntent.Mixed,
            new("rule.creature-origination", "biological"),
            [new("parent", new(NativeOriginInputKind.BiologicalParent),
                new(NativeOriginSourceKind.ManifestedProfile, parent.Profile!.Id))], [], []);
        var engine = new NativeOriginConstructionEngine(catalog);
        var authority = new ParentAuthority(parent.Profile!);
        NativeOriginConstructionResult EvaluateChild(NativeOriginProposal p) =>
            engine.Evaluate(new(p, new("campaign", "resistance-test"), AutoManifestDirectDefaults: false),
                manifestedContributorAuthority: authority);
        var offers = EvaluateChild(proposal).EvaluatedProposal.Candidates;
        var selected = offers.Where(x => x.Identity.IntrinsicSlotId is
            "creatureType" or "size" or "walkingSpeedFeet" ||
            x.Identity.MechanicalDefinitionId == "trait.damage-type-resistance").ToArray();
        Assert.Equal(4, selected.Length);
        var result = EvaluateChild(proposal with
        {
            Manifestations = selected.Select((c, i) => new NativeOriginManifestation("inherited-" + i,
                c.Id, SelectedValue: c.Identity.Kind == NativeOriginCharacteristicKind.Intrinsic
                    ? c.OfferedValue : null)).ToArray()
        });
        Assert.True(result.Status == NativeOriginConstructionStatus.Authorized,
            string.Join("; ", result.Issues.Select(x => x.Code + ":" + x.Path)));
        var grant = Assert.Single(result.Profile!.Underlying.InherentGrants,
            g => g.Identity.MechanicalDefinitionId == "trait.damage-type-resistance");
        Assert.Equal("parent-revision-1", Assert.Single(grant.InheritedFrom!).ContributorProfileRevision);
        AssertCommittedDamage(result, "fire", "cold");
    }

    private static void AssertCommittedDamage(NativeOriginConstructionResult origin, string type, string otherType)
    {
        var catalog = Catalog();
        var grant = Assert.Single(origin.Profile!.Current.InherentGrants,
            g => g.Identity.MechanicalDefinitionId == "trait.damage-type-resistance");
        var character = Guid.NewGuid();
        var id = character.ToString("D");
        var projection = new NativeCharacterProjection(1, catalog.RulesetId, catalog.Fingerprint,
            "partial", new Dictionary<string, NativeNumeric>(), [], [], [], []);
        var health = new NativeHealthState(id, 3, 11, 10, new("temp", 2), false, false, []);
        var request = new NativeVerifiedDamageRequest("encounter", "committed-damage", "source", "actor",
            id, 3, catalog.RulesetId, catalog.Fingerprint, NativeDamageOriginKind.Other, 10,
            DamageGroups: [new(type, [8]), new(otherType, [2])]);
        var dependency = new NativeCombatExecutionRevision("character", id, 7, 7);
        var configured = new NativePersonalConfiguredResistanceEvidence(origin, [grant.Id]);
        var evidence = new NativePersonalTraitDamageEvidence(request, health, character, 7,
            projection, [], [dependency], configured);
        var owner = new ConfiguredDamageOwner(evidence)
        {
            VerifiedCharacterId = id,
            VerifiedOrigin = origin.Profile
        };
        NativeVerifiedDamagePlan Receive() => NativeVerifiedCombatDamage.Plan(catalog, health, request, owner);
        var plan = Receive();
        Assert.Equal("resolved", plan.Status);
        Assert.Equal(6, plan.Mitigation!.FinalDamage);
        Assert.Equal(6, plan.Health!.State!.CurrentHitPoints);
        Assert.Equal(dependency, Assert.Single(plan.DefenseReadRevisions!));
        owner.Current = evidence with { ConfiguredResistance = configured with { ApplicableGrantIds = [] } };
        Assert.Equal(10, Receive().Mitigation!.FinalDamage);
        owner.Current = evidence with { ConfiguredResistance = configured with { ApplicableGrantIds = ["unknown"] } };
        Assert.Equal("personal-trait-defense-required", Receive().Status);

        // The exact committed grant is authority, not a caller's copied offer
        // or mutable reconstruction of an ancestor's past configuration.
        var wrong = JsonSerializer.SerializeToElement(otherType);
        var alteredConfig = origin.Profile.Current with {
            InherentGrants = origin.Profile.Current.InherentGrants.Select(g => g.Id == grant.Id
                ? g with { Parameters = new Dictionary<string, JsonElement> { ["damageType"] = wrong } } : g).ToArray()
        };
        var altered = origin with {
            Profile = origin.Profile with { Underlying = alteredConfig, Current = alteredConfig },
            EvaluatedProposal = origin.EvaluatedProposal with {
                Candidates = origin.EvaluatedProposal.Candidates.Select(c => grant.SourceCandidateIds.Contains(c.Id)
                    ? c with { OfferedParameters = new Dictionary<string, JsonElement> { ["damageType"] = wrong } } : c).ToArray()
            }
        };
        owner.Current = evidence with { ConfiguredResistance = configured with { Origin = altered } };
        Assert.Equal("personal-trait-defense-required", Receive().Status);
        // An authentic grant with an altered saved offer also fails.
        owner.Current = evidence with { ConfiguredResistance = configured with {
            Origin = origin with { EvaluatedProposal = altered.EvaluatedProposal } } };
        Assert.Equal("personal-trait-defense-required", Receive().Status);
        owner.Current = evidence;
        owner.VerifiedOrigin = null;
        Assert.Equal("personal-trait-defense-required", Receive().Status);
        owner.VerifiedOrigin = origin.Profile;
        owner.Current = evidence with { ReadRevisions = [] };
        Assert.Equal("personal-trait-defense-required", Receive().Status);
    }

    [Fact]
    public void FireAndNecroticAreVariantsOfOneGeneNotAutomaticDualExpression()
    {
        var (proposal, fire, necrotic, _) = Select(
            "ancestry.tiefling.infernal", "trait.damage-type-resistance",
            "ancestry.tiefling.chthonic", "trait.damage-type-resistance");
        Assert.NotEqual(fire.Id, necrotic.Id);
        Assert.Equal("fire", fire.OfferedParameters!["damageType"].GetString());
        Assert.Equal("necrotic", necrotic.OfferedParameters!["damageType"].GetString());
        var unresolved = Evaluate(proposal, new TestAuthority());
        Assert.Equal(NativeOriginConstructionStatus.Unresolved, unresolved.Status);
        Assert.Contains(unresolved.Issues, x =>
            x.Code == "shared-definition-reconciliation-required" &&
            x.Path == "trait.damage-type-resistance");
    }

    [Theory]
    [InlineData("ancestry.dragonborn.red", "fire", "cold")]
    [InlineData("ancestry.dragonborn.white", "cold", "fire")]
    public void PaidChromaticImmunityReplacesResistanceOnlyDuringActualOwnedDuration(
        string ancestry, string type, string otherType)
    {
        var catalog = Catalog();
        var origin = new NativeOriginConstructionEngine(catalog).Evaluate(
            new(new NativeOriginProposal("warding-" + ancestry, NativeOriginIntent.Direct,
                new("rule.creature-origination", "biological"), [], [], [], SelectedAncestryId: ancestry),
                AutoManifestDirectDefaults: true));
        Assert.Equal(NativeOriginConstructionStatus.Authorized, origin.Status);
        var grant = Assert.Single(origin.Profile!.Current.InherentGrants,
            g => g.Identity.MechanicalDefinitionId == "trait.temporary-damage-immunity");
        var resistance = Assert.Single(origin.Profile.Current.InherentGrants,
            g => g.Identity.MechanicalDefinitionId == "trait.damage-type-resistance");
        var character = Guid.NewGuid();
        var id = character.ToString("D");
        var projection = new NativeCharacterProjection(1, catalog.RulesetId, catalog.Fingerprint,
            "partial", new Dictionary<string, NativeNumeric> { ["advancement.total-level"] = new("resolved", 5) },
            [], [], [], []);
        var health = new NativeHealthState(id, 3, 20, 20, new("temp", 2), false, false, []);
        // Absolute immunity is the established +100 endpoint. It is not a
        // second additive resistance or a vulnerability-cancellable bonus.
        var damage = new NativeVerifiedDamageRequest("encounter", "damage-event", "attacker-source", "actor",
            id, 3, catalog.RulesetId, catalog.Fingerprint, NativeDamageOriginKind.Other, 10,
            DamageGroups: [new(type, [8], Vulnerabilities: [50]), new(otherType, [2])]);
        var dependency = new NativeCombatExecutionRevision("character", id, 7, 7);
        var configured = new NativePersonalConfiguredResistanceEvidence(origin, [resistance.Id]);
        var evidence = new NativePersonalTraitDamageEvidence(damage, health, character, 7,
            projection, [], [dependency], configured);
        var resource = new NativeResource("owned-warding-use", 1, 1, "long-rest");
        var basis = new NativeTemporaryImmunityBasis(character, 7, origin, projection,
            "resources", 8, resource, "effects", 9, [dependency]);
        var owner = new ConfiguredDamageOwner(evidence)
        {
            VerifiedCharacterId = id, VerifiedOrigin = origin.Profile, ImmunityBasis = basis,
            RequireTimedRead = true, TimedRead = new("effects", 9, [],
                [dependency, new("timed-effects", "effects", 9, 9)])
        };
        NativeVerifiedDamagePlan Receive() => NativeVerifiedCombatDamage.Plan(catalog, health, damage, owner);
        Assert.Equal(10, Receive().Mitigation!.FinalDamage); // passive only
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor",
            NativeActionBudgetExperiment.Independent).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), owner).State!;
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        events = NativeCombatEventResolution.Plan(events, new("open-ward", events.Revision, "encounter",
            NativeCombatEventOperation.Open, "ward", Opening: new("ward", "actor", grant.Id,
                NativeCombatEventKind.Activity, "ward-opening")), owner).State!;
        var request = new NativeTemporaryImmunityActivationRequest(
            new("ward", actor.Revision, "encounter", "actor", actor.TurnId, grant.Id,
                NativeCombatActivityKind.Action, NativeCombatPayment.PrimaryAction),
            new("resolve-ward", events.Revision, "encounter", NativeCombatEventOperation.Resolve,
                "ward", EvidenceId: "ward-resolved", Outcome: NativeCombatEventOutcome.Completed),
            "ward-occurrence", 100);
        NativeTemporaryImmunityActivationPlan Activate() =>
            NativeTemporaryDamageImmunity.PlanActivation(catalog, actor, events, request, owner);
        owner.ImmunityBasis = basis with { Projection = projection with
        {
            Values = new Dictionary<string, NativeNumeric> { ["advancement.total-level"] = new("resolved", 4) }
        }};
        Assert.Null(Activate().Occurrence);
        owner.ImmunityBasis = basis with { Resource = resource with { Current = 0 } };
        Assert.Equal("insufficient-resource", Activate().Status);
        owner.ImmunityBasis = basis;
        owner.AllowCommit = false;
        Assert.Null(Activate().Occurrence);
        owner.AllowCommit = true;
        var activated = Activate();
        Assert.True(activated.Status == "ready-for-owner-commit", activated.Status + ": " + activated.Reason);
        Assert.True(actor.PrimaryActionAvailable);
        Assert.False(activated.Activity!.PrimaryActionAvailable);
        Assert.Equal(NativeCombatEventPhase.After, activated.Events!.Stack[^1].Phase);
        Assert.Equal(0, activated.Resource!.Current);
        Assert.Equal(0, NativeResourceResolution.Recover(resource, 0, NativeRecoveryEvent.ShortRest).Current);
        Assert.Equal(1, NativeResourceResolution.Recover(resource, 0, NativeRecoveryEvent.LongRest).Current);
        var occurrence = activated.Occurrence!;
        Assert.Equal(type, occurrence.DamageTypeId);
        Assert.Equal(grant.Id, occurrence.GrantId);
        Assert.Contains(new NativeCombatExecutionRevision("resource", "resources", 8, 9), activated.Envelope!.Revisions);
        Assert.Contains(new NativeCombatExecutionRevision("timed-effects", "effects", 9, 10), activated.Envelope.Revisions);
        Assert.Contains(occurrence.Timing.Id, activated.Envelope.NewReceiptIds);
        // The staged occurrence is not active until received by its owner.
        var item = new NativeTimedDamageImmunityEvidence(occurrence, origin,
            new("encounter", damage.EventId, 159, []));
        var read = new NativeTimedDamageDefenseRead("effects", 10, [item],
            [dependency, new("timed-effects", "effects", 10, 10)]);
        owner.TimedRead = read;
        Assert.Equal("personal-trait-defense-required", Receive().Status);
        owner.CommittedImmunity = occurrence;
        owner.Claimed.UnionWith(activated.Envelope.NewReceiptIds);
        Assert.Null(Activate().Occurrence);
        var active = Receive();
        Assert.Equal("resolved", active.Status);
        Assert.Equal(2, active.Mitigation!.FinalDamage);
        Assert.Equal(20, active.Health!.State!.CurrentHitPoints);
        Assert.Equal(100, active.GroupedMitigation!.Groups!.Single(g => g.DamageTypeId == type).EffectivePercentage);
        Assert.Contains(new NativeCombatExecutionRevision("timed-effects", "effects", 10, 10), active.DefenseReadRevisions!);
        owner.TimedRead = read with { ApplicableOccurrences = [item with { Occurrence = occurrence with { DamageTypeId = otherType } }] };
        Assert.Equal("personal-trait-defense-required", Receive().Status);
        owner.TimedRead = read with { ReadRevisions = [dependency] };
        Assert.Equal("personal-trait-defense-required", Receive().Status);
        owner.TimedRead = read with { ReadRevisions = [dependency with { ExpectedRevision = 6, CandidateRevision = 6 },
            new("timed-effects", "effects", 10, 10)] };
        Assert.Equal("personal-trait-defense-required", Receive().Status);
        owner.TimedRead = null;
        Assert.Equal("personal-trait-defense-required", Receive().Status);
        // At the exact one-minute boundary the same timing evaluator used by
        // the existing scheduler terminates the occurrence. It no longer
        // contributes to damage even before the effect owner removes it.
        var expired = item with { Observation = item.Observation with { ElapsedWorldSeconds = 160 } };
        Assert.Equal("terminate", NativeEffectTiming.Evaluate(occurrence.Timing, expired.Observation, owner).Status);
        owner.TimedRead = read with { ApplicableOccurrences = [expired] };
        Assert.Equal(10, Receive().Mitigation!.FinalDamage);
        owner.TimedRead = read with { EffectRevision = 11, ApplicableOccurrences = [],
            ReadRevisions = [dependency, new("timed-effects", "effects", 11, 11)] };
        Assert.Equal(10, Receive().Mitigation!.FinalDamage);
        // Ordinary inherited resistance remains possessed; expiration is
        // neither loss of its grant nor replenishment of the spent use.
        Assert.Equal(50, resistance.EffectiveValue!.Value.GetProperty("damageResistance").GetProperty("percent").GetInt32());
        Assert.Equal(0, activated.Resource.Current);
    }


    [Theory]
    [InlineData(0, false, 8)]
    [InlineData(25, false, 8)]
    [InlineData(50, false, 6)]
    [InlineData(75, false, 4)]
    [InlineData(100, false, 0)]
    [InlineData(50, true, 0)]
    public void ActualPotentVenomModifiesOnlyOutgoingPoisonAfterTargetComposition(
        int resistance, bool immune, int expectedPoison)
    {
        var catalog = Catalog();
        var source = NativeOriginAbyssalPoisonPricingTests.Direct(catalog, "abyssal");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, source.Status);
        var venom = Assert.Single(source.Profile!.Underlying.InherentGrants,
            g => g.Identity.MechanicalDefinitionId == "trait.potent-venom");
        var target = NativeOriginAbyssalPoisonPricingTests.Direct(catalog, "abyssal");
        var targetResistance = Assert.Single(target.Profile!.Underlying.InherentGrants,
            g => g.Identity.MechanicalDefinitionId == "trait.damage-type-resistance");
        var character = Guid.NewGuid();
        var sourceCharacter = Guid.NewGuid();
        var id = character.ToString("D");
        var projection = new NativeCharacterProjection(1, catalog.RulesetId, catalog.Fingerprint,
            "partial", new Dictionary<string, NativeNumeric>(), [], [], [], []);
        var health = new NativeHealthState(id, 3, 20, 20, null, false, false, []);
        var damage = new NativeVerifiedDamageRequest("encounter", "poison-event", "actual-damage-source", "target",
            id, 3, catalog.RulesetId, catalog.Fingerprint, NativeDamageOriginKind.Other, 10,
            DamageGroups: [new("poison", [8], Resistances: [resistance], Immune: immune), new("fire", [2])]);
        var targetRead = new NativeCombatExecutionRevision("character", id, 7, 7);
        var sourceRead = new NativeCombatExecutionRevision("character", sourceCharacter.ToString("D"), 8, 8);
        // The owner explicitly withholds the target's native resistance in
        // this first matrix; external/other applicable defenses remain in
        // the exact verified grouped request.
        var configured = new NativePersonalConfiguredResistanceEvidence(target, []);
        var evidence = new NativePersonalTraitDamageEvidence(damage, health, character, 7, projection,
            [], [targetRead], configured);
        var outgoing = new NativeOutgoingTraitDamageEvidence(damage, health, "attacker", sourceCharacter, 8,
            source, [venom.Id], [sourceRead]);
        var owner = new ConfiguredDamageOwner(evidence)
        {
            VerifiedCharacterId = id, VerifiedOrigin = target.Profile,
            VerifiedOutgoingCharacterId = sourceCharacter.ToString("D"), VerifiedOutgoingOrigin = source.Profile,
            RequireOutgoing = true, Outgoing = outgoing
        };
        NativeVerifiedDamagePlan Receive() => NativeVerifiedCombatDamage.Plan(catalog, health, damage, owner);
        var actual = Receive();
        Assert.True(actual.Status == "resolved", actual.Status + ": " + actual.Reason);
        Assert.Equal(expectedPoison + 2, actual.Mitigation!.FinalDamage);
        Assert.Equal(18 - expectedPoison, actual.Health!.State!.CurrentHitPoints);
        Assert.Contains(targetRead, actual.DefenseReadRevisions!);
        Assert.Contains(sourceRead, actual.DefenseReadRevisions!);
        Assert.Equal(resistance, Assert.Single(damage.DamageGroups![0].Resistances!));
        // Native target resistance is composed before the outgoing effect.
        owner.Current = evidence with { ConfiguredResistance = configured with { ApplicableGrantIds = [targetResistance.Id] } };
        Assert.Equal(2 + (immune || resistance == 100 ? 0 : 8 * (100 - (Math.Max(50, resistance) - 25)) / 100),
            Receive().Mitigation!.FinalDamage);
        owner.Current = evidence;
        owner.Outgoing = outgoing with { ApplicableGrantIds = [] };
        Assert.Equal(2 + (immune ? 0 : 8 * (100 - resistance) / 100), Receive().Mitigation!.FinalDamage);
        owner.Outgoing = outgoing with { ApplicableGrantIds = [venom.Id, venom.Id] };
        Assert.Equal("outgoing-trait-damage-required", Receive().Status);
        owner.Outgoing = outgoing with { ReadRevisions = [] };
        Assert.Equal("outgoing-trait-damage-required", Receive().Status);
        owner.Outgoing = outgoing with { ReadRevisions = [sourceRead, targetRead with { ExpectedRevision = 6, CandidateRevision = 6 }] };
        Assert.Equal("outgoing-trait-damage-required", Receive().Status);
        owner.Outgoing = outgoing with { Request = damage with { EventId = "different-event" } };
        Assert.Equal("outgoing-trait-damage-required", Receive().Status);
        owner.Outgoing = outgoing;
        owner.VerifiedOutgoingOrigin = null;
        Assert.Equal("outgoing-trait-damage-required", Receive().Status);
        owner.VerifiedOutgoingOrigin = source.Profile;
        owner.Outgoing = null;
        Assert.Equal("outgoing-trait-damage-required", Receive().Status);

        // No change to existing vulnerability or flat DR. The same
        // source-qualified damage receiver works for an ordinary attack.
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "weapon-attack", "attacker", "target",
            "weapon", catalog.RulesetId, catalog.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [new("earned", 4)], NativeCombatAttackSourceKind.Weapon,
                5, 0, NativeCombatWeaponQualification.Proficient),
            18, null, NativeDefenseProfile.Normal, new Dictionary<string, int>());
        var attacked = damage with
        {
            SourceId = "weapon", Origin = NativeDamageOriginKind.Attack, Attack = attack,
            AttackDisposition = NativeDamageAttackDisposition.OrdinaryHit,
            DamageGroups = [new("poison", [8], Resistances: [50], Vulnerabilities: [25],
                TypeDamageReduction: [1]), new("fire", [2])]
        };
        owner.Current = evidence with { Request = attacked };
        owner.Outgoing = outgoing with { Request = attacked };
        var hit = NativeVerifiedCombatDamage.Plan(catalog, health, attacked, owner);
        Assert.True(hit.Status == "resolved", hit.Status + ": " + hit.Reason);
        Assert.Equal(9, hit.Mitigation!.FinalDamage);
        Assert.True(hit.Triggers!.SuccessfulHit);
        owner.Outgoing = owner.Outgoing with { ActorId = "not-the-attacker" };
        Assert.Equal("outgoing-trait-damage-required",
            NativeVerifiedCombatDamage.Plan(catalog, health, attacked, owner).Status);
        // An opaque signed percentage cannot establish the original
        // resistance/vulnerability split. It requires the actual breakdown.
        var opaque = damage with { DamageGroups = [new("poison", [8], SourceDefinedPercentage: 50), new("fire", [2])] };
        owner.Current = evidence with { Request = opaque };
        owner.Outgoing = outgoing with { Request = opaque };
        Assert.Equal("outgoing-trait-damage-required",
            NativeVerifiedCombatDamage.Plan(catalog, health, opaque, owner).Status);
    }

}
