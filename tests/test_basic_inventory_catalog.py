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

if __name__ == "__main__":
    unittest.main()
