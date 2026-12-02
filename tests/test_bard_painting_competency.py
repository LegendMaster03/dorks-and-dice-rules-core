"""The restored ordinary Painting competency is independent of Bard."""
import json
from pathlib import Path
import unittest

NATIVE = Path(__file__).resolve().parents[1] / "data/rulesets/first-party-001/native"


class PaintingCompetencyTests(unittest.TestCase):
    def test_restored_painting_is_an_ordinary_crafting_method(self):
        catalog = json.loads((NATIVE / "competencies.json").read_text(encoding="utf-8"))
        painting = [c for c in catalog["competencies"] if c["id"] == "competency.painting"]
        self.assertEqual(len(painting), 1)
        self.assertEqual(painting[0]["associatedTools"], ["Painter's Supplies"])
        self.assertEqual(painting[0]["profile"]["abilityResolution"], "per-activity")
        self.assertNotIn("proficiency", painting[0]["profile"])
        self.assertIn("competency.inscription", {c["id"] for c in catalog["competencies"]})
        methods = next(c for c in catalog["competencyCategories"]
                       if c["id"] == "competency-category.crafting-method")["competencyIds"]
        self.assertEqual(methods.count("competency.painting"), 1)
        self.assertIn("competency.inscription", methods)


if __name__ == "__main__":
    unittest.main()
