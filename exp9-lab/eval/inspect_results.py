#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Print failed checks and report text for an evaluation label."""
from __future__ import annotations

import argparse
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("label")
    parser.add_argument("--all", action="store_true", help="also print passing cases")
    parser.add_argument("--out-root", default=str(ROOT / "results"))
    args = parser.parse_args()
    path = Path(args.out_root) / args.label / "results.jsonl"
    rows = [json.loads(line) for line in path.read_text(encoding="utf-8").splitlines() if line.strip()]
    for row in rows:
        if row["pass"] and not args.all:
            continue
        judgement = row.get("judgement", {})
        print("=" * 24, row["case_id"], row.get("http_status"), "PASS" if row["pass"] else "FAIL")
        failed = [c for c in judgement.get("checks", []) if not c["ok"]]
        for check in failed:
            print("  -", check["name"], ":", check.get("detail", "")[:300])
        metrics = judgement.get("metrics", {})
        print(
            "  mode=",
            metrics.get("report_mode"),
            "tags=",
            metrics.get("tags"),
            "retrieved=",
            metrics.get("retrieved_tip_ids"),
            "cited=",
            metrics.get("cited_tip_ids"),
            "coverage=",
            metrics.get("tag_coverage"),
            "tokens=",
            metrics.get("tokens_total"),
        )
        response = row.get("response") or {}
        report = response.get("report") if isinstance(response, dict) else None
        if isinstance(report, dict):
            print("  summary:", report.get("summary"))
            print("  weaknesses:", report.get("weaknesses"))
            print("  suggestions:", report.get("suggestions"))
            meta = response.get("meta") or {}
            if meta.get("errors"):
                print("  meta.errors:", meta.get("errors"))
        else:
            print("  raw:", str(row.get("raw_response_text", ""))[:300])


if __name__ == "__main__":
    main()
