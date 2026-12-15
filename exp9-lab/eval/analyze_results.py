#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Build comparison tables, regression/stability tables and report_data.json."""
from __future__ import annotations

import csv
import datetime as dt
import json
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
RESULTS = ROOT / "results"
LABELS = ("baseline", "iter1", "iter2")
STABILITY_LABELS = ("stability_baseline", "stability_iter2")


def load_jsonl(path: Path):
    return [
        json.loads(line)
        for line in path.read_text(encoding="utf-8").splitlines()
        if line.strip()
    ]


def coverage_fraction(record):
    value = record.get("judgement", {}).get("metrics", {}).get("tag_coverage", "")
    try:
        a, b = value.split("/")
        return int(a), int(b)
    except Exception:
        return 0, 0


def summarize(records, cases):
    ai = [r for r in records if r.get("kind") == "ai"]
    invalid = [r for r in records if r.get("kind") == "invalid"]
    ai_pass = sum(1 for r in ai if r.get("pass"))
    inv_pass = sum(1 for r in invalid if r.get("pass"))
    modes = {}
    for r in ai:
        mode = r.get("judgement", {}).get("metrics", {}).get("report_mode", "")
        modes[mode] = modes.get(mode, 0) + 1
    executed = [r for r in records if r.get("executed")]
    llm_ok = [r for r in ai if r.get("judgement", {}).get("metrics", {}).get("report_mode") == "llm+rag"]
    model_calls = [
        r
        for r in executed
        if int(r.get("judgement", {}).get("metrics", {}).get("tokens_total", 0) or 0) > 0
    ]
    cov_num = cov_den = 0
    for r in ai:
        a, b = coverage_fraction(r)
        cov_num += a
        cov_den += b

    def avg(rows, key="latency_sec"):
        return round(sum(float(r.get(key, 0) or 0) for r in rows) / len(rows), 3) if rows else 0.0

    prompt = sum(
        int(r.get("judgement", {}).get("metrics", {}).get("prompt_tokens", 0) or 0)
        for r in executed
    )
    completion = sum(
        int(r.get("judgement", {}).get("metrics", {}).get("completion_tokens", 0) or 0)
        for r in executed
    )
    total_tokens = prompt + completion
    return {
        "cases_total": len(records),
        "passed": sum(1 for r in records if r.get("pass")),
        "failed": sum(1 for r in records if not r.get("pass")),
        "pass_rate": round(sum(1 for r in records if r.get("pass")) / len(records), 4),
        "ai_total": len(ai),
        "ai_passed": ai_pass,
        "ai_pass_rate": round(ai_pass / len(ai), 4) if ai else 0.0,
        "invalid_total": len(invalid),
        "invalid_passed": inv_pass,
        "invalid_pass_rate": round(inv_pass / len(invalid), 4) if invalid else 0.0,
        "mode_llm_rag": modes.get("llm+rag", 0),
        "mode_fallback": modes.get("fallback", 0),
        "fallback_rate": round(modes.get("fallback", 0) / len(ai), 4) if ai else 0.0,
        "avg_latency_all_sec": avg(executed),
        "avg_latency_ai_ok_sec": avg(llm_ok),
        "avg_latency_ai_all_sec": avg(ai),
        "avg_latency_invalid_sec": avg(invalid),
        "prompt_tokens": prompt,
        "completion_tokens": completion,
        "total_tokens": total_tokens,
        "model_call_count": len(model_calls),
        "avg_tokens_per_model_call": round(
            sum(
                int(r.get("judgement", {}).get("metrics", {}).get("tokens_total", 0) or 0)
                for r in model_calls
            )
            / len(model_calls),
            1,
        )
        if model_calls
        else 0.0,
        "tag_coverage": f"{cov_num}/{cov_den}",
        "tag_coverage_rate": round(cov_num / cov_den, 4) if cov_den else 0.0,
        "manual_result_counts": {
            "通过": sum(1 for r in ai if r.get("manual_result") == "通过"),
            "需改进": sum(1 for r in ai if r.get("manual_result") == "需改进"),
            "不通过": sum(1 for r in ai if r.get("manual_result") == "不通过"),
        },
    }


def transition(prev, curr):
    if not prev and curr:
        return "新增通过"
    if prev and not curr:
        return "由通过变为未通过"
    if not prev and not curr:
        return "仍未通过"
    return "保持通过"


def main():
    cases = load_jsonl(ROOT / "data" / "test_cases.jsonl")
    case_by_id = {c["id"]: c for c in cases}
    rows_by_label = {
        label: {r["case_id"]: r for r in load_jsonl(RESULTS / label / "results.jsonl")}
        for label in LABELS
    }

    versions = {
        label: summarize(list(rows_by_label[label].values()), cases) for label in LABELS
    }

    comparison = []
    for case in cases:
        cid = case["id"]
        recs = {label: rows_by_label[label][cid] for label in LABELS}
        row = {
            "case_id": cid,
            "group": case.get("group", ""),
            "category": case.get("category", ""),
            "name": case.get("name", ""),
            "kind": case.get("kind", ""),
            "baseline_pass": recs["baseline"]["pass"],
            "iter1_pass": recs["iter1"]["pass"],
            "iter2_pass": recs["iter2"]["pass"],
            "baseline_mode": recs["baseline"]["judgement"]["metrics"].get("report_mode", ""),
            "iter1_mode": recs["iter1"]["judgement"]["metrics"].get("report_mode", ""),
            "iter2_mode": recs["iter2"]["judgement"]["metrics"].get("report_mode", ""),
            "baseline_latency": recs["baseline"]["latency_sec"],
            "iter1_latency": recs["iter1"]["latency_sec"],
            "iter2_latency": recs["iter2"]["latency_sec"],
            "baseline_tokens": recs["baseline"]["judgement"]["metrics"].get("tokens_total", 0),
            "iter1_tokens": recs["iter1"]["judgement"]["metrics"].get("tokens_total", 0),
            "iter2_tokens": recs["iter2"]["judgement"]["metrics"].get("tokens_total", 0),
            "baseline_coverage": recs["baseline"]["judgement"]["metrics"].get("tag_coverage", ""),
            "iter1_coverage": recs["iter1"]["judgement"]["metrics"].get("tag_coverage", ""),
            "iter2_coverage": recs["iter2"]["judgement"]["metrics"].get("tag_coverage", ""),
            "iter1_change": transition(recs["baseline"]["pass"], recs["iter1"]["pass"]),
            "iter2_change": transition(recs["iter1"]["pass"], recs["iter2"]["pass"]),
            "baseline_to_final": transition(recs["baseline"]["pass"], recs["iter2"]["pass"]),
            "baseline_note": recs["baseline"].get("manual_note", ""),
            "iter2_note": recs["iter2"].get("manual_note", ""),
        }
        comparison.append(row)

    # comparison.csv
    with open(RESULTS / "comparison.csv", "w", encoding="utf-8-sig", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=list(comparison[0].keys()))
        writer.writeheader()
        writer.writerows(comparison)

    # regression.csv
    regression_rows = []
    regressions = {}
    for step, key in (("baseline->iter1", "iter1_change"), ("iter1->iter2", "iter2_change")):
        counts = {}
        for row in comparison:
            counts[row[key]] = counts.get(row[key], 0) + 1
        regressions[step] = counts
        regression_rows.append(
            {
                "step": step,
                "newly_passed": counts.get("新增通过", 0),
                "still_failed": counts.get("仍未通过", 0),
                "regressed": counts.get("由通过变为未通过", 0),
                "kept_passed": counts.get("保持通过", 0),
            }
        )
    with open(RESULTS / "regression.csv", "w", encoding="utf-8-sig", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=list(regression_rows[0].keys()))
        writer.writeheader()
        writer.writerows(regression_rows)

    # Stability
    stability_rows = []
    stability_summary = {}
    for label in STABILITY_LABELS:
        records = load_jsonl(RESULTS / label / "results.jsonl")
        by_case = {}
        for rec in records:
            cid = rec["case_id"]
            by_case.setdefault(cid, []).append(rec)
            stability_rows.append(
                {
                    "label": label,
                    "case_id": cid,
                    "run": rec["run"],
                    "pass": rec["pass"],
                    "mode": rec["judgement"]["metrics"].get("report_mode", ""),
                    "latency_sec": rec["latency_sec"],
                    "retrieved": "|".join(rec["judgement"]["metrics"].get("retrieved_tip_ids", [])),
                    "cited": "|".join(rec["judgement"]["metrics"].get("cited_tip_ids", [])),
                    "error": rec["judgement"].get("error", ""),
                    "summary": (rec.get("response") or {}).get("report", {}).get("summary", "")
                    if isinstance((rec.get("response") or {}).get("report"), dict)
                    else "",
                }
            )
        version_summary = {}
        for cid, recs in sorted(by_case.items()):
            version_summary[cid] = {
                "runs": len(recs),
                "pass_count": sum(1 for r in recs if r["pass"]),
                "pass_flags": [r["pass"] for r in recs],
                "modes": [r["judgement"]["metrics"].get("report_mode", "") for r in recs],
                "latencies": [round(r["latency_sec"], 3) for r in recs],
                "avg_latency": round(sum(r["latency_sec"] for r in recs) / len(recs), 3),
            }
        stability_summary[label] = version_summary
    with open(RESULTS / "stability.csv", "w", encoding="utf-8-sig", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=list(stability_rows[0].keys()))
        writer.writeheader()
        writer.writerows(stability_rows)

    faults = {}
    for label in LABELS:
        path = RESULTS / f"fault_{label}.json"
        if path.exists():
            faults[label] = json.loads(path.read_text(encoding="utf-8-sig"))

    # Cost estimate based on the public qwen-plus list price (non-thinking mode).
    prompt_tokens = sum(v["prompt_tokens"] for v in versions.values()) + sum(
        sum(
            int(r.get("judgement", {}).get("metrics", {}).get("prompt_tokens", 0) or 0)
            for r in load_jsonl(RESULTS / label / "results.jsonl")
        )
        for label in STABILITY_LABELS
    )
    completion_tokens = sum(v["completion_tokens"] for v in versions.values()) + sum(
        sum(
            int(r.get("judgement", {}).get("metrics", {}).get("completion_tokens", 0) or 0)
            for r in load_jsonl(RESULTS / label / "results.jsonl")
        )
        for label in STABILITY_LABELS
    )
    estimate_yuan = prompt_tokens / 1_000_000 * 0.8 + completion_tokens / 1_000_000 * 2.0

    report_data = {
        "generated_at": dt.datetime.now().astimezone().isoformat(timespec="seconds"),
        "model": "qwen-plus",
        "parameters": {
            "temperature": 0.2,
            "top_k": 3,
            "max_tokens": 800,
            "timeout_sec": 30,
        },
        "cases": cases,
        "versions": versions,
        "comparison": comparison,
        "regressions": regressions,
        "regression_table": regression_rows,
        "stability": stability_summary,
        "faults": faults,
        "cost": {
            "prompt_tokens": prompt_tokens,
            "completion_tokens": completion_tokens,
            "total_tokens": prompt_tokens + completion_tokens,
            "estimate_yuan": round(estimate_yuan, 4),
            "price_note": "按 qwen-plus 非思考模式公开标价（输入 0.8 元/百万 Token，输出 2 元/百万 Token）估算；不含冒烟与故障探测调用，实际以百炼账单为准。",
        },
    }
    (RESULTS / "report_data.json").write_text(
        json.dumps(report_data, ensure_ascii=False, indent=2), encoding="utf-8"
    )
    print(json.dumps(versions, ensure_ascii=False, indent=2))
    print("regressions:", regressions)
    print("cost:", report_data["cost"])
    print("wrote", RESULTS / "report_data.json")


if __name__ == "__main__":
    main()
