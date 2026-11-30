using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 从已有的 CoachScene 复制一份，替换成真实 AI 控制器。
/// 菜单：Tools → 实验8 → 生成真实 AI 演示场景
/// </summary>
public static class CoachSceneLiveSwitcher
{
    private const string SourceScene = "Assets/Scenes/CoachScene.scene";
    private const string LiveScene = "Assets/Scenes/CoachSceneLive.scene";

    [MenuItem("Tools/实验8/生成真实 AI 演示场景")]
    public static void CreateLiveScene()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("请先停止运行", "Unity 正在 Play 模式，先点 Stop。", "知道了");
            return;
        }

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SourceScene) == null)
        {
            EditorUtility.DisplayDialog("找不到 CoachScene",
                "请先执行：Tools → 实验8 → 创建教练结算场景", "OK");
            return;
        }

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(LiveScene) != null)
        {
            if (!EditorUtility.DisplayDialog("场景已存在", LiveScene + " 已存在，要覆盖吗？", "覆盖", "取消"))
                return;
            AssetDatabase.DeleteAsset(LiveScene);
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        if (!AssetDatabase.CopyAsset(SourceScene, LiveScene))
        {
            EditorUtility.DisplayDialog("复制失败", "无法复制场景，请检查 Console。", "OK");
            return;
        }

        Scene scene = EditorSceneManager.OpenScene(LiveScene, OpenSceneMode.Single);
        var demo = Object.FindObjectOfType<CoachPanelController>();
        GameObject panel = null;
        if (demo != null)
        {
            panel = demo.gameObject;
            Object.DestroyImmediate(demo, true);
        }
        else
        {
            panel = GameObject.Find("CoachPanel");
        }

        if (panel == null)
        {
            EditorUtility.DisplayDialog("找不到 CoachPanel",
                "场景里没有找到 CoachPanel，请检查场景结构。", "OK");
            return;
        }

        if (panel.GetComponent<CoachPanelControllerLive>() == null)
            panel.AddComponent<CoachPanelControllerLive>();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = panel;
        EditorUtility.DisplayDialog("完成",
            "已生成：" + LiveScene + "\n\n现在运行 python coach_server.py，再按 Play 测试。", "OK");
    }
}
