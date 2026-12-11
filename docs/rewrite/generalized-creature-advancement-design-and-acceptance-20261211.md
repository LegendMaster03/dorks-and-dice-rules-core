# Generalized Creature Advancement — consolidated design and acceptance

Date: 2026-12-11. Repository: LegendMaster03/dorks-and-dice-rules-core.
Branch: feature/generalized-creature-advancement.
Original main: 6242271d4eea4021f768b67c47ca25c854a00218.
Mechanics checkpoint: bdbb405c099a2b3b55e078c0ab34b51632e5661a.

This is the consolidated controlling design and current acceptance inventory for this extension. The dated incremental reports remain historical implementation evidence; their earlier outstanding-work statements are not a current backlog. The [shared companion design](companion-system-design-and-integration-20261209.md) remains the base relationship contract. The [consumer addendum](generalized-creature-advancement-consumer-handoff-20261211.md) and [Chain handoff](generalized-creature-advancement-chain-handoff-20261211.md) describe the next workstreams, not new active class content.

**Disposition:** bounded generalized framework suitable for owner review. No production consumer readiness, merge approval, universal lifecycle policy or class-specific balance decision follows from Core validation. The mechanical checkpoint passed full CI; this documentation revision must also pass the branch workflow before final acceptance. The limitations below are explicit; the owner should assess whether a proposed first class application requires any of them before approving merge.

## 1. Approved mechanical foundation

| Decision | Implemented contract |
|---|---|
| D1 independent creature development | Advancement attaches to the durable individual occurrence, not a companion relationship, and is available to standalone individual owners. |
| D2 governed foundation | Authored selected foundation characteristics may be replaced under explicitly established governance, with provenance. |
| D3 existing individual | An ordinary individual's actual inherent development survives binding. No implicit replacement from class level or new relationship. |
| D4 governed creation | A dedicated explicit unused-occurrence creation; compound creation and relationship acquisition/replacement receive one atomic candidate. |
| D5 Hit Dice | Type, count and authored base HP gains are independent. Inherit faces only from unambiguous ordinary dice, or author them explicitly. |
| D6 capability distinction | Possession, availability, activity permission/payment and actual execution are separate. |
| D7 typed capabilities | Bounded mechanical operations address exact native capabilities, not source prose or arbitrary statistic strings. |
| D8 eligibility | Explicit definition, established-foundation or effective-projection reference point. |
| D9 acquisition and arithmetic reuse | Earned existing class/feat receipts, ordinary statistic/training/health/resource/casting/activity rules. |
| D10 peer sources | No primary source, priority order or implicit duplicate award; compatible terms compose, conflict fails closed. |
| D11 ownership | Detached candidates; existing authoritative owner loads, authorizes, checks revision and receipt, receives atomically. |
| D12 intrinsic/elective split | Authored intrinsic contributions support viability; explicit earned choices specialize. No universal creature level, XP, currency or progression table. |

The continuation's bounded retention disposition distinguishes established foundation from currently governing progression, historical acquisition from current applicability, and explicitly retained capability restrictions from dependent development. Suspension/retirement does not automatically undo an established foundation or restore a default Bestiary individual. The invoking system must authorize the actual outcome; the implemented retention operation is one supported outcome, not a universal narrative consequence. Alternative transformations or dependent gate dispositions need the applicable explicit procedure.

## 2. Canonical representation and projection

- NativeCreatureAdvancementEvidence includes exact NativeCreatureFoundationScope (owner, catalog identity/fingerprint, definition, individual occurrence, state revision), established mode, existing projection inputs, complete source list and verified current character histories where applicable. NativeCreatureAdvancementReadResult exposes resolved sources, actual projection, elective opportunities and synchronized dependency values. NativeCreatureProjector.ProjectOwnerLoadedAdvancement uses the owner-restored evidence; ordinary ProjectEffective is for ordinary individuals. Missing evidence on an actually governed individual is not permission to read it as ordinary.
- NativeCreatureFoundation composes authored replacement contributions for selected die pools, base abilities, BAB, PM, defenses, base saves and save proficiency. Unspecified fields retain ordinary inherent terms. Equivalent compatible peer replacements compose once, conflicts fail closed. Ordinary individuals reject replacement foundations; governed creation/transformation requires actual applicable foundation coverage.
- A definition's progression row is the entire current authored contribution at the highest applicable milestone, not all earlier rows added again. Intrinsic additions/minima/derived scores, extra HP, additional die pools, defense/statistic and training contributions, ordinary resources, attack capacity and capability rules compose through NativeEffectiveCreature and the existing recipient-aware and native mechanical calculators. Stable identity follows the authored benefit and actual individual, and a specific elective receipt when applicable.
- Character-class authority requires the exact earned acquisition authorizing the definition and actual class occurrence/level. Character-feature authority requires exact earned feature/feat and applies its feature milestone. Independent-creature authority is owned by the actual individual, with its state revision and authorized authored milestone. Synchronized-progression authority names an existing external source AND subject plus actual revision and value; no implicit mutation of that authority. Direct cross-character histories within one maintained roster are deliberately unsupported: use the explicit synchronized representation when appropriate.
- Equivalent peer bindings of the same nonrepeatable definition at the same selected row share its contribution with all provenance. Different rows of that definition or incompatible replacement terms are unresolved. Distinct definitions can compose. The same definition with elective opportunities is restricted to one binding per individual because there is no approved shared-choice allocation/ownership policy; this prevents duplicate opportunities without selecting a primary source. Multiple distinct compatible elective definitions are permitted.
- Eligibility uses NativeCompanionRelationships.Evaluate and typed facts at the authored reference point. Definition excludes development, established foundation excludes subsequent development, effective projection includes applicable contributions. Missing capability facts remain unknown. New ordinary-to-governed transformation also verifies prior established-foundation eligibility. A change that makes a binding ineligible is unresolved until the owner supplies a supported disposition.

## 3. Typed capability composition and execution

| Native capability | Supported progression | Existing receiving boundary |
|---|---|---|
| Natural attack | Availability, typed dice/reach/range changes on possessed capability | Contextual attack and projected progression, verified roll, damage settlement; actual anatomy/geometry and paid activity |
| Movement and sense | Availability and native speed/range | Existing movement/spatial and skill/observation owners; no invented locomotion mode |
| Damage defense | Availability and typed resistance/vulnerability/immunity/reduction terms | NativeCreatureDamageDefenses and ordinary typed damage/health |
| Innate magic | Availability of actual typed grant, exact grant scope | NativeCastingLifecycle and existing casting/payment/effect authority; at-will bounded profile |
| Originating damage rider | Availability and typed damage contribution | Existing ordinary/critical grouped damage |
| Save-dependent condition rider | Availability and exact save/condition evidence | NativeCreatureConditionRiderReceiving with ordinary health/condition transaction |
| Regeneration | Availability and authored amount, original start/end | NativeCreatureRegenerationReceiving and NativeCombatBoundaryExecution, existing recovery owner |
| Attack capacity | Noncumulative total or explicit cumulative count | NativeCombatActivityResolution.ResolveAttackCapacity; existing paid Attack sequence |

A gate opening does not manufacture an absent capability. Actual feature grants, anatomy, eligibility, target, conditions, timing, permission and payment must still be verified. Conflicting explicit gate/magnitude rules fail closed; elective options use the same typed capability composition, not a second effect vocabulary. A closed capability does not erase possession or automatically remove an unrelated entitlement. Completeness is category-specific; SourceCombat and other unconverted prose are evidence, not executable native input. Do not infer unsupported content from the absence of a capability.

Regeneration processes original logical boundaries (including Delay); destination start/end do not repeat recurrence. Positive-HP bounded healing only, exact owner-verified suppression history, no automatic stacking of several effective profiles. Ordinary Attack capacity extends slots within a paid Attack Action, not bonus actions, reactions, creature-specific Multiattack or autonomous permission. Cooperative attack/damage, magic, movement, skill, observation, protective response, command and boundary receiving use actual roster facts and the existing execution owners.

## 4. Elective development

NativeCreatureElectives validates authored opportunity ID, minimum milestone, permitted options, nonrepeatability and prerequisites. The exact individual/definition/binding/opportunity identity distinguishes choices. The owner supplies accepted events and consumed opportunities; new receipt captures selected option, acceptance revision and earned milestone. A choice is not implicitly acquired when a row becomes available. Acquisition and prerequisite history remain historical; contribution applies only while eligible. Current status distinguishes not-earned, unspent, selected, inactive, suspended and retired. A historical accepted choice is not another unspent opportunity on return.

Nonrepeatable options may use intrinsic typed additions/minima, training, defense, attack capacity, capability rules, ordinary additional Hit Dice or resource entitlements; they do not replace established foundation. Repeatable options are bounded to compatible additive effects without fixed replacements, persistent entitlement identities or capability gates. Entitlement pool identity is exact elective receipt rather than shared intrinsic pool ID. Explicit initial balance receiving is required. On downward milestone loss, ordinary balance-bearing elective choices retain exact unavailable balances keyed to the acquisition event; on return restore exactly those balances, not a fresh acquisition or refill. Inactive capability choices that require a gate disposition remain unresolved, as does combining independently parked elective balances with whole-source suspension.

## 5. Lifecycle and receiving semantics

| Operation | Supported behavior |
|---|---|
| Ordinary existing individual | Read inherent foundation and applicable additive/capability development, no silent replacement. |
| Governed Create | Owner verifies unused occurrence, actual authority, canonical foundation and explicit initial HP/dice/resources. |
| Transform | Explicit ordinary-to-governed same occurrence, standalone or maintained complete roster. Preserve actual health, spent replacement capacity, unrelated contributions and relationship. |
| Bind/Remove | Late already-earned character additive binding, independent additive changes, explicit synchronized additive binding change; no implicit nonadditive removal or erasure of choice receipts. |
| Suspend | Explicit character binding disposition, with optional exact frozen authored foundation and intrinsic capability rules; park removed additive balances. |
| Restore | Actual still-earned source with original binding and exact retained balance. Optional bounded same-identity capacity growth, with only explicit newly earned dice available. |
| Retire | Actual loss of character acquisition, active or suspended; preserve original occurrence, last earned milestone/revision, exact retained foundation/gates, parked balances and choice receipts. Retired source has no live authority. |
| Reestablish | Explicit owner-authorized restoration of exact reacquired character source on same individual, no implicit fresh binding, no refill. Owner retains historical retirement/application receipts. |
| Bond/dismiss/return/release/replace | Existing relationship lifecycle and individual state. Incoming/departing live dependent bindings require exact dispositions; retained historical sources travel with original individual, not successor. |
| Character milestone/feature change | Complete actual previous/current acquisition tracks and maintained individuals. Pure downward milestones can occur without lost feature; explicit losses and retained choice settlement. |
| Synchronized change | Actual monotonic external revisions, complete affected roster, consistent same-subject reads and all changed individuals in one candidate. Departing additive binding remains a checked dependency in its removal transaction. |

Default relationship capacity remains one maintained, one deployed, one per command unless explicit existing capacity grants apply; dismissal does not free maintenance. Bonded and ephemeral are relationship types, not species or development schedules. The invoked source declares access, eligibility, procedure and role. No source becomes primary. Physical identity and permanent training stay with the individual. Creation/replacement requires independent unused-identity evidence; no transfer of departing balances.

NativeCreatureEntitlementSettlement checks actual current maximum HP, exact Hit Die pool terms and ordinary resources, then calls NativeHealthResolution.ReceiveEntitlementChange and NativeResourceResolution.ReceiveEntitlementChange. Explicit new balances, bounded added dice increments and exact losses are required. Growth does not heal or refill; loss does not automatically defeat, revive or clamp. Temporary HP/mortality remain with ordinary health state. A pool conversion requires explicit owning procedure; no universal conversion formula. Resources and dice parked outside active projection are not spendable or rest-recoverable.

## 6. Acceptance matrix

Code evidence at the mechanics checkpoint is in NativeEffectiveCreatureTests and NativeCompanionCommandExecutionTests, plus the pre-existing shared regression suites. Status "validated" refers to Core owner-loaded planner tests, not production persistence.

| Assignment requirement | Status / representative evidence |
|---|---|
| Ordinary and governed actual Bestiary identities | Validated: RealNativeOwlAndWolfHaveNormalizedFactsWithoutCompanionMetadata; GovernedCreationUsesOrdinaryBestiaryAndRequiresUnusedOccurrenceAndBalances; ImportedImpProjectsGovernedFoundationButCreationRequiresNativeResourceCoverage. Imp source-statblock projection is not executable complete resource coverage. |
| Inherited type, statistical/defensive foundation, conflicts | Validated: GovernedCreationReplacesInnateDiceButPreservesCreatureIdentity; FoundationUsesSharedArithmeticAndPreservesIndividualAdditionalDice; EquivalentPeerFoundationSourcesComposeOnceAndConflictsDoNotFallBack; AuthoredCombatFoundationAndTrainingComposeThroughNativeCalculations. |
| Exact authority and eligibility | Validated: CanonicalClassAdvancementUsesEarnedTrackInsteadOfCallerSelectedLevel; FeatureAdvancementRequiresExactRestoredFeatRatherThanCatalogPresence; SynchronizedMilestonesSelectAuthoredRowsAndRetainPeerProvenance; AdvancementEligibilityKeepsDefinitionFoundationAndEffectiveFactsDistinct. |
| Standalone and maintained development | Validated: IndependentAdvancementSettlementRetainsSpentDiceAndBalancesAndRequiresExplicitDisposition; CharacterAdvancementReceivesRetainedSourceProgressionWithoutNewFeatureAndSettlesLoss; SynchronizedRosterReceivesEverySharedDependencyAndPreservesDistinctIndividualBalances. |
| Governed establishment, bonding and replacement | Validated: CompoundGovernedManifestationAndReplacementReceiveUnusedIdentityAndFinalEntitlementsAtomically; AlreadyEstablishedCharacterGovernedCreatureBondsWithExplicitRetainedSource; ExplicitTransformationOfExistingWolfPreservesIdentityHealthAndSpentDice; MaintainedWolfTransformationComposesExistingRecipientEntitlementsAndPreservesSpentState. |
| Source loss, suspension, return | Validated within bounded character-source dispositions: GovernedSourceSuspensionRetainsExactFoundationAndCapabilityRulesWithoutRefillingBalances (including retirement, release, independent elective, rebond and reestablishment); SuspendedAdditiveSourceRestoresOnlyRetainedAndNewlyEarnedCapacityAfterCharacterProgression; SynchronizedAdditiveBindingRequiresExplicitOperationAndRetainsDepartingRead; IndependentProgressionCannotSilentlyRemoveCapabilityRestriction. |
| Receipt and entitlement development | Validated: ElectiveEntitlementsUseDistinctPoolsAndExplicitInitialBalances; MaintainedCharacterAdvancingCreatureReceivesElectiveThroughFullRoster (including pure level loss and return); HistoricalStatisticalElectiveRemainsConsumedAcrossMilestoneLossAndReturn; ElectiveCapabilityDevelopmentUsesCanonicalIntrinsicCompositionAndExactReceipts. |
| Existing typed capability execution | Validated within authored categories: GovernedDamageDefensesReceiveThroughOrdinaryTypedDamageAndHealth; InnateSpellAvailabilityGovernsActualCastingAndRetainsDistinctGrantIdentity; OriginatingDamageRidersGovernOrdinaryAndCriticalProfileThroughExistingReceivers; SaveDependentConditionRiderReceivesExactRootAndHealthInOneExistingTransaction. |
| Complete command and cooperative execution | Validated: OwnerLoadedCommandReceivesExactAdvancementAttackCapacityAndExternalDependencies; IntrinsicAndElectiveAttackCapacityUseExistingPaidAttackSequenceAndExactOwnerReads; CoordinatedNaturalAttackUsesPaidActivityAndOrdinaryCombatRoll and PaidMagicalCooperationReceivesHealingAndIndividualSlotTogether (ordinary/synchronized variants, distinct external subjects). |
| Actual boundaries and roster receiving | Validated: GovernedRegenerationUsesOrdinaryHealthAndActualLogicalBoundaryWithoutRefreshingResources; GovernedRegenerationReceivesOriginalDelayBoundaryOnce (both initiative modes); MaintainedRegenerationComposesCanonicalRosterAndBoundaryDependenciesOnce. |
| Mixed roster and ordinary regression | Ordinary roster, synchronized multiple-individual roster, and advancement plus ordinary recipient grants exercised. Post-checkpoint regression extends SynchronizedRosterReceivesEverySharedDependencyAndPreservesDistinctIndividualBalances with a genuinely unadvanced third individual, requiring unchanged health/resources/entitlements and read-only individual revisions across synchronized advancement and binding acquisition/removal; final exact CI must verify this variant. |
| Missing/stale/conflicting/unauthorized evidence | Negative assertions throughout establishment, advancement, choice, entitlement, attack, casting, roster, boundary and lifecycle suites. |
| Durable consumers | Outside Core scope, not implemented/validated here. |

## 7. Bounded limits and scope classification

These are not all equivalent. The first group is a genuine general lifecycle limitation: if the first class application requires one of these transitions, extend the relevant existing receiver before relying on it. Do not silently substitute another policy.

- Nonadditive independent or synchronized source suspension/retirement, external retirement/reestablishment, governed-to-governed transformation, and synchronized transformation are not complete. Character-derived retained-source procedures cover the primary first-use case. Additive external binding and removal are supported.
- Whole-source retention of elective capability rules, milestone loss of elective capability gates, mixed inactive elective/whole-source parked balances, changed parked terms/shrinkage/replacement and reestablishment under a different acquisition identity require explicit disposition. A source with such unsupported combination fails closed. The supported retaining operation is not a general answer to removing dependent access. Exact same-identity growth is bounded and does not convert pools.
- Same-definition peer elective allocation remains intentionally withheld pending a precise shared opportunity ownership policy; different compatible definitions may contribute.
- Foundation replacement is intrinsic establishment, not an elective. Repeating a fixed replacement or entitlement is not supported. Typed limited-use innate payment, complex conditional/bypassed defenses, save-dependent damage, specialized movement, regeneration stacking/zero-HP recovery, fixed Multiattack sequences and additional actions/reactions are specialized mechanical integration work, not necessary for a generic schedule to exist. Use an existing owner when a future authored rule requires it.
- Complete source Bestiary conversion, new class-specific tables and eligibility, production persistence, universal XP or levels, Trainer/Sidekick and other class redesign are outside scope.

## 8. Architecture review

The branch diff inventory contains the advancement/foundation/capability/elective adapters, existing companion and native execution integration, test fixtures, historical reports and branch CI. It adds no active class or Bestiary data changes, production consumer service, HTTP authentication mechanism, persistence store or parallel combat engine. The review inspected actual canonical projection/settlement, receipt history, source transitions, establishment, roster and boundary receiving and representative actual tests; it is not exhaustive formal verification of all changed lines or every possible content combination.

Key corrections from the review: stable elective entitlement keys distinguish intrinsic and choice pools; history survives downward milestone/retirement; retired character provenance is not a live character dependency; no implicit nonadditive removal; complete external reads survive explicit binding removal; maintained transformation uses full roster entitlements rather than a second arithmetic path; command/boundary dependency composition rejects conflict and deduplicates matching reads. Health and resource arithmetic stays in their existing resolvers. Deterministic hashed occurrence/dependency IDs identify data; they are not security signatures. Same definition, same receipt or same pool must not imply a new award. Consumers must load complete authoritative evidence and must never convert missing evidence to ordinary projection or default balances.

No new permission/XP/resource/action budget was introduced. The code deliberately distinguishes a partial projection with known typed coverage from a ready-for-owner-commit candidate, and a candidate from an actual persisted transaction. Residual lifecycle limitations above remain explicit; no universal future policy was approved by this document.

## 9. Validation and readiness

Exact mechanics checkpoint: bdbb405c099a2b3b55e078c0ab34b51632e5661a.
[Workflow 48725728348](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/48725728348) completed successfully. Logs inspected: restore and Release build, 119 focused tests (included in Mechanics), 3,339 Mechanics, 230 Host, 826 Python, 4,395 total, 2,042 native records audited, strict audit and split validation passed; 62 warnings, zero errors. Original reviewed baseline had 4,381 passing tests and 62 warnings. Main remained at the pinned baseline; branch at this code checkpoint was 49 ahead / zero behind, 72 changed paths, 8,505 insertions / 195 deletions. Final documentation and any later correction require exact HEAD CI verification; no recursive self-SHA claim.

The generalized architecture is available for the next design work to evaluate on owner acceptance and merge. The Chain designer should use the [specific handoff](generalized-creature-advancement-chain-handoff-20261211.md), not infer a Warlock progression from fixture values. The actual consumer implementation remains a separate receiving workstream. No merge or deployment is authorized.
