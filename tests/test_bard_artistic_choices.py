"""Validate the approved early Expression repertoire and catalog references."""
import json
from pathlib import Path
import unittest

NATIVE = Path(__file__).resolve().parents[1] / "data/rulesets/first-party-001/native"


class BardArtisticChoicesTests(unittest.TestCase):
    def test_expression_and_technique_catalog(self):
        rows = json.loads((NATIVE / "rules/bard-artistic-expressions.json").read_text())
        indexed = {r["id"]: r for r in rows}
        self.assertEqual(len(rows), len(indexed))
        rule = indexed["rule.bard-artistic-expressions"]
        self.assertEqual(rule["techniqueSelectionLevels"], [10, 14, 18])
        self.assertEqual(rule["selectionMode"], "single-expression")
        self.assertFalse(rule["advancedTechniqueCatalogComplete"])
        expressions = {r["id"]: r for r in rows if r["kind"] == "artistic-expression"}
        self.assertEqual(set(rule["expressionIds"]), set(expressions))
        painting = expressions["artistic-expression.bard.painting"]
        self.assertEqual(painting["specializationSelectionLevel"], 3)
        self.assertEqual(set(painting["specializationIds"]), {"artistic-specialization.bard." + s for s in ("quadratura", "cubism", "futurism", "thinner")})
        for spec in painting["specializationIds"]:
            self.assertEqual(indexed[spec]["kind"], "artistic-specialization")
            self.assertEqual(indexed[spec]["parentExpression"], painting["id"])
            progression = indexed[spec]["progression"]
            self.assertEqual([r["bardLevel"] for r in progression], [3, 6])
            feature = indexed[progression[1]["featureIds"][0]]
            self.assertEqual(feature["parentSpecialization"], spec)
            self.assertEqual(feature["minimumBardLevel"], 6)
        self.assertEqual({r["name"] for r in rows if r["kind"] == "artistic-technique" and r["parentExpression"] == painting["id"]}, {"Alla Prima", "Muralism"})
        singing = expressions["artistic-expression.bard.singing"]
        self.assertEqual(singing["specializationSelectionLevel"], 3)
        self.assertEqual(set(singing["specializationIds"]), {"artistic-specialization.bard." + s for s in ("chanting", "throat-singing", "a-cappella")})
        for spec in singing["specializationIds"]:
            self.assertEqual(indexed[spec]["parentExpression"], singing["id"])
            self.assertEqual([r["bardLevel"] for r in indexed[spec]["progression"]], [3, 6])
            feature = indexed[indexed[spec]["progression"][1]["featureIds"][0]]
            self.assertEqual(feature["parentSpecialization"], spec)
        cooking = expressions["artistic-expression.bard.cooking"]
        self.assertEqual(cooking["specializationSelectionLevel"], 3)
        self.assertEqual(set(cooking["specializationIds"]), {"artistic-specialization.bard." + s for s in ("slow-cooking", "fast-food", "patisserie")})
        for spec in cooking["specializationIds"]:
            self.assertTrue(indexed[spec].get("selectable", True))
            self.assertEqual([r["bardLevel"] for r in indexed[spec]["progression"]], [3, 6])
        for technique in (r for r in rows if r["kind"] == "artistic-technique"):
            expression = expressions[technique["parentExpression"]]
            self.assertEqual(technique["prerequisite"]["id"], expression["training"]["id"])
            self.assertEqual(technique["minimumBardLevel"], 10)
            self.assertNotIn("spellGrants", technique)


if __name__ == "__main__":
    unittest.main()
