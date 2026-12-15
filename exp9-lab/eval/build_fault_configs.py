#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Create fault-injection configuration samples for every version."""
from __future__ import annotations

import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def main():
    for version in ("baseline", "iter1", "iter2"):
        version_dir = ROOT / "versions" / version
        config = json.loads(
            (version_dir / "config.json").read_text(encoding="utf-8-sig")
        )

        timeout_cfg = dict(config)
        timeout_cfg["timeout_sec"] = 0.001
        (version_dir / "config_timeout.json").write_text(
            json.dumps(timeout_cfg, ensure_ascii=False, indent=2) + "\n",
            encoding="utf-8",
        )

        missing_key_cfg = dict(config)
        missing_key_cfg["api_key_env"] = "COACH_MISSING_KEY"
        (version_dir / "config_missing_key.json").write_text(
            json.dumps(missing_key_cfg, ensure_ascii=False, indent=2) + "\n",
            encoding="utf-8",
        )

        bad_upstream_cfg = dict(config)
        bad_upstream_cfg["base_url"] = "http://127.0.0.1:9/v1"
        bad_upstream_cfg["timeout_sec"] = 2
        (version_dir / "config_bad_upstream.json").write_text(
            json.dumps(bad_upstream_cfg, ensure_ascii=False, indent=2) + "\n",
            encoding="utf-8",
        )
        print("wrote fault configs for", version)


if __name__ == "__main__":
    main()
