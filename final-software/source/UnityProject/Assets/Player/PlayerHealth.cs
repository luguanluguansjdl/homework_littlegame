using UnityEngine;
using System;

/// <summary>
/// 玩家生命 / 灵魂（空洞骑士式）。
///
/// 生命用「面具」表示：
///   · 默认 5 格面具，每次受击至少掉 1 格，受击后有短暂无敌时间；
///   · 旧的 maxHealth / currentHealth / OnHealthChanged 接口保留，换算成「面具数 × healthPerMask」，
///     这样旧 UI 和旧敌人伤害数值不用全部改；
///   · 敌人攻击仍然调用 TakeDamage(float)；如果要给击退方向，调用带 sourceWorldPosition 的重载。
///
/// 灵魂只用于回血（没有法术技能）：
///   · 用普通攻击命中敌人获得灵魂；
///   · 凝聚回血由 PlayerFocusHeal 消耗 soul，每次回 1 格面具消耗 healSoulCost；
///   · 这里只负责数值和事件，不处理按键/硬直。
/// </summary>
public class PlayerHealth : MonoBehaviour, IDamageable
{
    [Header("面具生命")]
    [Min(1)] public int maxMasks = 5;
    [Tooltip("兼容旧 UI 和旧伤害数值：每格面具折算多少旧版生命值")]
    [Min(1f)] public float healthPerMask = 20f;
    [Tooltip("受击后的无敌时间（秒）")]
    [Min(0f)] public float invincibilityTime = 1.3f;

    [Header("灵魂 / 回血")]
    [Tooltip("灵魂上限；空洞骑士基础是 99")]
    [Min(0f)] public float maxSoul = 99f;
    [Tooltip("凝聚回一格面具消耗的灵魂；空洞骑士基础是 33")]
    [Min(0f)] public float healSoulCost = 33f;

    public int currentMasks { get; private set; }
    public float currentHealth => currentMasks * healthPerMask;
    public float maxHealth => maxMasks * healthPerMask;
    public float soul { get; private set; }
    public bool IsDead { get; private set; }
    public bool IsInvincible => invincibleTimer > 0f;
    public bool IsFullHealth => currentMasks >= maxMasks;
    public bool CanStartFocus => !IsDead && !IsFullHealth && soul + 0.001f >= healSoulCost;

    public event Action<float, float> OnHealthChanged;
    public event Action<int, int> OnMasksChanged;
    public event Action<float, float> OnSoulChanged;
    /// <summary>受击时触发；第一个参数是远离伤害来源的方向，第二个是原始伤害数值。</summary>
    public event Action<Vector2, float> OnDamaged;
    public event Action OnDeath;

    private float invincibleTimer;

    void Awake()
    {
        currentMasks = maxMasks;
        soul = 0f;
    }

    void Update()
    {
        if (invincibleTimer > 0f) invincibleTimer -= Time.deltaTime;
    }

    void Start()
    {
        NotifyAll();
    }

    /// <summary>兼容 IDamageable 的旧接口：不知道伤害来源时使用。</summary>
    public void TakeDamage(float damage)
    {
        ApplyDamage(damage, transform.position);
    }

    /// <summary>带伤害来源位置的版本：受击方向会用于玩家的击退。</summary>
    public void TakeDamage(float damage, Vector2 sourceWorldPosition)
    {
        ApplyDamage(damage, sourceWorldPosition);
    }

    private void ApplyDamage(float damage, Vector2 sourceWorldPosition)
    {
        if (IsDead) return;
        if (damage < 0f)
        {
            Debug.LogWarning("[PlayerHealth] 负伤害被拒绝");
            return;
        }
        if (damage <= 0f) return;
        if (invincibleTimer > 0f) return;

        int masksLost = Mathf.Max(1, Mathf.CeilToInt(damage / Mathf.Max(0.001f, healthPerMask)));
        currentMasks = Mathf.Max(0, currentMasks - masksLost);
        invincibleTimer = Mathf.Max(0f, invincibilityTime);

        Vector2 away = (Vector2)transform.position - sourceWorldPosition;
        if (away.sqrMagnitude > 0.0001f) away.Normalize();
        else away = Vector2.zero;

        Debug.Log($"[PlayerHealth] 受到 {damage} 伤害，掉 {masksLost} 格面具，剩余 {currentMasks}/{maxMasks}，灵魂 {soul:0}");
        OnHealthChanged?.Invoke(currentHealth, maxHealth);
        OnMasksChanged?.Invoke(currentMasks, maxMasks);
        OnDamaged?.Invoke(away, damage);

        if (currentMasks <= 0) Die();
    }

    public void AddSoul(float amount)
    {
        if (IsDead || amount <= 0f) return;

        float before = soul;
        soul = Mathf.Min(maxSoul, soul + amount);
        if (Mathf.Abs(soul - before) > 0.0001f)
            OnSoulChanged?.Invoke(soul, maxSoul);
    }

    /// <summary>消耗灵魂；数额不足时返回 false，不消耗。</summary>
    public bool SpendSoul(float amount)
    {
        if (amount <= 0f) return false;
        if (soul + 0.0001f < amount) return false;

        soul = Mathf.Max(0f, soul - amount);
        OnSoulChanged?.Invoke(soul, maxSoul);
        return true;
    }

    /// <summary>回复 1 格面具（不处理灵魂消耗；灵魂由 PlayerFocusHeal 扣）。</summary>
    public bool HealMask()
    {
        if (IsDead || currentMasks >= maxMasks) return false;

        currentMasks++;
        OnHealthChanged?.Invoke(currentHealth, maxHealth);
        OnMasksChanged?.Invoke(currentMasks, maxMasks);
        return true;
    }

    /// <summary>旧接口：按 healthPerMask 折算成面具回复。</summary>
    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f) return;

        int masks = Mathf.Max(1, Mathf.CeilToInt(amount / Mathf.Max(0.001f, healthPerMask)));
        for (int i = 0; i < masks && currentMasks < maxMasks; i++)
            HealMask();
    }

    /// <summary>重开一局时由 GameManager 调用：满面具、清空灵魂、清空无敌帧。</summary>
    public void ResetHealth()
    {
        currentMasks = maxMasks;
        soul = 0f;
        IsDead = false;
        invincibleTimer = 0f;
        NotifyAll();
    }

    private void Die()
    {
        if (IsDead) return;
        IsDead = true;
        Debug.Log("[PlayerHealth] 玩家死亡");
        OnHealthChanged?.Invoke(currentHealth, maxHealth);
        OnMasksChanged?.Invoke(currentMasks, maxMasks);
        OnDeath?.Invoke();

        if (GameManager.Instance != null) GameManager.Instance.GameOver();
    }

    private void NotifyAll()
    {
        OnHealthChanged?.Invoke(currentHealth, maxHealth);
        OnMasksChanged?.Invoke(currentMasks, maxMasks);
        OnSoulChanged?.Invoke(soul, maxSoul);
    }
}
