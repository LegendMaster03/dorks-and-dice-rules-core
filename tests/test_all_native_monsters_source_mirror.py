"""Every selected native monster preserves its reviewed source stat block."""
import json
from pathlib import Path
import unittest

ROOT=Path(__file__).resolve().parents[1]
NATIVE=ROOT / "data/rulesets/first-party-001/native/bestiary"
WORKING=ROOT / "data/rulesets/first-party-001/working/bestiary"

# Only these explicitly promoted native facts may differ from the reviewed source.
# Compare every remaining field exactly; additions or changes to source evidence fail.
def assert_native_profile_preserved(test, selected, historical):
    profiles = {
        "monster.owl": ("size.tiny", 120, 0, 4, 1, 2, "1d4 - 1"),
        "monster.wolf": ("size.medium", 60, 0.25, 8, 2, 9, "2d8 + 2"),
    }
    if selected["id"] in profiles:
        size, darkvision, cr, faces, count, base_hp, source_formula = profiles[selected["id"]]
        definition = historical["definition"]
        expected = {
            "abilityScores": {name: definition[key] for name, key in (
                ("strength", "str"), ("dexterity", "dex"), ("constitution", "con"),
                ("intelligence", "int"), ("wisdom", "wis"), ("charisma", "cha"))},
            "movementSpeeds": definition["speed"],
            "sizeId": size,
            "senses": {"sense.darkvision": darkvision},
            "creatureTypeId": "creature-type.beast",
            "challengeRating": cr,
            "hitDice": [{"poolId": "innate", "sourceId": selected["id"], "faces": faces,
                         "fixedCount": count, "fixedBaseHitPoints": base_hp}],
            "resources": [],
        }
        test.assertEqual("beast", definition["type"])
        test.assertEqual(source_formula, definition["hp"]["formula"])
        test.assertEqual(definition["hp"]["average"], base_hp + ((definition["con"] - 10) // 2) * count)
        test.assertEqual(str(cr) if cr == 0 else "1/4", definition["cr"])
        test.assertIn(f"Darkvision {darkvision} ft.", definition["senses"])
        test.assertEqual({"size.tiny": ["T"], "size.medium": ["M"]}[size], definition["size"])
        test.assertEqual(expected, selected["definition"].pop("nativeEffectiveProfile"))
    if "familyId" in historical:
        test.assertEqual([historical.pop("familyId")], selected.pop("parentFamilyIds"))
        for key in ("size", "speed", "senses"):
            test.assertNotIn(key, selected["definition"])
            historical["definition"].pop(key)
    test.assertEqual(historical, selected)

class NativeBestiaryMirrorTests(unittest.TestCase):
    def test_every_native_monster_preserves_selected_definition(self):
        for p in sorted(NATIVE.glob("*.json")):
            with self.subTest(monster=p.stem):
                selected=json.loads(p.read_text(encoding="utf-8"))
                historical=json.loads((WORKING/p.name).read_text(encoding="utf-8"))
                self.assertEqual("retained-native-definition",historical.pop("baselineStatus"))
                historical["statBlockFoundationId"]="rule.monster-statblock-foundation"
                assert_native_profile_preserved(self, selected, historical)

    def test_every_selected_working_monster_was_promoted_and_aliases_not_duplicated(self):
        native_ids = {
            json.loads(path.read_text(encoding="utf-8"))["id"]
            for path in NATIVE.glob("*.json")
        }
        for source_path in sorted(WORKING.glob("*.json")):
            source = json.loads(source_path.read_text(encoding="utf-8"))
            status = source.get("baselineStatus")
            with self.subTest(monster=source_path.stem):
                if status == "retained-native-definition":
                    self.assertTrue((NATIVE/source_path.name).is_file(),
                                    "Selected creature is missing from native")
                    self.assertIn(source["id"], native_ids)
                elif status == "native-identity-alias":
                    self.assertFalse((NATIVE/source_path.name).exists(),
                                     "Source identity alias must not create a duplicate monster")
                    self.assertIn(source["aliasOf"], native_ids)
                else:
                    self.assertFalse((NATIVE/source_path.name).exists(),
                                     "Unreconciled source candidate became authoritative")

if __name__=="__main__":
    unittest.main()
