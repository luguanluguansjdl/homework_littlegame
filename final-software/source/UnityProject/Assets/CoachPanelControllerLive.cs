using System;
using System.Collections;
using System.Collections.Generic;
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
    public Text statsText;
    public Text subHeaderText;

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
    private GameSummary activeInput;
    private bool useExternalInput;

    /// <summary>用户在总结页点击“再战一局 / 返回”时触发；融合场景由 BattleSummaryFlow 订阅后重开战斗。</summary>
    public event Action OnRestartRequested;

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
        // 融合场景中面板由 BattleSummaryFlow 激活后会立刻调用 AnalyzeBattle；
        // 此时 busy 已经为 true，这里不要再把界面覆盖成初始占位文案。
        if (!busy && !useExternalInput)
        {
            ShowReport(
                "点击“重新分析”，Unity 会调用本地 Python 服务，再调用教练模型。",
                "等待分析……",
                "1. 先启动 coach_server.py。\n2. 再点重新分析。\n3. 服务不可用时会显示本地统计简报。",
                "来源：等待接口返回"
            );
        }
    }

    /// <summary>
    /// 由 BattleSummaryFlow 在战斗结束时调用：用真实战斗数据替换演示输入，
    /// 自动向本地 AI 服务发起一次分析。若 AI 服务不可用，会退回到本地统计简报。
    /// </summary>
    public void AnalyzeBattle(GameSummary input, string statsLine, string subHeader = "")
    {
        activeInput = input ?? new GameSummary();
        useExternalInput = true;

        if (statsText != null) statsText.text = string.IsNullOrEmpty(statsLine) ? "本局战斗已结束" : statsLine;
        if (subHeaderText != null && !string.IsNullOrEmpty(subHeader)) subHeaderText.text = subHeader;

        if (busy)
        {
            if (currentRequest != null) currentRequest.Abort();
            StopAllCoroutines();
            busy = false;
            currentRequest = null;
        }

        StartCoroutine(RequestReport(activeInput));
    }

    public void OnGenerateClicked()
    {
        if (busy) return;
        if (!useExternalInput || activeInput == null) activeInput = PickInput();
        StartCoroutine(RequestReport(activeInput));
    }

    public void OnCancelClicked()
    {
        if (currentRequest != null) currentRequest.Abort();
        StopAllCoroutines();
        busy = false;
        currentRequest = null;
        SetButtons(true);
        ShowReport("已取消本次分析。", "—", "—", "未调用模型");
    }

    public void OnRetryClicked()
    {
        if (busy) return;
        if (activeInput == null) activeInput = PickInput();
        StartCoroutine(RequestReport(activeInput));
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
        if (currentRequest != null) currentRequest.Abort();
        StopAllCoroutines();
        busy = false;
        currentRequest = null;

        if (OnRestartRequested != null)
        {
            OnRestartRequested.Invoke();
            return;
        }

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
            string err = currentRequest.error;
            Debug.LogWarning("[CoachPanelLive] 无法连接 AI 服务：" + err);
            ShowLocalReport(input,
                "AI 服务未连接，已使用本地统计规则生成简报。\n请先运行 coach_server.py，再点击“重新分析”重试。",
                "无法连接 AI 服务：" + err);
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
            ShowLocalReport(input,
                "AI 服务返回的内容无法解析，已使用本地统计规则生成简报。\n可点击“重新分析”重试。",
                "响应 JSON 解析失败：" + e.Message);
            FinishRequest();
            yield break;
        }

        if (response == null || !response.ok || response.report == null)
        {
            string err = response != null ? response.error : "空响应";
            ShowLocalReport(input,
                "AI 服务返回错误，已使用本地统计规则生成简报。\n可点击“重新分析”重试。",
                "AI 服务错误：" + err);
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
            return demoInputs[UnityEngine.Random.Range(0, demoInputs.Length)];
        return new GameSummary();
    }

    /// <summary>
    /// AI 服务不可用时仍然把总结页跑通：根据本局数值生成一份明确标注为“本地统计兜底”的简报。
    /// 这样“再战一局”按钮始终可用，用户也可以点击“重新分析”再次请求 AI。
    /// </summary>
    private void ShowLocalReport(GameSummary input, string statusMessage, string debugReason)
    {
        if (input == null) input = new GameSummary();

        CoachReport report = BuildLocalReport(input);
        string weakness = report.weaknesses != null ? string.Join("\n", report.weaknesses) : "—";
        var sb = new StringBuilder();
        if (report.suggestions != null)
        {
            foreach (var s in report.suggestions)
            {
                if (s == null) continue;
                sb.AppendLine("- " + s.text);
            }
        }
        if (sb.Length == 0) sb.Append("—");

        ShowReport(report.summary, weakness, sb.ToString(), "来源：本地统计兜底（未使用大模型）");
        if (statusText != null) statusText.text = statusMessage;
        Debug.LogWarning("[CoachPanelLive] 使用本地统计兜底：" + debugReason);
    }

    private static string Percent(float rate)
    {
        return Mathf.RoundToInt(Mathf.Clamp01(rate) * 100f) + "%";
    }

    private CoachReport BuildLocalReport(GameSummary s)
    {
        int duration = Mathf.Max(0, s.battle_duration_sec);
        float left = Mathf.Clamp01(s.dodge_success_left);
        float right = Mathf.Clamp01(s.dodge_success_right);
        float attacksPerMinute = duration > 0 ? s.attack_count * 60f / duration : 0f;
        bool hasDodgeSample = s.dodge_count >= 4;

        var weaknesses = new List<string>();
        var suggestions = new List<string>();

        if (s.event_count < 50)
        {
            weaknesses.Add("有效战斗事件偏少（" + s.event_count + " 条），本结论仅供参考");
            suggestions.Add("先完整打完一局（事件数达到 50 条以上），再让 AI 分析你的风格。");
        }

        if (hasDodgeSample)
        {
            bool leftWeak = left < 0.50f && left + 0.08f < right;
            bool rightWeak = right < 0.50f && right + 0.08f < left;
            if (left < 0.50f && right < 0.50f)
            {
                weaknesses.Add("左右闪避成功率都低于 50%（左 " + Percent(left) + " / 右 " + Percent(right) + "）");
                suggestions.Add("看到敌人起手时提前拉开距离，优先保证不吃招，再找恢复窗口反击。");
            }
            else if (leftWeak)
            {
                weaknesses.Add("向左闪避成功率偏低（左 " + Percent(left) + " / 右 " + Percent(right) + "）");
                suggestions.Add("向左闪避连续失利时，改为向右绕后或先后撤再找机会。");
            }
            else if (rightWeak)
            {
                weaknesses.Add("向右闪避成功率偏低（左 " + Percent(left) + " / 右 " + Percent(right) + "）");
                suggestions.Add("向右闪避连续失利时，改为向左绕后或先后撤再找机会。");
            }
        }

        if (s.attack_count < 8 || attacksPerMinute < 6f)
        {
            weaknesses.Add("主动进攻频率偏低（" + attacksPerMinute.ToString("0.0") + " 次/分钟）");
            suggestions.Add("敌人攻击后的恢复期是安全输出窗口，可以尝试每次至少打出一轮攻击。");
        }

        if (s.hits_taken >= 4)
        {
            weaknesses.Add("受击次数偏多（" + s.hits_taken + " 次）");
            suggestions.Add("血量下降后先拉开距离、回血或等无敌帧结束，不要急着对拼。");
        }

        if (s.attack_count > 0 && s.combo_breaks >= Mathf.Max(2, s.attack_count / 12))
        {
            weaknesses.Add("连击被打断偏多（" + s.combo_breaks + " 次），有贪刀倾向");
            suggestions.Add("每次打完两到三段就停手观察敌人起手，确认安全后再继续追击。");
        }

        if (weaknesses.Count == 0) weaknesses.Add("暂未发现明显短板");
        if (suggestions.Count == 0) suggestions.Add("保持当前攻守节奏，下一局继续观察闪避与连击数据。");

        var reportSuggestions = new Suggestion[suggestions.Count];
        for (int i = 0; i < suggestions.Count; i++)
            reportSuggestions[i] = new Suggestion { tip_id = "LOCAL", text = suggestions[i] };

        string summary = s.attack_count == 0 && s.dodge_count == 0
            ? "本局持续 " + duration + " 秒，没有采集到足够的玩家操作。"
            : "本局持续 " + duration + " 秒，共出手 " + s.attack_count + " 次、闪避 " + s.dodge_count
              + " 次（左 " + Percent(left) + " / 右 " + Percent(right) + "），受到 " + s.hits_taken
              + " 次伤害，造成 " + s.damage_dealt + " 点伤害。";

        return new CoachReport
        {
            summary = summary,
            weaknesses = weaknesses.ToArray(),
            suggestions = reportSuggestions,
            mode = "local_fallback"
        };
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

    public void AutoWire()
    {
        if (loadingGroup == null) loadingGroup = FindGO("LoadingGroup");
        if (reportGroup == null) reportGroup = FindGO("ReportGroup");
        if (fallbackGroup == null) fallbackGroup = FindGO("FallbackGroup");
        if (summaryText == null) summaryText = FindText("ReportGroup/SummaryCard/Body");
        if (weaknessText == null) weaknessText = FindText("ReportGroup/WeaknessCard/Body");
        if (suggestionText == null) suggestionText = FindText("ReportGroup/SuggestionCard/Body");
        if (sourceText == null) sourceText = FindText("ReportGroup/SourceText");
        if (statusText == null) statusText = FindText("ReportGroup/NoteText");
        if (statsText == null) statsText = FindText("StatsText");
        if (subHeaderText == null) subHeaderText = FindText("SubHeader");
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
