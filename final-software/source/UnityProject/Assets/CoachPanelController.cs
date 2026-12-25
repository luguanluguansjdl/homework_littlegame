using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 结算页的界面状态控制器（实验8页面演示版）。
/// 现在从 10 条演示数据中随机抽一条，模拟 Loading / Report / Fallback 三态。
/// 真实 AI 接入时，把 DemoGenerate 里的随机数据替换成 UnityWebRequest 调用实验7服务即可。
/// </summary>
public class CoachPanelController : MonoBehaviour
{
    [Header("三态根节点")]
    public GameObject loadingGroup;
    public GameObject reportGroup;
    public GameObject fallbackGroup;

    [Header("报告文本")]
    public Text summaryText;
    public Text weaknessText;
    public Text suggestionText;
    public Text sourceText;

    [Header("按钮")]
    public Button generateButton;
    public Button saveButton;
    public Button backButton;
    public Button cancelButton;
    public Button retryButton;

    [Header("演示数据：随机抽一条")]
    public DemoCase[] demoCases = BuildDefaultCases();

    public static DemoCase[] BuildDefaultCases()
    {
        return new DemoCase[]
        {
        new DemoCase
        {
            name = "TC01 正常均衡",
            summary = "这局你打了 40 次攻击，右侧闪避成功率 62%，只吃了 5 次伤害，整体节奏比较稳；左侧 55% 还有一点提升空间。",
            weaknesses = "左侧闪避还可以更稳",
            suggestions = "1. 左闪失败后不要连续左闪，改用向右绕后。\n2. 保持现在的攻守节奏，下一局重点观察左侧起手。",
            source = "来源：T08 / T02"
        },
        new DemoCase
        {
            name = "TC02 左侧闪避弱",
            summary = "这局你打了 35 次攻击，向右闪的成功率有 66%，说明向右拉开距离的判断是稳的；但左侧只有 32%，向左闪时明显更容易吃招。",
            weaknesses = "向左闪时容易吃招\n连击收手还可以更稳",
            suggestions = "1. 左闪失败后立刻改向右绕后，不要连续左闪。\n2. 把左闪改成“后撤 + 右移”二选一。",
            source = "来源：T01 / T02 / T12"
        },
        new DemoCase
        {
            name = "TC03 贪刀",
            summary = "这局你打出 72 次攻击，但连击中断 9 次、被击中 8 次，贪刀倾向比较明显；不过左右闪避都在 50% 以上，说明你不是不会躲。",
            weaknesses = "有一点贪刀倾向，出手偏急\n连击中断偏多",
            suggestions = "1. 每次打完两段就停手观察敌人起手。\n2. 贪刀时先数自己的攻击段数，超过两段就后撤。\n3. 攻击后摇期间不要立刻再按攻击。",
            source = "来源：T03 / T04 / T11"
        },
        new DemoCase
        {
            name = "TC04 进攻过低",
            summary = "这局你只出手 6 次，进攻欲望确实不强；不过 20 次闪避只吃了 3 次伤害，说明防守底子不错。下一局先定个小目标：每 5 秒至少主动出一次手。",
            weaknesses = "进攻欲望不是很强\n敌人恢复期没有主动压上去",
            suggestions = "1. 敌人恢复期间主动靠近，至少保证每 5 秒一次有效攻击。\n2. 不要急着变凶，先把出手频率提上来。",
            source = "来源：T05"
        },
        new DemoCase
        {
            name = "TC05 信息不足",
            summary = "本局只有 18 个有效事件，数据不足 50 条，先不急着下结论；建议完整打 1 分钟再生成教练报告。",
            weaknesses = "这局有效战斗数据还不够",
            suggestions = "1. 先完整打 1 分钟，确保事件数达到 50 条。\n2. 下一局再分析风格。",
            source = "来源：T07"
        },
        new DemoCase
        {
            name = "TC06 受击偏多",
            summary = "这局你被击中 14 次，受击偏多；攻击 30 次说明你在主动进攻，但收招和闪避时机要再稳一点。",
            weaknesses = "这局挨的伤害偏多\n闪避时机不够稳",
            suggestions = "1. 看到敌人起手先闪，不要用闪避取消攻击后摇。\n2. 血量低于 50% 时先拉开距离，等恢复窗口再进攻。",
            source = "来源：T06 / T10"
        },
        new DemoCase
        {
            name = "TC07 极端数据",
            summary = "这局 90 次攻击、12 次连击中断、16 次受击，贪刀和受击问题同时存在；下一局先减少追击，把“打完两段就收”作为唯一目标。",
            weaknesses = "贪刀倾向明显\n受击次数偏多",
            suggestions = "1. 每次最多打两段，第三段先忍住。\n2. 左闪失败后改向右绕后。\n3. 先练“看到起手就闪”。",
            source = "来源：T03 / T06 / T01"
        },
        new DemoCase
        {
            name = "TC08 无明显弱点",
            summary = "这局攻击和闪避各 30 次，只吃了 2 次伤害，整体很稳；没有特别突出的单一弱点，下一局保持节奏就好。",
            weaknesses = "没有特别突出的单一问题",
            suggestions = "1. 保持现在的攻守节奏。\n2. 下一局重点观察左侧闪避和连击中断。",
            source = "来源：T08"
        },
        new DemoCase
        {
            name = "TC09 超出范围",
            summary = "本报告只分析本局战斗数据，不提供 Boss、关卡或剧情攻略；这局你的右侧闪避 62%，可以继续保持。",
            weaknesses = "问题超出本局战斗数据范围",
            suggestions = "1. 教练报告只看本局战斗数据。\n2. 关卡攻略请查看对应攻略资料。",
            source = "来源：T09"
        },
        new DemoCase
        {
            name = "TC10 长局",
            summary = "这局长达 5 分钟、触发 220 个事件，你打了 80 次攻击，输出比较稳定；连击中断 4 次，后半段收手可以更果断。",
            weaknesses = "连击中断偏多\n长局后半段收手不够及时",
            suggestions = "1. 打完两段先停手观察敌人起手。\n2. 长局里优先保证闪避，不要为了补伤害硬追。",
            source = "来源：T03 / T04"
        },
      new DemoCase
      {
        name = "TC08 数据量不足",
        summary = "本局仅有 12 个有效事件，远低于生成报告所需的最低 50 条阈值，当前数据量不足以支撑准确的风格分析。",
        weaknesses = "有效战斗数据缺失",
        suggestions = "1. 请保持连续战斗 1 分钟以上，确保采集到足够的事件。\n2. 避免频繁暂停，积累数据后再查看教练报告。",
        source = "来源：T02"
      },
      new DemoCase
      {
        name = "TC09 样本过少",
        summary = "检测到本局时长过短，仅记录了 8 次交互，样本量过小导致分析模型无法收敛，暂无法提供弱点建议。",
        weaknesses = "战斗时长太短",
        suggestions = "1. 尝试完整打完一局，积累更多操作数据。\n2. 数据达到 50 条后系统将自动重新分析。",
        source = "来源：T05"
      },
      new DemoCase
      {
        name = "TC10 分析超时",
        summary = "教练模型在 5000ms 内未返回结果，可能是由于当前服务器负载过高或网络波动导致响应超时。",
        weaknesses = "系统响应延迟",
        suggestions = "1. 请检查当前网络连接状态。\n2. 稍后点击“重新生成报告”按钮重试。",
        source = "来源：SYS_ERR_408"
      },
      new DemoCase
      {
        name = "TC11 服务无响应",
        summary = "请求 AI 分析服务时发生超时错误，未能获取到本局的战斗评估数据，请稍后再试。",
        weaknesses = "网络连接不稳定",
        suggestions = "1. 建议切换到更稳定的网络环境。\n2. 若多次超时，请联系客服反馈。",
        source = "来源：SYS_ERR_504"
      }
        };
    }

    [ContextMenu("恢复默认演示数据（14条）")]
    public void ResetDemoCases()
    {
        demoCases = BuildDefaultCases();
        caseBag.Clear();
        Debug.Log("[CoachPanel] 已恢复演示数据，共 " + demoCases.Length + " 条");
    }

    private bool busy;
    private readonly List<int> caseBag = new List<int>();

    void Reset()
    {
        AutoWire();
    }

    [ContextMenu("自动绑定子物体")]
    public void AutoWireFromMenu()
    {
        AutoWire();
        Debug.Log("[CoachPanel] 已自动绑定子物体。检查 Inspector 是否还有 None。");
    }

    void Awake()
    {
        AutoWire();
        if (demoCases == null || demoCases.Length == 0) demoCases = BuildDefaultCases();
        Debug.Log("[CoachPanel] 演示数据数量：" + demoCases.Length + " 条");
        if (generateButton != null) generateButton.onClick.AddListener(OnGenerateClicked);
        if (saveButton != null) saveButton.onClick.AddListener(OnSaveClicked);
        if (backButton != null) backButton.onClick.AddListener(OnBackClicked);
        if (cancelButton != null) cancelButton.onClick.AddListener(OnCancelClicked);
        if (retryButton != null) retryButton.onClick.AddListener(OnRetryClicked);
    }

    void Start()
    {
        ShowReport(
            "点击“生成教练报告”，会从演示数据中随机抽一条，模拟 AI 返回结果。",
            "等待分析……",
            "1. 先接入 CoachReportService。\n2. 再把这里替换成真实建议。\n3. 失败时显示模板报告。",
            "来源：等待 RAG 返回"
        );
    }

    public void OnGenerateClicked()
    {
        if (busy) return;
        StartCoroutine(DemoGenerate());
    }

    public void OnCancelClicked()
    {
        StopAllCoroutines();
        busy = false;
        ShowReport("已取消本次分析。", "—", "—", "未调用模型");
    }

    public void OnRetryClicked()
    {
        if (busy) return;
        StartCoroutine(DemoGenerate());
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
            Debug.Log("[CoachPanel] 报告已保存：" + path);
        }
        catch (System.Exception e)
        {
            Debug.LogError("[CoachPanel] 保存失败：" + e.Message);
        }
    }

    public void OnBackClicked()
    {
        Debug.Log("[CoachPanel] 返回主菜单/结算页。可在这里接 GameManager.BackToMenu()。");
    }

    [ContextMenu("显示数据不足案例")]
    public void ShowInsufficientCase()
    {
        ShowCaseByKeyword("数据量不足");
    }

    [ContextMenu("显示超时案例")]
    public void ShowTimeoutCase()
    {
        ShowCaseByKeyword("超时");
    }

    private void ShowCaseByKeyword(string keyword)
    {
        if (demoCases == null) demoCases = BuildDefaultCases();
        foreach (var c in demoCases)
        {
            if (c != null && c.name.Contains(keyword))
            {
                ShowReport(c.summary, c.weaknesses, c.suggestions, c.source);
                Debug.Log("[CoachPanel] 强制显示案例：" + c.name);
                return;
            }
        }
        Debug.LogWarning("[CoachPanel] 没有找到包含“" + keyword + "”的案例");
    }

    [ContextMenu("模拟 AI 失败（演示降级）")]
    public void SimulateFailure()
    {
        StopAllCoroutines();
        busy = false;
        ShowFallback("模拟：模型超时，已生成模板报告。\n可以点“重试”再次生成。");
    }

    private IEnumerator DemoGenerate()
    {
        busy = true;
        ShowLoading();

        // TODO: 这里替换为 UnityWebRequest POST 到实验7的本地 HTTP 服务。
        // 目前从演示数据中洗牌抽取，用于页面和状态演示。
        yield return new WaitForSeconds(1.2f);

        int index = NextCaseIndex();
        if (index >= 0)
        {
            DemoCase c = demoCases[index];
            Debug.Log("[CoachPanel] 本次演示样例：" + c.name + "（剩余 " + caseBag.Count + " 条）");
            ShowReport(c.summary, c.weaknesses, c.suggestions, c.source);
        }
        else
        {
            ShowReport("没有配置演示数据。", "—", "—", "—");
        }

        busy = false;
    }

    private int NextCaseIndex()
    {
        if (demoCases == null || demoCases.Length == 0) return -1;
        if (caseBag.Count == 0)
        {
            for (int i = 0; i < demoCases.Length; i++) caseBag.Add(i);
            for (int i = caseBag.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                int tmp = caseBag[i];
                caseBag[i] = caseBag[j];
                caseBag[j] = tmp;
            }
            Debug.Log("[CoachPanel] 重新洗牌，共 " + demoCases.Length + " 条演示数据");
        }
        int last = caseBag.Count - 1;
        int picked = caseBag[last];
        caseBag.RemoveAt(last);
        return picked;
    }

    private void ShowLoading()
    {
        if (loadingGroup != null) loadingGroup.SetActive(true);
        if (reportGroup != null) reportGroup.SetActive(false);
        if (fallbackGroup != null) fallbackGroup.SetActive(false);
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

    public void ShowFallback(string message)
    {
        if (loadingGroup != null) loadingGroup.SetActive(false);
        if (reportGroup != null) reportGroup.SetActive(false);
        if (fallbackGroup != null) fallbackGroup.SetActive(true);
        var t = fallbackGroup != null ? fallbackGroup.GetComponentInChildren<Text>() : null;
        if (t != null) t.text = message;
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
    public class DemoCase
    {
        public string name;
        public string summary;
        public string weaknesses;
        public string suggestions;
        public string source;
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
