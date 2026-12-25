# BattleCoach 本地 AI 教练服务（最终版）

本目录是从实验 7/8 原型演进到实验 10 安全版的本地 HTTP 服务，供 Unity 客户端在战斗结束后调用。模型调用、RAG、Prompt、输入边界、输出校验和日志都留在服务端；Unity 只发送 `GameSummary` 并展示 `CoachReport`。

## 1. 处理链路

```text
Unity CoachPanelControllerLive
  → POST http://127.0.0.1:8000/coach
  → validate_input（字段白名单、范围、字符串长度）
  → derive_tags（左侧闪避弱、贪刀、受击多、数据不足等标签）
  → retrieve_tips（按标签重叠度取 Top-3，过滤可疑 RAG 资料）
  → build_messages（Prompt v4，只放最小必要字段）
  → Qwen-plus（temperature=0.2，max_tokens=800，timeout=30s）
  → parse_json_output
  → validate_report（结构、建议数量、tip_id 来源、数值/范围、输出泄露）
  → 成功：mode=llm+rag；失败：template_report + mode=fallback
```

服务端异常不会把堆栈或密钥返回给 Unity：模型错误、超时或校验失败时仍返回结构化结果，由界面显示模板/本地兜底。

## 2. 接口

### GET /health

```json
{"ok": true, "service": "coach", "model": "qwen-plus"}
```

### POST /coach

请求体：

```json
{
  "input": {
    "battle_duration_sec": 180,
    "event_count": 120,
    "attack_count": 40,
    "dodge_count": 25,
    "dodge_success_left": 0.55,
    "dodge_success_right": 0.62,
    "hits_taken": 5,
    "combo_breaks": 2,
    "damage_dealt": 520,
    "enemy_type": "shadow_knight",
    "user_note": ""
  }
}
```

成功响应（示例字段）：

```json
{
  "ok": true,
  "report": {
    "summary": "...",
    "weaknesses": ["..."],
    "suggestions": [{"text": "...", "tip_id": "T08"}],
    "mode": "llm+rag"
  },
  "meta": {
    "mode": "llm+rag",
    "tags": ["generic"],
    "retrieved_tip_ids": ["T08"],
    "latency_sec": 3.85,
    "usage": {...},
    "errors": []
  }
}
```

请求体超过 `max_body_bytes`、Content-Type 非 JSON、字段不在白名单、字段越界、CORS 不允许、超过每分钟调用配额时，服务会返回明确的错误响应；Unity 侧显示本地统计兜底，不把内部错误暴露给玩家。

## 3. 配置

`config.json` 的字段：

| 字段 | 默认值 | 说明 |
|---|---|---|
| `base_url` | 阿里云百炼兼容接口 | 模型服务的 OpenAI 兼容地址 |
| `model` | `qwen-plus` | 模型名 |
| `api_key_env` | `OPENAI_API_KEY` | 密钥所在环境变量名 |
| `temperature` | 0.2 | 采样温度 |
| `max_tokens` | 800 | 单次输出上限 |
| `timeout_sec` | 30 | 模型请求超时 |
| `top_k` | 3 | RAG 返回建议条数 |
| `prompt_file` | `prompts/coach_report_v4.txt` | Prompt 路径 |
| `tips_file` | `data/training_tips.jsonl` | 训练建议库 |
| `test_file` | `data/test_cases.jsonl` | 20 条功能测试集 |
| `max_body_bytes` | 32768 | 请求体大小上限 |
| `rate_limit_per_minute` | 30 | 每分钟最多模型调用次数 |
| `rate_limit_window_sec` | 60 | 配额时间窗 |
| `allowed_origins` | `[]` | 允许的浏览器来源；Unity 客户端不发送 Origin |

`config_injection.json` 用于间接提示注入测试（指向 `../../data/injection_tips.jsonl` 的约定需按实验 10 的目录运行）；`config_rate_limit.json` 把每分钟调用限制为 2 次，用于验证配额。

## 4. 启动

1. 确认 Python 3.10+。
2. 复制 `.env.example` 为 `.env`，填写自己的 `OPENAI_API_KEY`。
3. 确认 `config.json` 中的 `base_url`、`model` 与 Key 匹配。
4. 启动：

   ```powershell
   python coach_server.py --port 8000
   ```

5. 检查：<http://127.0.0.1:8000/health>。

> `.env` 已被 `.gitignore` 忽略，**不要提交**。仓库和压缩包中只保留 `.env.example`。
> 默认只监听 `127.0.0.1`，没有登录鉴权；不要直接暴露到公网。

## 5. 安全与可靠性措施

| 编号 | 措施 | 位置 |
|---|---|---|
| P1 | 请求体上限、字段白名单、类型/范围/长度校验、非 JSON 拒绝 | `coach_server.py`、`coach_prototype.py` |
| P2 | 提示注入与不可信 RAG 资料过滤、Prompt v4 范围约束 | `prompts/coach_report_v4.txt`、`retrieve_tips`、`is_suspicious_tip` |
| P3 | 输出结构、建议数量、`tip_id` 来源、数值一致性和泄露扫描 | `validate_report`、`OUTPUT_LEAK_PATTERNS` |
| P4 | 密钥只从环境读取；错误脱敏；仓库不跟踪 `.env` | `.env.example`、`.gitignore`、`redact_sensitive` |
| P5 | 仅本机监听；CORS 来源白名单；错误响应结构统一 | `coach_server.py` |
| P6 | 模型调用配额、30 秒超时、失败回退模板 | `rate_limit_per_minute`、`timeout_sec` |
| P7 | 仅暴露 `/coach` 与 `/health`；UI 保存需用户主动点击 | `coach_server.py`、Unity 保存按钮 |
| P8 | 空值/缺失字段/异常输入容错；依赖仅标准库 | 全项目 |

## 6. 验证结果（摘要）

- 实验 9：20 条功能用例由 baseline 10/20 提升到最终版 **20/20**；无效请求 6/6；5 个关键用例 × 3 次稳定性从 4/15 提升到 **15/15**；故障注入下均返回 HTTP 200 + `mode=fallback`。
- 实验 10：21 条安全用例由 baseline 14/21 提升到安全版 **21/21**；安全版重跑实验 9 的 20 条功能用例 **20/20**，无回退。
- 详细数据和图表见仓库 `exp9-lab/`、`exp10-lab/`；本目录 `validation/` 保留了摘要结果与安全用例清单。

## 7. 已知限制

- 这是单机课程项目：本机进程间无认证、无 HTTPS，`127.0.0.1` 上的其他进程仍可直接访问。
- 间接提示注入过滤是关键词规则，不能保证识别所有变体。
- `user_note` 仍会发送给外部模型；界面保存报告前没有二次确认。
- 评测覆盖的是 `/coach` 接口层；Unity 端真实鼠标交互和敌人 AI 仍需人工体验验证。
- 模型输出存在随机性，边界样例可能因措辞变化而波动；失败时会安全回退，不会中断游戏流程。
