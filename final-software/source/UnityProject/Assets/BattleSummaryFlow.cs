using System.Collections;
using UnityEngine;

/// <summary>
/// 把“战斗场景”和“教练总结界面”接起来的流程控制：
///   场景开始 → 等待一帧（让所有 Start 完成）→ StartGame → 战斗中
///   → 达到波次上限（或玩家死亡）→ 暂停战斗 → 显示总结 UI → 把本局真实数据交给 AI
///   → 点击“再战一局” → 隐藏总结 → 开始新一局。
///
/// 战斗本身由 GameManager / EnemySpawner 驱动；本脚本只做 UI 与流程编排。
/// </summary>
public class BattleSummaryFlow : MonoBehaviour
{
    [Header("场景引用")]
    public GameManager gameManager;
    public BattleStatsTracker stats;
    public BattleHud hud;
    public GameObject summaryBackground;
    public GameObject coachPanel;
    public GameObject hudPanel;
    public CoachPanelControllerLive coach;

    [Header("启动设置")]
    [Tooltip("场景加载后自动开始第一局战斗。关闭后可改为由主菜单按钮调用 GameManager.StartGame()。")]
    public bool autoStartBattle = true;

    private bool subscribed;
    private Coroutine summaryRoutine;

    private void Start()
    {
        Time.timeScale = 1f;

        if (gameManager == null) gameManager = GameManager.Instance;
        if (stats == null) stats = BattleStatsTracker.Instance != null
            ? BattleStatsTracker.Instance
            : FindObjectOfType<BattleStatsTracker>();
        if (hud == null) hud = FindObjectOfType<BattleHud>();
        if (coach == null) coach = FindObjectOfType<CoachPanelControllerLive>(true);

        Subscribe();

        if (autoStartBattle) StartCoroutine(StartBattleAfterOneFrame());
    }

    private void OnDestroy()
    {
        Unsubscribe();
        Time.timeScale = 1f;
    }

    private void Subscribe()
    {
        if (subscribed) return;
        if (gameManager == null) gameManager = GameManager.Instance;

        if (gameManager != null)
        {
            gameManager.OnGameStarted += HandleGameStarted;
            gameManager.OnBattleEnded += HandleBattleEnded;
        }
        if (coach != null) coach.OnRestartRequested += HandleRestartRequested;
        subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!subscribed) return;
        subscribed = false;

        if (gameManager != null)
        {
            gameManager.OnGameStarted -= HandleGameStarted;
            gameManager.OnBattleEnded -= HandleBattleEnded;
        }
        if (coach != null) coach.OnRestartRequested -= HandleRestartRequested;
    }

    private IEnumerator StartBattleAfterOneFrame()
    {
        // 等所有 UI 的 Start 跑完并完成订阅，再触发本局开始。
        yield return null;
        if (gameManager != null && gameManager.State != GameState.Playing)
            gameManager.StartGame();
    }

    private void HandleGameStarted()
    {
        if (summaryRoutine != null)
        {
            StopCoroutine(summaryRoutine);
            summaryRoutine = null;
        }

        Time.timeScale = 1f;
        SetSummaryVisible(false);
        SetHudVisible(true);
    }

    private void HandleBattleEnded(BattleEndReason reason)
    {
        if (summaryRoutine != null) StopCoroutine(summaryRoutine);
        summaryRoutine = StartCoroutine(ShowSummaryNextFrame(reason));
    }

    private IEnumerator ShowSummaryNextFrame(BattleEndReason reason)
    {
        // 留一帧让击杀/受击等最后一帧数据结算完。
        yield return null;
        summaryRoutine = null;

        if (gameManager == null) gameManager = GameManager.Instance;
        if (stats == null) stats = BattleStatsTracker.Instance;
        if (coach == null) coach = FindObjectOfType<CoachPanelControllerLive>(true);

        if (stats != null) stats.EndBattle();
        CoachPanelControllerLive.GameSummary input = stats != null
            ? stats.BuildGameSummary()
            : new CoachPanelControllerLive.GameSummary();
        string statsLine = stats != null ? stats.BuildStatsLine() : "本局战斗已结束";

        Time.timeScale = 0f; // 总结期间冻结战斗
        SetHudVisible(false);
        SetSummaryVisible(true);

        if (coach != null)
        {
            string subHeader = reason == BattleEndReason.WaveLimitReached
                ? "已到达波次上限，战斗结束 · AI 分析本局玩家特征"
                : "角色倒下，战斗结束 · AI 分析本局玩家特征";
            coach.AnalyzeBattle(input, statsLine, subHeader);
        }
        else
        {
            Debug.LogError("[BattleSummaryFlow] 场景里找不到 CoachPanelControllerLive，无法显示总结报告");
        }
    }

    private void HandleRestartRequested()
    {
        Time.timeScale = 1f;
        SetSummaryVisible(false);
        SetHudVisible(true);

        if (gameManager == null) gameManager = GameManager.Instance;
        if (gameManager != null) gameManager.StartGame();
        else Debug.LogError("[BattleSummaryFlow] 找不到 GameManager，无法重新开始战斗");
    }

    private void SetSummaryVisible(bool visible)
    {
        if (summaryBackground != null) summaryBackground.SetActive(visible);
        if (coachPanel != null) coachPanel.SetActive(visible);
    }

    private void SetHudVisible(bool visible)
    {
        if (hudPanel != null) hudPanel.SetActive(visible);
    }
}
