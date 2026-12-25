# My 2D Game Prototype
A 2D platforme game developed with Unity.

## 战斗 + 教练总结融合场景（BattleCoach）

`Assets/Scenes/BattleCoach.scene` 把 `EnemyTest` 的封闭空间战斗和 `CoachScene` 的总结界面融合成一条完整流程：

1. 进入场景后自动开始战斗。
2. 敌人按波次刷新（方块敌人 + 浮空十字敌人，默认 3 波：3 / 5 / 7 个）。
3. 清空最后一波（或玩家倒下）后战斗结束、暂停，并自动打开总结界面。
4. `BattleStatsTracker` 采集本局真实的攻击、闪避（左/右成功率）、受击、连击中断、造成伤害、击杀和波次数，
   由 `CoachPanelControllerLive` 发到本地教练服务 `http://127.0.0.1:8000/coach` 做 AI 分析。
5. AI 服务不可用时，页面会用同一份数据生成本地统计简报（明确标注“本地统计兜底”），不会卡住流程；
   服务恢复后点“重新分析”即可再次请求大模型。
6. 点“再战一局”会关闭总结、解冻并开始新一局。

### 使用

- 直接打开 `Assets/Scenes/BattleCoach.scene` 按 Play。操作：A/D 移动、空格跳跃、J 攻击、Shift 冲刺、F 回血。
- 先启动实验 7 的本地服务（在 `lab7_coach` 目录运行 `python coach_server.py`），再进总结页即可调用大模型。
- 需要重新生成融合场景时，使用菜单 `Tools → 实验8 → 生成战斗+总结融合场景`。
- 波次上限、每波敌人数量、混合敌人预制体都在 `EnemySpawner` 的 Inspector 里调整。

### 相关脚本

- `Assets/BattleStatsTracker.cs`：本局战斗数据采集与 `GameSummary` 生成。
- `Assets/BattleSummaryFlow.cs`：开战 → 波次上限 → 总结 → 再战一局的流程编排。
- `Assets/BattleHud.cs`：战斗中的波次 / 生命 / 灵魂 / 操作提示。
- `Assets/CoachPanelControllerLive.cs`：AI 请求、真实数据输入、本地兜底和重开按钮。
- `Assets/Editor/BattleCoachSceneBuilder.cs`：一键生成场景与两个敌人预制体。

> 敌人根据总结结果自动调整策略的部分暂未实现，目前只负责采集数据、展示 AI 分析并进入下一局。
