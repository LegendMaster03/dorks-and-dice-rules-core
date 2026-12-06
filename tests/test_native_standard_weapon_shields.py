"""Native standard item identities link to approved type data without importing prices."""
import json
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1] / "data/rulesets/first-party-001/native"


# Ordinary firearm authoring scope. Exceptional-Bulk types have their own
# catalog and operation tests; shared technological ancestry is intentional.
ORDINARY_FIREARMS = {
    "equipment.weapon.flintlock-pistol",
    "equipment.weapon.musket",
    "equipment.weapon.blunderbuss",
    "equipment.weapon.blackpowder-pistol",
    "equipment.weapon.blackpowder-revolver",
    "equipment.weapon.blackpowder-rifle",
    "equipment.weapon.revolver",
    "equipment.weapon.semiautomatic-pistol",
    "equipment.weapon.hunting-rifle",
    "equipment.weapon.automatic-rifle",
    "equipment.weapon.shotgun",
    "equipment.weapon.laser-pistol",
    "equipment.weapon.laser-rifle",
    "equipment.weapon.antimatter-rifle",
}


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
        self.assertTrue(ORDINARY_FIREARMS <= {w["id"] for w in catalog["equipmentTypes"]})
        for weapon in catalog["equipmentTypes"]:
            memberships = set(weapon.get("groupIds", []))
            if weapon["id"] not in ORDINARY_FIREARMS:
                continue
            tech = memberships & {prefix + "family." + s for s in (
                "black-powder-firearm", "modern-firearm", "energy-weapon")}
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

    def test_selected_new_masteries_retain_execution_and_balance_review_boundaries(self):
        traits = {t["id"]: t for t in json.loads(
            (ROOT / "equipment-traits.json").read_text())}
        for slug in ("concentrated-shot", "suppressive-shot"):
            with self.subTest(mastery=slug):
                trait = traits["trait.equipment." + slug]
                self.assertEqual("equipment-mastery", trait["traitCategory"])
                self.assertEqual(
                    "selected-for-playtest; shared-settlement-pending; balance-review-pending",
                    trait["status"])

    def test_firearm_progression_uses_exact_three_inherited_or_direct_ranks(self):
        catalog = json.loads((ROOT / "equipment-qualifications.json").read_text())
        traits = {t["id"]: t for t in json.loads(
            (ROOT / "equipment-traits.json").read_text())}
        groups = {g["id"]: g for g in catalog["equipmentGroups"]}
        def ancestors(ids):
            seen = set()
            pending = list(ids)
            while pending:
                group = pending.pop()
                if group not in seen:
                    seen.add(group)
                    pending.extend(groups[group].get("parentGroupIds", []))
            return seen
        expected = {
            "flintlock-pistol": ("rapid-reload", "focused-strike", "close-quarters-combat"),
            "musket": ("rapid-reload", "focused-strike", "concentrated-shot"),
            "blunderbuss": ("rapid-reload", "graze", "reeling-blow"),
            "blackpowder-pistol": ("rapid-reload", "quick-draw", "close-quarters-combat"),
            "blackpowder-revolver": ("rapid-reload", "vex", "hail-of-ammunition"),
            "blackpowder-rifle": ("rapid-reload", "slow", "piercing-shot"),
            "revolver": ("speed-loader", "focused-strike", "deadeye"),
            "semiautomatic-pistol": ("speed-loader", "vex", "hail-of-ammunition"),
            "hunting-rifle": ("distant-striker", "focused-strike", "concentrated-shot"),
            "automatic-rifle": ("speed-loader", "suppressive-shot", "hail-of-ammunition"),
            "shotgun": ("close-quarters-combat", "sap", "reeling-blow"),
            "laser-pistol": ("speed-loader", "focused-strike", "vex"),
            "laser-rifle": ("distant-striker", "deadeye", "piercing-shot"),
            "antimatter-rifle": ("focused-strike", "weak-spot", "vicious-strike"),
        }
        actual = {}
        for weapon in catalog["equipmentTypes"]:
            inherited = ancestors(weapon["groupIds"])
            if weapon["id"] not in ORDINARY_FIREARMS:
                continue
            self.assertIn("equipment.group.weapon.firearm", inherited)
            grants = list(weapon.get("traitGrants", []))
            for group in inherited:
                grants.extend(groups[group].get("traitGrants", []))
            mastery = sorted((g for g in grants if
                traits[g["traitId"]]["traitCategory"] == "equipment-mastery"),
                key=lambda g: g["requiredTrainingLevel"])
            with self.subTest(weapon=weapon["id"]):
                self.assertEqual([2, 3, 4], [g["requiredTrainingLevel"] for g in mastery])
                self.assertEqual(3, len({g["traitId"] for g in mastery}))
                actual[weapon["id"].removeprefix("equipment.weapon.")] = tuple(
                    g["traitId"].removeprefix("trait.equipment.") for g in mastery)
        self.assertEqual(expected, actual)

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
