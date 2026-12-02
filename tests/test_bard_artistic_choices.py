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
        self.assertEqual(rule["techniqueSelectionLevels"], [3, 6, 10, 14, 18])
        self.assertEqual(rule["selectionMode"], "single-expression")
        self.assertFalse(rule["advancedTechniqueCatalogComplete"])
        expressions = {r["id"]: r for r in rows if r["kind"] == "artistic-expression"}
        self.assertEqual(set(rule["expressionIds"]), set(expressions))
        for technique in (r for r in rows if r["kind"] == "artistic-technique"):
            expression = expressions[technique["parentExpression"]]
            self.assertEqual(technique["prerequisite"]["id"], expression["training"]["id"])
            self.assertIn(technique["minimumBardLevel"], (3, 6))
            self.assertNotIn("spellGrants", technique)


if __name__ == "__main__":
    unittest.main()
