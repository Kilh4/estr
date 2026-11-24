"""Validate the published screen contracts, including references across fields."""
import json
from pathlib import Path

from jsonschema import Draft202012Validator

SCREENS = Path(__file__).resolve().parents[2] / "contracts" / "screens"


def verify(path, validator):
    screen = json.loads(path.read_text(encoding="utf-8"))
    validator.validate(screen)
    if path.name != screen["id"] + ".screen.json":
        raise ValueError(f"{path.name}: file name must match screen id")

    fields = {}
    for section in screen["header"]:
        for field in section["fields"]:
            name = field["name"]
            if name in fields:
                raise ValueError(f"{path.name}: repeated field {name}")
            values = [option["value"] for option in field.get("options", [])]
            if len(set(values)) != len(values):
                raise ValueError(f"{name}: repeated option")
            fields[name] = field

    for rule in screen["fieldRules"]:
        when = rule["when"]
        source = fields.get(when["field"])
        if source is None or rule["target"] not in fields:
            raise ValueError(f"{path.name}: unknown source or target in {rule}")
        if source["type"] == "select":
            allowed = {option["value"] for option in source["options"]}
            if set(when["oneOf"]) - allowed:
                raise ValueError(f"{path.name}: unknown choice in {rule}")
    print(f"OK {screen['id']} ({len(fields)} fields, {len(screen['fieldRules'])} rules)")


if __name__ == "__main__":
    schema = json.loads((SCREENS / "screen.schema.json").read_text(encoding="utf-8"))
    Draft202012Validator.check_schema(schema)
    validator = Draft202012Validator(schema)
    paths = sorted(SCREENS.glob("*.screen.json"))
    if not paths:
        raise SystemExit("No published screens")
    for path in paths:
        verify(path, validator)
