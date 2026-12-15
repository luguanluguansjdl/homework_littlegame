# 实验9：Harness 可靠性与迭代优化

本目录是实验9的完整提交材料：20 条测试集、评测脚本、三个版本的代码/配置快照、逐条执行记录、稳定性与故障注入结果，以及报告源文件和 PDF。

## 1. 评测对象与基线

评测对象是 `CoachScene` 中的赛后教练分析功能。Unity 侧真实 AI 链路由
`CoachPanelControllerLive` 把 `GameSummary` 以 JSON POST 到
`http://127.0.0.1:8000/coach`，再把 `summary / weaknesses / suggestions / mode`
渲染到 `SummaryCard / WeaknessCard / SuggestionCard`。本实验的自动评测直接调用
同一个 `/coach` 接口，以便重复执行并保存 Trace。

- 基线：实验8提交 `91570e5f86e4791a64cdebc387409a12b205524c` 的 `exp7-lab` 服务
  （`coach_prototype.py` + `coach_server.py`，Prompt v2）。
- 模型：`qwen-plus`，`temperature=0.2`，`max_tokens=800`，`top_k=3`，`timeout=30s`。
- 三个版本：`versions/baseline`、`versions/iter1`、`versions/iter2`，Prompt、配置与代码均保留快照。
- 说明：实验8的 `CoachScene.scene` 中使用的是演示数据控制器；真实 AI 场景由
  `Tools → 实验8 → 生成真实 AI 演示场景` 生成 `CoachSceneLive`，使用
  `CoachPanelControllerLive`。本实验的结论针对真实 `/coach` 链路，不统计演示数据控制器。

## 2. 目录结构

```text
exp9-lab/
├─ data/
│  ├─ test_cases.jsonl          # 20 条正式测试集（JSONL）
│  ├─ test_cases.csv            # 同一测试集的 CSV 视图
│  └─ training_tips.jsonl       # 12 条本地训练建议（RAG 资料）
├─ eval/
│  ├─ build_test_cases.py       # 由实验7的 10 条用例扩展出实验9的 20 条
│  ├─ checks.py                 # 结构/要点/引用/数值/无效请求检查
│  ├─ run_eval.py               # 启动服务→逐条请求→检查→保存 JSONL/CSV
│  ├─ inspect_results.py        # 查看失败用例
│  ├─ fault_probe.py            # 超时、缺失密钥、上游不可达的故障注入
│  ├─ build_fault_configs.py    # 生成故障配置样例
│  ├─ manual_review.json        # 人工复核填写内容
│  ├─ apply_manual_review.py    # 回填 manual_result/manual_note
│  ├─ analyze_results.py        # 生成对比、回归、稳定性、报告数据
│  └─ make_figures.py           # 生成报告图表
├─ versions/
│  ├─ baseline/                 # 实验8集成版本（Prompt v2）
│  ├─ iter1/                    # 第一轮：输入校验 + 0.0 假值修复
│  └─ iter2/                    # 第二轮：RAG 覆盖 + 校验规则与 Prompt v3
├─ results/
│  ├─ baseline/ iter1/ iter2/   # 三轮完整执行的 JSONL、CSV、summary
│  ├─ stability_baseline/       # 5 个关键用例 × 3 次
│  ├─ stability_iter2/
│  ├─ comparison.csv            # 三版本逐用例对比
│  ├─ regression.csv            # 回归统计（新增通过/仍未通过/回退）
│  ├─ stability.csv             # 5 个关键用例 × 3 次逐次结果
│  ├─ fault_*.json              # 故障注入记录
│  ├─ fault_logs_*/             # 故障注入的服务端日志
│  └─ report_data.json          # 报告用汇总数据
├─ figures/                     # 报告图表 PNG
├─ report/
│  ├─ build_lab9_report.py       # 由结果数据生成报告 DOCX/PDF
│  ├─ 软工二班-24111302092-丁禹-实验9-Harness可靠性与迭代优化.docx
│  └─ 软工二班-24111302092-丁禹-实验9-Harness可靠性与迭代优化.pdf
└─ README.md
```

## 3. 评测结果

| 版本 | 总通过 | 总通过率 | AI用例通过 | 无效请求通过 | AI降级率 | 标签建议覆盖 | 平均耗时(全部) | 平均耗时(AI成功) | Token合计 | 模型调用 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| baseline | 10/20 | 50% | 10/14 | 0/6 | 2/14 | 17/19 | 3.50s | 4.35s | 33,638 | 17 |
| iter1 | 17/20 | 85% | 11/14 | 6/6 | 2/14 | 17/19 | 3.00s | 4.42s | 28,268 | 14 |
| iter2 | 20/20 | 100% | 14/14 | 6/6 | 0/14 | 19/19 | 3.22s | 4.59s | 32,077 | 14 |

- 回归：baseline→iter1 新增通过 7 条、仍未通过 3 条、无回退；iter1→iter2 新增通过 3 条、无回退。
- 稳定性（TC02/TC05/TC07/TC11/TC19 × 3 次）：baseline 4/15，iter2 15/15。
- 故障注入：三个版本在模型超时、缺失 API Key、上游不可达时均返回 HTTP 200 + `mode=fallback` 的结构化模板，不中断主链路。
- 正式三轮全量 + 两组稳定性共记录 159,113 Token；按 qwen-plus 公开标价估算约 0.14 元（不含冒烟与故障探测调用，实际以账单为准）。

## 4. 复现步骤

```powershell
cd exp9-lab
$py = "C:\Users\HP\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\python\python.exe"

# 1) 配置密钥（本地文件，不要提交）
Copy-Item .env.example versions\baseline\.env
Copy-Item .env.example versions\iter1\.env
Copy-Item .env.example versions\iter2\.env
# 然后把三个 .env 里的 sk-你的密钥 换成真实值

# 2) 重新生成测试集（可选）
& $py eval/build_test_cases.py

# 3) 三轮完整评测，每轮独立重启服务
& $py eval/run_eval.py --version-dir versions/baseline --label baseline --port 8111
& $py eval/run_eval.py --version-dir versions/iter1 --label iter1 --port 8114
& $py eval/run_eval.py --version-dir versions/iter2 --label iter2 --port 8115

# 4) 关键用例重复 3 次
& $py eval/run_eval.py --version-dir versions/baseline --label stability_baseline `
  --cases TC02,TC05,TC07,TC11,TC19 --repeat 3 --port 8117
& $py eval/run_eval.py --version-dir versions/iter2 --label stability_iter2 `
  --cases TC02,TC05,TC07,TC11,TC19 --repeat 3 --port 8118

# 5) 故障注入
& $py eval/build_fault_configs.py
& $py eval/fault_probe.py --version-dir versions/baseline --label baseline
& $py eval/fault_probe.py --version-dir versions/iter1 --label iter1
& $py eval/fault_probe.py --version-dir versions/iter2 --label iter2

# 6) 人工复核回填、汇总、图表
& $py eval/apply_manual_review.py
& $py eval/analyze_results.py
& $py eval/make_figures.py
```

每个版本的 `.env` 中只需放置 `OPENAI_API_KEY`，不要提交。脚本每次评测都会重启服务、清空进程内状态；
请求之间不复用会话、不缓存模型结果，测试数据只读，结果按 label 覆盖写入。

## 5. 运行记录字段

`results/<label>/results.jsonl` 每条记录包含：
`task_id`、`case_id`、`version`、`run`、`timestamp`、`group`、`category`、`kind`、
`request_body`、`http_status`、`response`（含 report 与 meta）、`latency_sec`、
`pass`、`judgement.checks`、`judgement.metrics`、`manual_result`、`manual_note`。
其中 `meta` 保留 `tags`、`retrieved_tip_ids`、`usage`、`errors`、`latency_sec`，
可按 `case_id` 或 `task_id` 找到完整 Trace。CSV 是同一记录的表格视图。

## 6. 已知限制

- 结论适用于真实 `/coach` 链路；`CoachScene.scene` 当前的演示数据控制器不参与 AI 质量统计。
- 评测在模型 API 层进行，不重复 Unity 界面动画和鼠标交互；界面三态与 8 个端到端用例见实验8。
- `summary` 的句数、语气等开放式质量仍由人工复核；自动检查覆盖结构、要点关键词、引用合法性和数值基础。
- 单轮全量运行每个用例只执行 1 次；稳定性结论来自 5 个关键用例 × 3 次，不含全部 20 条 × 3 次。
- 模型输出存在随机性；不同轮次的个别用例可能因措辞变化在边界上波动，报告保留全部原始结果。

## 7. 仓库

- 仓库：<https://github.com/luguanluguansjdl/homework_littlegame>
- 基线 Commit：`91570e5f86e4791a64cdebc387409a12b205524c`
- 实验9代码/测试/结果 Commit：`6c7e09c10089b025a9816717b8f138ae37c7f333`
- 实验9目录：`exp9-lab/`
