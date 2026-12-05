"""Native standard item identities link to approved type data without importing prices."""
import json
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1] / "data/rulesets/first-party-001/native"


class StandardWeaponShieldTests(unittest.TestCase):
    def test_each_approved_type_has_a_native_item_link(self):
        catalog = json.loads((ROOT / "equipment-qualifications.json").read_text())
        types = {t["id"]: t for t in catalog["equipmentTypes"]
                 if t["equipmentCategory"] in {"weapon", "shield"}}
        items = [item for path in (ROOT / "items").glob("*.json")
                 for item in json.loads(path.read_text())]
        linked = {item["equipmentTypeId"] for item in items
                  if item.get("equipmentTypeId") in types}
        self.assertEqual(set(types), linked)
        self.assertEqual(len(items), len({item["id"] for item in items}))

    def test_harpoon_ordinary_profiles_and_remote_tether_are_separate(self):
        catalog = json.loads((ROOT / "equipment-qualifications.json").read_text())
        harpoon = next(t for t in catalog["equipmentTypes"]
                       if t["id"] == "equipment.weapon.harpoon")
        self.assertEqual({"melee", "thrown"},
                         {p["delivery"] for p in harpoon["attackProfiles"]})
        self.assertEqual("pending", harpoon["remoteTetherStatus"])
        for profile in harpoon["attackProfiles"]:
            self.assertEqual({"count": 1, "sides": 8}, profile["dice"])
            self.assertEqual(["piercing"], profile["damageTypes"])

    def test_exceptional_weapons_have_complete_handheld_profiles(self):
        catalog = json.loads((ROOT / "equipment-qualifications.json").read_text())
        types = {t["id"]: t for t in catalog["equipmentTypes"]}
        items = {item["id"]: item for path in (ROOT / "items").glob("*.json")
                 for item in json.loads(path.read_text())}
        expected = {
            "scorpion": 3,
            "ballista": 4,
            "heavy-ballista": 5,
            "mangonel": 5,
            "onager": 5,
            "traction-trebuchet": 6,
            "counterweight-trebuchet": 8,
            "swivel-gun": 3,
            "falconet": 4,
            "field-cannon": 5,
            "naval-cannon": 6,
            "bombard": 7,
            "organ-gun": 5,
            "black-powder-mortar": 5,
            "heavy-machine-gun": 2,
            "autocannon": 4,
            "artillery-cannon": 6,
            "laser-cannon": 4,
            "antimatter-cannon": 5,
            "battering-ram": 4
        }
        for slug, bulk in expected.items():
            with self.subTest(weapon=slug):
                t = types["equipment.weapon." + slug]
                self.assertEqual(bulk, t["bulk"])
                self.assertNotIn("specialProcedureStatus", t)
                self.assertNotIn("operationRequirements", t)
                self.assertEqual("weapon", t["equipmentCategory"])
                self.assertGreater(t["weight"], 0)
                self.assertEqual("selected-for-playtest", t["rulesStatus"])
                profile, = t["attackProfiles"]
                self.assertGreater(profile["dice"]["count"], 0)
                if profile["delivery"] == "projectile":
                    a = t["ammunition"]
                    self.assertNotIn("status", a)
                    self.assertEqual("ammunition", items[a["itemId"]]["inventoryCategory"])
                    self.assertGreaterEqual(a["replenishment"]["capacity"], a["perAttack"])
                    self.assertGreaterEqual(a["replenishment"]["quantity"], a["perAttack"])
                    self.assertGreaterEqual(profile["rangeFeet"]["maximum"], profile["rangeFeet"]["normal"])
                else:
                    self.assertEqual("melee", profile["delivery"])

    def test_native_standard_item_facts_match_approved_type(self):
        catalog = json.loads((ROOT / "equipment-qualifications.json").read_text())
        types = {t["id"]: t for t in catalog["equipmentTypes"]}
        standard = json.loads((ROOT / "items/standard-weapon-shields.json").read_text())
        for item in standard:
            with self.subTest(item=item["id"]):
                source = types[item["equipmentTypeId"]]
                self.assertEqual(source["name"], item["name"])
                self.assertEqual(source["equipmentCategory"], item["inventoryCategory"])
                self.assertEqual(source["weight"], item["weight"])
                self.assertEqual("lb", item["weightUnit"])
                self.assertEqual(source["id"], item["sourceReference"])
                self.assertFalse(item["requiresAttunement"])
                self.assertNotIn("valueCopper", item)
                self.assertNotIn("srdReferences", item)


if __name__ == "__main__":
    unittest.main()
