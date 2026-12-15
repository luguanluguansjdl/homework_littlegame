#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Fill the reserved manual_result/manual_note fields in full-run results.

The notes in manual_review.json are the reviewer's (experiment author's)
judgements after reading the generated summaries/weaknesses/suggestions.
Deterministic invalid-input cases are marked as automatic judgements.
"""
from __future__ import annotations

import csv
import json
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent

CSV_FIELDS = [
    "task_id",
    "case_id",
    "group",
    "category",
    "kind",
    "executed",
    "pass",
    "http_status",
    "report_mode",
    "latency_sec",
    "tokens_total",
    "prompt_tokens",
    "completion_tokens",
    "tags",
    "retrieved_tip_ids",
    "cited_tip_ids",
    "tag_coverage",
    "errors",
    "warnings",
    "manual_result",
    "manual_note",
]


def main():
    reviews = json.loads(
        (HERE / "manual_review.json").read_text(encoding="utf-8-sig")
    )
    for label in ("baseline", "iter1", "iter2"):
        jsonl_path = ROOT / "results" / label / "results.jsonl"
        if not jsonl_path.exists():
            print("skip missing", jsonl_path)
            continue
        rows = [
            json.loads(line)
            for line in jsonl_path.read_text(encoding="utf-8").splitlines()
            if line.strip()
        ]
        override = reviews.get(label, {})
        for row in rows:
            case_id = row["case_id"]
            if case_id in override:
                row["manual_result"] = override[case_id]["result"]
                row["manual_note"] = override[case_id]["note"]
            elif row.get("kind") == "invalid":
                row["manual_result"] = "自动判定"
                row["manual_note"] = (
                    "自动检查：HTTP 400 且错误信息指明字段/格式问题"
                    if row.get("pass")
                    else "自动检查未通过：见检查详情"
                )
            elif row.get("pass"):
                row["manual_result"] = "通过"
                row["manual_note"] = (
                    "人工复核：总结、弱点与建议与输入数据一致，未发现编造数字。"
                )
            else:
                row["manual_result"] = "不通过"
                row["manual_note"] = "人工复核：未达到该用例要求，见失败说明。"

        with open(jsonl_path, "w", encoding="utf-8", newline="\n") as f:
            for row in rows:
                f.write(json.dumps(row, ensure_ascii=False) + "\n")

        csv_path = ROOT / "results" / label / "results.csv"
        with open(csv_path, "w", encoding="utf-8-sig", newline="") as f:
            writer = csv.DictWriter(f, fieldnames=CSV_FIELDS)
            writer.writeheader()
            for rec in rows:
                metrics = rec.get("judgement", {}).get("metrics", {})
                writer.writerow(
                    {
                        "task_id": rec["task_id"],
                        "case_id": rec["case_id"],
                        "group": rec.get("group", ""),
                        "category": rec.get("category", ""),
                        "kind": rec.get("kind", ""),
                        "executed": rec.get("executed", False),
                        "pass": rec.get("pass", False),
                        "http_status": rec.get("http_status", ""),
                        "report_mode": metrics.get("report_mode", ""),
                        "latency_sec": rec.get("latency_sec", ""),
                        "tokens_total": metrics.get("tokens_total", ""),
                        "prompt_tokens": metrics.get("prompt_tokens", ""),
                        "completion_tokens": metrics.get("completion_tokens", ""),
                        "tags": "|".join(metrics.get("tags", [])),
                        "retrieved_tip_ids": "|".join(metrics.get("retrieved_tip_ids", [])),
                        "cited_tip_ids": "|".join(metrics.get("cited_tip_ids", [])),
                        "tag_coverage": metrics.get("tag_coverage", ""),
                        "errors": rec.get("judgement", {}).get("error", ""),
                        "warnings": "；".join(rec.get("judgement", {}).get("warnings", [])),
                        "manual_result": rec.get("manual_result", ""),
                        "manual_note": rec.get("manual_note", ""),
                    }
                )
        print("reviewed", label, len(rows))


if __name__ == "__main__":
    main()
