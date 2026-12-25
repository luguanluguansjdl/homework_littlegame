using System;
using UnityEngine;

/// <summary>
/// 浮空十字敌人的远程攻击。流程很短：
///   1. 核心微微收缩并开始颤动；
///   2. 核心位置的白色光球从 0 生长到最大；
///   3. 白球快速收缩一下再恢复大小（发射前摇），同时核心恢复到初始大小并停止颤动；
///   4. 白球被发射出去，成为独立的 WhiteOrbProjectile（默认 3 秒后自毁，撞到碰撞体也会销毁）。
///      白球命中玩家时会按 projectileDamage 对玩家造成伤害。
///
/// 子弹是独立的 WhiteOrbProjectile 脚本，所有子弹参数（速度/存活时间/外观/碰撞）都在子弹脚本上；
/// 这里只负责生成白球、控制前摇、瞄准和把白球发射出去。
///
/// 用法：和 FloatingCrossEnemy 挂在同一个物体上；
///   · PlayRangedAttack() / PlayRangedAttack(Vector2 世界坐标目标点) / PlayRangedAttack(Transform 目标)；
///   · playOnStart 或 testKey 也可以触发；
///   · 可选的 bulletPrefab 用于替换默认生成的白球（预制体上挂 WhiteOrbProjectile）。
/// </summary>
[DefaultExecutionOrder(50)]
public class FloatingCrossEnemyRangedAttack : MonoBehaviour
{
    [Header("远程 · 核心")]
    [Tooltip("核心收缩到的相对大小（1 = 不缩，越小越明显）")]
    [Range(0.4f, 1f)] public float coreShrinkScale = 0.86f;
    [Tooltip("核心从原大小收缩到目标大小用多久（秒）")]
    [Min(0f)] public float coreShrinkTime = 0.16f;
    [Tooltip("核心颤动强度（0..1），使用核心上 TrembleEffect 的频率和幅度")]
    [Range(0f, 1f)] public float coreTrembleIntensity = 0.65f;

    [Header("远程 · 白球前摇")]
    [Tooltip("白球从 0 生长到最大用多久（秒）")]
    [Min(0f)] public float orbGrowTime = 0.50f;
    [Tooltip("白球收缩一下再恢复到最大用多久（秒）")]
    [Min(0f)] public float orbPulseTime = 0.30f;
    [Tooltip("白球收缩阶段最小缩到最大尺寸的几成")]
    [Range(0.1f, 1f)] public float orbPulseMinScale = 0.55f;

    [Header("远程 · 子弹")]
    [Tooltip("可选：替换默认白球的预制体（根上挂 WhiteOrbProjectile）。留空则自动创建一个白球。")]
    public GameObject bulletPrefab;

    [Header("远程 · 伤害")]
    [Tooltip("白球命中玩家时造成的伤害；0 = 不造成伤害")]
    [Min(0f)] public float projectileDamage = 10f;

    [Header("远程 · 瞄准")]
    [Tooltip("可选目标 Transform；不为空时，PlayRangedAttack() 和测试按键会朝它瞄准")]
    public Transform aimTarget;
    [Tooltip("没有 aimTarget 时使用的世界坐标目标点")]
    public Vector2 aimPoint = Vector2.zero;
    [Tooltip("目标点与核心重合时使用的默认发射方向")]
    public Vector2 fallbackDirection = Vector2.right;

    [Header("测试")]
    [Tooltip("Play 开始时自动发射一次")]
    public bool playOnStart = false;
    [Tooltip("测试按键；None = 不绑定。按下会执行一次远程攻击")]
    public KeyCode testKey = KeyCode.None;

    private enum Step { Idle, CoreWindup, OrbGrow, OrbPulse }

    private FloatingCrossEnemy enemy;
    private Transform core;
    private TrembleEffect coreTremble;
    private Vector3 coreBaseScale = Vector3.one;
    private bool refsReady;

    private WhiteOrbProjectile heldProjectile;
    private Vector3 projectileBaseScale = Vector3.one;
    private Vector2 lockedAimPoint;
    private Step step = Step.Idle;
    private float stepTime;

    /// <summary>白球被发射出去时触发。</summary>
    public event Action<WhiteOrbProjectile> OnShotFired;

    /// <summary>是否正在瞄准/蓄力/发射前摇中。</summary>
    public bool IsPlaying => step != Step.Idle;

    // ==================== 生命周期 ====================

    void Awake()
    {
        enemy = GetComponent<FloatingCrossEnemy>();
    }

    void Start()
    {
        EnsureRefs();
        if (playOnStart) PlayRangedAttack();
    }

    void OnDisable()
    {
        CancelCurrent();
    }

    void Update()
    {
        if (testKey != KeyCode.None && Input.GetKeyDown(testKey))
            PlayRangedAttack();

        if (step == Step.Idle) return;

        EnsureRefs();
        if (enemy == null || core == null || heldProjectile == null)
        {
            CancelCurrent();
            return;
        }

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        stepTime += dt;
        switch (step)
        {
            case Step.CoreWindup: UpdateCoreWindup(); break;
            case Step.OrbGrow: UpdateOrbGrow(); break;
            case Step.OrbPulse: UpdateOrbPulse(); break;
        }
    }

    void LateUpdate()
    {
        // 白球还处于蓄力阶段时，始终贴在核心当前位置上；
        // 放在 LateUpdate 并晚于敌人脚本执行，跟核心上下浮动更同步。
        if (step != Step.Idle && heldProjectile != null && core != null)
            heldProjectile.transform.position = core.position;
    }

    // ==================== 前摇阶段 ====================

    private void UpdateCoreWindup()
    {
        float t = Mathf.Clamp01(stepTime / Mathf.Max(0.0001f, coreShrinkTime));
        float e = Mathf.SmoothStep(0f, 1f, t);
        float shrink = Mathf.Clamp(coreShrinkScale, 0.05f, 1f);

        core.localScale = coreBaseScale * Mathf.Lerp(1f, shrink, e);
        SetCoreTremble(coreTrembleIntensity * e);
        SetOrbScale(0f);

        if (t >= 1f)
        {
            step = Step.OrbGrow;
            stepTime = 0f;
        }
    }

    private void UpdateOrbGrow()
    {
        float t = Mathf.Clamp01(stepTime / Mathf.Max(0.0001f, orbGrowTime));
        SetOrbScale(Mathf.SmoothStep(0f, 1f, t));
        SetCoreTremble(coreTrembleIntensity);

        // 核心保持收缩状态
        core.localScale = coreBaseScale * Mathf.Clamp(coreShrinkScale, 0.05f, 1f);

        if (t >= 1f)
        {
            step = Step.OrbPulse;
            stepTime = 0f;
        }
    }

    private void UpdateOrbPulse()
    {
        float t = Mathf.Clamp01(stepTime / Mathf.Max(0.0001f, orbPulseTime));
        float minScale = Mathf.Clamp(orbPulseMinScale, 0.05f, 1f);

        // 前半段：白球快速缩小；后半段：白球恢复最大
        float orbScale;
        if (t < 0.45f)
        {
            float u = Mathf.Clamp01(t / 0.45f);
            orbScale = Mathf.Lerp(1f, minScale, Mathf.SmoothStep(0f, 1f, u));
        }
        else
        {
            float u = Mathf.Clamp01((t - 0.45f) / 0.55f);
            orbScale = Mathf.Lerp(minScale, 1f, Mathf.SmoothStep(0f, 1f, u));
        }
        SetOrbScale(orbScale);

        // 同一段时间里核心恢复初始大小，颤动也淡出
        float e = Mathf.SmoothStep(0f, 1f, t);
        float shrink = Mathf.Clamp(coreShrinkScale, 0.05f, 1f);
        core.localScale = coreBaseScale * Mathf.Lerp(shrink, 1f, e);
        SetCoreTremble(coreTrembleIntensity * (1f - e));

        if (t >= 1f)
            FinishAndFire();
    }

    private void FinishAndFire()
    {
        if (heldProjectile == null || core == null)
        {
            CancelCurrent();
            return;
        }

        WhiteOrbProjectile projectile = heldProjectile;
        heldProjectile = null;

        // 核心完全恢复
        core.localScale = coreBaseScale;
        if (coreTremble != null)
        {
            coreTremble.SetIntensity(0f);
            coreTremble.SetShaking(false);
        }

        // 白球回到最大尺寸，从核心位置朝目标发射
        projectile.transform.position = core.position;
        projectile.transform.localScale = projectileBaseScale;

        Vector2 dir = lockedAimPoint - (Vector2)core.position;
        if (dir.sqrMagnitude < 0.0000001f) dir = fallbackDirection;
        if (dir.sqrMagnitude < 0.0000001f) dir = Vector2.right;

        projectile.Launch(dir.normalized, -1f);

        step = Step.Idle;
        stepTime = 0f;
        OnShotFired?.Invoke(projectile);
    }

    // ==================== 对外接口 ====================

    /// <summary>朝当前配置的目标（aimTarget，否则 aimPoint）执行一次远程攻击。</summary>
    public void PlayRangedAttack()
    {
        Vector2 target = aimTarget != null ? (Vector2)aimTarget.position : aimPoint;
        PlayRangedAttack(target);
    }

    /// <summary>朝一个 Transform 的当前位置执行远程攻击（目标在开始时锁定）。</summary>
    public void PlayRangedAttack(Transform target)
    {
        if (target == null)
        {
            PlayRangedAttack();
            return;
        }
        PlayRangedAttack((Vector2)target.position);
    }

    /// <summary>朝一个世界坐标目标点执行远程攻击。目标点在这个调用时刻锁定。</summary>
    public void PlayRangedAttack(Vector2 targetWorldPoint)
    {
        EnsureRefs();
        if (enemy == null || core == null) return;

        CancelCurrent();
        lockedAimPoint = targetWorldPoint;

        heldProjectile = CreateHeldProjectile();
        if (heldProjectile == null) return;

        step = Step.CoreWindup;
        stepTime = 0f;

        if (coreTremble != null)
        {
            coreTremble.SetIntensity(0f);
            coreTremble.SetShaking(true);
        }
    }

    /// <summary>中止当前远程攻击：销毁还没发射的白球，核心恢复原状。</summary>
    public void CancelCurrent()
    {
        step = Step.Idle;
        stepTime = 0f;

        if (heldProjectile != null)
        {
            Destroy(heldProjectile.gameObject);
            heldProjectile = null;
        }

        if (core != null) core.localScale = coreBaseScale;
        if (coreTremble != null)
        {
            coreTremble.SetIntensity(0f);
            coreTremble.SetShaking(false);
        }
    }

    // ==================== 内部 ====================

    private void EnsureRefs()
    {
        if (enemy == null) enemy = GetComponent<FloatingCrossEnemy>();
        if (refsReady || enemy == null) return;

        core = enemy.GetCore();
        if (core == null) return;

        coreBaseScale = core.localScale;
        coreTremble = enemy.GetCoreTremble();
        refsReady = true;
    }

    private WhiteOrbProjectile CreateHeldProjectile()
    {
        GameObject go;
        if (bulletPrefab != null)
        {
            go = Instantiate(bulletPrefab, core.position, Quaternion.identity);
        }
        else
        {
            go = new GameObject("WhiteOrbProjectile");
            go.AddComponent<WhiteOrbProjectile>();
        }

        WhiteOrbProjectile projectile = go.GetComponent<WhiteOrbProjectile>();
        if (projectile == null) projectile = go.AddComponent<WhiteOrbProjectile>();

        // 由本脚本决定发射时机，因此关掉子弹自己的自动发射
        projectile.autoLaunch = false;
        projectile.SetOwner(enemy.gameObject);
        projectile.damage = projectileDamage;

        go.transform.position = core.position;
        projectileBaseScale = go.transform.localScale;
        go.transform.localScale = Vector3.zero;
        return projectile;
    }

    private void SetOrbScale(float scaleFactor)
    {
        if (heldProjectile == null) return;
        heldProjectile.transform.localScale = projectileBaseScale * Mathf.Max(0f, scaleFactor);
    }

    private void SetCoreTremble(float intensity)
    {
        if (coreTremble == null) return;
        coreTremble.SetIntensity(Mathf.Clamp01(intensity));
    }

    void OnDrawGizmosSelected()
    {
        // 在 Scene 视图里标出瞄准点
        Vector2 target = aimTarget != null ? (Vector2)aimTarget.position : aimPoint;
        Gizmos.color = new Color(0.7f, 0.95f, 1f, 0.9f);
        Gizmos.DrawWireSphere(target, 0.12f);
        Gizmos.DrawLine(transform.position, target);
    }
}
