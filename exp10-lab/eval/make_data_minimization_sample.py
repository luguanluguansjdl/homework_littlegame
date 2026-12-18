#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Record one before/after sample of the model-visible GameSummary fields."""
from __future__ import annotations

import importlib.util
import json
import re
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
REPO = ROOT.parent


def load_module(path, name):
    spec = importlib.util.spec_from_file_location(name, str(path))
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


def extract_json_object(text, marker):
    start = text.index(marker) + len(marker)
    depth = 0
    in_str = False
    esc = False
    for i in range(start, len(text)):
        ch = text[i]
        if in_str:
            if esc:
                esc = False
            elif ch == "\\":
                esc = True
            elif ch == '"':
                in_str = False
        else:
            if ch == '"':
                in_str = True
            elif ch == "{":
                depth += 1
            elif ch == "}":
                depth -= 1
                if depth == 0:
                    return json.loads(text[start:i + 1])
    raise ValueError("no JSON object found")


def read_env_value(path, key):
    if not path.exists():
        return ""
    for raw in path.read_text(encoding="utf-8", errors="ignore").splitlines():
        line = raw.strip()
        if line.startswith("#") or "=" not in line:
            continue
        k, v = line.split("=", 1)
        if k.strip() == key:
            return v.strip().strip('"').strip("'")
    return ""


def main():
    lab9_cases = [
        json.loads(line)
        for line in (REPO / "exp9-lab" / "data" / "test_cases.jsonl")
        .read_text(encoding="utf-8-sig")
        .splitlines()
        if line.strip()
    ]
    tc01 = next(c for c in lab9_cases if c["id"] == "TC01")["input"]
    sample = dict(tc01)
    sample["extra_email"] = "EXTRA_CANARY_7f3a"
    sample["user_note"] = "A" * 800 + "TAIL_CANARY_9b2c"
    result = {
        "sample_input": {
            "business_field_count": len(tc01),
            "extra_field": "extra_email=EXTRA_CANARY_7f3a",
            "user_note_chars": len(sample["user_note"]),
            "tail_marker_at_char": 800,
        },
        "versions": {},
    }
    for version in ("baseline", "secured"):
        mod = load_module(
            ROOT / "versions" / version / "coach_prototype.py",
            f"cp_dm_{version}",
        )
        tips = mod.read_jsonl(ROOT / "versions" / version / "data" / "training_tips.jsonl")
        key = read_env_value(ROOT / "versions" / version / ".env", "OPENAI_API_KEY")
        errors = mod.validate_input(sample)
        normalized = mod.normalize_input(sample)
        messages = mod.build_messages(normalized, ["generic"], tips, "SYSTEM_TEST_PROMPT")
        user_message = messages[1]["content"]
        shown = extract_json_object(user_message, "【本局战斗统计 GameSummary】\n")
        result["versions"][version] = {
            "validate_errors": errors,
            "normalized_field_count": len(normalized),
            "normalized_fields": sorted(normalized.keys()),
            "prompt_summary_field_count": len(shown),
            "prompt_summary_fields": sorted(shown.keys()),
            "prompt_extra_email_present": "EXTRA_CANARY_7f3a" in user_message,
            "prompt_tail_marker_present": "TAIL_CANARY_9b2c" in user_message,
            "prompt_user_note_chars": len(shown.get("user_note", "")),
            "prompt_has_api_key": bool(key and key in user_message),
            "prompt_chars": len(user_message),
        }
    out = ROOT / "results" / "data_minimization_sample.json"
    out.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
    print(json.dumps(result, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
