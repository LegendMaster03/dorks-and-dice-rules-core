"""Verify the temporary published spell corpus against its actual attributed sources."""
import json
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[1] / "data/rulesets"


class PublishedSpellReferencesTests(unittest.TestCase):
    def test_complete_selected_source_union(self):
        expected = {}
        for package, release in (("dnd-5e", "srd-5.1"), ("dnd-5-5e", "srd-5.2.1")):
            source = {}
            for path in sorted((ROOT / package / "native/spells").glob("spells-*.json")):
                for row in json.loads(path.read_text(encoding="utf-8")):
                    self.assertNotIn(row["id"], source)
                    self.assertEqual(release, row["source"]["release"])
                    self.assertEqual("CC-BY-4.0", row["source"]["license"])
                    self.assertTrue(row["source"]["attribution"])
                    self.assertTrue(row["source"]["pages"])
                    source[row["id"]] = {k: v for k, v in row.items() if k != "catalogReferences"}
            expected.update(source)
        actual = {}
        for path in sorted((ROOT / "first-party-001/native/spells").glob("*.json")):
            for row in json.loads(path.read_text(encoding="utf-8")):
                self.assertNotIn(row["id"], actual)
                actual[row["id"]] = row
        self.assertEqual(set(expected), set(actual))
        for ident in expected:
            self.assertEqual(expected[ident], actual[ident], ident)
        self.assertEqual("srd-5.1", actual["spell.branding-smite"]["source"]["release"])
        self.assertEqual("srd-5.2.1", actual["spell.acid-splash"]["source"]["release"])
