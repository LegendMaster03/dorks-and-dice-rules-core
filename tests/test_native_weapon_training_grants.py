"""Native weapon proficiency and mastery source-contract regressions.

These tests validate authored JSON against the same canonical weapon taxonomy
used by the shared equipment resolver. They do not authorize a character to
receive a source or execute Weapon Mastery combat effects.
"""
import json
import unittest
from pathlib import Path


NATIVE = (Path(__file__).resolve().parents[1]
          / "data/rulesets/first-party-001/native")


def read(relative):
    return json.loads((NATIVE / relative).read_text(encoding="utf-8"))


def iter_nodes(value):
    if isinstance(value, dict):
        yield value
        for child in value.values():
            yield from iter_nodes(child)
    elif isinstance(value, list):
        for child in value:
            yield from iter_nodes(child)


class WeaponTrainingSourceTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        catalog = read("equipment-qualifications.json")
        cls.types = {x["id"]: x for x in catalog["equipmentTypes"]}
        cls.groups = {x["id"]: x for x in catalog["equipmentGroups"]}
        cls.weapons = {
            k: v for k, v in cls.types.items()
            if v["equipmentCategory"] == "weapon"
        }
        # Scan every currently authored native Class, Class feature and
        # Origin; no fixed expected file count in a developing ruleset.
        folders = ("classes", "features/classes", "species", "backgrounds",
                   "upbringings")
        cls.sources = []
        for folder in folders:
            for path in sorted((NATIVE / folder).rglob("*.json")):
                cls.sources.append(json.loads(path.read_text(encoding="utf-8")))

    def group_closure(self, direct):
        visited, visiting = set(), set()

        def visit(group_id):
            self.assertIn(group_id, self.groups)
            self.assertNotIn(group_id, visiting, "Cyclic group hierarchy")
            if group_id in visited:
                return
            visiting.add(group_id)
            for parent in self.groups[group_id].get("parentGroupIds", []):
                visit(parent)
            visiting.remove(group_id)
            visited.add(group_id)

        for group in direct:
            visit(group)
        return visited

    def test_weapon_classifications_are_nonexclusive_and_transitive(self):
        prefix = "equipment.group.weapon."
        for weapon_id, weapon in self.weapons.items():
            direct = weapon["groupIds"]
            with self.subTest(weapon=weapon_id):
                self.assertEqual(len(direct), len(set(direct)))
                inherited = self.group_closure(direct)
                self.assertIn(prefix + "all", inherited)
                self.assertTrue(any(x.startswith(prefix + "family.")
                                    for x in inherited))
                self.assertEqual(1, len(inherited & {
                    prefix + "simple", prefix + "martial"}))
                self.assertTrue(inherited & {prefix + "melee", prefix + "ranged"})
                for group in direct:
                    self.assertNotIn(group, self.group_closure(
                        [other for other in direct if other != group]))

    def test_weapon_group_edges_have_only_direct_parents(self):
        for group_id, group in self.groups.items():
            parents = group.get("parentGroupIds", [])
            with self.subTest(group=group_id):
                self.assertEqual(len(parents), len(set(parents)))
                self.assertNotIn(group_id, self.group_closure(parents))
                for parent in parents:
                    self.assertEqual(group["equipmentCategory"],
                                     self.groups[parent]["equipmentCategory"])
                    self.assertNotIn(parent, self.group_closure(
                        [other for other in parents if other != parent]))

    def test_hybrid_and_firearm_classification_resolves_shared_ancestors(self):
        prefix = "equipment.group.weapon."
        for weapon, expected in (
            ("halberd", ("family.axe", "family.bladed-polearm", "hafted", "polearm")),
            ("hoopak", ("family.sling", "family.staff", "family.spear", "projectile", "melee", "ranged")),
            ("musket", ("family.black-powder-firearm", "firearm", "projectile", "ranged")),
            ("javelin", ("family.spear", "melee", "thrown", "ranged")),
        ):
            closure = self.group_closure(self.weapons["equipment.weapon." + weapon]["groupIds"])
            self.assertTrue({prefix + name for name in expected} <= closure)
        self.assertNotIn(prefix + "polearm",
                         self.group_closure(self.weapons["equipment.weapon.javelin"]["groupIds"]))

    def test_all_authored_equipment_and_mastery_grants_reference_catalog(self):
        """No display-name inference or unrecognized target/selector IDs."""
        known = self.types.keys() | self.groups.keys()
        for source in self.sources:
            for node in iter_nodes(source):
                profs = node.get("equipmentProficiencyGrants")
                if profs is not None:
                    for field in ("fixed", "multiclassFixed"):
                        for grant in profs.get(field, []):
                            with self.subTest(source=source["id"],
                                              grant=grant["id"]):
                                self.assertIn(grant["targetId"], known)
                    for field in ("choices", "multiclassChoices"):
                        for choice in profs.get(field, []):
                            with self.subTest(source=source["id"],
                                              choice=choice["id"]):
                                self.assertGreaterEqual(choice["count"], 1)
                                category = choice["fromCategory"]
                                kind = choice.get("selectionKind",
                                                  "equipment-type")
                                self.assertIn(kind,
                                              ("equipment-type",
                                               "equipment-group"))
                                allowed_groups = choice.get("fromGroupIds", [])
                                if kind == "equipment-group":
                                    self.assertTrue(allowed_groups)
                                    self.assertNotIn("fromTypeIds", choice)
                                for group_id in allowed_groups:
                                    self.assertIn(group_id, self.groups)
                                    self.assertEqual(
                                        category,
                                        self.groups[group_id]["equipmentCategory"])
                                for type_id in choice.get("fromTypeIds", []):
                                    self.assertIn(type_id, self.types)
                                    self.assertEqual(
                                        category,
                                        self.types[type_id]["equipmentCategory"])
                mastery = node.get("weaponMasteryGrants")
                if mastery is None:
                    continue
                for grant in mastery.get("fixed", []):
                    with self.subTest(source=source["id"], mastery=grant["id"]):
                        target = grant["targetId"]
                        self.assertIn(target, known)
                        row = self.types.get(target, self.groups.get(target))
                        self.assertEqual("weapon", row["equipmentCategory"])
                for choice in mastery.get("choices", []):
                    with self.subTest(source=source["id"],
                                      mastery=choice["id"]):
                        self.assertIs(choice.get("requireProficiency"), True)
                        self.assertNotEqual(
                            "count" in choice,
                            "countByClassLevel" in choice)
                        for group_id in choice.get("fromGroupIds", []):
                            self.assertIn(group_id, self.groups)
                            self.assertEqual(
                                "weapon",
                                self.groups[group_id]["equipmentCategory"])
                        for type_id in choice.get("fromTypeIds", []):
                            self.assertIn(type_id, self.weapons)

    def test_elf_and_gladiator_grants_do_not_award_mastery(self):
        paths = (
            "upbringings/elf/high.json",
            "upbringings/elf/wood.json",
            "backgrounds/gladiator.json",
        )
        for path in paths:
            record = read(path)
            with self.subTest(path=path):
                self.assertIn("equipmentProficiencyGrants", record)
                self.assertNotIn("weaponMasteryGrants", record)

    def test_blade_pact_does_not_grant_permanent_weapon_training(self):
        """Bonded-item qualification is contextual, not all melee weapons."""
        pact = read("classes/base/warlock/pacts/blade.json")
        self.assertNotIn("equipmentProficiencyGrants", pact)
        self.assertNotIn("weaponMasteryGrants", pact)
        self.assertIn("While bonded, you are proficient",
                      pact["description"])
        self.assertIn("Weapon Mastery", pact["deepenedAtLevel5"])


if __name__ == "__main__":
    unittest.main()
