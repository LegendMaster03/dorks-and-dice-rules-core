"""Read-only projection of explicit biological usage of flat native traits.

Native source records contain trait references only. This design-time view
preserves canonical mechanics and source-local presentation without granting,
authorizing, or modifying any characteristic.
"""
from pathlib import Path
import copy
import json


_CONTEXT_FIELDS = {"id", "name", "description", "originBindings", "originComposition", "abilityChoiceWhen"}
_FORBIDDEN = {"trait", "originFamily", "originBindings", "originComposition", "requiresOperationalComponent"}


def biological_payloads(native_root):
    """Resolve the existing biological policy against the canonical corpus.

    Search by explicit canonical IDs, not by directory-derived eligibility.
    Do not cache editable authoring files.
    """
    native_root = Path(native_root)
    policy = json.loads((native_root / "rules" / "creature-origination.json").read_text(encoding="utf-8"))
    usages = policy["biologicalTransmission"]["genes"]
    if not isinstance(usages, dict):
        raise ValueError("Biological usages must be an object keyed by canonical trait ID")
    definitions = {}
    for path in sorted(native_root.rglob("*.json")):
        records = json.loads(path.read_text(encoding="utf-8"))
        for record in records if isinstance(records, list) else [records]:
            if not isinstance(record, dict) or record.get("id") not in usages:
                continue
            identity = record["id"]
            if record.get("kind") != "trait" or _FORBIDDEN.intersection(record):
                raise ValueError(f"Invalid flat trait definition: {path}")
            if identity in definitions:
                raise ValueError(f"Duplicate trait definition: {identity}")
            definitions[identity] = record

    result = {}
    for identity, usage in usages.items():
        if identity not in definitions or not isinstance(usage, dict) or set(usage) - _CONTEXT_FIELDS:
            raise ValueError(f"Invalid biological trait usage: {identity}")
        if not isinstance(usage.get("id"), str) or not usage["id"].strip():
            raise ValueError(f"Missing source-local ID: {identity}")
        for field in ("name", "description", "abilityChoiceWhen"):
            if field in usage and not isinstance(usage[field], str):
                raise ValueError(f"Invalid contextual field {field}: {identity}")
        for field in ("originBindings", "originComposition"):
            if field in usage and not isinstance(usage[field], dict):
                raise ValueError(f"Invalid contextual field {field}: {identity}")
        definition = definitions[identity]
        payload = copy.deepcopy({key: value for key, value in definition.items()
                                 if key not in {"kind", "rulesStatus"}})
        for field in ("id", "name", "description", "originBindings"):
            if field in usage:
                payload[field] = copy.deepcopy(usage[field])
        if "abilityChoiceWhen" in usage:
            choice = payload.get("abilityChoice")
            if not isinstance(choice, dict) or "when" in choice:
                raise ValueError(f"Invalid contextual choice timing: {identity}")
            choice["when"] = usage["abilityChoiceWhen"]
        result[identity] = payload
    return result


def expand_occurrences(traits, definitions, source):
    if not isinstance(traits, list):
        raise ValueError(f"Invalid traits array in {source}")
    expanded, seen = [], set()
    for occurrence in traits:
        if not isinstance(occurrence, dict) or set(occurrence) != {"traitId"}:
            raise ValueError(f"Unsupported trait reference in {source}")
        identity = occurrence["traitId"]
        if not isinstance(identity, str) or identity not in definitions:
            raise ValueError(f"Unresolved biological trait reference in {source}")
        payload = definitions[identity]
        if payload["id"] in seen:
            raise ValueError(f"Repeated local trait ID in {source}")
        seen.add(payload["id"])
        expanded.append(copy.deepcopy(payload))
    return expanded


def expand_species_traits(value, path):
    """Project a source record without modifying the input or authored files."""
    if not isinstance(value, dict) or value.get("kind") not in ("species", "ancestry"):
        return value
    if "traits" not in value:
        return value
    native_root = next((parent for parent in Path(path).resolve().parents
                        if (parent / "rules" / "creature-origination.json").is_file()), None)
    if native_root is None:
        raise ValueError(f"Missing native root for {path}")
    resolved = copy.deepcopy(value)
    resolved["traits"] = expand_occurrences(value["traits"], biological_payloads(native_root), path)
    return resolved
