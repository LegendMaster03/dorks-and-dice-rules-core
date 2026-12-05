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
