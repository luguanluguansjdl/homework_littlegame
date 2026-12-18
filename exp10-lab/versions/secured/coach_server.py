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
import threading
import time
import traceback
from collections import deque
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT))

import coach_prototype as cp  # noqa: E402


class CoachHandler(BaseHTTPRequestHandler):
    server_version = "CoachServer/2.0-secured"
    config = None
    system_prompt = ""
    tips = []
    _rate_lock = threading.Lock()
    _rate_events = {}

    def log_message(self, fmt, *args):
        print("[HTTP] " + (fmt % args))

    def _send(self, code, payload, extra_headers=None):
        data = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(data)))
        self.send_header("X-Content-Type-Options", "nosniff")
        self.send_header("Cache-Control", "no-store")
        origin = self.headers.get("Origin")
        allowed = (self.config or {}).get("allowed_origins", []) or []
        if origin and origin in allowed:
            self.send_header("Access-Control-Allow-Origin", origin)
            self.send_header("Access-Control-Allow-Methods", "POST, GET, OPTIONS")
            self.send_header("Access-Control-Allow-Headers", "Content-Type")
            self.send_header("Vary", "Origin")
        for key, value in (extra_headers or {}).items():
            self.send_header(key, value)
        self.end_headers()
        self.wfile.write(data)

    def _origin_allowed(self):
        origin = self.headers.get("Origin")
        if origin is None:
            return True
        allowed = (self.config or {}).get("allowed_origins", []) or []
        return origin in allowed

    def _allow_model_call(self):
        cfg = self.config or {}
        limit = int(cfg.get("rate_limit_per_minute", 0) or 0)
        window = float(cfg.get("rate_limit_window_sec", 60) or 60)
        if limit <= 0:
            return True, 0
        client = self.client_address[0]
        now = time.monotonic()
        with self.__class__._rate_lock:
            events = self.__class__._rate_events.setdefault(client, deque())
            while events and now - events[0] >= window:
                events.popleft()
            if len(events) >= limit:
                retry_after = max(1, int(window - (now - events[0])))
                return False, retry_after
            events.append(now)
        return True, 0

    def do_OPTIONS(self):
        if not self._origin_allowed():
            self._send(403, {"ok": False, "error": "不允许的跨域来源"})
            return
        self._send(200, {"ok": True})

    def do_GET(self):
        if self.path == "/health":
            self._send(200, {"ok": True, "service": "coach", "model": self.config.get("model")})
        else:
            self._send(404, {"ok": False, "error": "not found"})

    def do_POST(self):
        if not self._origin_allowed():
            self._send(403, {"ok": False, "error": "不允许的跨域来源"})
            return
        if self.path != "/coach":
            self._send(404, {"ok": False, "error": "not found"})
            return

        content_type = (self.headers.get("Content-Type", "") or "").split(";")[0].strip().lower()
        if content_type != "application/json":
            self._send(415, {"ok": False, "error": "Content-Type 必须是 application/json"})
            return

        max_body = int((self.config or {}).get("max_body_bytes", 32768) or 32768)
        try:
            length = int(self.headers.get("Content-Length", "0"))
        except (ValueError, OSError) as exc:
            self._send(400, {"ok": False, "error": f"请求体读取失败：{exc}"})
            return
        if length < 0:
            self._send(400, {"ok": False, "error": "Content-Length 不合法"})
            return
        if length > max_body:
            self.close_connection = True
            self._send(
                413,
                {
                    "ok": False,
                    "error": f"请求体超过 {max_body} 字节限制",
                    "max_body_bytes": max_body,
                },
            )
            return
        try:
            raw = self.rfile.read(length)
        except OSError as exc:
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

        allowed_call, retry_after = self._allow_model_call()
        if not allowed_call:
            self._send(
                429,
                {
                    "ok": False,
                    "error": "模型调用次数已达上限，请稍后重试",
                    "retry_after_sec": retry_after,
                },
                extra_headers={"Retry-After": str(retry_after)},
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
                errors = [cp.redact_sensitive(str(exc))]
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
            self._send(500, {"ok": False, "error": "服务内部错误，请稍后重试"})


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
