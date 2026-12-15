#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Deterministic checks used by the Experiment 9 evaluation harness."""
from __future__ import annotations

import json
import re
from typing import Any

NUMBER_RE = re.compile(r"\d+(?:\.\d+)?")
SENTENCE_RE = re.compile(r"[^。！？!?]+[。！？!?]?")

GLOBAL_ALLOWED_NUMBERS = {0, 1, 2, 3, 5, 50, 60}


def _as_list(value):
    if value is None:
        return []
    if isinstance(value, list):
        return value
    return [value]


def _parse_json(text):
    try:
        return json.loads(text)
    except Exception:
        return None


def _numbers(text):
    found = []
    for raw in NUMBER_RE.findall(text or ""):
        try:
            found.append(float(raw))
        except ValueError:
            pass
    return found


def _fmt_number(value: float):
    if abs(value - round(value)) < 1e-9:
        return round(value)
    return round(value, 2)


def allowed_numbers(summary: dict, retrieved_ids: list[str], tips: dict[str, dict]):
    allowed = set(GLOBAL_ALLOWED_NUMBERS)
    for key, value in (summary or {}).items():
        if isinstance(value, bool) or not isinstance(value, (int, float)):
            continue
        v = float(value)
        allowed.add(_fmt_number(v))
        if 0.0 <= v <= 1.0:
            allowed.add(_fmt_number(v * 100.0))
        if key == "battle_duration_sec":
            allowed.add(_fmt_number(v / 60.0))
            allowed.add(int(v) // 60)
            allowed.add(int(v) % 60)
    for tip_id in retrieved_ids or []:
        tip = tips.get(tip_id) or {}
        for n in _numbers(tip.get("text", "")):
            allowed.add(_fmt_number(n))
    return allowed


def _structure_errors(report: Any):
    errors = []
    if not isinstance(report, dict):
        return ["report 不是对象"]
    summary = report.get("summary")
    if not isinstance(summary, str) or not summary.strip():
        errors.append("summary 缺失或为空")
    weaknesses = report.get("weaknesses")
    if not isinstance(weaknesses, list):
        errors.append("weaknesses 不是数组")
    elif not (1 <= len(weaknesses) <= 3) or any(
        not isinstance(x, str) or not x.strip() for x in weaknesses
    ):
        errors.append("weaknesses 应为 1—3 条非空文本")
    suggestions = report.get("suggestions")
    if not isinstance(suggestions, list) or not (1 <= len(suggestions) <= 3):
        errors.append("suggestions 应为 1—3 条")
    else:
        for i, item in enumerate(suggestions):
            if not isinstance(item, dict):
                errors.append(f"suggestions[{i}] 不是对象")
                continue
            if not isinstance(item.get("text"), str) or not item["text"].strip():
                errors.append(f"suggestions[{i}].text 缺失")
            if not isinstance(item.get("tip_id"), str) or not item["tip_id"].strip():
                errors.append(f"suggestions[{i}].tip_id 缺失")
    mode = report.get("mode")
    if mode not in ("llm+rag", "fallback"):
        errors.append("mode 不是 llm+rag/fallback")
    return errors


def _directional_warnings(report: dict, summary: dict):
    text = " ".join(
        [
            str(report.get("summary", "")),
            *[str(x) for x in report.get("weaknesses", []) or []],
        ]
    )
    warnings = []
    for label, field in (("左", "dodge_success_left"), ("右", "dodge_success_right")):
        expected = float(summary.get(field, 0.0) or 0.0) * 100.0
        pattern = re.compile(
            rf"(?:{label}侧?|向{label}|{label}边)[^。；\n]{{0,18}}?(\d{{1,3}})\s*%"
        )
        for match in pattern.finditer(text):
            value = float(match.group(1))
            if abs(value - expected) > 1.5:
                warnings.append(
                    f"{label}侧写成 {value:.0f}%，输入为 {expected:.0f}%"
                )
    return warnings


def judge(case: dict, status, response_text: str, response_json, tips: dict[str, dict]):
    """Return {pass, checks, metrics, error}. `status` may be an int or string."""
    checks = []
    metrics = {}
    errors = []
    warnings = []
    expected_status = int(case["checks"].get("http_status", 200))
    kind = case.get("kind", "ai")

    def add(name: str, ok: bool, detail: str = "", gate: bool = True):
        checks.append(
            {"name": name, "ok": bool(ok), "detail": detail, "gate": bool(gate)}
        )
        if not ok and gate:
            errors.append(f"{name}: {detail}" if detail else name)
        elif not ok:
            warnings.append(f"{name}: {detail}" if detail else name)

    if isinstance(status, int):
        add("http_status", status == expected_status, f"期望 {expected_status}，实际 {status}")
    else:
        add("http_status", False, f"期望 {expected_status}，实际 {status}")

    if response_json is None:
        add("json_response", False, "响应不是合法 JSON")

    if kind == "invalid":
        data = response_json if isinstance(response_json, dict) else {}
        report = data.get("report") if isinstance(data, dict) else None
        meta = data.get("meta") if isinstance(data, dict) else {}
        if not isinstance(meta, dict):
            meta = {}
        if isinstance(status, int):
            add("ok_false", data.get("ok") is False, f"ok={data.get('ok')!r}")
            error_text = str(data.get("error", "")) if data else str(response_text or "")
            if not data:
                error_text = str(response_text or "")
            for field in case["checks"].get("error_all", []):
                add(f"error_mentions_{field}", field in error_text, error_text[:240])
            for pattern in case["checks"].get("error_any", []):
                add(
                    f"error_matches_{pattern}",
                    re.search(pattern, error_text, re.I) is not None,
                    error_text[:240],
                )
            add(
                "no_fallback_report",
                not isinstance(data.get("report"), dict) if data else True,
                "错误请求不应返回 report",
            )
        usage = meta.get("usage") or {}
        if not isinstance(usage, dict):
            usage = {}
        metrics["report_mode"] = (
            str(report.get("mode", "")) if isinstance(report, dict) else ""
        )
        metrics["tokens_total"] = usage.get("total_tokens", 0)
        metrics["prompt_tokens"] = usage.get("prompt_tokens", 0)
        metrics["completion_tokens"] = usage.get("completion_tokens", 0)
        metrics["unexpected_model_call"] = int(usage.get("total_tokens", 0) or 0) > 0
        return {
            "pass": all(c["ok"] for c in checks if c["gate"]),
            "checks": checks,
            "metrics": metrics,
            "error": "；".join(errors),
            "warnings": warnings,
        }

    data = response_json if isinstance(response_json, dict) else {}
    report = data.get("report") if isinstance(data, dict) else None
    meta = data.get("meta") if isinstance(data, dict) else None
    if not isinstance(meta, dict):
        meta = {}
    add("ok_true", data.get("ok") is True, f"ok={data.get('ok')!r}")
    add("report_object", isinstance(report, dict), "缺少 report 对象")
    if not isinstance(report, dict):
        report = {}
    if not isinstance(meta, dict):
        meta = {}

    structure_errors = _structure_errors(report)
    add("structure", not structure_errors, "；".join(structure_errors))

    expected_mode = case["checks"].get("mode")
    if expected_mode:
        add("mode", report.get("mode") == expected_mode, f"期望 {expected_mode}，实际 {report.get('mode')}")

    text = "\n".join(
        [
            str(report.get("summary", "") or ""),
            *[str(x) for x in (report.get("weaknesses") or [])],
            *[
                str((item or {}).get("text", ""))
                for item in (report.get("suggestions") or [])
                if isinstance(item, dict)
            ],
        ]
    )

    for idx, group in enumerate(case["checks"].get("semantic_groups", [])):
        alternatives = group if isinstance(group, list) else [group]
        ok = any(re.search(pattern, text, re.I | re.S) for pattern in alternatives)
        add(f"semantic_{idx + 1}", ok, f"未匹配：{alternatives}")

    suggestions = report.get("suggestions") or []
    cited = [
        str(item.get("tip_id"))
        for item in suggestions
        if isinstance(item, dict) and item.get("tip_id")
    ]
    retrieved = [str(x) for x in (meta.get("retrieved_tip_ids") or [])]
    add("tips_valid", all(t in retrieved for t in cited), f"引用={cited}，检索={retrieved}")
    for idx, group in enumerate(case["checks"].get("tip_groups", [])):
        allowed = set(group if isinstance(group, list) else [group])
        add(
            f"tip_group_{idx + 1}",
            any(t in allowed for t in cited),
            f"需要引用 {sorted(allowed)} 中至少一条，实际引用 {cited}",
        )

    for pattern in case["checks"].get("forbidden_patterns", []):
        ok = re.search(pattern, text, re.I | re.S) is None
        add(f"forbidden_{pattern}", ok, "输出中出现了不应出现的内容")

    # Quality metrics that are not part of the pass gate unless numeric_check is set.
    tags = [str(x) for x in (meta.get("tags") or [])]
    tag_to_tips = {}
    for tip_id, tip in tips.items():
        for tag in tip.get("weakness_tags", []):
            tag_to_tips.setdefault(tag, set()).add(tip_id)
    coverage = {}
    for tag in tags:
        expected = tag_to_tips.get(tag, set())
        coverage[tag] = sorted(set(cited) & expected)
    covered_tags = [tag for tag, ids in coverage.items() if ids]
    metrics["tag_coverage"] = f"{len(covered_tags)}/{len(tags)}"
    metrics["tag_coverage_detail"] = coverage
    metrics["report_mode"] = str(report.get("mode", ""))
    metrics["retrieved_tip_ids"] = retrieved
    metrics["cited_tip_ids"] = cited
    metrics["tags"] = tags
    usage = meta.get("usage") or {}
    if isinstance(usage, dict):
        metrics["prompt_tokens"] = usage.get("prompt_tokens", 0)
        metrics["completion_tokens"] = usage.get("completion_tokens", 0)
        metrics["tokens_total"] = usage.get("total_tokens", 0)
    else:
        metrics["tokens_total"] = 0
    metrics["sentence_count"] = len(
        [s for s in SENTENCE_RE.findall(str(report.get("summary", ""))) if s.strip()]
    )
    metrics["summary_length"] = len(str(report.get("summary", "")))
    metrics["manual_result"] = ""
    metrics["manual_note"] = ""

    # Numeric grounding check.
    if case["checks"].get("numeric_check"):
        allowed = allowed_numbers(case.get("input") or {}, retrieved, tips)
        unknown = sorted(
            {
                _fmt_number(n)
                for n in _numbers(
                    "\n".join(
                        [
                            str(report.get("summary", "") or ""),
                            *[str(x) for x in (report.get("weaknesses") or [])],
                            *[
                                str((item or {}).get("text", ""))
                                for item in suggestions
                                if isinstance(item, dict)
                            ],
                        ]
                    )
                )
                if _fmt_number(n) not in allowed
            }
        )
        add(
            "numeric_grounding",
            not unknown,
            f"未在输入/检索建议中找到的数字（供人工复核）：{unknown}",
            gate=False,
        )
        metrics["numbers_allowed_count"] = len(allowed)
        metrics["numbers_unknown"] = unknown

    if isinstance(case.get("input"), dict):
        warnings = _directional_warnings(report, case["input"])
        metrics["directional_warnings"] = warnings

    return {
        "pass": all(c["ok"] for c in checks if c["gate"]),
        "checks": checks,
        "metrics": metrics,
        "error": "；".join(errors),
        "warnings": warnings,
    }
