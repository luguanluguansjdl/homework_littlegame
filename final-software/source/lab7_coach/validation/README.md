# 最终版本验证摘要

本目录保留最终 AI 服务相关的测试摘要，完整逐条结果、图表与复现脚本见仓库 `exp9-lab/` 与 `exp10-lab/`。

| 文件 | 内容 |
|---|---|
| `lab9_iter2_summary.json` | 实验 9 最终迭代的 20 条功能用例汇总 |
| `lab9_stability_iter2_summary.json` | 5 个关键用例 × 3 次的稳定性结果 |
| `lab10_security_cases.json` | 21 条安全用例清单 |
| `lab10_protections.json` | 实验 10 的 P1—P8 防护清单 |
| `lab10_security_secured.csv` | 安全版 21 条安全用例逐条结果 |
| `lab10_lab9_regression_summary.json` | 安全版重跑实验 9 的 20 条功能用例，确认无回退 |

关键结果：

- 功能：baseline 10/20 → iter1 17/20 → iter2 20/20。
- 稳定性：baseline 4/15 → iter2 15/15。
- 安全：baseline 14/21 → secured 21/21。
- 安全版功能回归：20/20，无回退。
- 模型：qwen-plus，temperature=0.2，top_k=3，max_tokens=800，timeout=30s。
- 故障注入（超时、缺失 Key、上游不可达）：三个版本都返回 HTTP 200 + `mode=fallback` 的结构化结果。
