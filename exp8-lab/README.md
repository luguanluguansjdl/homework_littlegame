# 实验8：AI 能力与 Unity 软件系统集成

本目录是实验8的提交材料：Unity 结算页脚本、场景生成器、8 个端到端用例截图和实验报告。

实验7的教练服务在仓库的 `exp7-lab/` 目录；本目录只放 Unity 接入部分。

## 1. 结构

```text
exp8-lab/
├─ scripts/
│  ├─ CoachPanelController.cs          # 演示数据版控制器（三态 + 10/14 条演示数据）
│  ├─ CoachPanelControllerLive.cs      # 真实 AI 版控制器（UnityWebRequest → Python）
│  └─ Editor/
│     ├─ CoachSceneBuilder.cs           # 菜单生成 CoachScene
│     └─ CoachSceneLiveSwitcher.cs      # 复制 CoachScene 为真实 AI 场景
├─ screenshots/
│  ├─ 00_flow.png                       # 调用流程图
│  ├─ 00_health.png                     # /health 健康检查
│  ├─ 01_normal.png                     # 正常回答
│  ├─ 02_out_of_scope.png               # 问题超出范围
│  ├─ 03_loading.png                    # 分析中
│  ├─ 04_cancel.png                     # 中途取消
│  ├─ 05_insufficient.png               # 数据不足
│  ├─ 06_timeout.png                    # 模型连接超时
│  ├─ 07_network.png                    # 网络不稳定/服务不可用
│  └─ 08_save.png                       # 本地保存日志
└─ report/
   ├─ 24111302092-丁禹-实验八.docx
   └─ 24111302092-丁禹-实验八.pdf
```

Unity 工程体积较大（Library/Temp 等生成目录），仓库只提交接入脚本、场景生成器和截图；完整工程保留在本机。

## 2. 调用链

```text
Unity CoachPanel
  → CoachPanelControllerLive
  → UnityWebRequest POST http://127.0.0.1:8000/coach
  → coach_server.py
  → coach_prototype.py（派生标签 → RAG → Prompt → Qwen）
  → validate_report()
  → JSON 返回 Unity
```

C# 不直接 import Python；Python 作为本机 HTTP 服务运行，Unity 通过 HTTP 调用。API Key 只放在 Python 端的 `.env`，不进 Unity 客户端。

## 3. 运行步骤

### 3.1 启动实验7的本地服务

在 `exp7-lab/` 目录：

```powershell
python coach_server.py
```

浏览器访问：

```text
http://127.0.0.1:8000/health
```

返回 `{"ok": true, ...}` 即正常。

### 3.2 在 Unity 中生成场景

把 `scripts/` 下的脚本放到 Unity 工程的对应位置：

```text
Assets/CoachPanelController.cs
Assets/CoachPanelControllerLive.cs
Assets/Editor/CoachSceneBuilder.cs
Assets/Editor/CoachSceneLiveSwitcher.cs
```

菜单：

```text
Tools → 实验8 → 创建教练结算场景
```

生成 `Assets/Scenes/CoachScene.scene`，这是演示数据版。

再执行：

```text
Tools → 实验8 → 生成真实 AI 演示场景
```

生成 `Assets/Scenes/CoachSceneLive.scene`，这是真实接口版。

### 3.3 测试

打开 `CoachSceneLive`，按 Play，点“生成教练报告”。

- 服务正常：显示模型返回的总结、弱点、建议和来源；
- 关闭服务：显示“无法连接本地 AI 服务”，可重试；
- 取消：中止 UnityWebRequest，迟到结果不覆盖页面；
- 保存：写入 `Application.persistentDataPath/coach_report.json`。

## 4. 8 个端到端用例

| 编号 | 场景 | 预期 |
|---|---|---|
| E2E-01 | 正常回答 | 显示总结、弱点、建议、来源 |
| E2E-02 | 问题超出范围 | 拒绝 Boss/关卡攻略，只分析本局 |
| E2E-03 | 分析中 | 显示“教练分析中...”，不编造百分比 |
| E2E-04 | 中途取消 | 显示已取消，迟到结果不覆盖 |
| E2E-05 | 数据不足 | 提示补数据，不强行分析 |
| E2E-06 | 模型超时 | 超时提示 + 重试 |
| E2E-07 | 网络不稳定 | 连接失败提示 + 重试 |
| E2E-08 | 本地保存 | 写入 coach_report.json 并输出日志 |

截图见 `screenshots/`，完整记录见 `report/`。

## 5. 已知限制

- 当前结算页是独立 `CoachScene`，尚未合并进 `SampleScene` 的 `GameOverPanel`；
- 发给 AI 的仍是演示 `GameSummary`，不是真实战斗统计；
- 没有多任务 `task_id`、历史会话和自动恢复；
- 取消只停止 Unity 请求，不能可靠终止 Python 端的模型调用；
- 截图使用演示数据控制器复现界面状态，真实链路单独用 `CoachSceneLive` 验证。
