using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>一次性运行验证：自动进入 Play，打通战斗→波次上限→总结→再战一局。</summary>
[InitializeOnLoad]
public static class BattleCoachPlaytest
{
    private const string ActiveKey = "BattleCoachPlaytest.Active";
    private const string StartKey = "BattleCoachPlaytest.Start";
    private static int step;
    private static float nextStepTime;
    private static float summaryShowTime = -1f;
    private static bool summaryWaitLogged;
    private static float playStartTime;

    static BattleCoachPlaytest()
    {
        if (SessionState.GetBool(ActiveKey, false))
        {
            EditorApplication.update += Tick;
        }
    }

    public static void RunBatch()
    {
        SessionState.SetBool(ActiveKey, true);
        SessionState.SetFloat(StartKey, (float)EditorApplication.timeSinceStartup);
        step = 0;
        summaryShowTime = -1f;
        summaryWaitLogged = false;
        playStartTime = 0f;
        EditorSceneManager.OpenScene("Assets/Scenes/BattleCoach.scene", OpenSceneMode.Single);
        EditorApplication.update += Tick;
        Debug.Log("[Playtest] EnterPlaymode");
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        double now = EditorApplication.timeSinceStartup;
        float start = SessionState.GetFloat(StartKey, (float)now);

        if (!EditorApplication.isPlaying)
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode && now - start > 40)
            {
                Debug.LogError("[Playtest] Failed to enter play mode.");
                SessionState.SetBool(ActiveKey, false);
                EditorApplication.Exit(1);
            }
            return;
        }

        if (playStartTime <= 0f) playStartTime = (float)now;
        float t = (float)(now - playStartTime);
        GameManager gm = GameManager.Instance;
        BattleSummaryFlow flow = Object.FindObjectOfType<BattleSummaryFlow>();
        BattleStatsTracker stats = Object.FindObjectOfType<BattleStatsTracker>();
        EnemySpawner spawner = EnemySpawner.Instance;

        switch (step)
        {
            case 0:
                if (t < 2.6f) return;
                Debug.Log("[Playtest] step0 t=" + t.ToString("0.0")
                          + " state=" + (gm != null ? gm.State.ToString() : "<no gm>")
                          + " wave=" + (gm != null ? gm.Wave : -1)
                          + " spawning=" + (spawner != null && spawner.IsSpawning)
                          + " alive=" + (spawner != null ? spawner.AliveCount : -1)
                          + " enemies=" + Object.FindObjectsOfType<EnemyDummy>().Length
                          + " timeScale=" + Time.timeScale);
                if (gm == null || gm.State != GameState.Playing || gm.Wave < 1
                    || Object.FindObjectsOfType<EnemyDummy>().Length == 0)
                {
                    Fail("First wave did not start correctly.");
                    return;
                }
                SimulatePlayerAction();
                step = 1;
                nextStepTime = t + 1.0f;
                break;

            case 1:
                if (t < nextStepTime) return;
                if (stats != null)
                {
                    var summary = stats.BuildGameSummary();
                    Debug.Log("[Playtest] step1 stats: attack=" + summary.attack_count
                              + " dodge=" + summary.dodge_count
                              + " hits=" + summary.hits_taken
                              + " comboBreaks=" + summary.combo_breaks
                              + " damage=" + summary.damage_dealt
                              + " eventCount=" + summary.event_count
                              + " enemyType=" + summary.enemy_type
                              + " line=" + stats.BuildStatsLine());
                    if (summary.attack_count < 1 || summary.dodge_count < 1 || summary.damage_dealt < 1)
                    {
                        Fail("Battle stats were not collected (attack/dodge/damage).");
                        return;
                    }
                }
                else
                {
                    Fail("No BattleStatsTracker.");
                    return;
                }
                Debug.Log("[Playtest] step1 kill wave loop begins");
                step = 2;
                nextStepTime = t;
                break;

            case 2:
                // 反复击杀本波敌人，推动波次直到波次上限触发总结。
                if (t < nextStepTime) return;
                nextStepTime = t + 0.15f;
                foreach (EnemyDummy dummy in Object.FindObjectsOfType<EnemyDummy>())
                {
                    if (dummy != null) dummy.TakeDamage(99999f);
                }
                if (gm != null && gm.EndReason == BattleEndReason.WaveLimitReached)
                {
                    Debug.Log("[Playtest] step2 battle ended by wave limit at t=" + t.ToString("0.0")
                              + " kills=" + gm.Score + " wave=" + gm.Wave);
                    summaryShowTime = t;
                    step = 3;
                    nextStepTime = t + 2.0f;
                }
                else if (t > 40f)
                {
                    Fail("Wave limit was not reached. wave=" + (gm != null ? gm.Wave : -1));
                }
                break;

            case 3:
                if (t < nextStepTime) return;
                var coach = Object.FindObjectOfType<CoachPanelControllerLive>(true);
                if (coach == null)
                {
                    Fail("Coach controller missing after battle end.");
                    return;
                }
                Debug.Log("[Playtest] step3 summary panelActive=" + coach.gameObject.activeInHierarchy
                          + " timeScale=" + Time.timeScale
                          + " reportGroup=" + (coach.reportGroup != null && coach.reportGroup.activeInHierarchy)
                          + " loading=" + (coach.loadingGroup != null && coach.loadingGroup.activeInHierarchy)
                          + " fallback=" + (coach.fallbackGroup != null && coach.fallbackGroup.activeInHierarchy)
                          + " summary='" + (coach.summaryText != null ? coach.summaryText.text : "<null>") + "'"
                          + " status='" + (coach.statusText != null ? coach.statusText.text : "<null>") + "'");
                if (!coach.gameObject.activeInHierarchy || Time.timeScale > 0.001f)
                {
                    Fail("Summary UI did not open or battle was not frozen.");
                    return;
                }
                if (coach.loadingGroup != null && coach.loadingGroup.activeInHierarchy)
                {
                    if (!summaryWaitLogged)
                    {
                        summaryWaitLogged = true;
                        Debug.Log("[Playtest] AI request still loading, wait a bit.");
                    }
                    nextStepTime = t + 1.0f;
                    return;
                }
                if (!(coach.reportGroup != null && coach.reportGroup.activeInHierarchy))
                {
                    Fail("Summary page is neither loading nor showing a report.");
                    return;
                }
                string report = coach.summaryText != null ? coach.summaryText.text : "";
                if (string.IsNullOrEmpty(report) || report.Contains("等待分析"))
                {
                    Fail("Summary report text is empty or still placeholder: " + report);
                    return;
                }
                Debug.Log("[Playtest] step3 report accepted.");
                Debug.Log("[Playtest] step3 reopen battle via OnBackClicked");
                coach.OnBackClicked();
                step = 4;
                nextStepTime = t + 2.6f;
                break;

            case 4:
                if (t < nextStepTime) return;
                var coachAfter = Object.FindObjectOfType<CoachPanelControllerLive>(true);
                int enemyCount = Object.FindObjectsOfType<EnemyDummy>().Length;
                Debug.Log("[Playtest] step4 restart state=" + (gm != null ? gm.State.ToString() : "<no gm>")
                          + " timeScale=" + Time.timeScale
                          + " wave=" + (gm != null ? gm.Wave : -1)
                          + " enemies=" + enemyCount
                          + " coachPanelActive=" + (coachAfter != null && coachAfter.gameObject.activeInHierarchy)
                          + " hudActive=" + (flow != null && flow.hudPanel != null && flow.hudPanel.activeInHierarchy));
                if (gm == null || gm.State != GameState.Playing || gm.Wave < 1
                    || Time.timeScale < 0.999f || enemyCount == 0
                    || (coachAfter != null && coachAfter.gameObject.activeInHierarchy))
                {
                    Fail("Restart did not begin a new battle correctly.");
                    return;
                }
                Debug.Log("[Playtest] SUCCESS");
                SessionState.SetBool(ActiveKey, false);
                EditorApplication.Exit(0);
                break;
        }
    }

    private static void SimulatePlayerAction()
    {
        PlayerHealth health = Object.FindObjectOfType<PlayerHealth>();
        PlayerNailAttack nail = Object.FindObjectOfType<PlayerNailAttack>();
        SquashBall squash = Object.FindObjectOfType<SquashBall>();
        EnemyDummy enemy = Object.FindObjectOfType<EnemyDummy>();
        if (health == null || nail == null || squash == null || enemy == null) return;

        // 把玩家瞬移到敌人左侧并直接调用挥砍，验证 Attack / Damage 统计。
        health.ResetHealth();
        playerTeleport(health.transform, (Vector2)enemy.transform.position + new Vector2(-0.8f, 0.15f));
        MethodInfo slash = typeof(PlayerNailAttack).GetMethod("PerformSlash", BindingFlags.Instance | BindingFlags.NonPublic);
        if (slash != null)
        {
            slash.Invoke(nail, new object[] { PlayerNailAttack.SlashDirection.Forward });
            Debug.Log("[Playtest] simulated nail slash");
        }

        // 瞬移回出生点，清掉受击硬直/冷却，再让 FixedUpdate 发起一次冲刺，验证 Dodge 统计。
        playerTeleport(health.transform, new Vector2(-5f, -2.5f));
        SetPrivate(squash, "hurtTimer", 0f);
        SetPrivate(squash, "dashCdTimer", 0f);
        SetPrivate(squash, "dashTimer", 0f);
        SetPrivate(squash, "dashRequested", true);
        Debug.Log("[Playtest] simulated dash request");
    }

    private static void playerTeleport(Transform t, Vector2 pos)
    {
        Rigidbody2D rb = t.GetComponent<Rigidbody2D>();
        if (rb != null) rb.velocity = Vector2.zero;
        t.position = new Vector3(pos.x, pos.y, 0f);
    }

    private static void SetPrivate(object obj, string name, object value)
    {
        FieldInfo f = obj.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (f != null) f.SetValue(obj, value);
    }

    private static void Fail(string message)
    {
        Debug.LogError("[Playtest] FAIL: " + message);
        SessionState.SetBool(ActiveKey, false);
        EditorApplication.Exit(1);
    }
}
