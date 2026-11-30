# 实验7：赛后教练报告原型（LLM + 简单 RAG）一步步教程

> 一句话：把实验3里的“赛后教练报告”单独做成一个能真实调用模型的小工具，用 10 条测试数据证明它比模板更好，并在两周内迭代一版。

---

## 0. 先理解你要做什么

你不需要把整个游戏做完，也不需要本地部署模型。你只需要做一条小链路：

```text
一份战斗统计 JSON
   ↓
程序提取弱点标签（左侧闪避弱、贪刀、受击多……）
   ↓
按标签检索训练建议（简单 RAG）
   ↓
拼成 Prompt，调用模型
   ↓
检查输出 JSON 是否合格
   ↓
展示/保存教练报告；失败就回退模板
```

实验只要求“实际调用模型”，云 API 或本地模型都可以。**推荐先用云 API**，因为不用显卡、效果稳定；跑 10 条测试花不了多少钱。

最终交一个 PDF，里面要有：核心 AI 能力说明、可运行原型截图、10 条测试集与结果、基线对比、两周迭代记录、仓库链接和 Commit。

---

## 1. 准备环境（目的：确认 Python 能跑）

项目只使用 Python 标准库，不需要 `pip install`。

在 PowerShell 里执行：

```powershell
python --version
```

如果显示 `Python 3.10` 或更高版本，就可以了。  
如果提示找不到 `python`，试试：

```powershell
py --version
```

后面所有命令里的 `python` 都可以换成 `py`。

进入项目文件夹：

```powershell
cd "你的项目文件夹\lab7_coach"
```

---

## 2. 配置模型（目的：把模型名、Prompt、参数和密钥分开）

### 2.1 复制配置文件

```powershell
Copy-Item config.example.json config.json
Copy-Item .env.example .env
```

`config.json` 放模型名、接口地址、温度、Top-k、Prompt 路径等；  
`.env` 只放密钥。**`.env` 不要提交到仓库。**

### 2.2 选择模型服务

打开 `config.json`，按你用的平台改 `base_url` 和 `model`：

| 平台 | base_url | model 示例 |
|---|---|---|
| DeepSeek | `https://api.deepseek.com/v1` | `deepseek-chat` |
| 阿里云百炼（Qwen） | `https://dashscope.aliyuncs.com/compatible-mode/v1` | `qwen-plus` |
| OpenAI | `https://api.openai.com/v1` | `gpt-4o-mini` |
| 本地 Ollama | `http://localhost:11434/v1` | `qwen2.5:7b` |

模型名可能会更新，以平台文档为准。

### 2.3 填密钥

打开 `.env`，把 `sk-你的密钥` 换成真实 Key：

```text
OPENAI_API_KEY=sk-xxxxxxxx
```

所有平台都用这个变量名，换平台只需要改 `config.json` 的 `base_url` 和 `model`。

> 用 Ollama 本地模型时，`base_url` 是 `http://localhost:11434/v1`，代码检测到 localhost 就不会强制要 Key。

**这一步的目的：** 模型和密钥不写死在代码里，换模型、换 Prompt、对比两版时只改配置，不用改代码。

---

## 3. 看懂两个数据文件（目的：知道测试集和知识库长什么样）

### `data/training_tips.jsonl`

每行一条训练建议：

```json
{"tip_id":"T01","weakness_tags":["left_dodge"],"text":"左侧闪避成功率偏低时，先向后撤步拉开距离，再向右绕后。","source":"教练建议库 v0.1"}
```

`weakness_tags` 用来做检索。这个项目没有上向量数据库，而是用“标签重合度 + Top-k”做极简 RAG，足够完成实验。

### `data/test_cases.jsonl`

每行一条测试样例，共 10 条，覆盖：

- 正常数据；
- 左侧闪避弱；
- 贪刀；
- 进攻频率过低；
- 信息不足（事件数 < 50）；
- 受击偏多；
- 极端数据；
- 无明显弱点；
- 超出范围（问 Boss 攻略）；
- 长局。

每条都有 `expected_points`，这是人工判断时看的“要点”，不是标准答案。

**这一步的目的：** 后面两版必须用同一批输入，才能公平对比。

---

## 4. 先跑无 AI 基线（目的：确认数据、检索、模板都正常）

```powershell
python coach_prototype.py --all --mode template --out results_template
```

你会看到：

```text
已保存：...\results_template.json
已保存：...\results_template.csv
完成 10 条；降级 0 条；平均耗时 0.00s；总 Token 0
```

打开 `results_template.csv`，检查：

- 每条都有报告；
- 信息不足的 TC05 会提示“有效事件不足”；
- 超出范围的 TC09 会拒绝回答 Boss 攻略；
- 建议引用了 `T01`、`T07` 这样的 `tip_id`。

**这一步的目的：** 先把“不用 AI 也能跑”的基线做出来。后面模型版要和它对比，证明 AI 确实有提升。

---

## 5. 跑一条真实模型（目的：先确认 API 通不通）

```powershell
python coach_prototype.py --case TC02 --mode llm
```

正常会输出类似：

```text
===== TC02 (正常-左侧闪避弱) =====
模式：llm+rag  耗时：2.31s
派生标签：['left_dodge']
检索建议：['T01', 'T02', 'T12']

报告摘要：
本局战斗 160 秒……
```

如果失败，程序会回退模板，并打印错误原因。常见问题：

| 现象 | 原因 | 处理 |
|---|---|---|
| `401` | Key 不对/没填 | 检查 `.env` |
| `404` | `base_url` 或 `model` 不对 | 对照平台文档 |
| 连接失败 | 网络/代理/Ollama 没启动 | 检查网络或 `ollama serve` |
| 输出不是 JSON | 模型没按要求输出 | 先重跑；仍失败就加强 Prompt 或降低温度 |
| 一直 fallback | 校验太严/模型太弱 | 看 `errors`，换模型或调整 Prompt |

**这一步的目的：** 先用一条数据打通“输入 → 模型 → JSON → 校验”的链路，不要一上来跑 10 条，否则出错很难定位。

---

## 6. 跑全部 10 条，保存 v1（目的：形成第一版可评测结果）

```powershell
python coach_prototype.py --all --mode llm --out results_v1
```

输出会告诉你：10 条里有多少条降级、平均耗时、总 Token。

打开 `results_v1.json`，重点看：

- `mode` 是 `llm+rag` 还是 `fallback`；
- `errors` 里有没有“JSON 解析失败”“tip_id 不存在”“超出范围没有拒绝”；
- `usage.total_tokens` 记录用量；
- `latency_sec` 记录耗时。

**这一步的目的：** 这是第 1 周的“初版”。后面第 2 周要用同一批数据再跑一次。

---

## 7. 对比基线与 v1（目的：回答“AI 到底有没有用”）

```powershell
python evaluate.py results_template.json results_v1.json
```

会生成 `comparison.csv`，里面有：

- 基线和模型版的摘要；
- 模型版耗时、Token、错误；
- 两列空着的 `manual_relevance_baseline` / `manual_relevance_candidate`。

打开 CSV，人工给两条报告各打 1—5 分：

- 1 分：答非所问/编造；
- 3 分：基本正确但空泛；
- 5 分：具体、可执行、数字都对。

再统计：

- 10 条里几条成功、几条 fallback；
- 数值是否一致（报告里的数字是否都来自输入）；
- 建议是否引用了真实 `tip_id`；
- 平均耗时、总 Token、估算费用；
- 哪条是边界失败案例。

**这一步的目的：** 实验不是“跑通就行”，而是要证明它比基线好，或者至少说明差在哪里。

---

## 8. 第 2 周改进，跑 v2（目的：形成“迭代”证据）

根据 `results_v1` 的问题改，不要盲目改。常见改法：

- 模型爱编数字 → Prompt 里加“只能使用输入中的数字”，并加校验；
- RAG 召回不准 → 调整 `weakness_tags` 或 `top_k`；
- 信息不足时乱下结论 → Prompt 强制“事件数 < 50 只提示数据不足”；
- 输出不是 JSON → 降低 `temperature`，Prompt 里给完整 JSON 示例；
- 超时 → 换更快的模型或缩短 Prompt。

这次可以直接用已经写好的 v2 Prompt：`prompts/coach_report_v2.txt`。

它主要改了三件事：

1. **让教练更像人**：用第二人称、不要报流水账、先具体肯定再指出问题、每份报告最多一句鼓励、没有亮点就不硬夸。
2. **不暴露内部标签**：Prompt 里给了 `left_dodge → 向左闪时容易吃招` 这样的翻译表，并明确禁止出现“标签、字段、low_aggression”等内部词。
3. **代码层双保险**：`coach_prototype.py` 不再把原始 `weakness_tags` 直接塞给模型，而是先转成“左侧闪避成功率偏低；攻击贪刀、连击中断偏多”这样的中文判断，模型没有机会照抄英文标签。

用法：

```powershell
# 先把 v1 的配置留一份，方便对比
Copy-Item config.json config.v1.json

# 打开 config.json，把 prompt_file 改成 prompts/coach_report_v2.txt
notepad config.json

python coach_prototype.py --all --mode llm --out results_v2
python evaluate.py results_template.json results_v2.json
```

然后提交 Git：

```powershell
git init
git add .
git commit -m "v1: template baseline + first LLM prototype"
git tag v1

# 改完第 2 版后
git add .
git commit -m "v2: improve prompt/retrieval/validation"
git tag v2
```

**这一步的目的：** 实验要求“两周迭代”，PDF 里要能拿出 v1、v2 两次结果和两个 Commit/Tag。

---

## 9. 生成 PDF（目的：按学习通要求交作业）

PDF 建议按下面顺序写：

1. **核心 AI 能力说明**：面向谁、什么时候调用、比基础功能多什么价值。
2. **输入输出要求**：输入字段、输出 JSON、失败反馈、哪些程序检查、哪些人工判断。
3. **测试集**：10 条样例的编号、类别、期望要点（可截图表格）。
4. **原型架构图**：输入 → 特征提取 → RAG → Prompt → 模型 → 校验 → 输出；标出失败回退。
5. **可运行原型截图**：一条正常输出 + 一条 fallback 输出 + 日志。
6. **基线对比**：模板 vs v1 的表，含耗时、Token、人工相关性。
7. **两周迭代**：v1/v2 的 Commit、改动点、同一测试集结果对比。
8. **遗留问题与下一步**：按影响排序。
9. **实验小结**。
10. **仓库链接 + v1/v2 的 Commit/Tag**。

提交前检查：

- [ ] 真的调用了模型，不是固定回答；
- [ ] 10 条测试样例，含正常/信息不足/超范围；
- [ ] 有基线对比；
- [ ] 超时/格式错误有处理；
- [ ] 模型/Prompt 参数在 `config.json`；
- [ ] `.env` 没有提交；
- [ ] v1/v2 两个 Commit/Tag；
- [ ] PDF 命名符合要求。

---

## 文件说明

| 文件 | 作用 |
|---|---|
| `coach_prototype.py` | 主程序：特征提取、RAG、调模型、校验、回退、跑测试 |
| `evaluate.py` | 对比两版结果，生成 CSV |
| `config.example.json` | 配置模板 |
| `config.json` | 你实际使用的配置（不含密钥，可提交） |
| `.env` | 密钥，**不要提交** |
| `prompts/coach_report.txt` | 系统 Prompt |
| `data/training_tips.jsonl` | 训练建议知识库 |
| `data/test_cases.jsonl` | 10 条测试样例 |
| `results_template.json/.csv` | 无 AI 基线结果 |
| `results_v1.json/.csv` | 第 1 版结果 |
| `results_v2.json/.csv` | 第 2 版结果 |
| `comparison.csv` | 基线 vs 候选版对比表（含人工评分列） |

---

## 常见问题

**Q：一定要本地部署吗？**  
A：不用。云 API 最省事；本地 Ollama 只是另一种选择。

**Q：一定要 RAG 吗？**  
A：不一定要。实验允许只调用模型。这个项目用“标签检索 + Top-k”做极简 RAG，是因为实验3已经设计了训练建议库；如果时间紧，可以只用模型，但建议保留检索，报告更容易解释。

**Q：一定要 Agent 吗？**  
A：不用。报告生成是固定流水线，不需要 Agent；硬上只会增加延迟和不确定性。

**Q：没有 API Key 怎么办？**  
A：先跑 `--mode template` 把基线和数据跑通；有 Key 后再跑 `--mode llm`。也可以装 Ollama 用本地模型。

**Q：10 条够吗？**  
A：实验要求“不少于 10 个样例”，这 10 条刚好；如果时间允许，加到 12—15 条更好。

**Q：人工评分怎么打？**  
A：只看“建议是否具体、是否和输入数据对得上、有没有编造数字”，不要凭感觉给高分。
