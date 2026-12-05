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

    def test_blackpowder_firearms_use_shared_training_and_ammunition(self):
        catalog = json.loads((ROOT / "equipment-qualifications.json").read_text())
        types = {t["id"]: t for t in catalog["equipmentTypes"]}
        groups = {g["id"]: g for g in catalog["equipmentGroups"]}
        traits = {t["id"]: t for t in json.loads(
            (ROOT / "equipment-traits.json").read_text())}
        family = groups["equipment.group.weapon.family.black-powder-firearm"]
        self.assertIn("equipment.group.weapon.firearm", family["parentGroupIds"])
        self.assertEqual([{"traitId": "trait.equipment.rapid-reload",
                           "requiredTrainingLevel": 2}], family["traitGrants"])
        items = [item for path in (ROOT / "items").glob("*.json")
                 for item in json.loads(path.read_text())]
        ammunition = next(item for item in items
                          if item["id"] == "baseitem.firearm-bullet")
        self.assertEqual("ammunition", ammunition["inventoryCategory"])
        for slug in ("flintlock-pistol", "musket", "blunderbuss",
                     "blackpowder-pistol", "blackpowder-revolver",
                     "blackpowder-rifle"):
            with self.subTest(weapon=slug):
                weapon = types["equipment.weapon." + slug]
                self.assertIn(family["id"], weapon["groupIds"])
                self.assertIn("equipment.group.weapon.martial",
                              weapon["groupIds"])
                mastery = [g for g in weapon["traitGrants"]
                           if traits[g["traitId"]]["traitCategory"]
                           == "equipment-mastery"]
                self.assertEqual({3, 4}, {g["requiredTrainingLevel"]
                                         for g in mastery})
                self.assertEqual(2, len(mastery))
                ammo = weapon["ammunition"]
                self.assertNotIn("status", ammo)
                self.assertEqual(ammunition["id"], ammo["itemId"])
                self.assertEqual(1, ammo["perAttack"])
                reload = ammo["replenishment"]
                self.assertEqual("action", reload["cost"])
                self.assertGreaterEqual(reload["capacity"], ammo["perAttack"])
                self.assertGreaterEqual(reload["quantity"], 1)
                self.assertLessEqual(reload["quantity"], reload["capacity"])
                self.assertGreaterEqual(reload["minimumHands"], 1)
                self.assertGreater(weapon["sound"]["audibleDistanceFeet"], 0)
                self.assertTrue(any(item.get("equipmentTypeId") == weapon["id"]
                                    for item in items))

    def test_firearm_form_groups_and_resource_contract(self):
        catalog = json.loads((ROOT / "equipment-qualifications.json").read_text())
        groups = {g["id"]: g for g in catalog["equipmentGroups"]}
        items = {i["id"]: i for path in (ROOT / "items").glob("*.json")
                 for i in json.loads(path.read_text())}
        prefix = "equipment.group.weapon."
        firearms = prefix + "firearm"
        forms = {"handgun", "long-gun", "scattergun"}
        for form in forms:
            group = groups[prefix + form]
            self.assertEqual([firearms], group["parentGroupIds"])
            self.assertNotIn("traitGrants", group)
            self.assertNotIn("handlingPolicy", group)
        for weapon in catalog["equipmentTypes"]:
            memberships = set(weapon.get("groupIds", []))
            tech = memberships & {prefix + "family." + s for s in (
                "black-powder-firearm", "modern-firearm", "energy-weapon")}
            if not tech:
                continue
            with self.subTest(weapon=weapon["id"]):
                self.assertEqual(1, len(tech))
                self.assertEqual(1, len(memberships & {
                    prefix + "handgun", prefix + "long-gun"}))
                self.assertEqual(weapon["id"] in {
                    "equipment.weapon.blunderbuss", "equipment.weapon.shotgun"},
                    prefix + "scattergun" in memberships)
                for profile in weapon["attackProfiles"]:
                    self.assertNotIn("minimumHands", profile)
                ammo = weapon["ammunition"]
                reload = ammo["replenishment"]
                self.assertNotIn("status", ammo)
                self.assertEqual("ammunition", items[ammo["itemId"]]["inventoryCategory"])
                self.assertEqual(1, ammo["perAttack"])
                self.assertGreaterEqual(reload["capacity"], ammo["perAttack"])
                self.assertGreaterEqual(reload["quantity"], 1)
                self.assertLessEqual(reload["quantity"], reload["capacity"])
                self.assertEqual(2, reload["minimumHands"])
                if prefix + "family.black-powder-firearm" in tech:
                    self.assertEqual("baseitem.firearm-bullet", ammo["itemId"])
                    self.assertEqual("action", reload["cost"])
                elif prefix + "family.modern-firearm" in tech:
                    self.assertEqual("baseitem.modern-firearm-supply", ammo["itemId"])
                    self.assertEqual("object-interaction", reload["cost"])
                    self.assertGreater(weapon["sound"]["audibleDistanceFeet"], 0)
                elif weapon["id"] == "equipment.weapon.antimatter-rifle":
                    self.assertEqual("baseitem.antimatter-charge", ammo["itemId"])
                    self.assertEqual("action", reload["cost"])
                else:
                    self.assertEqual("baseitem.energy-charge", ammo["itemId"])
                    self.assertEqual("object-interaction", reload["cost"])
                if weapon["id"] == "equipment.weapon.blackpowder-pistol":
                    self.assertEqual(-2, weapon["bulk"])

    def test_approved_firearm_display_names_match_item_links(self):
        catalog = json.loads((ROOT / "equipment-qualifications.json").read_text())
        types = {t["id"]: t for t in catalog["equipmentTypes"]}
        standard = {item["equipmentTypeId"]: item for item in json.loads(
            (ROOT / "items/standard-weapon-shields.json").read_text())}
        expected = {
            "blackpowder-pistol": "Double-Barreled Pistol",
            "blackpowder-revolver": "Percussion Revolver",
            "blackpowder-rifle": "Long Rifle",
            "revolver": "Cartridge Revolver",
            "hunting-rifle": "Bolt-Action Rifle",
        }
        for slug, name in expected.items():
            with self.subTest(weapon=slug):
                type_id = "equipment.weapon." + slug
                self.assertEqual(name, types[type_id]["name"])
                self.assertEqual(name, standard[type_id]["name"])
                self.assertEqual("baseitem." + slug, standard[type_id]["id"])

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
