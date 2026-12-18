"""Every selected native monster preserves its reviewed source stat block."""
import json
from pathlib import Path
import unittest

ROOT=Path(__file__).resolve().parents[1]
NATIVE=ROOT / "data/rulesets/first-party-001/native/bestiary"
WORKING=ROOT / "data/rulesets/first-party-001/working/bestiary"
RELOCATIONS=ROOT / "docs/rewrite/bestiary-origin-relocations.json"
ROUTINE=ROOT / "tests/fixtures/routine-beast-cutover.json"


def retired_bestiary_ids():
    return {row["retiredBestiaryId"] for row in json.loads(RELOCATIONS.read_text())["entries"]}

# Only these explicitly promoted native facts may differ from the reviewed source.
# Compare every remaining field exactly; additions or changes to source evidence fail.
def assert_native_profile_preserved(test, selected, historical):
    profiles = {
        "monster.owl": ("size.tiny", 120, 0, 4, 1, 2, "1d4 - 1"),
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
    test.assertEqual(historical, selected)

class NativeBestiaryMirrorTests(unittest.TestCase):
    def test_every_native_monster_preserves_selected_definition(self):
        routine_data = json.loads(ROUTINE.read_text())
        routine = set(routine_data["converted"]) | set(routine_data["convertedOtherTypes"])
        for p in sorted(NATIVE.glob("*.json")):
            with self.subTest(monster=p.stem):
                selected=json.loads(p.read_text(encoding="utf-8"))
                if "entries" in selected:
                    # Authored progression records are not imported source mirrors.
                    self.assertFalse((WORKING / p.name).exists())
                    self.assertTrue(selected["entries"])
                    for entry in selected["entries"]:
                        self.assertEqual("monster", entry["kind"])
                        self.assertTrue(entry["definition"]["progressionId"])
                    continue
                if selected["id"] in routine | {"monster.wolf", "monster.frog", "monster.badger"}:
                    key = selected["id"].removeprefix("monster.")
                    self.assertEqual("creature-progression." + key, selected["definition"]["progressionId"])
                    self.assertEqual(key, selected["definition"]["defaultPresetId"])
                    self.assertNotIn("nativeEffectiveProfile", selected["definition"])
                    continue
                historical=json.loads((WORKING/p.name).read_text(encoding="utf-8"))
                self.assertEqual("retained-native-definition",historical.pop("baselineStatus"))
                historical["statBlockFoundationId"]="rule.monster-statblock-foundation"
                assert_native_profile_preserved(self, selected, historical)

    def test_every_selected_working_monster_was_promoted_and_aliases_not_duplicated(self):
        native_ids = {
            entry["id"]
            for path in NATIVE.glob("*.json")
            for document in [json.loads(path.read_text(encoding="utf-8"))]
            for entry in document.get("entries", [document])
        }
        historical_swarms = json.loads((ROOT / "tests/fixtures/swarm-existing-roster.json").read_text())
        historical_npcs = json.loads((ROOT / "tests/fixtures/origin-npc-roster.json").read_text())
        npc_presets = json.loads((NATIVE.parent / "origin-npc-encounter-presets.json").read_text())["entries"]
        migrated_presets = {"npc-preset." + row["sourceId"].removeprefix("monster.") for row in historical_npcs}
        self.assertEqual(23, len(migrated_presets))
        self.assertEqual(migrated_presets, {row["id"] for row in npc_presets})
        self.assertTrue(all(row["kind"] == "originNpcPreset" for row in npc_presets))
        dragon_cutover = json.loads((ROOT / "tests/fixtures/dragon-in-band-cutover.json").read_text())
        self.assertEqual(30, len({row["sourceId"] for row in dragon_cutover}))
        self.assertEqual(30, len([row for row in dragon_cutover if row["disposition"] == "replaced"]))
        for row in dragon_cutover:
            self.assertIn(row["replacementId"], native_ids)
            self.assertEqual(row["disposition"] != "replaced", row["sourceId"] in native_ids)
        routine_cutover = json.loads(ROUTINE.read_text())
        for row in routine_cutover["retired"]:
            self.assertTrue(row["sourceId"].startswith("monster.giant-"))
            self.assertIn(row["replacementId"], routine_cutover["converted"])
            self.assertIn(row["replacementId"], native_ids)
        retired = (retired_bestiary_ids() | {row["sourceId"] for row in routine_cutover["retired"]} | {row["sourceId"] for row in historical_swarms}
                   | {row["sourceId"] for row in historical_npcs}
                   | {row["sourceId"] for row in dragon_cutover if row["disposition"] == "replaced"}
                   | {"monster.commoner", "monster.cultist", "monster.noble", "monster.dire-wolf",
                      "monster.giant-frog", "monster.giant-badger"})
        self.assertFalse(native_ids & retired, "Relocated IDs must not appear in the active Bestiary")
        for source_path in sorted(WORKING.glob("*.json")):
            source = json.loads(source_path.read_text(encoding="utf-8"))
            status = source.get("baselineStatus")
            with self.subTest(monster=source_path.stem):
                if source["id"] in retired:
                    self.assertEqual("retained-native-definition", status)
                    self.assertFalse((NATIVE/source_path.name).exists())
                elif status == "retained-native-definition":
                    self.assertTrue((NATIVE/source_path.name).is_file(),
                                    "Selected creature is missing from native")
                    self.assertIn(source["id"], native_ids)
                elif status == "native-identity-alias":
                    self.assertFalse((NATIVE/source_path.name).exists(),
                                     "Source identity alias must not create a duplicate monster")
                    # Working aliases are archival evidence, not runtime redirects.
                    self.assertIn(source["aliasOf"], native_ids | retired)
                else:
                    self.assertFalse((NATIVE/source_path.name).exists(),
                                     "Unreconciled source candidate became authoritative")

    def test_relocations_preserve_source_and_record_future_destinations(self):
        rows = json.loads(RELOCATIONS.read_text(encoding="utf-8"))["entries"]
        self.assertTrue(rows)
        self.assertEqual(len(rows), len(retired_bestiary_ids()))
        manifest = json.loads((ROOT / "data/reference/srd/native-coverage-manifest.json").read_text())
        manifest_by_id = {row["nativeId"]: row for row in manifest["coverage"]}
        for row in rows:
            identity = row["retiredBestiaryId"]
            with self.subTest(monster=identity):
                self.assertEqual(manifest_by_id[identity]["path"], row["preservedSourcePath"])
                source = ROOT / row["preservedSourcePath"]
                self.assertEqual(WORKING, source.parent)
                self.assertEqual(NATIVE / source.name, ROOT / row["formerNativePath"])
                evidence = json.loads(source.read_text(encoding="utf-8"))
                self.assertEqual(identity, evidence["id"])
                self.assertEqual(row["name"], evidence["name"])
                self.assertTrue(row["destination"].strip())
                self.assertTrue(row["plan"].strip())
        origins = NATIVE.parent / "origination/biological/species"
        for path, identity in (
            (origins / "base/orc.json", "species.orc"),
            (origins / "ancestry/elf/drow.json", "ancestry.elf.drow"),
        ):
            self.assertEqual(identity, json.loads(path.read_text(encoding="utf-8"))["id"])


if __name__=="__main__":
    unittest.main()
