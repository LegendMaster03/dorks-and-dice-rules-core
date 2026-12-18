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
        self.assertEqual(16, len(armor))
        self.assertEqual(15, len({i["equipmentTypeId"] for i in armor}))
        self.assertEqual({t["id"] for t in types.values() if t["equipmentCategory"] == "armor"}, {i["equipmentTypeId"] for i in armor})
        for item in armor:
            base_weight = types[item["equipmentTypeId"]]["armorStatistics"]["referenceWeight"]
            if item["id"] == "baseitem.studded-leather-armor":
                self.assertEqual("equipment.armor.leather", item["equipmentTypeId"])
                self.assertEqual(base_weight + 5, item["weight"])
                self.assertEqual({"protectionContribution": 1, "armorCheckPenalty": -1},
                                 item["armorVariantAdjustments"])
                self.assertEqual({13}, {ref["weightPounds"] for ref in item["srdReferences"]})
            else:
                self.assertEqual(base_weight, item["weight"])
                self.assertNotIn("armorVariantAdjustments", item)
            self.assertEqual("medium", item["manufacturedCreatureSize"])
            self.assertEqual("humanoid", item["designedAnatomy"])
        by_id = {i["id"]: i for i in items}
        self.assertEqual(40, by_id["baseitem.chain-mail"]["weight"])
        self.assertEqual({55}, {ref["weightPounds"] for ref in by_id["baseitem.chain-mail"]["srdReferences"]})
        for identity in reconciliation.ARMOR_UNRESOLVED_VARIANTS:
            self.assertNotIn("equipmentTypeId", by_id[identity])
            self.assertEqual("armor-variant-unresolved", by_id[identity]["status"])

if __name__ == "__main__":
    unittest.main()
