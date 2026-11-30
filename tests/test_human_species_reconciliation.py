"""Regression checks for approved first-pass Human Species content."""
from tools.native_origin_trait_projection import expand_species_traits
import json
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[1]
NATIVE = ROOT / "data/rulesets/first-party-001/native/origination/biological/species/base/human.json"
WORKING = ROOT / "data/rulesets/first-party-001/working/species/base/human.json"
MANIFEST = ROOT / "data/reference/srd/native-coverage-manifest.json"


def read(path):
    return expand_species_traits(json.loads(path.read_text(encoding="utf-8")), path)


class HumanSpeciesReconciliationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.human = read(NATIVE)
        cls.traits = {trait["id"]: trait for trait in cls.human["traits"]}

    def test_authoritative_identity_and_characteristics(self):
        human = self.human
        self.assertEqual("species.human", human["id"])
        self.assertEqual("species", human["kind"])
        self.assertEqual("selected-native", human["status"])
        self.assertTrue(human["selectable"])
        self.assertEqual("humanoid", human["creatureType"])
        self.assertEqual(30, human["walkingSpeedFeet"])
        self.assertEqual(["small", "medium"], human["sizeChoice"]["from"])
        self.assertNotIn("defaultUpbringing", human)
        self.assertNotIn("parent", human)
        self.assertNotIn("candidateDefinitions", human)
        self.assertFalse(WORKING.exists())

    def test_current_customization_benefits_are_cumulative(self):
        self.assertEqual({"skillful", "versatile", "adaptable-learning",
                          "human-determination"}, set(self.traits))
        determination = self.traits["human-determination"]
        self.assertEqual({"attack-roll", "ability-check", "saving-throw"},
                         set(determination["rollAdvantage"]["eligibleRollTypes"]))
        self.assertEqual("before-roll",
                         determination["rollAdvantage"]["declarationTiming"])
        self.assertEqual({"value": 1, "recharge": "short-or-long-rest"},
                         determination["uses"])
        skill = self.traits["skillful"]
        feat = self.traits["versatile"]
        self.assertEqual("skill-proficiency", skill["grantType"])
        self.assertEqual("any-native-skill", skill["chooseFrom"])
        self.assertEqual(1, skill["choiceCount"])
        self.assertEqual("feat-choice", feat["grantType"])
        self.assertEqual("origin", feat["featCategory"])
        self.assertEqual(1, feat["choiceCount"])

    def test_adaptable_learning_has_no_active_rank_schedule(self):
        trait = self.traits["adaptable-learning"]
        self.assertIn("retired", trait["description"])
        self.assertTrue(trait["retiredSkillRankBenefit"])
        self.assertNotIn("additionalRanksAtCharacterLevel1", trait)
        self.assertNotIn("additionalRanksPerSubsequentCharacterLevel", trait)
        self.assertNotIn("allocation", trait)
        self.assertNotIn("obeysNormalSkillRankLimits", trait)

    def test_source_coverage_is_promoted_without_dropping_evidence(self):
        manifest = read(MANIFEST)
        rows = [r for r in manifest["coverage"]
                if r["nativeId"] == "species.human"]
        self.assertEqual(1, len(rows))
        self.assertEqual("approved-native-reconciled", rows[0]["status"])
        self.assertEqual(
            "data/rulesets/first-party-001/native/origination/biological/species/base/human.json",
            rows[0]["path"])
        self.assertEqual(2, rows[0]["sourceRecords"])
        self.assertEqual(2, len(rows[0]["candidates"]))


if __name__ == "__main__":
    unittest.main()
