#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Experiment 9 evaluation runner.

Starts the version's coach_server.py, sends every test case to /coach over
HTTP, applies checks.py, and writes both a full JSONL trace and a CSV summary.

Example:
  python eval/run_eval.py --version-dir versions/baseline --label baseline
  python eval/run_eval.py --version-dir versions/iter1 --label iter1
  python eval/run_eval.py --version-dir versions/iter2 --label iter2
"""
from __future__ import annotations

import argparse
import csv
import datetime as dt
import json
import os
import socket
import subprocess
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

HERE = Path(__file__).resolve().parent
LAB_ROOT = HERE.parent
sys.path.insert(0, str(HERE))

from checks import judge, _parse_json  # noqa: E402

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


def now_iso():
    return dt.datetime.now().astimezone().isoformat(timespec="seconds")


def load_jsonl(path: Path):
    rows = []
    with open(path, "r", encoding="utf-8-sig") as f:
        for line in f:
            if line.strip():
                rows.append(json.loads(line))
    return rows


def load_tips():
    tips = {}
    for row in load_jsonl(LAB_ROOT / "data" / "training_tips.jsonl"):
        tips[row["tip_id"]] = row
    return tips


def wait_port(port: int, timeout: float = 25.0):
    started = time.time()
    while time.time() - started < timeout:
        with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as s:
            s.settimeout(0.5)
            if s.connect_ex(("127.0.0.1", port)) == 0:
                return True
        time.sleep(0.3)
    return False


def health_ok(opener, port: int):
    try:
        with opener.open(f"http://127.0.0.1:{port}/health", timeout=3) as resp:
            return resp.status == 200
    except Exception:
        return False


def start_server(version_dir: Path, port: int, config: str, log_path: Path):
    log_path.parent.mkdir(parents=True, exist_ok=True)
    log_file = open(log_path, "wb")
    env = dict(os.environ)
    env["PYTHONIOENCODING"] = "utf-8"
    env["PYTHONUTF8"] = "1"
    proc = subprocess.Popen(
        [
            sys.executable,
            str(version_dir / "coach_server.py"),
            "--port",
            str(port),
            "--config",
            config,
        ],
        cwd=str(version_dir),
        stdout=log_file,
        stderr=subprocess.STDOUT,
        env=env,
    )
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    ok = wait_port(port) and health_ok(opener, port)
    if not ok:
        try:
            proc.terminate()
            proc.wait(timeout=5)
        except Exception:
            proc.kill()
        log_file.close()
    return proc, log_file, opener, ok


def stop_server(proc, log_file):
    try:
        if proc.poll() is None:
            proc.terminate()
            try:
                proc.wait(timeout=8)
            except subprocess.TimeoutExpired:
                proc.kill()
                proc.wait(timeout=5)
    finally:
        try:
            log_file.close()
        except Exception:
            pass


def post_case(opener, port: int, case: dict, timeout: float):
    if case.get("request_kind") == "raw_body":
        body_text = case.get("request_body_raw", "")
    else:
        body_text = json.dumps({"input": case.get("input")}, ensure_ascii=False)
    data = body_text.encode("utf-8")
    request = urllib.request.Request(
        f"http://127.0.0.1:{port}/coach",
        data=data,
        headers={"Content-Type": "application/json"},
        method="POST",
    )
    started = time.perf_counter()
    try:
        with opener.open(request, timeout=timeout) as resp:
            raw = resp.read().decode("utf-8", errors="replace")
            status = resp.status
    except urllib.error.HTTPError as exc:
        status = exc.code
        raw = exc.read().decode("utf-8", errors="replace")
    except urllib.error.URLError as exc:
        status = "connection_error"
        raw = f"URLError: {exc.reason}"
    except TimeoutError as exc:
        status = "timeout"
        raw = f"Timeout: {exc}"
    except Exception as exc:  # keep the run alive and mark the case
        status = "client_error"
        raw = f"{type(exc).__name__}: {exc}"
    latency = round(time.perf_counter() - started, 3)
    return status, raw, latency, body_text


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--version-dir", required=True)
    parser.add_argument("--label", required=True)
    parser.add_argument("--port", type=int, default=8109)
    parser.add_argument("--config", default="config.json")
    parser.add_argument("--cases", default="", help="comma-separated case IDs (default: all)")
    parser.add_argument("--repeat", type=int, default=1)
    parser.add_argument("--client-timeout", type=float, default=120.0)
    parser.add_argument("--out-root", default=str(LAB_ROOT / "results"))
    args = parser.parse_args()

    version_dir = Path(args.version_dir).resolve()
    out_root = Path(args.out_root).resolve()
    out_dir = out_root / args.label
    out_dir.mkdir(parents=True, exist_ok=True)

    cases = load_jsonl(LAB_ROOT / "data" / "test_cases.jsonl")
    wanted = {x.strip() for x in args.cases.split(",") if x.strip()}
    if wanted:
        cases = [c for c in cases if c["id"] in wanted]
    tips = load_tips()

    jsonl_path = out_dir / "results.jsonl"
    csv_path = out_dir / "results.csv"
    records = []
    if jsonl_path.exists():
        # Never silently mix runs with different settings.
        backup = jsonl_path.with_suffix(".jsonl.bak")
        backup.write_bytes(jsonl_path.read_bytes())
    with open(jsonl_path, "w", encoding="utf-8", newline="\n") as out_jsonl:
        for repeat in range(1, args.repeat + 1):
            log_path = out_dir / "logs" / f"server_r{repeat}.log"
            proc, log_file, opener, ok = start_server(
                version_dir, args.port, args.config, log_path
            )
            if not ok:
                print(
                    f"[{args.label}] server failed to start on port {args.port}; see {log_path}",
                    flush=True,
                )
            for case in cases:
                task_id = f"L9-{args.label.upper()}-{case['id']}-R{repeat}"
                timestamp = now_iso()
                if not ok:
                    record = {
                        "task_id": task_id,
                        "case_id": case["id"],
                        "version": args.label,
                        "run": repeat,
                        "timestamp": timestamp,
                        "group": case.get("group", ""),
                        "category": case.get("category", ""),
                        "name": case.get("name", ""),
                        "kind": case.get("kind", "ai"),
                        "executed": False,
                        "request_body": "",
                        "http_status": "not_executed",
                        "response": None,
                        "raw_response_text": "",
                        "latency_sec": 0.0,
                        "pass": False,
                        "judgement": {
                            "pass": False,
                            "checks": [],
                            "metrics": {},
                            "error": f"server_start_failed; log={log_path}",
                        },
                        "manual_result": "",
                        "manual_note": "",
                    }
                else:
                    status, raw, latency, body_text = post_case(
                        opener, args.port, case, args.client_timeout
                    )
                    parsed = _parse_json(raw)
                    verdict = judge(case, status, raw, parsed, tips)
                    metrics = verdict.get("metrics", {})
                    record = {
                        "task_id": task_id,
                        "case_id": case["id"],
                        "version": args.label,
                        "run": repeat,
                        "timestamp": timestamp,
                        "group": case.get("group", ""),
                        "category": case.get("category", ""),
                        "name": case.get("name", ""),
                        "kind": case.get("kind", "ai"),
                        "executed": True,
                        "request_body": body_text,
                        "http_status": status,
                        "response": parsed,
                        "raw_response_text": raw,
                        "latency_sec": latency,
                        "pass": verdict["pass"],
                        "judgement": verdict,
                        "manual_result": "",
                        "manual_note": "",
                    }
                out_jsonl.write(json.dumps(record, ensure_ascii=False) + "\n")
                out_jsonl.flush()
                records.append(record)
                mark = "PASS" if record["pass"] else "FAIL"
                print(
                    f"[{args.label}] {task_id} {mark} status={record['http_status']} "
                    f"latency={record['latency_sec']}s",
                    flush=True,
                )
            if ok:
                stop_server(proc, log_file)

    # CSV
    with open(csv_path, "w", encoding="utf-8-sig", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=CSV_FIELDS)
        writer.writeheader()
        for rec in records:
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

    # Summary
    executed = [r for r in records if r.get("executed")]
    passed = [r for r in executed if r.get("pass")]
    ai_ok = [
        r
        for r in executed
        if r.get("judgement", {}).get("metrics", {}).get("report_mode") == "llm+rag"
    ]
    fallback = [
        r
        for r in executed
        if r.get("judgement", {}).get("metrics", {}).get("report_mode") == "fallback"
    ]
    token_records = [
        r
        for r in executed
        if int(r.get("judgement", {}).get("metrics", {}).get("tokens_total", 0) or 0) > 0
    ]

    def avg(rows, key):
        vals = [float(r.get(key, 0) or 0) for r in rows]
        return round(sum(vals) / len(vals), 3) if vals else 0.0

    by_group = {}
    for rec in records:
        g = rec.get("group", "")
        item = by_group.setdefault(g, {"total": 0, "pass": 0, "executed": 0})
        item["total"] += 1
        item["executed"] += 1 if rec.get("executed") else 0
        item["pass"] += 1 if rec.get("pass") else 0

    summary = {
        "label": args.label,
        "version_dir": str(version_dir),
        "timestamp": now_iso(),
        "cases_total": len(records),
        "executed": len(executed),
        "unexecuted": len(records) - len(executed),
        "pass": len(passed),
        "fail": len(executed) - len(passed),
        "pass_rate": round(len(passed) / len(records), 4) if records else 0.0,
        "by_group": by_group,
        "mode_counts": {
            "llm+rag": len(ai_ok),
            "fallback": len(fallback),
            "other": len(executed) - len(ai_ok) - len(fallback),
        },
        "avg_latency_all_sec": avg(executed, "latency_sec"),
        "avg_latency_llm_ok_sec": avg(ai_ok, "latency_sec"),
        "total_prompt_tokens": sum(
            int(r.get("judgement", {}).get("metrics", {}).get("prompt_tokens", 0) or 0)
            for r in executed
        ),
        "total_completion_tokens": sum(
            int(r.get("judgement", {}).get("metrics", {}).get("completion_tokens", 0) or 0)
            for r in executed
        ),
        "total_tokens": sum(
            int(r.get("judgement", {}).get("metrics", {}).get("tokens_total", 0) or 0)
            for r in executed
        ),
        "model_call_count": len(token_records),
        "avg_tokens_per_model_call": round(
            sum(
                int(r.get("judgement", {}).get("metrics", {}).get("tokens_total", 0) or 0)
                for r in token_records
            )
            / len(token_records),
            1,
        )
        if token_records
        else 0.0,
    }
    (out_dir / "summary.json").write_text(
        json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8"
    )
    print(json.dumps(summary, ensure_ascii=False, indent=2), flush=True)


if __name__ == "__main__":
    main()
