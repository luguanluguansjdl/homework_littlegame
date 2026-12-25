using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class BattleCoachVerify
{
    public static void RunBatch()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/BattleCoach.scene", OpenSceneMode.Single);

        Debug.Log("===== BattleCoach Verify =====");
        GameObject[] roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
        var names = new List<string>();
        foreach (var r in roots) names.Add(r.name + " [active=" + r.activeInHierarchy + "]");
        Debug.Log("[Verify] roots: " + string.Join(" | ", names));

        int missingScripts = 0;
        foreach (var r in roots)
        {
            foreach (Transform t in r.GetComponentsInChildren<Transform>(true))
            {
                int n = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                if (n > 0)
                {
                    missingScripts += n;
                    Debug.LogError("[Verify] missing scripts on " + t.name + ": " + n);
                }
            }
        }
        Debug.Log("[Verify] missing scripts total = " + missingScripts);

        var flow = Object.FindObjectOfType<BattleSummaryFlow>(true);
        var stats = Object.FindObjectOfType<BattleStatsTracker>(true);
        var coach = Object.FindObjectOfType<CoachPanelControllerLive>(true);
        var hud = Object.FindObjectOfType<BattleHud>(true);
        var gm = Object.FindObjectOfType<GameManager>(true);
        var spawner = Object.FindObjectOfType<EnemySpawner>(true);

        Debug.Log("[Verify] flow=" + (flow != null) + " stats=" + (stats != null) + " coach=" + (coach != null)
                  + " hud=" + (hud != null) + " gm=" + (gm != null) + " spawner=" + (spawner != null));

        if (flow != null) Dump("flow", flow,
            "gameManager", "stats", "hud", "summaryBackground", "coachPanel", "hudPanel", "coach");
        if (stats != null) Dump("stats", stats, "player", "nailAttack", "movement");
        if (coach != null) Dump("coach", coach,
            "loadingGroup", "reportGroup", "fallbackGroup", "summaryText", "weaknessText", "suggestionText",
            "sourceText", "statusText", "statsText", "subHeaderText", "generateButton", "saveButton",
            "backButton", "cancelButton", "retryButton");
        if (hud != null) Dump("hud", hud, "statusText", "healthText", "hintText");
        if (spawner != null)
        {
            Debug.Log("[Verify] spawner maxWaves=" + spawner.maxWaves + " prefabs="
                      + (spawner.enemyPrefabs != null ? spawner.enemyPrefabs.Length : -1)
                      + " points=" + (spawner.spawnPoints != null ? spawner.spawnPoints.Length : -1));
            Dump("spawner", spawner, "enemyPrefab");
        }

        if (coach != null)
        {
            Debug.Log("[Verify] panel active=" + coach.gameObject.activeInHierarchy
                      + " background active=" + (flow != null && flow.summaryBackground != null && flow.summaryBackground.activeInHierarchy)
                      + " hud panel active=" + (flow != null && flow.hudPanel != null && flow.hudPanel.activeInHierarchy));
        }

        VerifyPrefab("Assets/Prefabs/Enemies/BoxEnemy.prefab", "box_enemy");
        VerifyPrefab("Assets/Prefabs/Enemies/FloatingCrossEnemy.prefab", "floating_cross");

        var build = EditorBuildSettings.scenes;
        Debug.Log("[Verify] build scene[0]=" + (build.Length > 0 ? build[0].path : "<none>"));

        Debug.Log("===== BattleCoach Verify Done =====");
    }

    private static void VerifyPrefab(string path, string enemyType)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogError("[Verify] prefab missing: " + path);
            return;
        }
        var dummy = prefab.GetComponent<EnemyDummy>();
        var brain = prefab.GetComponent<EnemyBrain>();
        Debug.Log("[Verify] prefab=" + path + " dummy=" + (dummy != null)
                  + " hp=" + (dummy != null ? dummy.hp : -1)
                  + " enemyType=" + (dummy != null ? dummy.enemyType : "<none>")
                  + " brain=" + (brain != null)
                  + " typeOk=" + (dummy != null && dummy.enemyType == enemyType));
    }

    private static void Dump(string label, object obj, params string[] fields)
    {
        var sb = new StringBuilder();
        sb.Append("[Verify] ").Append(label).Append(": ");
        foreach (var f in fields)
        {
            FieldInfo fi = obj.GetType().GetField(f, BindingFlags.Instance | BindingFlags.Public);
            if (fi == null)
            {
                sb.Append(f).Append("=<no field>; ");
                continue;
            }
            object v = fi.GetValue(obj);
            bool isNull = v == null || (v is UnityEngine.Object && (UnityEngine.Object)v == null);
            sb.Append(f).Append(isNull ? "=NULL" : "=OK").Append("; ");
        }
        Debug.Log(sb.ToString());
    }
}
