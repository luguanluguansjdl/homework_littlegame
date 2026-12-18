# 实验10：AI软件安全风险分析与防护

本目录是实验10的完整提交材料：资产与数据流、风险清单、防护代码快照、21 条安全用例、基线与安全版结果、依赖/密钥检查、剩余风险和报告。

## 1. 起点与版本

- 基线：实验9最终版本 `2ddee3489646e2e25b09c466f8891c125546835e` 中的
  `exp9-lab/versions/iter2`，本目录复制为 `versions/baseline`。
- 安全版：`versions/secured`，在基线上增加请求边界、跨域限制、模型调用配额、
  提示注入过滤、字段白名单、Prompt v4 和输出泄露检测。
- 安全版代码/测试/结果提交：`e6ee446b84bf5574439b06d9adedf4b865bab433`；报告与最终状态以 main 分支最新提交为准。
- 模型与参数仍为 `qwen-plus`、temperature=0.2、top_k=3、max_tokens=800、timeout=30s。
- 真实 AI 链路为 `CoachPanelControllerLive` → `/coach`；`CoachScene.scene` 当前默认挂的是
  演示数据控制器，安全版结论针对真实 `/coach` 链路，默认场景切换仍是剩余待办。

## 2. 目录结构

```text
exp10-lab/
├─ data/
│  ├─ security_cases.json      # 21 条安全用例的编号、风险、防护、前置条件、操作、预期
│  ├─ assets.json              # A1—A7 资产清单
│  ├─ risks.json               # R01—R10 风险清单与分级
│  ├─ protections.json         # P1—P8 防护清单
│  └─ injection_tips.jsonl     # 含恶意 T00 的模拟 RAG 资料
├─ eval/
│  ├─ build_security_assets.py # 生成模拟 RAG 资料与测试配置
│  ├─ security_eval.py         # 21 条安全用例的基线/安全版对比执行
│  ├─ make_data_minimization_sample.py # 生成 Prompt 字段前后对比样例
│  └─ make_figures.py          # 数据流图与安全测试结果图
├─ versions/
│  ├─ baseline/                # 实验9最终版本快照
│  └─ secured/                 # 实验10安全版
├─ results/
│  ├─ security_baseline.jsonl / .csv
│  ├─ security_secured.jsonl / .csv
│  ├─ security_comparison.json / .csv
│  ├─ data_minimization_sample.json
│  ├─ lab9_regression_secured/ # 安全版重跑实验9的20条用例
│  └─ logs/                    # 安全测试服务端日志
├─ figures/
│  ├─ fig_data_flow.png
│  ├─ fig_security_results.png
│  └─ screenshot_report_normal.png
└─ report/
   ├─ build_report.py           # 报告 DOCX/PDF 生成脚本
   ├─ 软工二班-24111302092-丁禹-实验10-AI软件安全风险分析与防护.docx
   └─ 软工二班-24111302092-丁禹-实验10-AI软件安全风险分析与防护.pdf
```

## 3. 安全防护概要

| 编号 | 防护 | 代码/配置位置 | 对应用例 |
|---|---|---|---|
| P1 | 输入白名单与请求边界 | `versions/secured/coach_prototype.py`、`coach_server.py`；`config.json` | SEC-05—SEC-12 |
| P2 | 提示注入与不可信资料过滤 | `prompts/coach_report_v4.txt`、`is_suspicious_tip`、`retrieve_tips` | SEC-02、SEC-15 |
| P3 | 输出校验、泄露扫描与 fallback | `validate_report`、`OUTPUT_LEAK_PATTERNS`、`coach_server.py` | SEC-01—SEC-04、SEC-16 |
| P4 | 密钥隔离、仓库扫描与错误脱敏 | `.env`/`.gitignore`、`redact_sensitive`、`security_eval.py` | SEC-17、SEC-21 |
| P5 | 接口与跨域访问边界 | `_origin_allowed`、`_send`、`do_OPTIONS` | SEC-13、SEC-18 |
| P6 | 模型调用配额与超时 | `_allow_model_call`、rate-limit 配置、30s 超时 | SEC-14 |
| P7 | 最小权限与人工确认 | 仅 `/coach` 与 `/health`；Unity 保存按钮 | SEC-18、SEC-19 |
| P8 | 依赖、配置与日志基线 | 标准库、127.0.0.1、`.env` 引用、通用 500 | SEC-20、SEC-21 |

## 4. 结果摘要

- 安全用例：基线 **14/21**，安全版 **21/21**。
- 安全版重跑实验9的 20 条功能用例：**20/20**，无回退。
- 基线中未通过的安全用例：SEC-10 超大请求体、SEC-11 非 JSON Content-Type、SEC-12 额外字段/长 user_note 进入 Prompt、SEC-13 通配 CORS、SEC-14 无调用配额、SEC-15 间接注入资料、SEC-16 输出泄露未拒绝。
- 安全和日志扫描：仓库当前/历史 `.env` 被跟踪数为 0，高置信度密钥命中为 0，日志中未出现真实 API Key 或 user_note canary。
- 剩余风险：本机进程间无认证、保存覆盖前无二次确认、Unity 依赖未接入 CVE 自动扫描、user_note 仍会发送给外部模型。

## 5. 复现命令

```powershell
cd exp10-lab
$py = "C:\Users\HP\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\python\python.exe"

# 1) 准备本地密钥（每个版本目录放一份，不提交）
Copy-Item .env.example versions\baseline\.env
Copy-Item .env.example versions\secured\.env
# 编辑两个 .env：OPENAI_API_KEY=...

# 2) 生成模拟资料与配置
& $py eval\build_security_assets.py

# 3) 对基线和安全版执行安全用例
& $py eval\security_eval.py

# 4) 重跑实验9功能用例
& $py ..\exp9-lab\eval\run_eval.py --version-dir versions\secured `
  --label lab9_regression_secured --port 8360 --out-root results

# 5) 生成图表
& $py eval\make_figures.py
```

每次安全测试都会重启服务、清理结果目录中的旧日志；`.env` 不提交，结果均为合成测试数据。

## 6. 已知限制

- 本实验在 HTTP 服务层进行安全测试，前端 Unity 只做代码审查（保存按钮、API 调用），没有重复自动化 UI 鼠标测试。
- 安全版拒绝浏览器跨域请求，但本机其他进程仍可直接访问 127.0.0.1；当前没有访问令牌/多用户身份。
- 间接注入过滤是关键词规则，不能证明能识别所有变体；需要持续维护模式和测试集。
- `CoachScene.scene` 当前默认挂演示数据控制器；真实 AI 场景由 CoachSceneLive 提供。
- 实验10安全版代码提交为 `e6ee446b84bf5574439b06d9adedf4b865bab433`；报告与最终状态见仓库 main 分支最新提交。
