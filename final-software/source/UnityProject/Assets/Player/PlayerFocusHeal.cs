using UnityEngine;

/// <summary>
/// 空洞骑士式「凝聚」回血：
///   · 按住 healKey 开始凝聚；需要站在地面上、至少有 33 灵魂且不是满血；
///   · 先经过 startupTime 的起手（0.25 秒），之后按每格 healTimePerMask 秒的速度持续消耗灵魂；
///   · 每消耗满一格 healSoulCost（33）灵魂，回复 1 格面具；按住不放可以连续回多格；
///   · 中途松开按键、离开地面或被敌人打中都会中断，已经消耗掉的灵魂不会返还（和空洞骑士一致）；
///   · 凝聚期间由 SquashBall 锁住水平移动、跳跃和冲刺；贴墙滑行/空中不能凝聚。
///
/// 本脚本不处理任何法术；灵魂的唯一用途就是回血。
/// </summary>
[RequireComponent(typeof(PlayerHealth), typeof(SquashBall))]
public class PlayerFocusHeal : MonoBehaviour
{
    [Header("按键与节奏")]
    public KeyCode healKey = KeyCode.F;
    [Tooltip("起手时间（秒）；这期间不消耗灵魂")]
    [Min(0f)] public float startupTime = 0.25f;
    [Tooltip("之后每回复一格面具需要的时间（秒）")]
    [Min(0.01f)] public float healTimePerMask = 0.891f;
    [Tooltip("必须在落地状态才能凝聚")]
    public bool requireGrounded = true;

    private PlayerHealth health;
    private SquashBall movement;

    private bool focusing;
    private float startupTimer;
    private float soulDrainedForMask;

    public bool IsFocusing => focusing;

    /// <summary>起手进度 0..1；不在凝聚时返回 0。</summary>
    public float StartupProgress
    {
        get
        {
            if (!focusing) return 0f;
            if (startupTimer <= 0f) return 1f;
            return 1f - Mathf.Clamp01(startupTimer / Mathf.Max(0.0001f, startupTime));
        }
    }

    /// <summary>当前这一格面具的凝聚进度 0..1（起手完成后才开始计时）。</summary>
    public float HealProgress
    {
        get
        {
            if (!focusing || startupTimer > 0f || health == null) return 0f;
            return Mathf.Clamp01(soulDrainedForMask / Mathf.Max(0.0001f, health.healSoulCost));
        }
    }

    private void Awake()
    {
        health = GetComponent<PlayerHealth>();
        movement = GetComponent<SquashBall>();
    }

    private void OnEnable()
    {
        if (health == null) health = GetComponent<PlayerHealth>();
        if (health != null)
        {
            health.OnDamaged += HandleDamaged;
            health.OnDeath += HandleDeath;
        }
    }

    private void OnDisable()
    {
        if (health != null)
        {
            health.OnDamaged -= HandleDamaged;
            health.OnDeath -= HandleDeath;
        }
        CancelFocus();
    }

    private void Update()
    {
        if (health == null) return;

        if (!focusing)
        {
            if (health.CanStartFocus && Input.GetKey(healKey) && CanStayGrounded())
                BeginFocus();
            return;
        }

        if (!Input.GetKey(healKey))
        {
            CancelFocus();       // 松开：已经消耗的灵魂不退
            return;
        }

        if (health.IsDead || !CanStayGrounded())
        {
            CancelFocus();
            return;
        }

        UpdateFocus(Time.deltaTime);
    }

    private bool CanStayGrounded()
    {
        if (!requireGrounded) return true;
        return movement != null && movement.IsGrounded;
    }

    private void BeginFocus()
    {
        focusing = true;
        startupTimer = Mathf.Max(0f, startupTime);
        soulDrainedForMask = 0f;
    }

    private void UpdateFocus(float dt)
    {
        if (dt <= 0f) return;

        // 起手阶段：不消耗灵魂
        if (startupTimer > 0f)
        {
            startupTimer -= dt;
            if (startupTimer > 0f) return;
            // 刚好跨过起手的这一帧只处理剩余的一点点时间；这里从下一帧开始扣灵魂就够了
            return;
        }

        if (health.IsFullHealth)
        {
            CancelFocus();
            return;
        }

        float cost = health.healSoulCost;
        float rate = cost / Mathf.Max(0.01f, healTimePerMask);
        float remaining = Mathf.Max(0f, cost - soulDrainedForMask);
        float drain = Mathf.Min(remaining, rate * dt);

        if (drain > 0f)
        {
            if (!health.SpendSoul(drain))
            {
                CancelFocus();
                return;
            }
            soulDrainedForMask += drain;
        }

        if (soulDrainedForMask >= cost - 0.001f)
        {
            if (!health.HealMask())
            {
                CancelFocus();
                return;
            }

            soulDrainedForMask = 0f;

            // 满血、或者剩下的灵魂已经不够下一格：停止凝聚
            if (health.IsFullHealth || health.soul + 0.001f < cost)
                CancelFocus();
        }
    }

    private void CancelFocus()
    {
        focusing = false;
        startupTimer = 0f;
        soulDrainedForMask = 0f;
    }

    private void HandleDamaged(Vector2 awayDirection, float damage)
    {
        if (focusing) CancelFocus();
    }

    private void HandleDeath()
    {
        if (focusing) CancelFocus();
    }
}
