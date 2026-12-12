"""Regression checks for selected coherent native content in the evolving catalog.

This suite validates content identities and relationships; it does not execute
class mechanics, convert source editions, or authorize a release.
"""
import json
from copy import deepcopy
from collections import Counter
from pathlib import Path
import unittest

from tools.audit_native_baseline import top_level_records

ROOT = Path(__file__).resolve().parents[1]
PACKAGE = ROOT / "data/rulesets/first-party-001"
NATIVE = PACKAGE / "native"
WORKING = PACKAGE / "working"
MONSTERS = (
    "wolf", "baboon", "goblin-minion", "goblin-warrior", "goblin-boss",
    "hobgoblin-warrior", "hobgoblin-captain", "bugbear-stalker", "bugbear-warrior",
    "weretiger", "brown-bear", "tiger", "priest", "aboleth", "lich", "adult-red-dragon",
)
def read(path):
    return json.loads(path.read_text(encoding="utf-8"))


class NativeContentRegressionTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.catalog = {}
        cls.counts = Counter()
        for path in sorted(NATIVE.rglob("*.json")):
            for entry in top_level_records(read(path), path=path, native_root=NATIVE):
                identity = entry["id"]
                if identity in cls.catalog:
                    raise AssertionError(f"Duplicate native identity: {identity}")
                if entry.get("kind") == "metadata":
                    continue
                cls.catalog[identity] = entry
                cls.counts[entry["kind"]] += 1

    def test_inventory(self):
        # The catalog is actively authored; no total or category size is fixed.
        self.assertEqual(len(self.catalog), sum(self.counts.values()))
        for kind in ("condition", "leveled-condition", "rule", "ruleChapter",
                     "class", "classFeature", "monster", "monsterFamily"):
            with self.subTest(kind=kind):
                self.assertGreater(self.counts[kind], 0)
        for name in MONSTERS:
            self.assertIn("monster." + name, self.catalog)
        self.assertIn("class.warlock", self.catalog)

    def test_selected_monsters_preserve_stats_and_roles(self):
        for name in MONSTERS:
            with self.subTest(creature=name):
                selected = self.catalog["monster." + name]
                self.assertEqual("monster", selected["kind"])
                self.assertEqual("rule.monster-statblock-foundation",
                                 selected["statBlockFoundationId"])
                source = read(WORKING / "bestiary" / (name + ".json"))
                self.assertEqual("retained-native-definition", source.pop("baselineStatus"))
                selected_copy = deepcopy(selected)
                selected_copy.pop("statBlockFoundationId")
                if name == "wolf":
                    self.assertEqual({
                        "abilityScores": {
                            "strength": 14, "dexterity": 15, "constitution": 12,
                            "intelligence": 3, "wisdom": 12, "charisma": 6,
                        },
                        "movementSpeeds": {"walk": 40},
                        "sizeId": "size.medium",
                        "senses": {"sense.darkvision": 60},
                        "creatureTypeId": "creature-type.beast",
                        "challengeRating": 0.25,
                        "hitDice": [{"poolId": "innate", "sourceId": "monster.wolf", "faces": 8,
                                     "fixedCount": 2, "fixedBaseHitPoints": 9}],
                        "resources": [],
                    }, selected_copy["definition"].pop("nativeEffectiveProfile"))
                if "familyId" in source:
                    self.assertEqual([source.pop("familyId")], selected_copy.pop("parentFamilyIds"))
                    for key in ("size", "speed", "senses"):
                        self.assertNotIn(key, selected_copy["definition"])
                        source["definition"].pop(key)
                self.assertEqual(source, selected_copy)
                definition = selected["definition"]
                self.assertTrue(definition["ac"])
                self.assertGreater(definition["hp"]["average"], 0)
                self.assertIn("cr", definition)

    def test_monster_families_have_distinct_real_members(self):
        families = read(NATIVE / "monster-families.json")["monsterFamilies"]
        family_ids = {f["id"] for f in families}
        for family in families:
            self.assertEqual("monsterFamily", family["kind"])
            self.assertNotIn("memberIds", family)
            self.assertIsInstance(family["definition"], dict)
            self.assertTrue(set(family["parentFamilyIds"]) <= family_ids)
        for entry in self.catalog.values():
            if entry["kind"] != "monster":
                continue
            self.assertNotIn("familyId", entry)
            parents = entry.get("parentFamilyIds", [])
            self.assertEqual(len(parents), len(set(parents)))
            self.assertTrue(set(parents) <= family_ids)
        expected = {
            "goblin": {"monster.goblin-minion", "monster.goblin-warrior", "monster.goblin-boss"},
            "hobgoblin": {"monster.hobgoblin-warrior", "monster.hobgoblin-captain"},
            "bugbear": {"monster.bugbear-warrior", "monster.bugbear-stalker"},
        }
        for name, members in expected.items():
            ident = "monster-family." + name
            self.assertEqual(members, {
                e["id"] for e in self.catalog.values()
                if e["kind"] == "monster" and ident in e.get("parentFamilyIds", [])
            })
            family = self.catalog[ident]["definition"]
            for member in members:
                source = read(WORKING / "bestiary" / (member.removeprefix("monster.") + ".json"))["definition"]
                self.assertEqual({"S": "size.small", "M": "size.medium"}[source["size"][0]], family["sizeId"])
                self.assertEqual(source["speed"], family["movementSpeeds"])
                self.assertEqual(["Darkvision 60 ft."], source["senses"])
                self.assertEqual({"sense.darkvision": 60}, family["senses"])

    def test_no_staging_metadata_or_competing_variants_become_authoritative(self):
        for identity, entry in self.catalog.items():
            with self.subTest(identity=identity):
                self.assertNotIn("baselineStatus", entry)
                self.assertNotIn("candidateDefinitions", entry)
                self.assertNotIn("candidateSpecializations", entry)
        experiment = read(ROOT / "data/reference/experiments/warlock-modular-alpha-0.3.1.json")
        self.assertFalse(experiment["runtimeAuthority"])
        self.assertEqual(20, len(experiment["levels"]))
        self.assertEqual(1, experiment["levels"][0]["invocationsElectiveTotal"])
        self.assertEqual(12, experiment["levels"][-1]["invocationsElectiveTotal"])
        self.assertEqual("pending-native-reconciliation",
                         read(WORKING / "classes/base/warlock.json")["baselineStatus"])


if __name__ == "__main__":
    unittest.main()
