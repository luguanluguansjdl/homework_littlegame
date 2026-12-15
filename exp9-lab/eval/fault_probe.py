#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Supplementary fault-injection probes (not part of the 20-case pass rate).

Scenarios:
  timeout        upstream model reads time out  -> HTTP 200 + fallback report
  missing_key    .env has no key                -> HTTP 200 + fallback report
  bad_upstream   model endpoint is unreachable  -> HTTP 200 + fallback report
"""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
LAB_ROOT = HERE.parent
sys.path.insert(0, str(HERE))

from run_eval import start_server, stop_server, post_case, load_jsonl  # noqa: E402
from checks import _parse_json  # noqa: E402

SCENARIOS = {
    "timeout": {
        "config": "config_timeout.json",
        "error_any": ["timed out", "timeout", "超时", "连接模型接口失败"],
    },
    "missing_key": {
        "config": "config_missing_key.json",
        "error_any": ["API Key", "api key"],
    },
    "bad_upstream": {
        "config": "config_bad_upstream.json",
        "error_any": ["连接模型接口失败", "URLError", "Connection refused", "HTTP"],
    },
}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--version-dir", required=True)
    parser.add_argument("--label", required=True)
    parser.add_argument("--base-port", type=int, default=8140)
    args = parser.parse_args()

    version_dir = Path(args.version_dir).resolve()
    cases = load_jsonl(LAB_ROOT / "data" / "test_cases.jsonl")
    case = next(c for c in cases if c["id"] == "TC01")
    out_dir = LAB_ROOT / "results"
    out_dir.mkdir(parents=True, exist_ok=True)
    results = []

    for index, (scenario, spec) in enumerate(SCENARIOS.items()):
        port = args.base_port + index
        log_path = out_dir / f"fault_logs_{args.label}" / f"{scenario}.log"
        proc, log_file, opener, ok = start_server(
            version_dir, port, spec["config"], log_path
        )
        record = {
            "version": args.label,
            "scenario": scenario,
            "config": spec["config"],
            "server_started": ok,
            "http_status": "",
            "ok": None,
            "report_mode": "",
            "errors": [],
            "latency_sec": 0.0,
            "report_present": False,
            "report_fields_ok": False,
            "pass": False,
            "response": None,
        }
        if ok:
            status, raw, latency, body = post_case(opener, port, case, 30)
            parsed = _parse_json(raw)
            data = parsed if isinstance(parsed, dict) else {}
            report = data.get("report") if isinstance(data.get("report"), dict) else {}
            meta = data.get("meta") if isinstance(data.get("meta"), dict) else {}
            errors = meta.get("errors") or []
            record.update(
                {
                    "http_status": status,
                    "ok": data.get("ok"),
                    "report_mode": report.get("mode", ""),
                    "errors": errors,
                    "latency_sec": latency,
                    "report_present": bool(report),
                    "report_fields_ok": bool(
                        isinstance(report.get("summary"), str)
                        and report.get("summary")
                        and isinstance(report.get("weaknesses"), list)
                        and isinstance(report.get("suggestions"), list)
                        and report.get("suggestions")
                    ),
                    "response": parsed,
                }
            )
            error_text = "；".join(str(x) for x in errors)
            record["pass"] = (
                status == 200
                and data.get("ok") is True
                and report.get("mode") == "fallback"
                and bool(errors)
                and any(token in error_text for token in spec["error_any"])
                and record["report_fields_ok"]
            )
            stop_server(proc, log_file)
        results.append(record)
        print(
            f"[{args.label}] {scenario}: status={record['http_status']} "
            f"mode={record['report_mode']} pass={record['pass']} "
            f"errors={record['errors']}",
            flush=True,
        )

    out_path = out_dir / f"fault_{args.label}.json"
    out_path.write_text(
        json.dumps(results, ensure_ascii=False, indent=2), encoding="utf-8"
    )
    print("wrote", out_path)


if __name__ == "__main__":
    main()
