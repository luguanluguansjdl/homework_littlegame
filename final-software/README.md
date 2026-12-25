# BattleCoach 最终个人软件（提交目录）

本目录是最终提交内容的仓库镜像：

- `source/`：最终源码（Unity 客户端 + 实验 10 安全版本地 AI 服务），对应源码 Commit `936bdfd`。
- `report/`：最终版《设计与实现》PDF 与《答辩 PPT》。
- 演示视频按提交要求单独上传，不放入仓库。

设计、实现、测试与安全数据见 `report/` 中的 PDF；实验 7—10 的完整过程记录仍在仓库的 `exp7-lab` 至 `exp10-lab` 目录。

---

# BattleCoach：2D 战斗与 AI 教练总结

**课程**：软件需求分析与建模  
**班级**：软工二班　**学号**：24111302092　**姓名**：丁禹

## 1. 软件简介

BattleCoach 是一款 Unity 2D 横版动作小游戏。玩家在封闭场景中按波次迎战方块敌人与浮空十字敌人，HUD 实时显示波次、击杀、场上敌人、生命和灵魂。清空最后一波或玩家倒下后，游戏冻结战斗，自动收集本局真实战斗数据，并打开“战斗总结”页面：程序先做弱点标签提取和训练建议检索，再调用 Qwen-plus 生成教练报告；模型或本地服务不可用时，页面用同一份数据生成“本地统计兜底”简报，流程不会卡死。

核心流程：

```text
进入 BattleCoach 场景
  → 自动开始第 1 波（3 / 5 / 7 个敌人，方块 + 浮空混合）
  → 玩家操作：A/D 移动、空格跳跃、J 攻击、Shift 冲刺、F 回血
  → 清空三波或角色倒下
  → 冻结战斗，BattleStatsTracker 生成 GameSummary
  → 本地 coach_server.py：标签 → RAG → Prompt → Qwen-plus → 校验
  → 总结页展示 / 本地兜底 / 重新分析 / 保存报告 / 再战一局
```

## 2. 目录结构

```text
项目源代码/
├─ README.md                    本文件
├─ UnityProject/                Unity 客户端
│  ├─ Assets/
│  │  ├─ Scenes/BattleCoach.scene      最终主场景（Build Settings 首场景）
│  │  ├─ Scenes/EnemyTest.scene        原始战斗场景
│  │  ├─ Scenes/CoachScene.scene       原始总结场景
│  │  ├─ BattleSummaryFlow.cs          开战、结算、冻结、重开流程
│  │  ├─ BattleStatsTracker.cs         本局战斗统计
│  │  ├─ BattleHud.cs                  战斗 HUD
│  │  ├─ CoachPanelControllerLive.cs   总结页、HTTP 请求、本地兜底
│  │  ├─ GameManager.cs                状态机、积分、波次、存档
│  │  ├─ EnemySpawner.cs               波次刷怪
│  │  ├─ DataManager.cs                save.json 读写与异常处理
│  │  ├─ Player/                       玩家控制、生命、攻击、冲刺
│  │  ├─ BE/、FE/                      两类敌人与攻击适配器
│  │  └─ Editor/
│  │     ├─ BattleCoachSceneBuilder.cs 一键生成场景和敌人预制体
│  │     ├─ BattleCoachVerify.cs       批处理场景配置校验
│  │     └─ BattleCoachPlaytest.cs     批处理自动通关与重开验证
│  ├─ Packages/manifest.json     Unity 包依赖清单
│  └─ ProjectSettings/           Unity 工程设置
└─ lab7_coach/                   本地 AI 教练服务（实验 10 最终安全版）
   ├─ coach_server.py            HTTP 服务，POST /coach
   ├─ coach_prototype.py         标签、RAG、Prompt、调用与校验
   ├─ config.json                模型、参数、Prompt 路径等（不含密钥）
   ├─ config.example.json        配置样例
   ├─ .env.example               密钥环境变量样例（需要自行复制为 .env）
   ├─ prompts/                   Prompt v1—v4（默认 v4）
   ├─ data/                      训练建议库与 20 条测试集
   └─ validation/                最终版功能/安全测试摘要
```

## 3. 环境要求

| 部分 | 环境 |
|---|---|
| 客户端 | Windows 10/11 64 位，Tuanjie 2022.3.62t15（团结引擎，Unity 2022.3 系列） |
| 客户端依赖 | Unity Package Manager 按 `Packages/manifest.json` 自动解析；主要是 URP 2D、UGUI、TextMeshPro 等，首次打开需要联网下载 |
| AI 服务 | Python 3.10 及以上；只使用标准库，不需要 `pip install` |
| 模型服务 | 默认 Qwen-plus（阿里云百炼兼容接口）；也可改配置为 DeepSeek、OpenAI 兼容接口或本地 Ollama |
| 网络 | 只有需要真实大模型报告时才联网；离线时使用本地统计兜底 |

> 本项目由 Tuanjie 2022.3.62t15 创建。如果使用标准 Unity 2022.3 LTS，请按实际版本调整 `Packages/manifest.json` 中的 URP 等包版本；使用 Tuanjie 时直接打开即可。

## 4. 启动步骤

### 4.1 启动本地 AI 服务

1. 进入 `lab7_coach` 目录。
2. 复制密钥样例并填写自己的 API Key（`config.json` 已带默认配置）：

   ```powershell
   Copy-Item .env.example .env
   ```

   编辑 `.env`：

   ```text
   OPENAI_API_KEY=sk-你的密钥
   ```

   编辑 `config.json` 中的 `base_url`、`model`、`temperature` 等。默认配置为 `qwen-plus`。

3. 启动服务：

   ```powershell
   cd lab7_coach
   python coach_server.py --port 8000
   ```

   服务监听 `http://127.0.0.1:8000`。浏览器或 PowerShell 访问 `http://127.0.0.1:8000/health`，应返回 `{"ok": true, ...}`。

### 4.2 打开 Unity 客户端

1. 用 Tuanjie 打开 `UnityProject` 目录，等待包解析和资源导入完成。
2. 打开 `Assets/Scenes/BattleCoach.scene`。
3. 点击 Play。场景会自动开始第 1 波。
4. 操作：`A/D` 移动，空格跳跃，`J` 攻击，`Shift` 冲刺，`F` 回血。
5. 清空三波敌人或角色倒下后，进入总结页；点击“再战一局”会重新开始。

> 如果只演示战斗/兜底，可以不启动 4.1 的服务：总结页会显示“AI 服务未连接，已使用本地统计规则生成简报”。服务启动后点击“重新分析”会再次请求大模型。

## 5. 示例输入、操作与预期结果

### 5.1 游戏内操作

- 进入场景后不要操作，等待数秒，HUD 应显示波次 1/3、场上 3 个敌人。
- 用 `J` 连续攻击敌人，敌人血条减少；击杀数实时增加。
- 清空第 1 波后，约 1.5 秒进入第 2 波（5 个敌人）；清空第 2 波后进入第 3 波（7 个敌人）。
- 清空第 3 波后，`timeScale` 变为 0，总结面板出现。
- 点击“再战一局”后，总结关闭、波次回到 1/3、HUD 恢复。

### 5.2 本地服务样例

请求：

```powershell
Invoke-RestMethod -Method Post -Uri http://127.0.0.1:8000/coach `
  -ContentType 'application/json' `
  -Body '{"input":{"battle_duration_sec":180,"event_count":120,"attack_count":40,"dodge_count":25,"dodge_success_left":0.55,"dodge_success_right":0.62,"hits_taken":5,"combo_breaks":2,"damage_dealt":520,"enemy_type":"shadow_knight","user_note":""}}'
```

一次实际评测结果（TC01）的核心字段：

```json
{
  "mode": "llm+rag",
  "summary": "这局你打了 40 次攻击，右侧闪避成功率有 62%，左侧也有 55%，说明整体闪避判断比较稳；受击才 5 次，防守端很扎实。不过连击中断了 2 次，说明收招或衔接还有微调空间。",
  "weaknesses": ["连击衔接可以更顺"],
  "suggestions": [
    {"tip_id": "T08", "text": "未发现单一弱点，建议保持攻守节奏，下一局重点观察左侧闪避和连击中断。"}
  ],
  "latency_sec": 3.85,
  "usage": {"total_tokens": 1918, "prompt_tokens": 1771, "completion_tokens": 147}
}
```

失败时仍返回 `ok=true`、`report.mode="fallback"` 和 `meta.errors`，界面展示用同一份统计生成的规则简报。

## 6. 数据与存档

- 战斗存档：`Application.persistentDataPath/save.json`，包含 `highScore`、`lastScore`、`playCount`、`lastPlayed`。Windows 下通常在：

  ```text
  C:\Users\<用户名>\AppData\LocalLow\DefaultCompany\My project\save.json
  ```

- 总结报告保存：点击“保存报告”写入 `Application.persistentDataPath/coach_report.json`。
- 损坏的 `save.json` 会备份为 `save.json.corrupt.bak`，随后使用默认值，程序不会崩溃。
- AI 测试集：`lab7_coach/data/test_cases.jsonl`；训练建议库：`lab7_coach/data/training_tips.jsonl`。
- 配置：`lab7_coach/config.json`；Prompt：`lab7_coach/prompts/`。

## 7. 测试与验证

### 7.1 AI 服务评测

```powershell
cd lab7_coach
python coach_prototype.py --all --mode template --out results_template
```

> 完整的 20 条功能用例、稳定性测试、故障注入和 21 条安全用例运行脚本在仓库 `exp9-lab/eval/` 与 `exp10-lab/eval/`；最终摘要见 `lab7_coach/validation/` 和仓库实验报告。

### 7.2 Unity 批处理验证

在 Tuanjie 命令行中执行（将路径换成本机路径）：

```powershell
# 场景配置校验
Tuanjie.exe -batchmode -projectPath "UnityProject" -executeMethod BattleCoachVerify.RunBatch -logFile "verify.log" -quit

# 自动战斗 → 波次上限 → 总结 → 再战一局
Tuanjie.exe -batchmode -projectPath "UnityProject" -executeMethod BattleCoachPlaytest.RunBatch -logFile "playtest.log"
```

`BattleCoachPlaytest` 会自动进入 Play、模拟一次挥砍和一次冲刺、清空三波并在结束后退出；它用于验证流程和统计，不替代真实手感测试。

## 8. 配置与安全说明

- `.env` 只放在 AI 服务端，**不提交到仓库，也不拷贝到 Unity 客户端**。
- Unity 客户端不包含 API Key；只配置本机服务地址 `http://127.0.0.1:8000/coach`。
- 服务端对模型输出做字段、`tip_id`、来源和数值一致性校验；失败时回退模板报告。
- 最终服务采用实验 10 安全版：请求体上限、字段白名单、CORS 限制、每分钟调用配额、提示注入过滤、输出泄露扫描、超时与错误脱敏。
- 这是单机课程项目：HTTP 服务仅监听 `127.0.0.1`，没有登录鉴权和 HTTPS，不能直接暴露到公网。
- 模型上下文只包含本局 GameSummary、程序提取的标签和检索出的训练建议，不包含 Unity 工程文件或账号信息。

## 9. 仓库

- GitHub 仓库：<https://github.com/luguanluguansjdl/homework_littlegame>
- 实验 7（AI 服务原型）的提交记录：`11fa5ef`（原型）、`e4ea828`（人工评分对比）、`67f5c9c`（加入本地 AI 服务和真实调用脚本）。
- 实验 8（Unity 接入）的提交记录：`3b38a38`。
- 最终版本所在目录：仓库 `final-software/source/`（内容与本压缩包中的“项目源代码”目录一致）；对应 Commit 以仓库页面和设计文档中的版本记录为准。

> 如果仓库地址访问受限，请确认仓库为公开状态，或改为提供可访问的 Gitee 镜像。
