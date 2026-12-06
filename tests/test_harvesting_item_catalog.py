"""Check harvested inventory identity coverage without duplicating creature-type tables."""
import json
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1] / "data/rulesets/first-party-001/native"

class HarvestingItemCatalogTests(unittest.TestCase):
    def test_all_existing_component_keys_have_one_raw_item_definition(self):
        source = json.loads((ROOT / "harvesting/loot-tavern-lite.json").read_text())
        items = json.loads((ROOT / "items/harvesting-and-crafting.json").read_text())
        expected = {component["key"]: component["displayName"]
                    for creature in source["creatureTypes"] for component in creature["defaultComponents"]}
        actual = {item["harvestComponentKey"]: item["name"] for item in items
                  if item["inventoryCategory"] == "harvest-component"}
        self.assertEqual(expected, actual)
        self.assertEqual(len(items), len({item["id"] for item in items}))
        for item in items:
            if item["id"] != "baseitem.nunchaku":
                self.assertNotIn("weight", item)
                self.assertNotIn("equipmentTypeId", item)
            else:
                # Approved native standard mass and identity; the original
                # source reference remains evidence, not a source weight.
                self.assertEqual("equipment.weapon.nunchaku", item["equipmentTypeId"])
                self.assertEqual(1, item["weight"])
                self.assertEqual("lb", item["weightUnit"])
                self.assertTrue(item["sourceReferences"])
            if item["inventoryCategory"] == "harvest-component":
                self.assertEqual("item.harvest-component." + item["harvestComponentKey"], item["id"])
                self.assertTrue(item["requiresOccurrenceProvenance"])
                self.assertEqual(source["id"], item["sourceReference"])
        self.assertEqual({"frail", "robust", "potent", "mythic", "deific"},
                         {item["essenceGrade"] for item in items if item["inventoryCategory"] == "essence"})
        self.assertEqual({"baseitem.nunchaku", "baseitem.slingshot", "baseitem.tetherhook"},
                         {item["id"] for item in items if item["inventoryCategory"] == "weapon"})

if __name__ == "__main__":
    unittest.main()
