using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

/// <summary>
/// 一键生成“战斗 + 教练总结”融合场景。
/// 菜单：Tools → 实验8 → 生成战斗+总结融合场景
///
/// 生成的场景基于 EnemyTest 的封闭战斗场景，额外加入：
///   · 两个敌人预制体（方块敌人 / 浮空十字敌人，均挂 EnemyDummy 生命）
///   · GameManager + EnemySpawner（3 波上限，混合敌人）
///   · BattleStatsTracker（真实战斗数据）
///   · 教练总结 UI（由 CoachScene 的界面改为运行时真实数据 + CoachPanelControllerLive）
///   · BattleSummaryFlow（开战、波次上限结束、总结、再战一局的流程）
///
/// 战斗场景和总结界面原有文件都不会被修改，只新增 BattleCoach.scene。
/// </summary>
public static class BattleCoachSceneBuilder
{
    private const string SourceBattleScene = "Assets/Scenes/EnemyTest.scene";
    private const string TargetScene = "Assets/Scenes/BattleCoach.scene";
    private const string PrefabFolder = "Assets/Prefabs/Enemies";
    private const string BoxPrefabPath = PrefabFolder + "/BoxEnemy.prefab";
    private const string CrossPrefabPath = PrefabFolder + "/FloatingCrossEnemy.prefab";
    private const int MaxWaves = 3;

    private static Font uiFont;

    [MenuItem("Tools/实验8/生成战斗+总结融合场景")]
    public static void CreateBattleCoachScene()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("请先停止运行", "Tuanjie 正在 Play 模式，先点上方 Stop。", "知道了");
            return;
        }

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(TargetScene) != null)
        {
            if (!EditorUtility.DisplayDialog("场景已存在",
                    TargetScene + " 已存在，要覆盖吗？", "覆盖", "取消"))
                return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        try
        {
            BuildInternal();
            Selection.activeGameObject = GameObject.Find("CoachPanel");
            EditorUtility.DisplayDialog("完成",
                "融合场景已生成：\n" + TargetScene +
                "\n\n直接按 Play 开始 3 波战斗；清完最后一波后会自动进入总结并调用 AI。\n" +
                "记得先启动 lab7_coach 目录下的 coach_server.py。", "OK");
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            EditorUtility.DisplayDialog("生成失败", e.Message + "\n\n详细堆栈请看 Console。", "OK");
        }
    }

    /// <summary>供命令行使用：Tuanjie.exe -batchmode -quit -executeMethod BattleCoachSceneBuilder.CreateBattleCoachSceneBatch</summary>
    public static void CreateBattleCoachSceneBatch()
    {
        BuildInternal();
        Debug.Log("[BattleCoachBuilder] 融合场景生成完成：" + TargetScene);
    }

    private static void BuildInternal()
    {
        if (EditorApplication.isPlaying)
            throw new InvalidOperationException("请先退出 Play 模式再生成融合场景。");
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SourceBattleScene) == null)
            throw new InvalidOperationException("找不到战斗场景：" + SourceBattleScene);

        EnsureFolder("Assets/Prefabs");
        EnsureFolder(PrefabFolder);

        // 如果正在重新生成，目标场景可能就在编辑器里打开着：先离开它，避免删除失败。
        Scene openedTarget = SceneManager.GetSceneByPath(TargetScene);
        if (openedTarget.IsValid() && openedTarget.isLoaded)
            EditorSceneManager.OpenScene(SourceBattleScene, OpenSceneMode.Single);

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(TargetScene) != null)
            AssetDatabase.DeleteAsset(TargetScene);
        if (!AssetDatabase.CopyAsset(SourceBattleScene, TargetScene))
            throw new InvalidOperationException("无法复制战斗场景到：" + TargetScene);
        AssetDatabase.Refresh();

        Scene scene = EditorSceneManager.OpenScene(TargetScene, OpenSceneMode.Single);

        GameObject boxSource = FindRoot(scene, "BE");
        GameObject crossSource = FindRoot(scene, "FE");
        GameObject player = FindRoot(scene, "Player");
        if (boxSource == null || crossSource == null || player == null)
            throw new InvalidOperationException("EnemyTest 场景里缺少 BE / FE / Player，无法生成融合场景。");

        GameObject boxPrefab = CreateEnemyPrefab(boxSource, BoxPrefabPath, "BoxEnemy", 30f, "box_enemy");
        GameObject crossPrefab = CreateEnemyPrefab(crossSource, CrossPrefabPath, "FloatingCrossEnemy", 24f, "floating_cross");

        // 原 EnemyTest 里的 BE/FE 是测试用的单独个体，后续由刷怪器统一生成，移除以免干扰波次。
        UnityEngine.Object.DestroyImmediate(boxSource);
        UnityEngine.Object.DestroyImmediate(crossSource);

        // 事件系统（EnemyTest 原本没有 UI）。
        if (UnityEngine.Object.FindObjectOfType<EventSystem>() == null)
        {
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        GameManager gameManager = new GameObject("GameManager").AddComponent<GameManager>();
        EnemySpawner spawner = BuildSpawner(boxPrefab, crossPrefab);

        uiFont = CreateUiFont();
        GameObject uiRoot = new GameObject("BattleUI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = uiRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = uiRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        BuildSummaryAndHud(canvas, out GameObject background,
            out GameObject coachPanel, out CoachPanelControllerLive coachController,
            out GameObject hudPanel, out BattleHud hud);

        var flowGo = new GameObject("BattleFlow");
        var stats = flowGo.AddComponent<BattleStatsTracker>();
        stats.player = player.GetComponent<PlayerHealth>();
        stats.nailAttack = player.GetComponent<PlayerNailAttack>();
        stats.movement = player.GetComponent<SquashBall>();
        if (stats.player == null || stats.nailAttack == null || stats.movement == null)
            throw new InvalidOperationException("Player 上缺少 PlayerHealth / PlayerNailAttack / SquashBall，无法采集战斗数据。");

        var flow = flowGo.AddComponent<BattleSummaryFlow>();
        flow.gameManager = gameManager;
        flow.stats = stats;
        flow.hud = hud;
        flow.summaryBackground = background;
        flow.coachPanel = coachPanel;
        flow.hudPanel = hudPanel;
        flow.coach = coachController;
        flow.autoStartBattle = true;

        // 让新场景成为默认启动场景，同时保留原有构建场景。
        var buildScenes = new List<EditorBuildSettingsScene>();
        buildScenes.Add(new EditorBuildSettingsScene(TargetScene, true));
        EditorBuildSettingsScene[] oldScenes = EditorBuildSettings.scenes;
        if (oldScenes != null)
        {
            for (int i = 0; i < oldScenes.Length; i++)
            {
                if (oldScenes[i] == null || oldScenes[i].path == TargetScene) continue;
                buildScenes.Add(oldScenes[i]);
            }
        }
        EditorBuildSettings.scenes = buildScenes.ToArray();

        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("保存融合场景失败：" + TargetScene);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[BattleCoachBuilder] 生成完成：{TargetScene}，波次上限 {MaxWaves}，敌人预制体 {BoxPrefabPath} / {CrossPrefabPath}");
    }

    private static GameObject CreateEnemyPrefab(GameObject source, string prefabPath,
        string prefabName, float hp, string enemyType)
    {
        GameObject copy = UnityEngine.Object.Instantiate(source);
        copy.name = prefabName;
        copy.transform.position = Vector3.zero;
        copy.transform.rotation = Quaternion.identity;
        copy.SetActive(true);
        copy.layer = 3; // Enemy Layer（旧注释约定）

        EnemyDummy dummy = copy.GetComponent<EnemyDummy>();
        if (dummy == null) dummy = copy.AddComponent<EnemyDummy>();
        dummy.hp = hp;
        dummy.contactDamage = 10f;
        dummy.contactDamageCooldown = 1f;
        dummy.enemyType = enemyType;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(copy, prefabPath);
        UnityEngine.Object.DestroyImmediate(copy);
        if (prefab == null)
            throw new InvalidOperationException("保存敌人预制体失败：" + prefabPath);
        return prefab;
    }

    private static EnemySpawner BuildSpawner(GameObject boxPrefab, GameObject crossPrefab)
    {
        var go = new GameObject("EnemySpawner");
        EnemySpawner spawner = go.AddComponent<EnemySpawner>();
        spawner.enemyPrefab = boxPrefab;
        spawner.enemyPrefabs = new[] { boxPrefab, crossPrefab };
        spawner.alternatePrefabs = true;
        spawner.maxWaves = MaxWaves;
        spawner.baseEnemiesPerWave = 3;
        spawner.enemiesPerWaveIncrement = 2;
        spawner.spawnInterval = 0.45f;
        spawner.timeBetweenWaves = 1.5f;
        spawner.spawnRadius = 5.5f;
        spawner.spawnPoints = new[]
        {
            CreateSpawnPoint(go.transform, "SpawnPoint_Left", new Vector3(-7.5f, -1.2f, 0f)),
            CreateSpawnPoint(go.transform, "SpawnPoint_Right", new Vector3(7.5f, -1.2f, 0f)),
            CreateSpawnPoint(go.transform, "SpawnPoint_LeftHigh", new Vector3(-5.5f, 0.9f, 0f)),
            CreateSpawnPoint(go.transform, "SpawnPoint_RightHigh", new Vector3(5.5f, 0.9f, 0f)),
        };
        return spawner;
    }

    private static Transform CreateSpawnPoint(Transform parent, string name, Vector3 localPosition)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        return go.transform;
    }

    private static GameObject FindRoot(Scene scene, string name)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] != null && roots[i].name == name) return roots[i];
        }
        return null;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        string leaf = System.IO.Path.GetFileName(path);
        if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }

    private static Font CreateUiFont()
    {
        string[] names = { "Microsoft YaHei", "Microsoft YaHei UI", "SimHei", "SimSun", "Arial" };
        for (int i = 0; i < names.Length; i++)
        {
            Font f = Font.CreateDynamicFontFromOSFont(names[i], 28);
            if (f != null) return f;
        }
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    // ==================== UI ====================

    private static void BuildSummaryAndHud(Canvas canvas, out GameObject background,
        out GameObject panelGo, out CoachPanelControllerLive controller,
        out GameObject hudPanel, out BattleHud hud)
    {
        Transform canvasTransform = canvas.transform;

        // 全屏底色（默认关闭，进入总结时由 BattleSummaryFlow 打开）
        var bg = AddRect("Background", canvasTransform);
        Stretch(bg);
        var bgImg = bg.gameObject.AddComponent<Image>();
        bgImg.color = new Color(0.043f, 0.055f, 0.078f, 1f);
        bgImg.raycastTarget = false;
        background = bg.gameObject;

        var panel = AddRect("CoachPanel", canvasTransform);
        Stretch(panel);
        panelGo = panel.gameObject;

        var header = AddText(panel, "Header", "战斗总结", 46, Hex("#F2F4F8"), TextAnchor.MiddleCenter);
        PlaceTop(header.rectTransform, 34, 62, 80, 80);
        header.fontStyle = FontStyle.Bold;

        var sub = AddText(panel, "SubHeader", "本局战斗已结束 · AI 正在分析玩家特征", 22, Hex("#9AA4B2"), TextAnchor.MiddleCenter);
        PlaceTop(sub.rectTransform, 98, 32, 80, 80);

        var stats = AddText(panel, "StatsText", "本局战斗已结束", 24, Hex("#C9D2E0"), TextAnchor.MiddleCenter);
        PlaceTop(stats.rectTransform, 136, 32, 80, 80);

        // 报告区域
        var report = AddRect("ReportGroup", panel);
        Stretch(report, 100, 100, 180, 120);

        BuildCard(report, "SummaryCard", 0, 200, "本局总结",
            "AI 正在分析本局战斗数据，请稍候……", 24);

        BuildCard(report, "WeaknessCard", 215, 120, "主要弱点",
            "等待分析……", 24);

        BuildCard(report, "SuggestionCard", 350, 300, "下一局建议",
            "分析完成后，这里显示 AI 根据本局玩家特征给出的建议。", 24);

        var source = AddText(report, "SourceText", "来源：等待接口返回", 20, Hex("#8FA0B8"), TextAnchor.UpperLeft);
        PlaceTop(source.rectTransform, 670, 30, 4, 4);

        var note = AddText(report, "NoteText", "AI 建议仅供参考，可重新分析、保存或再战一局。", 18, Hex("#6F7C90"), TextAnchor.UpperLeft);
        PlaceTop(note.rectTransform, 705, 28, 4, 4);

        // 底部按钮
        var row = AddRect("ButtonRow", panel);
        PlaceBottom(row, 26, 64, 100, 100);
        var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 16;
        h.childAlignment = TextAnchor.MiddleRight;
        h.childControlWidth = true;
        h.childForceExpandWidth = false;
        h.childControlHeight = true;
        h.childForceExpandHeight = true;

        var generateBtn = AddButton(row, "GenerateButton", "重新分析", 220, Hex("#D6B36A"), Hex("#151A22"));
        var saveBtn = AddButton(row, "SaveButton", "保存报告", 160, Hex("#2A3444"), Hex("#F2F4F8"));
        var backBtn = AddButton(row, "BackButton", "再战一局", 160, Hex("#2A3444"), Hex("#F2F4F8"));

        // 加载遮罩
        var loading = AddRect("LoadingGroup", panel);
        Stretch(loading);
        var loadingBg = loading.gameObject.AddComponent<Image>();
        loadingBg.color = new Color(0.02f, 0.03f, 0.04f, 0.78f);

        var loadingText = AddText(loading, "LoadingText", "AI 正在分析本局战斗特征…", 32, Hex("#F2F4F8"), TextAnchor.MiddleCenter);
        Center(loadingText.rectTransform, 900, 60, 0, 40);

        var cancelBtn = AddButton(loading, "CancelButton", "取消", 180, Hex("#2A3444"), Hex("#F2F4F8"));
        Center(cancelBtn.GetComponent<RectTransform>(), 180, 56, 0, -50);

        // 降级遮罩（正常流程中 AI 不可用会显示本地统计简报，这个遮罩仍可用于极端错误提示）
        var fallback = AddRect("FallbackGroup", panel);
        Stretch(fallback);
        var fallbackBg = fallback.gameObject.AddComponent<Image>();
        fallbackBg.color = new Color(0.08f, 0.03f, 0.03f, 0.88f);

        var fallbackText = AddText(fallback, "FallbackText", "AI 建议暂不可用，已生成模板报告。", 28, Hex("#F2F4F8"), TextAnchor.MiddleCenter);
        Center(fallbackText.rectTransform, 900, 80, 0, 50);

        var retryBtn = AddButton(fallback, "RetryButton", "重试", 180, Hex("#D6B36A"), Hex("#151A22"));
        Center(retryBtn.GetComponent<RectTransform>(), 180, 56, 0, -40);

        loading.gameObject.SetActive(false);
        fallback.gameObject.SetActive(false);

        controller = panel.gameObject.AddComponent<CoachPanelControllerLive>();
        controller.loadingGroup = loading.gameObject;
        controller.reportGroup = report.gameObject;
        controller.fallbackGroup = fallback.gameObject;
        controller.summaryText = FindText(report, "SummaryCard/Body");
        controller.weaknessText = FindText(report, "WeaknessCard/Body");
        controller.suggestionText = FindText(report, "SuggestionCard/Body");
        controller.sourceText = source;
        controller.statusText = note;
        controller.statsText = stats;
        controller.subHeaderText = sub;
        controller.generateButton = generateBtn;
        controller.saveButton = saveBtn;
        controller.backButton = backBtn;
        controller.cancelButton = cancelBtn;
        controller.retryButton = retryBtn;
        // 融合场景只使用真实战斗数据，不随机抽演示输入。
        controller.demoInputs = new CoachPanelControllerLive.GameSummary[0];

        // 战斗 HUD（始终在战斗期间显示）
        var hudRect = AddRect("HudPanel", canvasTransform);
        Stretch(hudRect);
        hudPanel = hudRect.gameObject;
        hud = hudPanel.AddComponent<BattleHud>();

        var hudStatus = AddText(hudRect, "StatusText", "波次 0/" + MaxWaves + "    击杀 0    场上敌人 0",
            26, Hex("#F2F4F8"), TextAnchor.UpperLeft);
        PlaceTopLeft(hudStatus.rectTransform, 28, 22, 1100, 40);
        hudStatus.fontStyle = FontStyle.Bold;

        var hudHealth = AddText(hudRect, "HealthText", "生命 5/5    灵魂 0",
            22, Hex("#E6C36A"), TextAnchor.UpperLeft);
        PlaceTopLeft(hudHealth.rectTransform, 28, 62, 800, 34);

        var hudHint = AddText(hudRect, "HintText",
            "A/D 移动  ·  空格 跳跃  ·  J 攻击  ·  Shift 冲刺  ·  F 回血",
            18, Hex("#AEB8C8"), TextAnchor.LowerLeft);
        PlaceBottomLeft(hudHint.rectTransform, 28, 20, 1200, 30);

        hud.statusText = hudStatus;
        hud.healthText = hudHealth;
        hud.hintText = hudHint;

        // 战斗时隐藏总结页；总结时由 BattleSummaryFlow 打开。
        panelGo.SetActive(false);
        background.SetActive(false);
        hudPanel.SetActive(true);
    }

    private static void BuildCard(Transform parent, string name, float top, float height, string title, string body, int bodySize)
    {
        var card = AddRect(name, parent);
        PlaceTop(card, top, height, 0, 0);
        var img = card.gameObject.AddComponent<Image>();
        img.color = Hex("#161B24");
        img.raycastTarget = false;

        var titleText = AddText(card, "Title", title, 24, Hex("#D6B36A"), TextAnchor.UpperLeft);
        PlaceTop(titleText.rectTransform, 16, 32, 24, 24);
        titleText.fontStyle = FontStyle.Bold;

        var bodyText = AddText(card, "Body", body, bodySize, Hex("#E8EDF5"), TextAnchor.UpperLeft);
        PlaceTop(bodyText.rectTransform, 54, height - 70, 24, 24);
    }

    private static RectTransform AddRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    private static Text AddText(Transform parent, string name, string text, int size, Color color, TextAnchor anchor)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = uiFont;
        t.fontSize = size;
        t.color = color;
        t.text = text;
        t.alignment = anchor;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    private static Button AddButton(Transform parent, string name, string label, float width, Color bg, Color fg)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = bg;
        img.raycastTarget = true;

        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;
        var colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.9f, 0.9f, 0.9f, 1f);
        colors.pressedColor = new Color(0.75f, 0.75f, 0.75f, 1f);
        colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
        btn.colors = colors;

        var text = AddText(go.transform, "Text", label, 24, fg, TextAnchor.MiddleCenter);
        Stretch(text.rectTransform, 12, 12, 0, 0);

        var le = go.AddComponent<LayoutElement>();
        le.preferredWidth = width;
        le.preferredHeight = 64;
        return btn;
    }

    private static Text FindText(Transform root, string path)
    {
        var t = root.Find(path);
        return t != null ? t.GetComponent<Text>() : null;
    }

    private static void Stretch(RectTransform rt, float left = 0, float right = 0, float top = 0, float bottom = 0)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }

    private static void PlaceTop(RectTransform rt, float top, float height, float left, float right)
    {
        rt.anchorMin = new Vector2(0, 1);
        rt.anchorMax = new Vector2(1, 1);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.offsetMin = new Vector2(left, -top - height);
        rt.offsetMax = new Vector2(-right, -top);
    }

    private static void PlaceTopLeft(RectTransform rt, float left, float top, float width, float height)
    {
        rt.anchorMin = new Vector2(0, 1);
        rt.anchorMax = new Vector2(0, 1);
        rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = new Vector2(left, -top);
        rt.sizeDelta = new Vector2(width, height);
    }

    private static void PlaceBottom(RectTransform rt, float bottom, float height, float left, float right)
    {
        rt.anchorMin = new Vector2(0, 0);
        rt.anchorMax = new Vector2(1, 0);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, bottom + height);
    }

    private static void PlaceBottomLeft(RectTransform rt, float left, float bottom, float width, float height)
    {
        rt.anchorMin = new Vector2(0, 0);
        rt.anchorMax = new Vector2(0, 0);
        rt.pivot = new Vector2(0, 0);
        rt.anchoredPosition = new Vector2(left, bottom);
        rt.sizeDelta = new Vector2(width, height);
    }

    private static void Center(RectTransform rt, float width, float height, float x, float y)
    {
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(width, height);
        rt.anchoredPosition = new Vector2(x, y);
    }

    private static Color Hex(string hex)
    {
        Color c;
        return ColorUtility.TryParseHtmlString(hex, out c) ? c : Color.white;
    }
}
