using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 一键生成“赛后教练报告”结算场景。
/// 菜单：Tools → 实验8 → 创建教练结算场景
///
/// 生成的场景只包含 UI 骨架和占位交互，真实 AI 调用请接 CoachPanelController。
/// </summary>
public static class CoachSceneBuilder
{
    private const string ScenePath = "Assets/Scenes/CoachScene.scene";
    private static Font uiFont;

    [MenuItem("Tools/实验8/创建教练结算场景")]
    public static void CreateCoachScene()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("请先停止运行", "Unity 正在 Play 模式，先点上方 Stop，再创建场景。", "知道了");
            return;
        }

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
        {
            if (!EditorUtility.DisplayDialog("场景已存在", ScenePath + " 已存在，要覆盖吗？", "覆盖", "取消"))
                return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 相机：给 Game 视图一个深色底，UI 是 Overlay，不依赖相机。
        var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        camGo.tag = "MainCamera";
        var cam = camGo.GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.04f, 0.05f, 0.07f, 1f);
        cam.orthographic = true;
        cam.orthographicSize = 5f;

        if (Object.FindObjectOfType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

        uiFont = Font.CreateDynamicFontFromOSFont("Microsoft YaHei", 28);
        if (uiFont == null)
            uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // Canvas
        var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        BuildUI(canvas.transform);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.Refresh();
        Selection.activeGameObject = canvasGo;
        EditorUtility.DisplayDialog("完成", "场景已创建：\n" + ScenePath + "\n\n按 Play 可以预览三态切换。", "OK");
    }

    private static void BuildUI(Transform canvas)
    {
        // 全屏底色
        var bg = AddRect("Background", canvas);
        Stretch(bg);
        var bgImg = bg.gameObject.AddComponent<Image>();
        bgImg.color = new Color(0.043f, 0.055f, 0.078f, 1f);
        bgImg.raycastTarget = false;

        var panel = AddRect("CoachPanel", canvas);
        Stretch(panel);

        var header = AddText(panel, "Header", "赛后教练报告", 46, Hex("#F2F4F8"), TextAnchor.MiddleCenter);
        PlaceTop(header.rectTransform, 34, 62, 80, 80);
        header.fontStyle = FontStyle.Bold;

        var sub = AddText(panel, "SubHeader", "本局战斗已结束 · AI 教练分析", 22, Hex("#9AA4B2"), TextAnchor.MiddleCenter);
        PlaceTop(sub.rectTransform, 98, 32, 80, 80);

        var stats = AddText(panel, "StatsText", "本局击杀：--     最高击杀：--", 24, Hex("#C9D2E0"), TextAnchor.MiddleCenter);
        PlaceTop(stats.rectTransform, 136, 32, 80, 80);

        // 报告区域
        var report = AddRect("ReportGroup", panel);
        Stretch(report, 100, 100, 180, 120);

        BuildCard(report, "SummaryCard", 0, 200, "本局总结",
            "点击“生成教练报告”，这里显示实验7返回的本局总结。", 24);

        BuildCard(report, "WeaknessCard", 215, 120, "主要弱点",
            "等待分析……", 24);

        BuildCard(report, "SuggestionCard", 350, 300, "下一局建议",
            "1. 先接入 CoachReportService。\n2. 再把这里替换成真实建议。\n3. 失败时显示模板报告。", 24);

        var source = AddText(report, "SourceText", "来源：等待 RAG 返回", 20, Hex("#8FA0B8"), TextAnchor.UpperLeft);
        PlaceTop(source.rectTransform, 670, 30, 4, 4);

        var note = AddText(report, "NoteText", "AI 建议仅供参考，可重新生成、保存或放弃。", 18, Hex("#6F7C90"), TextAnchor.UpperLeft);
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

        var generateBtn = AddButton(row, "GenerateButton", "生成教练报告", 220, Hex("#D6B36A"), Hex("#151A22"));
        var saveBtn = AddButton(row, "SaveButton", "保存报告", 160, Hex("#2A3444"), Hex("#F2F4F8"));
        var backBtn = AddButton(row, "BackButton", "返回", 120, Hex("#2A3444"), Hex("#F2F4F8"));

        // 加载遮罩
        var loading = AddRect("LoadingGroup", panel);
        Stretch(loading);
        var loadingBg = loading.gameObject.AddComponent<Image>();
        loadingBg.color = new Color(0.02f, 0.03f, 0.04f, 0.78f);

        var loadingText = AddText(loading, "LoadingText", "教练分析中...", 32, Hex("#F2F4F8"), TextAnchor.MiddleCenter);
        Center(loadingText.rectTransform, 600, 60, 0, 40);

        var cancelBtn = AddButton(loading, "CancelButton", "取消", 180, Hex("#2A3444"), Hex("#F2F4F8"));
        Center(cancelBtn.GetComponent<RectTransform>(), 180, 56, 0, -50);

        // 降级遮罩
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

        var ctrl = panel.gameObject.AddComponent<CoachPanelController>();
        ctrl.loadingGroup = loading.gameObject;
        ctrl.reportGroup = report.gameObject;
        ctrl.fallbackGroup = fallback.gameObject;
        ctrl.summaryText = FindText(report, "SummaryCard/Body");
        ctrl.weaknessText = FindText(report, "WeaknessCard/Body");
        ctrl.suggestionText = FindText(report, "SuggestionCard/Body");
        ctrl.sourceText = source;
        ctrl.generateButton = generateBtn;
        ctrl.saveButton = saveBtn;
        ctrl.backButton = backBtn;
        ctrl.cancelButton = cancelBtn;
        ctrl.retryButton = retryBtn;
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

    private static void PlaceBottom(RectTransform rt, float bottom, float height, float left, float right)
    {
        rt.anchorMin = new Vector2(0, 0);
        rt.anchorMax = new Vector2(1, 0);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, bottom + height);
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
