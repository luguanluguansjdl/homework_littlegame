#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
实验7/8 本地 AI 服务：把 coach_prototype.py 暴露成 HTTP 接口。

启动：
  python coach_server.py
  python coach_server.py --port 8000

Unity 调用：
  POST http://127.0.0.1:8000/coach
  Content-Type: application/json
  Body: {"input": { ...GameSummary... }}

返回：
  {"ok": true, "report": {...}, "meta": {...}}
  模型失败时仍然返回 200，report.mode = "fallback"，meta.errors 说明原因。
"""

import argparse
import json
import sys
import time
import traceback
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT))

import coach_prototype as cp  # noqa: E402


class CoachHandler(BaseHTTPRequestHandler):
    server_version = "CoachServer/1.0"
    config = None
    system_prompt = ""
    tips = []

    def log_message(self, fmt, *args):
        print("[HTTP] " + (fmt % args))

    def _send(self, code, payload):
        data = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(data)))
        self.send_header("Access-Control-Allow-Origin", "*")
        self.send_header("Access-Control-Allow-Methods", "POST, GET, OPTIONS")
        self.send_header("Access-Control-Allow-Headers", "Content-Type")
        self.end_headers()
        self.wfile.write(data)

    def do_OPTIONS(self):
        self._send(200, {"ok": True})

    def do_GET(self):
        if self.path == "/health":
            self._send(200, {"ok": True, "service": "coach", "model": self.config.get("model")})
        else:
            self._send(404, {"ok": False, "error": "not found"})

    def do_POST(self):
        if self.path != "/coach":
            self._send(404, {"ok": False, "error": "not found"})
            return

        try:
            length = int(self.headers.get("Content-Length", "0"))
            raw = self.rfile.read(length)
        except (ValueError, OSError) as exc:
            self._send(400, {"ok": False, "error": f"请求体读取失败：{exc}"})
            return

        try:
            payload = json.loads(raw.decode("utf-8"))
        except (json.JSONDecodeError, UnicodeDecodeError) as exc:
            self._send(400, {"ok": False, "error": f"请求体不是合法 JSON：{exc}"})
            return
        if not isinstance(payload, dict):
            self._send(400, {"ok": False, "error": "请求体必须是 JSON 对象"})
            return
        if "input" not in payload:
            self._send(400, {"ok": False, "error": "请求体缺少 input 对象"})
            return

        input_errors = cp.validate_input(payload["input"])
        if input_errors:
            self._send(
                400,
                {
                    "ok": False,
                    "error": "输入不合法：" + "；".join(input_errors),
                    "details": input_errors,
                },
            )
            return

        try:
            summary = cp.normalize_input(payload["input"])
            started = time.time()
            tags = cp.derive_tags(summary)
            tips = cp.retrieve_tips(self.tips, tags, int(self.config.get("top_k", 3)))
            usage = {}
            errors = []

            try:
                messages = cp.build_messages(summary, tags, tips, self.system_prompt)
                text, usage = cp.call_llm(self.config, messages)
                report = cp.parse_json_output(text)
                errors = cp.validate_report(report, tags, tips)
                if errors:
                    raise ValueError("；".join(errors))
                report["mode"] = "llm+rag"
            except Exception as exc:
                # 模型失败时不让 Unity 端崩溃，返回模板报告 + 错误原因
                errors = [str(exc)]
                report = cp.template_report(summary, tags, tips)
                report["mode"] = "fallback"
                traceback.print_exc()

            elapsed = round(time.time() - started, 2)
            self._send(200, {
                "ok": True,
                "report": report,
                "meta": {
                    "mode": report.get("mode"),
                    "tags": tags,
                    "retrieved_tip_ids": [tip["tip_id"] for tip in tips],
                    "latency_sec": elapsed,
                    "usage": usage,
                    "errors": errors,
                },
            })
        except Exception as exc:
            traceback.print_exc()
            self._send(500, {"ok": False, "error": f"服务内部错误：{exc}"})


def main():
    parser = argparse.ArgumentParser(description="Experiment 7/8 local coach server")
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=8000)
    parser.add_argument("--config", default=str(ROOT / "config.json"))
    args = parser.parse_args()

    cp.load_env()
    config = cp.load_config(args.config)
    system_prompt = Path(config["prompt_file"]).read_text(encoding="utf-8-sig")
    tips = cp.read_jsonl(config["tips_file"])

    CoachHandler.config = config
    CoachHandler.system_prompt = system_prompt
    CoachHandler.tips = tips

    server = ThreadingHTTPServer((args.host, args.port), CoachHandler)
    print(f"Coach server: http://{args.host}:{args.port}/coach")
    print(f"Model: {config.get('model')}  Prompt: {config.get('prompt_file')}")
    print("Ctrl+C 停止。")
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        print("\n停止服务。")
    finally:
        server.server_close()


if __name__ == "__main__":
    main()
