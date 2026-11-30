#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
对比两版结果，生成 comparison.csv。
用法：
  python evaluate.py results_template.json results_v1.json
"""

import argparse
import csv
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parent


def load(path):
    data = json.loads(Path(path).read_text(encoding="utf-8"))
    return {item["case_id"]: item for item in data}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("baseline", help="基线结果 JSON，例如 results_template.json")
    parser.add_argument("candidate", help="原型结果 JSON，例如 results_v1.json")
    parser.add_argument("--out", default=str(ROOT / "comparison.csv"))
    args = parser.parse_args()

    baseline = load(args.baseline)
    candidate = load(args.candidate)
    ids = list(candidate.keys())

    rows = []
    for case_id in ids:
        b = baseline.get(case_id, {})
        c = candidate.get(case_id, {})
        b_out = b.get("output", {})
        c_out = c.get("output", {})
        b_usage = b.get("usage") or {}
        c_usage = c.get("usage") or {}
        rows.append({
            "case_id": case_id,
            "category": c.get("category", ""),
            "baseline_mode": b.get("mode", ""),
            "candidate_mode": c.get("mode", ""),
            "baseline_latency": b.get("latency_sec", ""),
            "candidate_latency": c.get("latency_sec", ""),
            "candidate_tokens": c_usage.get("total_tokens", ""),
            "candidate_errors": "；".join(c.get("errors", [])),
            "baseline_summary": b_out.get("summary", ""),
            "candidate_summary": c_out.get("summary", ""),
            "manual_relevance_baseline": "",
            "manual_relevance_candidate": "",
            "notes": "",
        })

    out = Path(args.out)
    with open(out, "w", encoding="utf-8-sig", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=list(rows[0].keys()) if rows else [])
        writer.writeheader()
        writer.writerows(rows)

    total = len(rows)
    fallback = sum(1 for row in rows if row["candidate_mode"] == "fallback")
    avg_latency = sum(float(row["candidate_latency"] or 0) for row in rows) / total if total else 0
    tokens = sum(int(row["candidate_tokens"] or 0) for row in rows)
    print(f"共 {total} 条")
    print(f"候选版降级：{fallback} 条")
    print(f"候选版平均耗时：{avg_latency:.2f}s")
    print(f"候选版总 Token：{tokens}")
    print(f"已保存：{out}")
    print("请打开 CSV，在 manual_relevance_baseline / manual_relevance_candidate 两列按 1—5 分人工打分。")


if __name__ == "__main__":
    main()
