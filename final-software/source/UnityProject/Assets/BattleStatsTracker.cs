using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// 一场战斗的玩家特征统计器。
/// 它只负责“采集并生成 GameSummary”，不负责界面、也不调用 AI。
/// 数据源：
///   · PlayerNailAttack.OnAttack / OnHitEnemy：攻击次数、造成伤害
///   · SquashBall.OnDashStarted + PlayerHealth.OnDamaged：闪避次数、左右成功率、受击、连击中断
///   · EnemySpawner：刷出的敌人类型
///   · GameManager：击杀数、当前波次、战斗结束事件
/// 新开一局时由 GameManager.OnGameStarted 自动清零。
/// </summary>
[DisallowMultipleComponent]
public class BattleStatsTracker : MonoBehaviour
{
    public static BattleStatsTracker Instance { get; private set; }

    [Header("自动查找的引用（留空即可）")]
    public PlayerHealth player;
    public PlayerNailAttack nailAttack;
    public SquashBall movement;

    [Header("统计口径")]
    [Tooltip("最后一次出招后多久内被打断，算作一次“连击中断/贪刀”。")]
    [Min(0f)] public float comboWindow = 0.7f;
    [Tooltip("冲刺结束后再多等多久才判定为闪避成功，避免冲刺最后几帧的伤害被漏掉。")]
    [Min(0f)] public float dashResolvePadding = 0.06f;

    private bool hooked;
    private bool inBattle;
    private float battleStartTime;

    private int attackCount;
    private int dodgeCount;
    private int dodgeLeftAttempts;
    private int dodgeLeftSuccess;
    private int dodgeRightAttempts;
    private int dodgeRightSuccess;
    private int hitsTaken;
    private int comboBreaks;
    private float damageDealt;

    private float lastAttackTime = -999f;
    private bool pendingDash;
    private bool pendingDashFailed;
    private float pendingDashResolveTime;
    private int pendingDashDirection;

    private readonly Dictionary<string, int> enemyTypeCounts = new Dictionary<string, int>();

    public bool InBattle => inBattle;

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        ResolveRefs();
        Hook();
    }

    private void OnDestroy()
    {
        Unhook();
        if (Instance == this) Instance = null;
    }

    private void ResolveRefs()
    {
        if (player == null) player = FindObjectOfType<PlayerHealth>();
        if (nailAttack == null) nailAttack = FindObjectOfType<PlayerNailAttack>();
        if (movement == null) movement = FindObjectOfType<SquashBall>();
    }

    private void Hook()
    {
        if (hooked) return;
        hooked = true;

        if (nailAttack != null)
        {
            nailAttack.OnAttack += HandleAttack;
            nailAttack.OnHitEnemy += HandleHitEnemy;
        }
        if (movement != null) movement.OnDashStarted += HandleDashStarted;
        if (player != null) player.OnDamaged += HandlePlayerDamaged;

        if (GameManager.Instance != null)
        {
            GameManager.Instance.OnGameStarted += BeginBattle;
            GameManager.Instance.OnBattleEnded += HandleBattleEnded;
        }
    }

    private void Unhook()
    {
        if (!hooked) return;
        hooked = false;

        if (nailAttack != null)
        {
            nailAttack.OnAttack -= HandleAttack;
            nailAttack.OnHitEnemy -= HandleHitEnemy;
        }
        if (movement != null) movement.OnDashStarted -= HandleDashStarted;
        if (player != null) player.OnDamaged -= HandlePlayerDamaged;

        if (GameManager.Instance != null)
        {
            GameManager.Instance.OnGameStarted -= BeginBattle;
            GameManager.Instance.OnBattleEnded -= HandleBattleEnded;
        }
    }

    /// <summary>新一局开始：清空上一局的全部统计。</summary>
    public void BeginBattle()
    {
        inBattle = true;
        battleStartTime = Time.time;

        attackCount = 0;
        dodgeCount = 0;
        dodgeLeftAttempts = 0;
        dodgeLeftSuccess = 0;
        dodgeRightAttempts = 0;
        dodgeRightSuccess = 0;
        hitsTaken = 0;
        comboBreaks = 0;
        damageDealt = 0f;
        lastAttackTime = -999f;
        pendingDash = false;
        pendingDashFailed = false;
        enemyTypeCounts.Clear();

        Debug.Log("[BattleStats] 开始记录本局战斗数据");
    }

    /// <summary>战斗结束：停止累计，并结算最后一次尚未完成的冲刺。</summary>
    public void EndBattle()
    {
        if (!inBattle) return;
        if (pendingDash && !pendingDashFailed) ResolvePendingDash(true);
        pendingDash = false;
        inBattle = false;
    }

    private void HandleBattleEnded(BattleEndReason reason)
    {
        EndBattle();
    }

    private void Update()
    {
        if (inBattle && pendingDash && !pendingDashFailed && Time.time >= pendingDashResolveTime)
            ResolvePendingDash(true);
    }

    private void HandleAttack()
    {
        if (!inBattle) return;
        attackCount++;
        lastAttackTime = Time.time;
    }

    private void HandleHitEnemy(IDamageable target, float damage)
    {
        if (!inBattle || damage <= 0f) return;
        damageDealt += damage;
    }

    private void HandlePlayerDamaged(Vector2 awayDirection, float damage)
    {
        if (!inBattle) return;

        hitsTaken++;

        // 出招后很短时间内被打，说明收招/追击时吃了招，记为一次连击中断。
        if (Time.time - lastAttackTime <= comboWindow) comboBreaks++;

        // 冲刺途中被打，则这次冲刺不算成功闪避。
        if (pendingDash) ResolvePendingDash(false);
    }

    private void HandleDashStarted(float direction)
    {
        if (!inBattle) return;

        // 正常情况下冲刺之间有冷却，不会重叠；这里兜底：若上一次还没结算，先按成功结算。
        if (pendingDash) ResolvePendingDash(!pendingDashFailed);

        dodgeCount++;
        pendingDash = true;
        pendingDashFailed = false;
        pendingDashDirection = direction >= 0f ? 1 : -1;

        if (pendingDashDirection > 0) dodgeRightAttempts++;
        else dodgeLeftAttempts++;

        float dashDuration = movement != null ? movement.dashDuration : 0.15f;
        pendingDashResolveTime = Time.time + Mathf.Max(0f, dashDuration) + Mathf.Max(0f, dashResolvePadding);
    }

    private void ResolvePendingDash(bool success)
    {
        if (!pendingDash) return;
        pendingDash = false;

        if (!success) return;
        if (pendingDashDirection > 0) dodgeRightSuccess++;
        else dodgeLeftSuccess++;
    }

    /// <summary>刷怪器每生成一个敌人时调用，用于生成 enemy_type。</summary>
    public void RecordEnemyType(string enemyType)
    {
        if (string.IsNullOrEmpty(enemyType)) return;
        if (!inBattle) return;

        if (enemyTypeCounts.TryGetValue(enemyType, out int count))
            enemyTypeCounts[enemyType] = count + 1;
        else
            enemyTypeCounts[enemyType] = 1;
    }

    private string BuildEnemyType()
    {
        if (enemyTypeCounts.Count == 0) return "unknown";

        var types = new List<string>(enemyTypeCounts.Keys);
        types.Sort();
        return string.Join("+", types);
    }

    private int Kills
    {
        get { return GameManager.Instance != null ? GameManager.Instance.Score : 0; }
    }

    private int BattleDuration
    {
        get { return Mathf.Max(0, Mathf.RoundToInt(Time.time - battleStartTime)); }
    }

    private static float Rate(int success, int attempts)
    {
        return attempts > 0 ? Mathf.Clamp01(success / (float)attempts) : 0f;
    }

    /// <summary>生成发给教练服务的 GameSummary（字段名与服务端 JSON 保持一致）。</summary>
    public CoachPanelControllerLive.GameSummary BuildGameSummary()
    {
        return new CoachPanelControllerLive.GameSummary
        {
            battle_duration_sec = BattleDuration,
            // 统计攻击、闪避、受击、连击中断和击杀等有意义的战斗事件，作为数据充分度参考。
            event_count = attackCount + dodgeCount + hitsTaken + comboBreaks + Kills,
            attack_count = attackCount,
            dodge_count = dodgeCount,
            dodge_success_left = Rate(dodgeLeftSuccess, dodgeLeftAttempts),
            dodge_success_right = Rate(dodgeRightSuccess, dodgeRightAttempts),
            hits_taken = hitsTaken,
            combo_breaks = comboBreaks,
            damage_dealt = Mathf.RoundToInt(damageDealt),
            enemy_type = BuildEnemyType(),
            user_note = ""
        };
    }

    /// <summary>给总结页顶部显示的一行战斗数据。</summary>
    public string BuildStatsLine()
    {
        GameManager gm = GameManager.Instance;
        EnemySpawner spawner = EnemySpawner.Instance;

        int wave = gm != null ? gm.Wave : 0;
        int maxWaves = spawner != null ? spawner.maxWaves : 0;
        string wavePart = maxWaves > 0 ? wave + "/" + maxWaves : wave.ToString();
        int duration = BattleDuration;

        var sb = new StringBuilder();
        sb.Append("波次 ").Append(wavePart)
          .Append("  ·  击杀 ").Append(Kills)
          .Append("  ·  用时 ").Append((duration / 60).ToString("00")).Append(":").Append((duration % 60).ToString("00"))
          .Append("  ·  攻击 ").Append(attackCount)
          .Append("  ·  闪避 ").Append(dodgeCount)
          .Append("（左 ").Append(Mathf.RoundToInt(Rate(dodgeLeftSuccess, dodgeLeftAttempts) * 100f)).Append("% / 右 ")
          .Append(Mathf.RoundToInt(Rate(dodgeRightSuccess, dodgeRightAttempts) * 100f)).Append("%）")
          .Append("  ·  受击 ").Append(hitsTaken);
        return sb.ToString();
    }
}
