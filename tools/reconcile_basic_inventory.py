#!/usr/bin/env python3
"""One-time, reproducible basic inventory facts promotion from the two pinned SRDs.

Do not promote source combat/use mechanics; use reviewed native equipment mappings.
The generated source divergence ledger entries are exact and independently
checked by validate_ruleset_split.py. --write updates only the selected files;
--emit additionally prints compact per-record JSON for candidate inspection.
"""
import argparse
import json
from pathlib import Path
from collections import Counter, defaultdict

ROOT = Path(__file__).resolve().parents[1]
PACKAGE = ROOT / "data/rulesets/first-party-001"
NATIVE = PACKAGE / "native/items/mundane-equipment.json"
LEDGER = ROOT / "docs/content-promotion/promotion-ledger.json"
REPORT = ROOT / "docs/content-promotion/basic-item-srd-reconciliation.json"
RECONCILIATION = "docs/rewrite/native-inventory-projection.md"

# Approved ordinary armor identity and reference-mass override.
ARMOR_RECONCILIATION = "docs/rewrite/ordinary-armor-reconciliation-20261207.md"
ARMOR_STANDARD_LINKS = {
    "baseitem.breastplate": "equipment.armor.breastplate",
    "baseitem.chain-mail": "equipment.armor.chain-mail",
    "baseitem.chain-shirt": "equipment.armor.chain-shirt",
    "baseitem.half-plate-armor": "equipment.armor.half-plate",
    "baseitem.hide-armor": "equipment.armor.hide",
    "baseitem.leather-armor": "equipment.armor.leather",
    "baseitem.padded-armor": "equipment.armor.padded",
    "baseitem.plate-armor": "equipment.armor.full-plate",
    "baseitem.scale-mail": "equipment.armor.scale",
    "baseitem.splint-armor": "equipment.armor.splint"
}
ARMOR_ADDITIONAL_LINKS = {
    "baseitem.lamellar-cuirass": "equipment.armor.lamellar-cuirass",
    "baseitem.armored-coat": "equipment.armor.armored-coat",
    "baseitem.lamellar-armor": "equipment.armor.lamellar",
    "baseitem.brigandine": "equipment.armor.brigandine",
    "baseitem.heavy-lamellar-armor": "equipment.armor.heavy-lamellar"
}
# Built-in catalog variants share their base type's training and handling.
# These adjustments are not an attachable modification or a stacking rule.
ARMOR_REFERENCE_VARIANTS = {
    "baseitem.studded-leather-armor": ("equipment.armor.leather", 5, 1, -1),
}
ARMOR_UNRESOLVED_VARIANTS = {
    "baseitem.ring-mail": "reinforced textile variant; base construction unresolved",
}

CATEGORIES = {
    "M": "weapon", "R": "weapon", "LA": "armor", "MA": "armor",
    "HA": "armor", "S": "shield", "A": "ammunition", "AT": "tool",
    "T": "tool", "GS": "tool", "INS": "tool", "SCF": "focus",
    "G": "gear", "TG": "trade-good", "FD": "food", "TAH": "tack",
}
EXCLUDED = {
    "item.stabling-per-day", "item.chicken", "item.cow", "item.goat",
    "item.ox", "item.pig", "item.sheep",
}
# Explicit equivalences of edition-specific names/units. Separate individual
# items and bundled quantities, and keep different rope materials distinct.
ALIASES = {
    "item.acid-vial": "item.acid",
    "item.alchemist-s-fire-flask": "item.alchemist-s-fire",
    "item.antitoxin-vial": "item.antitoxin",
    "item.basic-poison-vial": "item.basic-poison",
    "item.ball-bearings-bag-of-1-000": "item.ball-bearings",
    "item.caltrops-bag-of-20": "item.caltrops",
    "item.chain-10-feet": "item.chain",
    "item.costume-clothes": "item.costume",
    "item.holy-water-flask": "item.holy-water",
    "item.ink-1-ounce-bottle": "item.ink",
    "item.iron-spikes-10": "item.iron-spikes",
    "item.ladder-10-foot": "item.ladder",
    "item.oil-flask": "item.oil",
    "item.paper-one-sheet": "item.paper",
    "item.parchment-one-sheet": "item.parchment",
    "item.perfume-vial": "item.perfume",
    "item.pole-10-foot": "item.pole",
    "item.playing-cards": "item.playing-card-set",
    "item.rations-1-day": "item.rations",
    "item.robes": "item.robe",
    "item.steel-mirror": "item.mirror",
    "item.two-person-tent": "item.tent",
    "item.loaf-of-bread": "item.bread-loaf",
    "item.hunk-of-cheese": "item.cheese-wedge",
    "baseitem.bolt": "baseitem.crossbow-bolt",
    "baseitem.bolts-20": "baseitem.crossbow-bolts-20",
    "baseitem.needle": "baseitem.blowgun-needle",
    "baseitem.needles-50": "baseitem.blowgun-needles-50",
    "item.net": "baseitem.net",
}
# Canonical equipment links reviewed against the existing qualification
# taxonomy; do not infer links at runtime or add proficiency groups here.
LINKS = {
    **{"baseitem." + key: "equipment.weapon." + key for key in (
        "club", "dagger", "dart", "javelin", "mace", "quarterstaff", "sickle",
        "sling", "spear", "shortbow", "greataxe", "hand-crossbow", "longsword",
        "rapier", "shortsword", "scimitar", "whip", "greatclub", "handaxe",
        "light-hammer", "battleaxe", "longbow", "morningstar")},
    "baseitem.blowgun": "equipment.weapon.short-blowgun",
    "baseitem.flail": "equipment.weapon.one-handed-flail",
    "baseitem.glaive": "equipment.weapon.glaive",
    "baseitem.greatsword": "equipment.weapon.greatsword",
    "baseitem.halberd": "equipment.weapon.halberd",
    "baseitem.heavy-crossbow": "equipment.weapon.heavy-crossbow",
    "baseitem.lance": "equipment.weapon.lance",
    "baseitem.light-crossbow": "equipment.weapon.light-crossbow",
    "baseitem.maul": "equipment.weapon.maul",
    "baseitem.musket": "equipment.weapon.musket",
    "baseitem.net": "equipment.weapon.weighted-net",
    "baseitem.pike": "equipment.weapon.pike",
    "baseitem.pistol": "equipment.weapon.flintlock-pistol",
    "baseitem.trident": "equipment.weapon.trident",
    "baseitem.war-pick": "equipment.weapon.war-pick",
    "baseitem.warhammer": "equipment.weapon.warhammer",
    **ARMOR_STANDARD_LINKS,
    "baseitem.shield": "equipment.shield.shield",
    "item.thieves-tools": "equipment.tool.thieves-tools",
    "item.dice-set": "equipment.tool.dice-set",
    "item.playing-card-set": "equipment.tool.playing-card-set",
    "item.navigator-s-tools": "equipment.tool.navigators-tools",
    **{"baseitem." + key: "equipment.tool." + key for key in ("lute", "flute", "drum")},
}

def read(path):
    return json.loads(path.read_text(encoding="utf-8"))

def dump(data):
    return json.dumps(data, indent=2, ensure_ascii=False) + "\n"

def changed_paths(selected, historical, prefix=""):
    if selected == historical:
        return set()
    if isinstance(selected, dict) and isinstance(historical, dict):
        result = set()
        for key in selected.keys() | historical.keys():
            next_path = prefix + "/" + key
            if key not in selected or key not in historical:
                result.add(next_path)
            else:
                result.update(changed_paths(selected[key], historical[key], next_path))
        return result
    if isinstance(selected, list) and isinstance(historical, list) and len(selected) == len(historical):
        result = set()
        for i, (new, old) in enumerate(zip(selected, historical)):
            result.update(changed_paths(new, old, prefix + "/" + str(i)))
        return result
    return {prefix}

def number(value):
    return isinstance(value, (int, float)) and not isinstance(value, bool) and value >= 0

def apply_ordinary_armor(item, equipment):
    stats = equipment["armorStatistics"]
    if equipment["equipmentCategory"] != "armor" or stats["referenceCreatureSize"] != "medium" or stats["weightUnit"] != "lb":
        raise ValueError("Invalid approved armor reference " + equipment["id"])
    item.update(name=equipment["name"], equipmentTypeId=equipment["id"],
                weight=stats["referenceWeight"], weightUnit="lb",
                manufacturedCreatureSize="medium", designedAnatomy="humanoid",
                status="ordinary-armor-reference")
    item.pop("weightResolution", None)


def generate():
    rows = defaultdict(list)
    source_counts = Counter()
    source_seen = set()
    for ruleset in ("dnd-5e", "dnd-5-5e"):
        for path in sorted((ROOT / "data/rulesets" / ruleset / "native/items").glob("structured-*.json")):
            for source in read(path):
                code = source.get("type", "").split("|")[0]
                if (source.get("kind") not in ("baseitem", "item") or
                        source.get("rarity") != "none" or code not in CATEGORIES or
                        source["id"] in EXCLUDED):
                    continue
                identity = ruleset, source["id"]
                if identity in source_seen:
                    raise ValueError("Duplicate source " + str(identity))
                source_seen.add(identity)
                source_counts[ruleset] += 1
                canonical = ALIASES.get(source["id"], source["id"])
                rows[canonical].append((ruleset, path, source, code))
    working = {}
    for directory in ("equipment", "magic"):
        for path in sorted((PACKAGE / "working/items" / directory).glob("*.json")):
            original = read(path)
            identity = original["id"]
            if identity in working:
                raise ValueError("Duplicate staged identity " + identity)
            working[identity] = (path, original)
    taxonomy = {row["id"]: row for row in read(PACKAGE / "native/equipment-qualifications.json")["equipmentTypes"]}
    definitions, divergences, conflicts, unresolved, categories_conflict, missing = [], {}, [], [], [], []
    for identity, entries in sorted(rows.items()):
        if len({x[0] for x in entries}) != len(entries):
            raise ValueError("Ambiguous source alias " + identity)
        # Only exact canonical IDs supply the display name; prefer the modern
        # name if both exact identities exist, but retain the preserved name.
        preferred = next((x for x in reversed(entries) if x[2]["id"] == identity), entries[0])
        preserved = working.get(identity)
        name = preserved[1]["name"] if preserved else preferred[2]["name"]
        kinds = {CATEGORIES[x[3]] for x in entries}
        category = next(iter(kinds)) if len(kinds) == 1 else "unresolved"
        if category == "unresolved":
            categories_conflict.append({"id": identity, "sourceCategories": sorted(kinds)})
        # Native Weighted Net is an entangling weapon; preserve the edition
        # disagreement in source references and the reconciliation report.
        if identity == "baseitem.net":
            category = "weapon"
        item = {"id": identity, "name": name, "kind": "item", "inventoryCategory": category}
        if identity in LINKS:
            equipment = taxonomy[LINKS[identity]]
            if equipment["equipmentCategory"] != category:
                raise ValueError("Qualification mismatch " + identity)
            item["equipmentTypeId"] = equipment["id"]
            if identity == "baseitem.shield":
                # Use the approved native name for acquisition. The same ID
                # and source references still link the legacy Shield.
                item["name"] = equipment["name"]
        masses = [source.get("weight") if number(source.get("weight")) else None
                  for _, _, source, _ in entries]
        known = {mass for mass in masses if mass is not None}
        if len(known) == 1 and None not in masses:
            item.update(weight=masses[0], weightUnit="lb")
        elif len(known) > 1:
            item["weightResolution"] = "source-conflict"
            conflicts.append({"id": identity, "sourceWeights": dict(zip((x[0] for x in entries), masses))})
        else:
            item["weightResolution"] = "source-incomplete"
            unresolved.append(identity)
        item["requiresAttunement"] = False
        if preserved:
            item["sourceReference"] = preserved[0].relative_to(PACKAGE).as_posix()
        else:
            missing.append(identity)
        refs = []
        for ruleset, path, source, code in entries:
            ref = {"rulesetId": ruleset, "definitionId": source["id"],
                   "release": source["source"]["release"],
                   "sourcePath": path.relative_to(ROOT).as_posix(), "sourceType": code}
            if number(source.get("weight")):
                ref["weightPounds"] = source["weight"]
            if number(source.get("value")):
                ref["valueCopper"] = source["value"]
            refs.append(ref)
        item["srdReferences"] = refs
        item["status"] = "inventory-facts-only"
        if identity in ARMOR_STANDARD_LINKS:
            apply_ordinary_armor(item, taxonomy[ARMOR_STANDARD_LINKS[identity]])
        elif identity in ARMOR_REFERENCE_VARIANTS:
            equipment_id, added_mass, protection, acp = ARMOR_REFERENCE_VARIANTS[identity]
            name = item["name"]
            apply_ordinary_armor(item, taxonomy[equipment_id])
            item.update(name=name, weight=item["weight"] + added_mass, armorVariantAdjustments={
                "protectionContribution": protection, "armorCheckPenalty": acp,
            })
        elif identity in ARMOR_UNRESOLVED_VARIANTS:
            item.update(status="armor-variant-unresolved",
                        armorVariantReconciliation=ARMOR_UNRESOLVED_VARIANTS[identity])
        definitions.append(item)
        if preserved:
            historical = dict(preserved[1])
            status = historical.pop("baselineStatus", None)
            if status not in ("retained-native-definition", "pending-native-reconciliation"):
                raise ValueError("Unexpected source status " + identity)
            divergences[identity] = {
                "reconciliationDocument": RECONCILIATION,
                "sourceBaselineStatus": status,
                "reason": "Owner-authorized nonmagical item identity and physical inventory facts; edition references retain differences; preserved staged mechanics are unchanged and not executed.",
                "changedPaths": sorted(changed_paths(item, historical)),
            }
            if identity in ARMOR_STANDARD_LINKS or identity in ARMOR_REFERENCE_VARIANTS or identity in ARMOR_UNRESOLVED_VARIANTS:
                divergences[identity].update(
                    reconciliationDocument=ARMOR_RECONCILIATION,
                    reason="Owner-approved ordinary armor reconciliation; native reference statistics or explicitly unresolved variant status replace source assumptions; edition references and staged mechanics remain unchanged.")
            elif identity == "baseitem.shield":
                divergences[identity]["reason"] = (
                    "Publish the approved Light Shield name under the existing inventory identity. "
                    "The preserved Shield name and source statistics remain in the edition and working records.")
    for identity, equipment_id in sorted(ARMOR_ADDITIONAL_LINKS.items()):
        if identity in rows or identity in working:
            raise ValueError("Additional armor identity conflicts with source " + identity)
        item = {"id": identity, "name": taxonomy[equipment_id]["name"], "kind": "item",
                "inventoryCategory": "armor", "requiresAttunement": False,
                "sourceReference": equipment_id, "srdReferences": []}
        apply_ordinary_armor(item, taxonomy[equipment_id])
        definitions.append(item)
    # Existing four native definitions and any previous generated identities
    # must survive. Never silently discard an independently promoted item.
    previous = {row["id"]: row for row in read(NATIVE)}
    current = {row["id"]: row for row in definitions}
    if not previous.keys() <= current.keys():
        raise ValueError("Existing native item omitted: " + str(previous.keys() - current.keys()))
    for identity, row in previous.items():
        if identity in ARMOR_STANDARD_LINKS or identity in ARMOR_REFERENCE_VARIANTS:
            # Only explicit approved armor may replace source mass/link.
            approved = current[identity]
            source_masses = {ref.get("weightPounds") for ref in approved["srdReferences"]}
            if row.get("equipmentTypeId") not in (None, approved["equipmentTypeId"]) or row.get("weight") not in source_masses | {approved["weight"]}:
                raise ValueError("Unexpected prior armor identity or mass " + identity)
            continue
        if row.get("equipmentTypeId") != current[identity].get("equipmentTypeId"):
            raise ValueError("Existing qualification changed " + identity)
        if row.get("weight") != current[identity].get("weight"):
            raise ValueError("Existing weight changed " + identity)
    covered = {(ref["rulesetId"], ref["definitionId"]) for item in definitions for ref in item["srdReferences"]}
    if covered != source_seen:
        raise ValueError("Incomplete source coverage")
    report = {
        "status": "candidate-inventory-facts-only",
        "sourceScope": "Both edition-local structured SRD catalogs: nonmagical base items, portable gear, tools, ammunition, food, trade goods and tack. Excludes mounts, livestock, vehicles, ships, services, magic items, groups and variant templates.",
        "counts": {"source5e": source_counts["dnd-5e"], "source55e": source_counts["dnd-5-5e"],
                   "canonical": len(definitions), "massResolved": sum("weight" in x for x in definitions),
                   "conflicts": len(conflicts), "unknown": len(unresolved),
                   "qualificationLinks": sum("equipmentTypeId" in x for x in definitions),
                   "stagedMirrors": len(divergences), "missingWorking": len(missing)},
        "categories": dict(sorted(Counter(x["inventoryCategory"] for x in definitions).items())),
        "ordinaryArmorReferences": len(ARMOR_STANDARD_LINKS) + len(ARMOR_ADDITIONAL_LINKS) + len(ARMOR_REFERENCE_VARIANTS),
        "unresolvedArmorVariants": ARMOR_UNRESOLVED_VARIANTS,
        "renamedSourceIds": ALIASES, "weightConflicts": conflicts, "unresolvedWeightIds": unresolved,
        "categoryConflicts": categories_conflict, "withoutStagedMirror": missing,
    }
    return definitions, divergences, report

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--write", action="store_true")
    parser.add_argument("--emit", action="store_true")
    args = parser.parse_args()
    items, divergences, report = generate()
    if args.write:
        ledger = read(LEDGER)
        ledger["sourceDivergences"].update(divergences)
        for path, data in ((NATIVE, items), (LEDGER, ledger), (REPORT, report)):
            path.write_text(dump(data), encoding="utf-8")
    if args.emit:
        for item in items:
            print("BASIC_ITEM_DEF " + json.dumps(item, ensure_ascii=True, separators=(",", ":")))
        for identity, divergence in divergences.items():
            print("BASIC_ITEM_DIVERGENCE " + json.dumps([identity, divergence], ensure_ascii=True, separators=(",", ":")))
        print("BASIC_ITEM_REPORT " + json.dumps(report, ensure_ascii=True, separators=(",", ":")))
    print(json.dumps(report["counts"], indent=2))

if __name__ == "__main__":
    main()
