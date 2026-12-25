using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 战斗中的极简 HUD：波次/击杀/场上敌人、生命与灵魂、操作提示。
/// 直接每帧读取 GameManager / EnemySpawner / PlayerHealth，不依赖额外事件，
/// 这样重开一局时不需要重新订阅，也不会因为面板先后激活顺序漏掉刷新。
/// </summary>
public class BattleHud : MonoBehaviour
{
    public Text statusText;
    public Text healthText;
    public Text hintText;

    private PlayerHealth player;

    void Start()
    {
        if (statusText == null) statusText = FindText("StatusText");
        if (healthText == null) healthText = FindText("HealthText");
        if (hintText == null) hintText = FindText("HintText");
        player = FindObjectOfType<PlayerHealth>();
    }

    void Update()
    {
        GameManager gm = GameManager.Instance;
        EnemySpawner spawner = EnemySpawner.Instance;
        if (player == null) player = FindObjectOfType<PlayerHealth>();

        if (statusText != null && gm != null)
        {
            int maxWaves = spawner != null ? spawner.maxWaves : 0;
            string wavePart = maxWaves > 0
                ? Mathf.Max(0, gm.Wave) + "/" + maxWaves
                : Mathf.Max(0, gm.Wave).ToString();
            int alive = spawner != null ? spawner.AliveCount : 0;

            statusText.text = "波次 " + wavePart
                              + "    击杀 " + gm.Score
                              + "    场上敌人 " + alive;
        }

        if (healthText != null && player != null)
        {
            healthText.text = "生命 " + player.currentMasks + "/" + player.maxMasks
                              + "    灵魂 " + Mathf.FloorToInt(player.soul);
        }
    }

    private Text FindText(string childName)
    {
        Transform t = transform.Find(childName);
        return t != null ? t.GetComponent<Text>() : null;
    }
}
