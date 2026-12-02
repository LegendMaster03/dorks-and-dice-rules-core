"""Validate the selected independent Bard progression."""
import json
from pathlib import Path
import unittest

NATIVE = Path(__file__).resolve().parents[1] / "data/rulesets/first-party-001/native"


class BardClassProgressionTests(unittest.TestCase):
    def test_class_profile_and_shared_feature_grants(self):
        cls = json.loads((NATIVE / "classes/base/bard/bard.json").read_text())
        features = json.loads((NATIVE / "features/classes/bard/features.json").read_text())["classFeatures"]
        indexed = {f["id"]: f for f in features}
        d = cls["definition"]
        self.assertEqual(d["hitDie"], {"number": 1, "faces": 8})
        self.assertEqual(d["skillChoices"]["count"], 3)
        self.assertEqual([r["level"] for r in d["progression"]], list(range(1, 21)))
        self.assertEqual(set(d["baseFeatureIds"]), set(indexed))
        for row in d["progression"]:
            level = row["level"]
            for ref in row["featureGrants"]:
                self.assertEqual(indexed[ref]["classLevel"], level)
        self.assertEqual([r["level"] for r in d["progression"] if any(
            indexed[ref]["definition"]["mechanics"]["kind"] == "asi-or-eligible-feat"
            for ref in r["featureGrants"])], [4, 8, 12, 16, 19])


if __name__ == "__main__":
    unittest.main()
