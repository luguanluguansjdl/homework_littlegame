using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// UI 管理：主菜单 / HUD / 结束面板三态切换，订阅 GameManager 与 PlayerHealth 事件刷新显示。
// 使用 UnityEngine.UI.Text（无需 TextMeshPro 依赖）。
// 这是 2.3 的"操作入口/页面"：开始按钮=输入入口，HUD=列表/详情反馈，结束面板=结果反馈。
public class UIManager : MonoBehaviour
{
    [Header("面板")]
    public GameObject menuPanel;
    public GameObject hudPanel;
    public GameObject gameOverPanel;

    [Header("HUD 文本")]
    public Text scoreText;
    public Text healthText;
    public Text waveText;

    [Header("结束面板文本")]
    public Text finalScoreText;
    public Text highScoreText;

    [Header("主菜单文本（显示历史最高分=启动时数据读取）")]
    public Text menuHighScoreText;

    [Header("按钮")]
    public Button startButton;
    public Button restartButton;
    public Button menuButton;

    [Header("文字颜色（深灰字在深色背景上几乎不可见，运行时统一改成亮色）")]
    public Color infoTextColor = Color.white;

    private PlayerHealth playerHealth;

    void Start()
    {
        AutoWire(); // 先把 Inspector 里丢失的引用按层级路径找回来，再继续
        ApplyTextColor(); // 再统一把深灰字改成亮色，否则在深色背景上等于没字

        if (startButton != null) startButton.onClick.AddListener(OnStartClicked);
        if (restartButton != null) restartButton.onClick.AddListener(OnRestartClicked);
        if (menuButton != null) menuButton.onClick.AddListener(OnMenuClicked);

        if (GameManager.Instance != null)
        {
            GameManager.Instance.OnScoreChanged += UpdateScore;
            GameManager.Instance.OnWaveChanged += UpdateWave;
            GameManager.Instance.OnGameStarted += OnGameStarted;
            GameManager.Instance.OnGameOver += OnGameOver;
        }
        else Debug.LogWarning("[UIManager] 未找到 GameManager，UI 无法联动");

        playerHealth = FindObjectOfType<PlayerHealth>();
        if (playerHealth != null) playerHealth.OnHealthChanged += UpdateHealth;

        // 启动即读档，显示历史最高分（2.2/2.4 的数据读取演示）
        DataManager.SaveData save = DataManager.Load();
        if (menuHighScoreText != null) menuHighScoreText.text = "最高击杀: " + save.highScore;

        ShowMenu();
    }

    void OnDestroy()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.OnScoreChanged -= UpdateScore;
            GameManager.Instance.OnWaveChanged -= UpdateWave;
            GameManager.Instance.OnGameStarted -= OnGameStarted;
            GameManager.Instance.OnGameOver -= OnGameOver;
        }
        if (playerHealth != null) playerHealth.OnHealthChanged -= UpdateHealth;
    }

    void OnStartClicked() { if (GameManager.Instance != null) GameManager.Instance.StartGame(); }
    void OnRestartClicked() { if (GameManager.Instance != null) GameManager.Instance.StartGame(); }
    void OnMenuClicked()
    {
        if (GameManager.Instance != null) GameManager.Instance.BackToMenu();
        ShowMenu();
        DataManager.SaveData save = DataManager.Load();
        if (menuHighScoreText != null) menuHighScoreText.text = "最高击杀: " + save.highScore;
    }

    void OnGameStarted() { ShowHUD(); }

    void OnGameOver(int finalScore)
    {
        ShowGameOver();
        if (finalScoreText != null) finalScoreText.text = "本局击杀: " + finalScore;
        DataManager.SaveData save = DataManager.Load();
        if (highScoreText != null) highScoreText.text = "最高击杀: " + save.highScore;
    }

    void UpdateScore(int s) { if (scoreText != null) scoreText.text = "击杀: " + s; }
    void UpdateWave(int w) { if (waveText != null) waveText.text = "波次: " + w; }
    void UpdateHealth(float cur, float max) { if (healthText != null) healthText.text = $"HP: {cur:0} / {max:0}"; }

    void ShowMenu() { SetPanels(true, false, false); }

    void ShowHUD()
    {
        SetPanels(false, true, false);
        // 兜底刷新：即便某个事件没接上（或界面是后来才被激活的），进 HUD 时也一定显示当前数值
        if (GameManager.Instance != null)
        {
            UpdateScore(GameManager.Instance.Score);
            UpdateWave(GameManager.Instance.Wave);
        }
        if (playerHealth != null) UpdateHealth(playerHealth.currentHealth, playerHealth.maxHealth);

        // 自检：一行说清 HUD 到底有没有开、每个文本现在的实际内容是什么
        Debug.Log("[UIManager] HUD 已显示：hudPanel=" + (hudPanel != null ? hudPanel.name + "/active=" + hudPanel.activeSelf : "空")
                  + " | healthText=" + (healthText != null ? "'" + healthText.text + "'" : "空")
                  + " | scoreText=" + (scoreText != null ? "'" + scoreText.text + "'" : "空")
                  + " | waveText=" + (waveText != null ? "'" + waveText.text + "'" : "空"));
    }

    void ShowGameOver() { SetPanels(false, false, true); }

    void SetPanels(bool menu, bool hud, bool over)
    {
        // 引用为空时原来会静默什么都不做（面板既不显示也不报错），现在至少留下痕迹
        if (menuPanel != null) menuPanel.SetActive(menu);
        else Debug.LogWarning("[UIManager] menuPanel 为空，主菜单无法切换");
        if (hudPanel != null) hudPanel.SetActive(hud);
        else Debug.LogWarning("[UIManager] hudPanel 为空，HUD 无法显示");
        if (gameOverPanel != null) gameOverPanel.SetActive(over);
        else Debug.LogWarning("[UIManager] gameOverPanel 为空，结束面板无法切换");
    }

    [ContextMenu("自动绑定子物体")]
    public void AutoWireFromMenu()
    {
        AutoWire();
        Debug.Log("[UIManager] 已重新自动绑定。");
    }

    /// <summary>
    /// 按层级路径补回被清空的引用（本脚本挂在 Canvas 上，三个面板都是它的直接子物体）。
    /// Inspector 里手滑清空某个槽位时，UI 会静默失效、且没有任何报错——这里统一兜底。
    /// </summary>
    private void AutoWire()
    {
        if (menuPanel == null) menuPanel = FindGO("MenuPanel");
        if (hudPanel == null) hudPanel = FindGO("HUDPanel");
        if (gameOverPanel == null) gameOverPanel = FindGO("GameOverPanel");

        if (scoreText == null) scoreText = FindText("HUDPanel/ScoreText");
        if (healthText == null) healthText = FindText("HUDPanel/HealthText");
        if (waveText == null) waveText = FindText("HUDPanel/WaveText");

        if (finalScoreText == null) finalScoreText = FindText("GameOverPanel/FinalScoreText");
        if (highScoreText == null) highScoreText = FindText("GameOverPanel/HighScoreText");
        if (menuHighScoreText == null) menuHighScoreText = FindText("MenuPanel/HighScoreText");

        if (startButton == null) startButton = FindButton("MenuPanel/StartButton");
        if (restartButton == null) restartButton = FindButton("GameOverPanel/RestartButton");
        if (menuButton == null) menuButton = FindButton("GameOverPanel/MenuButton");

        List<string> missing = new List<string>();
        if (menuPanel == null) missing.Add("MenuPanel");
        if (hudPanel == null) missing.Add("HUDPanel");
        if (gameOverPanel == null) missing.Add("GameOverPanel");
        if (scoreText == null) missing.Add("HUDPanel/ScoreText");
        if (healthText == null) missing.Add("HUDPanel/HealthText");
        if (waveText == null) missing.Add("HUDPanel/WaveText");
        if (startButton == null) missing.Add("MenuPanel/StartButton");
        if (restartButton == null) missing.Add("GameOverPanel/RestartButton");
        if (menuButton == null) missing.Add("GameOverPanel/MenuButton");

        if (missing.Count > 0)
        {
            Debug.LogError("[UIManager] 以下引用为空且自动绑定失败，对应界面会静默不显示："
                           + string.Join("、", missing));
        }
    }

    /// <summary>
    /// 所有界面文字统一改成高对比度颜色。
    /// Unity 新建 Text 的默认色是 0.196 深灰，背景一深就完全看不见（对比度只有 1/255）。
    /// </summary>
    private void ApplyTextColor()
    {
        if (scoreText != null) scoreText.color = infoTextColor;
        if (healthText != null) healthText.color = infoTextColor;
        if (waveText != null) waveText.color = infoTextColor;
        if (finalScoreText != null) finalScoreText.color = infoTextColor;
        if (highScoreText != null) highScoreText.color = infoTextColor;
        if (menuHighScoreText != null) menuHighScoreText.color = infoTextColor;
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
}
