using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

/// <summary>
/// 真实 AI 版结算页控制器：
/// Unity -> UnityWebRequest POST -> 本地 Python coach_server.py -> 实验7 模型 -> JSON 返回。
///
/// 使用前：
///   1. 在 lab7_coach 目录运行 python coach_server.py
///   2. 把这个组件挂到 CoachPanel（或使用“生成真实 AI 场景”菜单）
///   3. 点 Generate 按钮
/// </summary>
public class CoachPanelControllerLive : MonoBehaviour
{
    [Header("本地 AI 服务")]
    public string apiUrl = "http://127.0.0.1:8000/coach";
    public int timeoutSec = 60;

    [Header("三态根节点")]
    public GameObject loadingGroup;
    public GameObject reportGroup;
    public GameObject fallbackGroup;

    [Header("报告文本")]
    public Text summaryText;
    public Text weaknessText;
    public Text suggestionText;
    public Text sourceText;
    public Text statusText;

    [Header("按钮")]
    public Button generateButton;
    public Button saveButton;
    public Button backButton;
    public Button cancelButton;
    public Button retryButton;

    [Header("演示输入：随机抽一条发给 AI")]
    public GameSummary[] demoInputs = new GameSummary[]
    {
        new GameSummary { battle_duration_sec = 180, event_count = 120, attack_count = 40, dodge_count = 25, dodge_success_left = 0.55f, dodge_success_right = 0.62f, hits_taken = 5, combo_breaks = 2, damage_dealt = 520, enemy_type = "shadow_knight", user_note = "" },
        new GameSummary { battle_duration_sec = 160, event_count = 100, attack_count = 35, dodge_count = 18, dodge_success_left = 0.32f, dodge_success_right = 0.66f, hits_taken = 7, combo_breaks = 3, damage_dealt = 430, enemy_type = "shadow_knight", user_note = "" },
        new GameSummary { battle_duration_sec = 210, event_count = 110, attack_count = 72, dodge_count = 12, dodge_success_left = 0.50f, dodge_success_right = 0.55f, hits_taken = 8, combo_breaks = 9, damage_dealt = 680, enemy_type = "shadow_knight", user_note = "" },
        new GameSummary { battle_duration_sec = 200, event_count = 80, attack_count = 6, dodge_count = 20, dodge_success_left = 0.60f, dodge_success_right = 0.58f, hits_taken = 3, combo_breaks = 1, damage_dealt = 120, enemy_type = "shadow_knight", user_note = "" },
        new GameSummary { battle_duration_sec = 25, event_count = 18, attack_count = 5, dodge_count = 3, dodge_success_left = 0.33f, dodge_success_right = 0.50f, hits_taken = 2, combo_breaks = 1, damage_dealt = 50, enemy_type = "shadow_knight", user_note = "" },
        new GameSummary { battle_duration_sec = 170, event_count = 95, attack_count = 30, dodge_count = 10, dodge_success_left = 0.48f, dodge_success_right = 0.45f, hits_taken = 14, combo_breaks = 4, damage_dealt = 350, enemy_type = "shadow_knight", user_note = "" },
        new GameSummary { battle_duration_sec = 240, event_count = 130, attack_count = 90, dodge_count = 8, dodge_success_left = 0.20f, dodge_success_right = 0.30f, hits_taken = 16, combo_breaks = 12, damage_dealt = 300, enemy_type = "shadow_knight", user_note = "" },
        new GameSummary { battle_duration_sec = 150, event_count = 140, attack_count = 30, dodge_count = 30, dodge_success_left = 0.60f, dodge_success_right = 0.62f, hits_taken = 2, combo_breaks = 1, damage_dealt = 480, enemy_type = "shadow_knight", user_note = "" },
        new GameSummary { battle_duration_sec = 180, event_count = 120, attack_count = 40, dodge_count = 25, dodge_success_left = 0.55f, dodge_success_right = 0.62f, hits_taken = 5, combo_breaks = 2, damage_dealt = 520, enemy_type = "shadow_knight", user_note = "这局怎么打败最终Boss？" },
        new GameSummary { battle_duration_sec = 300, event_count = 220, attack_count = 80, dodge_count = 40, dodge_success_left = 0.50f, dodge_success_right = 0.57f, hits_taken = 6, combo_breaks = 4, damage_dealt = 900, enemy_type = "shadow_knight", user_note = "" }
    };

    private UnityWebRequest currentRequest;
    private bool busy;
    private bool hooked;

    void Awake()
    {
        AutoWire();
        HookButtons();
    }

    void Reset()
    {
        AutoWire();
    }

    void Start()
    {
        ShowReport(
            "点击“生成教练报告”，Unity 会调用本地 Python 服务，再调用实验7的模型。",
            "等待分析……",
            "1. 先启动 coach_server.py。\n2. 再点生成。\n3. 失败会显示降级提示。",
            "来源：等待接口返回"
        );
    }

    public void OnGenerateClicked()
    {
        if (busy) return;
        StartCoroutine(RequestReport(PickInput()));
    }

    public void OnCancelClicked()
    {
        if (currentRequest != null) currentRequest.Abort();
        StopAllCoroutines();
        busy = false;
        SetButtons(true);
        ShowReport("已取消本次分析。", "—", "—", "未调用模型");
    }

    public void OnRetryClicked()
    {
        if (busy) return;
        StartCoroutine(RequestReport(PickInput()));
    }

    public void OnSaveClicked()
    {
        var data = new SavedReport
        {
            summary = summaryText != null ? summaryText.text : "",
            weaknesses = weaknessText != null ? weaknessText.text : "",
            suggestions = suggestionText != null ? suggestionText.text : "",
            source = sourceText != null ? sourceText.text : "",
            savedAt = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
        };
        string path = Path.Combine(Application.persistentDataPath, "coach_report.json");
        try
        {
            File.WriteAllText(path, JsonUtility.ToJson(data, true));
            if (statusText != null) statusText.text = "已保存：" + path;
            Debug.Log("[CoachPanelLive] 报告已保存：" + path);
        }
        catch (System.Exception e)
        {
            if (statusText != null) statusText.text = "保存失败：" + e.Message;
            Debug.LogError("[CoachPanelLive] 保存失败：" + e.Message);
        }
    }

    public void OnBackClicked()
    {
        Debug.Log("[CoachPanelLive] 返回主菜单/结算页。");
    }

    [ContextMenu("模拟 AI 失败（演示降级）")]
    public void SimulateFailure()
    {
        StopAllCoroutines();
        busy = false;
        SetButtons(true);
        ShowFallback("模拟：模型超时，已生成模板报告。\n可以点“重试”再次生成。");
    }

    private IEnumerator RequestReport(GameSummary input)
    {
        busy = true;
        ShowLoading();
        SetButtons(false);

        var payload = new ApiRequest { input = input };
        string json = JsonUtility.ToJson(payload);
        currentRequest = new UnityWebRequest(apiUrl, "POST");
        currentRequest.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
        currentRequest.downloadHandler = new DownloadHandlerBuffer();
        currentRequest.SetRequestHeader("Content-Type", "application/json");
        currentRequest.timeout = timeoutSec;

        yield return currentRequest.SendWebRequest();

        if (currentRequest.result != UnityWebRequest.Result.Success)
        {
            ShowFallback("无法连接本地 AI 服务：\n" + currentRequest.error +
                         "\n\n请先在 lab7_coach 目录运行：python coach_server.py");
            FinishRequest();
            yield break;
        }

        ApiResponse response = null;
        try
        {
            response = JsonUtility.FromJson<ApiResponse>(currentRequest.downloadHandler.text);
        }
        catch (System.Exception e)
        {
            ShowFallback("AI 服务返回的不是合法 JSON：\n" + e.Message);
            FinishRequest();
            yield break;
        }

        if (response == null || !response.ok || response.report == null)
        {
            string err = response != null ? response.error : "空响应";
            ShowFallback("AI 服务返回错误：\n" + err);
            FinishRequest();
            yield break;
        }

        ShowReport(response.report);
        if (statusText != null)
        {
            if (response.report.mode == "fallback")
            {
                string reason = response.meta != null && response.meta.errors != null
                    ? string.Join("；", response.meta.errors)
                    : "模型调用失败";
                statusText.text = "模板降级：" + reason;
            }
            else
            {
                string tips = response.meta != null && response.meta.retrieved_tip_ids != null
                    ? string.Join(" / ", response.meta.retrieved_tip_ids)
                    : "";
                statusText.text = "来源：" + tips + "    耗时：" +
                    (response.meta != null ? response.meta.latency_sec.ToString("0.00") : "?") + "s";
            }
        }

        FinishRequest();
    }

    private GameSummary PickInput()
    {
        if (demoInputs != null && demoInputs.Length > 0)
            return demoInputs[Random.Range(0, demoInputs.Length)];
        return new GameSummary();
    }

    private void FinishRequest()
    {
        busy = false;
        SetButtons(true);
        currentRequest = null;
    }

    private void ShowLoading()
    {
        if (loadingGroup != null) loadingGroup.SetActive(true);
        if (reportGroup != null) reportGroup.SetActive(false);
        if (fallbackGroup != null) fallbackGroup.SetActive(false);
    }

    private void ShowReport(CoachReport report)
    {
        string weakness = report.weaknesses != null ? string.Join("\n", report.weaknesses) : "—";
        var sb = new StringBuilder();
        if (report.suggestions != null)
        {
            foreach (var s in report.suggestions)
            {
                if (s == null) continue;
                sb.AppendLine("- [" + s.tip_id + "] " + s.text);
            }
        }
        if (sb.Length == 0) sb.Append("—");
        ShowReport(report.summary, weakness, sb.ToString(), "来源：接口返回");
    }

    private void ShowReport(string summary, string weakness, string suggestion, string source)
    {
        if (loadingGroup != null) loadingGroup.SetActive(false);
        if (fallbackGroup != null) fallbackGroup.SetActive(false);
        if (reportGroup != null) reportGroup.SetActive(true);

        if (summaryText != null) summaryText.text = summary;
        if (weaknessText != null) weaknessText.text = weakness;
        if (suggestionText != null) suggestionText.text = suggestion;
        if (sourceText != null) sourceText.text = source;
    }

    private void ShowFallback(string message)
    {
        if (loadingGroup != null) loadingGroup.SetActive(false);
        if (reportGroup != null) reportGroup.SetActive(false);
        if (fallbackGroup != null) fallbackGroup.SetActive(true);
        var t = fallbackGroup != null ? fallbackGroup.GetComponentInChildren<Text>() : null;
        if (t != null) t.text = message;
    }

    private void SetButtons(bool enabled)
    {
        if (generateButton != null) generateButton.interactable = enabled;
        if (saveButton != null) saveButton.interactable = enabled;
        if (backButton != null) backButton.interactable = enabled;
    }

    private void HookButtons()
    {
        if (hooked) return;
        hooked = true;
        if (generateButton != null) generateButton.onClick.AddListener(OnGenerateClicked);
        if (saveButton != null) saveButton.onClick.AddListener(OnSaveClicked);
        if (backButton != null) backButton.onClick.AddListener(OnBackClicked);
        if (cancelButton != null) cancelButton.onClick.AddListener(OnCancelClicked);
        if (retryButton != null) retryButton.onClick.AddListener(OnRetryClicked);
    }

    private void AutoWire()
    {
        if (loadingGroup == null) loadingGroup = FindGO("LoadingGroup");
        if (reportGroup == null) reportGroup = FindGO("ReportGroup");
        if (fallbackGroup == null) fallbackGroup = FindGO("FallbackGroup");
        if (summaryText == null) summaryText = FindText("ReportGroup/SummaryCard/Body");
        if (weaknessText == null) weaknessText = FindText("ReportGroup/WeaknessCard/Body");
        if (suggestionText == null) suggestionText = FindText("ReportGroup/SuggestionCard/Body");
        if (sourceText == null) sourceText = FindText("ReportGroup/SourceText");
        if (statusText == null) statusText = FindText("ReportGroup/NoteText");
        if (generateButton == null) generateButton = FindButton("ButtonRow/GenerateButton");
        if (saveButton == null) saveButton = FindButton("ButtonRow/SaveButton");
        if (backButton == null) backButton = FindButton("ButtonRow/BackButton");
        if (cancelButton == null) cancelButton = FindButton("LoadingGroup/CancelButton");
        if (retryButton == null) retryButton = FindButton("FallbackGroup/RetryButton");
    }

    private GameObject FindGO(string path)
    {
        var t = transform.Find(path);
        return t != null ? t.gameObject : null;
    }

    private Text FindText(string path)
    {
        var t = transform.Find(path);
        return t != null ? t.GetComponent<Text>() : null;
    }

    private Button FindButton(string path)
    {
        var t = transform.Find(path);
        return t != null ? t.GetComponent<Button>() : null;
    }

    [System.Serializable]
    public class GameSummary
    {
        public int battle_duration_sec;
        public int event_count;
        public int attack_count;
        public int dodge_count;
        public float dodge_success_left;
        public float dodge_success_right;
        public int hits_taken;
        public int combo_breaks;
        public int damage_dealt;
        public string enemy_type;
        public string user_note;
    }

    [System.Serializable]
    public class ApiRequest
    {
        public GameSummary input;
    }

    [System.Serializable]
    public class ApiResponse
    {
        public bool ok;
        public CoachReport report;
        public ApiMeta meta;
        public string error;
    }

    [System.Serializable]
    public class ApiMeta
    {
        public string mode;
        public string[] tags;
        public string[] retrieved_tip_ids;
        public float latency_sec;
        public string[] errors;
    }

    [System.Serializable]
    public class CoachReport
    {
        public string summary;
        public string[] weaknesses;
        public Suggestion[] suggestions;
        public string mode;
    }

    [System.Serializable]
    public class Suggestion
    {
        public string text;
        public string tip_id;
    }

    [System.Serializable]
    private class SavedReport
    {
        public string summary;
        public string weaknesses;
        public string suggestions;
        public string source;
        public string savedAt;
    }
}
