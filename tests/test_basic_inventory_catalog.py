"""Validate the native basic inventory promotion against both preserved SRDs."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
import reconcile_basic_inventory as reconciliation

class BasicInventoryCatalogTests(unittest.TestCase):
    def test_catalog_and_source_reconciliation_are_reproducible(self):
        items, divergences, report = reconciliation.generate()
        self.assertEqual(items, reconciliation.read(reconciliation.NATIVE))
        self.assertEqual(report, reconciliation.read(reconciliation.REPORT))
        ledger = reconciliation.read(reconciliation.LEDGER)["sourceDivergences"]
        for identity, expected in divergences.items():
            self.assertEqual(expected, ledger[identity], identity)
        by_id = {item["id"]: item for item in items}
        self.assertNotIn("item.ball-bearings-bag-of-1-000", by_id)
        self.assertEqual(
            {"item.ball-bearings-bag-of-1-000", "item.ball-bearings"},
            {ref["definitionId"] for ref in by_id["item.ball-bearings"]["srdReferences"]},
        )
        self.assertIn("item.ball-bearing", by_id)
        self.assertEqual("weapon", by_id["baseitem.warhammer"]["inventoryCategory"])
        self.assertNotIn("weight", by_id["baseitem.warhammer"])
        self.assertEqual("source-conflict", by_id["baseitem.warhammer"]["weightResolution"])
        self.assertEqual("weapon", by_id["baseitem.net"]["inventoryCategory"])
        self.assertEqual("equipment.weapon.weighted-net", by_id["baseitem.net"]["equipmentTypeId"])
        self.assertTrue(all(item.get("equipmentTypeId") for item in items
                            if item["inventoryCategory"] == "weapon"))
        self.assertEqual("equipment.weapon.longsword", by_id["baseitem.longsword"]["equipmentTypeId"])
        self.assertEqual(3, by_id["baseitem.longsword"]["weight"])
        self.assertEqual(0.05, by_id["baseitem.arrow"]["weight"])

    def test_ordinary_armor_uses_reviewed_reference_weights_and_preserves_source_facts(self):
        items = reconciliation.read(reconciliation.NATIVE)
        types = {t["id"]: t for t in reconciliation.read(reconciliation.PACKAGE / "native/equipment-qualifications.json")["equipmentTypes"]}
        armor = [i for i in items if i["status"] == "ordinary-armor-reference"]
        self.assertEqual(15, len(armor))
        self.assertEqual({t["id"] for t in types.values() if t["equipmentCategory"] == "armor"}, {i["equipmentTypeId"] for i in armor})
        for item in armor:
            self.assertEqual(types[item["equipmentTypeId"]]["armorStatistics"]["referenceWeight"], item["weight"])
            self.assertEqual("medium", item["manufacturedCreatureSize"])
            self.assertEqual("humanoid", item["designedAnatomy"])
        by_id = {i["id"]: i for i in items}
        self.assertEqual(40, by_id["baseitem.chain-mail"]["weight"])
        self.assertEqual({55}, {ref["weightPounds"] for ref in by_id["baseitem.chain-mail"]["srdReferences"]})
        for identity in reconciliation.ARMOR_UNRESOLVED_VARIANTS:
            self.assertNotIn("equipmentTypeId", by_id[identity])
            self.assertEqual("armor-variant-unresolved", by_id[identity]["status"])

    def test_light_shield_uses_approved_name_without_duplicate_identity(self):
        items = reconciliation.read(reconciliation.NATIVE)
        shields = [i for i in items if i.get("equipmentTypeId") == "equipment.shield.shield"]
        self.assertEqual(1, len(shields))
        self.assertEqual("baseitem.shield", shields[0]["id"])
        self.assertEqual("Light Shield", shields[0]["name"])
        self.assertIn("shield", shields[0]["name"].lower())
        self.assertEqual(2, len(shields[0]["srdReferences"]))

if __name__ == "__main__":
    unittest.main()
