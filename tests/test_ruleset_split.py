"""Regression tests for the Phase 1A native/working structural boundary."""
import contextlib
import io
import json
import sys
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import validate_ruleset_split
from validate_ruleset_split import (validate_native_tree, check_migration_ledger,
                                    matches_preserved_working_evidence, main)


class NativeWorkingBoundaryTests(unittest.TestCase):
    def test_current_native_and_working_contracts(self):
        self.assertEqual(0, main([]))

    def test_retired_snapshot_command_is_not_a_current_validation_mode(self):
        with contextlib.redirect_stderr(io.StringIO()):
            with self.assertRaises(SystemExit) as error:
                main(["--check-migration-sha"])
        self.assertEqual(2, error.exception.code)

    def test_original_migration_inventory_is_stable_across_later_rule_promotions(self):
        errors, original_files = check_migration_ledger()
        self.assertEqual([], errors)
        self.assertEqual(2277, original_files)

    def test_reject_duplicate_authority_and_staged_candidates(self):
        with tempfile.TemporaryDirectory() as d:
            root = Path(d)
            (root / "a.json").write_text(json.dumps({
                "id": "rule.test", "name": "Test", "kind": "rule",
                "candidateDefinitions": [{"key": "candidate-a", "content": {}}]
            }), encoding="utf-8")
            (root / "b.json").write_text(json.dumps({
                "id": "rule.test", "name": "Test 2", "kind": "rule",
                "baselineStatus": "retained-native-definition"
            }), encoding="utf-8")
            _, errors = validate_native_tree(root)
            self.assertTrue(any("candidate" in err for err in errors))
            self.assertTrue(any("duplicate" in err for err in errors))
            self.assertTrue(any("baselineStatus" in err for err in errors))

    def test_reject_nested_draft_data_in_authoritative_rules(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "nested.json"
            path.write_text(json.dumps({
                "id": "rule.nested", "name": "Nested", "kind": "rule",
                "definition": {"nested": {"candidateDefinitions": [{"content": {}}]}}
            }), encoding="utf-8")
            _, errors = validate_native_tree(Path(directory))
            self.assertTrue(any("definition.nested.candidateDefinitions" in e for e in errors))

    def test_only_exact_preserved_source_mirrors_are_allowed(self):
        native = {"id": "class.test", "name": "Test", "kind": "class",
                  "definition": {"progression": [1, 2]}}
        source = dict(native, baselineStatus="retained-native-definition")
        working_path = Path("some/staged/class/test.json")
        self.assertTrue(matches_preserved_working_evidence(native, source, working_path))
        self.assertFalse(matches_preserved_working_evidence(
            dict(native, definition={"progression": [1, 3]}), source, working_path))
        self.assertFalse(matches_preserved_working_evidence(
            native, dict(source, candidateDefinitions=[{"key": "candidate-a"}]), working_path))
        self.assertFalse(matches_preserved_working_evidence(
            native, dict(source, baselineStatus="pending-native-reconciliation"), working_path))

    def test_provisional_competency_source_uses_exact_file_status_and_ledger(self):
        native_path = ROOT / "data/rulesets/first-party-001/native/competencies.json"
        working_path = ROOT / "data/rulesets/first-party-001/working/competencies.json"
        native = next(row for row in json.loads(native_path.read_text(encoding="utf-8"))["competencies"]
                      if row["id"] == "competency.alchemy")
        source = next(row for row in json.loads(working_path.read_text(encoding="utf-8"))["competencies"]
                      if row["id"] == "competency.alchemy")
        self.assertTrue(matches_preserved_working_evidence(native, source, working_path))
        self.assertFalse(matches_preserved_working_evidence(
            native, source, working_path.with_name("unreviewed.json")))
        self.assertFalse(matches_preserved_working_evidence(
            dict(native, name="Unreviewed Alchemy"), source, working_path))

        original_read = validate_ruleset_split.read_json

        def unreviewed_source(path):
            data = original_read(path)
            if path == working_path:
                return dict(data, _meta=dict(data["_meta"], status="unreviewed"))
            return data

        with patch.object(validate_ruleset_split, "read_json", side_effect=unreviewed_source):
            self.assertFalse(matches_preserved_working_evidence(native, source, working_path))

    def test_selected_warlock_may_supersede_preserved_source_candidates(self):
        native_path = ROOT / "data/rulesets/first-party-001/native/classes/base/warlock/warlock.json"
        source_path = ROOT / "data/rulesets/first-party-001/working/classes/base/warlock.json"
        native = json.loads(native_path.read_text(encoding="utf-8"))
        source = json.loads(source_path.read_text(encoding="utf-8"))
        self.assertEqual("pending-native-reconciliation", source["baselineStatus"])
        self.assertIn("candidateDefinitions", source)
        self.assertTrue(matches_preserved_working_evidence(native, source, source_path))

    def test_monster_statblock_reference_is_non_numeric_mirror_annotation(self):
        original = {"id": "monster.test", "name": "Test", "kind": "monster",
                    "definition": {"ac": [10], "hp": {"average": 1}}}
        staged = dict(original, baselineStatus="retained-native-definition")
        selected = dict(original, statBlockFoundationId="rule.monster-statblock-foundation")
        self.assertTrue(matches_preserved_working_evidence(
            selected, staged, Path("some/staged/monster.json")))
        self.assertFalse(matches_preserved_working_evidence(
            dict(selected, definition={"ac": [11]}), staged,
            Path("some/staged/monster.json")))


if __name__ == "__main__":
    unittest.main()
