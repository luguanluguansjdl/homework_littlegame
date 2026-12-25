using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 浮空十字敌人的完整攻击：前摇（颤动 + 依次收拢）→ 最后一步（快速旋转 → 加速撞向目标点 → 惯性滑行减速 → 停下）。
///
/// 前摇：
///   四片独立颤动；按随机顺序依次收回展开位移，拼成完整正方形；振颤随各自的收拢结束而停止。
///
/// 冲锋（最后一步）：
///   1. 先把旋转从待机转速加速到 chargeSpinSpeed（spinUpTime 秒）；
///   2. 加速阶段每帧把速度矢量朝当前瞄准点加速（chargeAcceleration，上限 chargeMaxSpeed）：
///      · Homing：瞄准玩家当前位置；
///      · PredictJump：先瞄准玩家上方 predictJumpOffset，靠近后切回玩家位置；
///      · GroundSkim：先瞄准玩家正下方的贴地预测点，靠近后切回玩家位置；
///      · 离玩家小于 steerLockDistance 后不再改变速度方向，只沿当前方向继续加速；
///   3. 越过玩家所在平面（或固定目标点）后不立刻停：保持速度方向，按 postTargetDeceleration 继续滑行直到停止，
///      滑行期间旋转从快速旋转渐渐恢复到 FloatingCrossEnemy.idleOrbitSpeed（待机初速）；
///   4. 冲锋过程中撞到任何碰撞体：按点碰撞方式反射方向（Vector2.Reflect(冲锋方向, 碰撞法线)），
///      回弹距离 = 撞击瞬间移动速度 × reboundDistancePerSpeed，然后停下，旋转也恢复到待机转速。
///      撞到的如果是玩家，会按 chargeDamage 造成一次伤害并触发 OnHitPlayer，再进入回弹。
///   碰撞检测用圆形扫掠近似敌人的体积，半径默认取 enemy.bodySize（0 = 自动）；回弹方向仍按点碰撞算。
///   默认检测所有层并包含 Trigger，会自动忽略敌人自己和其他敌人（BE/FE）身上的碰撞体，
///   所以浮空敌人的冲锋不会被 BE 挡住。
///
/// 用法：
///   · 和 FloatingCrossEnemy 挂在同一个物体上；
///   · PlayAttack() / PlayAttack(Vector2 世界坐标目标点) / PlayAttack(Transform 目标) 播放完整攻击；
///   · 只想看前摇仍可单独调用 PlayWindup()；
///   · playOnStart 和 testKey 现在触发完整攻击；也支持在代码里指定目标点。
/// </summary>
[RequireComponent(typeof(FloatingCrossEnemy))]
public class FloatingCrossEnemyAttack : MonoBehaviour
{
    public enum ChargeAimMode
    {
        Homing,        // 直接追玩家当前位置
        PredictJump,   // 预判玩家跳起：先瞄玩家上方，靠近后切回玩家位置
        GroundSkim     // 预判地面冲刺：先压到地面附近，再撞向玩家
    }

    [Header("前摇 · 颤动")]
    [Tooltip("四片颤动强度从 0 渐入到 1 用多久（秒）")]
    [Min(0f)] public float trembleRampTime = 0.12f;
    [Tooltip("四片先颤动多久，再开始第一片收拢（秒）")]
    [Min(0f)] public float trembleLeadTime = 0.30f;
    [Tooltip("单片收拢结束前的颤动淡出时间（秒）")]
    [Min(0f)] public float trembleFadeTime = 0.08f;

    [Header("前摇 · 依次收拢")]
    [Tooltip("单片从展开位置收拢回正方形用多久（秒）")]
    [Min(0.01f)] public float contractTime = 0.42f;
    [Tooltip("相邻两片开始收拢的间隔（秒）；越大前摇越长")]
    [Min(0f)] public float contractStagger = 0.14f;

    [Header("冲锋 · 旋转")]
    [Tooltip("冲锋时的快速旋转速度（度/秒）")]
    [Min(0f)] public float chargeSpinSpeed = 360f;
    [Tooltip("从待机转速升到快速旋转用多久（秒）；0 = 立刻达到")]
    [Min(0f)] public float spinUpTime = 0.18f;

    [Header("冲锋 · 加速移动")]
    [Tooltip("向目标点加速时的加速度（世界单位/秒²）")]
    [Min(0.01f)] public float chargeAcceleration = 20f;
    [Tooltip("加速阶段的最大移动速度（世界单位/秒）")]
    [Min(0.01f)] public float chargeMaxSpeed = 8f;

    [Header("冲锋 · 追踪 / 预判")]
    [Tooltip("离玩家小于这个距离时不再改变速度方向，只沿当前方向继续正常加速（避免近身乱转）")]
    [Min(0f)] public float steerLockDistance = 1.5f;
    [Tooltip("Homing=直接追玩家；PredictJump=先瞄玩家上方再切回玩家；GroundSkim=先压到地面附近再撞向玩家")]
    public ChargeAimMode aimMode = ChargeAimMode.Homing;
    [Tooltip("PredictJump：初始瞄准点相对玩家向上的偏移（世界单位）")]
    public float predictJumpOffset = 1.2f;
    [Tooltip("PredictJump：离玩家小于这个距离时切回瞄准玩家当前位置")]
    [Min(0f)] public float predictSwitchDistance = 3f;
    [Tooltip("GroundSkim：贴地瞄准点离地面的高度；应大于冲锋碰撞半径，否则会先撞地")]
    [Min(0f)] public float groundSkimHeight = 1f;
    [Tooltip("GroundSkim：离贴地瞄准点多近时切回瞄准玩家当前位置")]
    [Min(0f)] public float groundSwitchDistance = 2f;
    [Tooltip("GroundSkim 找地面用的层；会自动跳过角色")]
    public LayerMask groundMask = ~0;

    [Header("冲锋 · 到达目标后的减速")]
    [Tooltip("到达目标点后继续滑行的减速度（世界单位/秒²），直到停下")]
    [Min(0.01f)] public float postTargetDeceleration = 16f;

    [Header("冲锋 · 碰撞回弹")]
    [Tooltip("能够挡住冲锋并触发回弹的层；默认全部层，会自动忽略自己身上的碰撞体")]
    public LayerMask collisionMask = ~0;
    [Tooltip("是否把 Trigger 碰撞体也算作碰撞目标")]
    public bool includeTriggers = true;
    [Tooltip("碰撞检测半径；0 = 自动使用 FloatingCrossEnemy.bodySize（当前拼合正方形的半边长）")]
    [Min(0f)] public float collisionRadius = 0f;
    [Tooltip("回弹距离 = 撞击瞬间速度 × 此系数（秒）")]
    [Min(0f)] public float reboundDistancePerSpeed = 0.15f;
    [Tooltip("回弹移动过程的用时（秒）")]
    [Min(0f)] public float reboundTime = 0.18f;

    [Header("冲锋 · 伤害")]
    [Tooltip("冲锋身体撞到玩家时造成的伤害；0 = 不造成伤害")]
    [Min(0f)] public float chargeDamage = 10f;

    [Header("冲锋目标")]
    [Tooltip("可选目标 Transform；不为空时，PlayAttack() 和测试按键会朝它的当前位置攻击")]
    public Transform attackTarget;
    [Tooltip("没有 attackTarget 时使用的世界坐标目标点")]
    public Vector2 targetPoint = Vector2.zero;

    [Header("测试")]
    [Tooltip("Play 开始时自动播放一次完整攻击")]
    public bool playOnStart = false;
    [Tooltip("测试按键；None = 不绑定。按下会朝当前配置的目标播放完整攻击")]
    public KeyCode testKey = KeyCode.None;
    [Tooltip("在 Console 打印本次的随机收拢顺序")]
    public bool logOrder = true;

    private enum ChargeState { None, SpinUp, Accelerating, Decelerating, Rebounding }

    private FloatingCrossEnemy enemy;
    private readonly TrembleEffect[] trembles = new TrembleEffect[4];
    private readonly int[] order = { 0, 1, 2, 3 };
    private readonly float[] contractStart = new float[4];
    private bool tremblesBound;

    private bool windupPlaying;
    private bool windupComplete;
    private float elapsed;

    // 每次 PlayWindup 时把参数快照下来，保证一次前摇内的总时长和每片的时间点一致
    private float runTotal;
    private float runContract;
    private float runRamp;
    private float runFade;

    // ---------- 冲锋运行时 ----------
    private ChargeState chargeState = ChargeState.None;
    private bool chargeQueued;        // 前摇结束后是否接着冲锋
    private bool chargeComplete;
    private bool wasBounced;
    private Vector2 chargeTargetPoint; // 最后已知的目标世界坐标（固定点或实时目标的缓存）
    private Transform homingTarget;    // 设置后冲锋期间持续读取目标当前位置
    private bool homingCharge;         // 本次冲锋是否带实时追踪目标
    private bool predictSwitched;      // PredictJump 是否已经切回瞄准玩家
    private bool groundSwitched;       // GroundSkim 是否已经切回瞄准玩家
    private Vector2 chargeDir = Vector2.right;
    private float chargeDistance;
    private float chargeTraveled;
    private float currentSpeed;
    private float spinUpElapsed;
    private float decelStartSpeed;
    private float decelSpinStart;
    private float reboundElapsed;
    private float reboundSpinStart;
    private Vector2 reboundStart;
    private Vector2 reboundEnd;
    private ContactFilter2D collisionFilter;
    private readonly List<RaycastHit2D> castHits = new List<RaycastHit2D>(16);

    private static readonly string[] PieceNames = { "左上", "右上", "左下", "右下" };

    /// <summary>前摇完整播完时触发（此时可能即将进入冲锋）。</summary>
    public event Action OnWindupFinished;
    /// <summary>冲锋阶段开始时触发（旋转开始加速时）。</summary>
    public event Action OnChargeStarted;
    /// <summary>冲锋彻底停下时触发（正常减速停下或碰撞回弹停下都算）。</summary>
    public event Action OnChargeFinished;
    /// <summary>冲锋撞到玩家并造成伤害时触发。</summary>
    public event Action<PlayerHealth> OnHitPlayer;

    public bool IsWindupPlaying => windupPlaying;
    public bool IsWindupComplete => windupComplete;
    public bool IsCharging => chargeState != ChargeState.None;
    public bool IsChargeComplete => chargeComplete;
    public bool IsAttackPlaying => windupPlaying || chargeState != ChargeState.None;
    public bool WasBounced => wasBounced;

    /// <summary>当前参数下的一次完整前摇时长（秒）。</summary>
    public float WindupDuration =>
        Lead + 3f * Stagger + ContractDuration;

    /// <summary>前摇进度 0..1。</summary>
    public float WindupProgress
    {
        get
        {
            if (windupPlaying) return Mathf.Clamp01(elapsed / Mathf.Max(0.0001f, runTotal));
            return windupComplete ? 1f : 0f;
        }
    }

    private float Lead => Mathf.Max(0f, trembleLeadTime);
    private float Stagger => Mathf.Max(0f, contractStagger);
    private float ContractDuration => Mathf.Max(0.0001f, contractTime);

    // ==================== 生命周期 ====================

    void Awake()
    {
        enemy = GetComponent<FloatingCrossEnemy>();
    }

    void Start()
    {
        if (playOnStart) PlayAttack();
    }

    void OnDisable()
    {
        // 被禁用时恢复姿态和待机转速，避免停在半路。
        ResetPose();
    }

    void Update()
    {
        if (testKey != KeyCode.None && Input.GetKeyDown(testKey))
            PlayAttack();

        if (windupPlaying)
        {
            UpdateWindup();
            return;
        }

        if (chargeState != ChargeState.None)
            UpdateCharge(Time.deltaTime);
    }

    // ==================== 前摇 ====================

    private void UpdateWindup()
    {
        BindTrembles();
        elapsed += Time.deltaTime;

        if (enemy == null) return;

        for (int i = 0; i < 4; i++)
        {
            float start = contractStart[i];
            float u = Mathf.Clamp01((elapsed - start) / Mathf.Max(0.0001f, runContract));

            // 收回展开位移，让这一片回到正方形里的位置
            enemy.SetPieceRetract(i, Mathf.SmoothStep(0f, 1f, u));

            // 每片自己的颤动：收拢到位就停；收拢末尾淡出，避免突然回正的一下跳变
            TrembleEffect tremble = trembles[i];
            if (tremble == null) continue;

            float end = start + Mathf.Max(0.0001f, runContract);
            if (elapsed >= end)
            {
                tremble.SetIntensity(0f);
                tremble.SetShaking(false);
            }
            else
            {
                if (!tremble.IsShaking) tremble.StartShaking();

                float wIn = runRamp <= 0.0001f ? 1f : Mathf.Clamp01(elapsed / runRamp);
                float wOut = runFade <= 0.0001f ? 1f : Mathf.Clamp01((end - elapsed) / runFade);
                tremble.SetIntensity(wIn * wOut);
            }
        }

        if (elapsed >= runTotal)
        {
            for (int i = 0; i < 4; i++)
            {
                enemy.SetPieceRetract(i, 1f);
                if (trembles[i] != null)
                {
                    trembles[i].SetIntensity(0f);
                    trembles[i].SetShaking(false);
                }
            }

            windupPlaying = false;
            windupComplete = true;
            OnWindupFinished?.Invoke();

            // 事件监听者可能重新发起了攻击；只有本次前摇确实结束、且没有新的前摇在跑时才接着冲锋
            if (chargeQueued && !windupPlaying)
            {
                chargeQueued = false;
                BeginCharge();
            }
        }
    }

    // ==================== 冲锋 ====================

    private void BeginCharge()
    {
        if (enemy == null) enemy = GetComponent<FloatingCrossEnemy>();
        if (enemy == null) return;

        homingCharge = homingTarget != null;
        if (homingTarget != null)
            chargeTargetPoint = homingTarget.position;
        predictSwitched = false;
        groundSwitched = false;

        Vector2 startPos = transform.position;
        Vector2 toTarget = chargeTargetPoint - startPos;
        chargeDistance = toTarget.magnitude;
        chargeDir = chargeDistance > 0.0001f ? toTarget / chargeDistance : Vector2.right;
        chargeTraveled = 0f;
        currentSpeed = 0f;
        spinUpElapsed = 0f;
        reboundElapsed = 0f;
        wasBounced = false;
        chargeComplete = false;

        collisionFilter = new ContactFilter2D();
        collisionFilter.SetLayerMask(collisionMask);
        collisionFilter.useTriggers = includeTriggers;

        // 冲锋的“初速”：敌人的待机转速
        enemy.ResetOrbitSpeed();

        if (spinUpTime > 0.0001f)
        {
            chargeState = ChargeState.SpinUp;
        }
        else
        {
            chargeState = ChargeState.Accelerating;
            enemy.SetOrbitSpeed(chargeSpinSpeed);
        }

        OnChargeStarted?.Invoke();
    }

    private void UpdateCharge(float dt)
    {
        if (enemy == null)
        {
            ClearChargeState();
            return;
        }
        if (dt <= 0f || chargeState == ChargeState.None) return;

        switch (chargeState)
        {
            case ChargeState.SpinUp:
            {
                spinUpElapsed += dt;
                float t = spinUpTime <= 0.0001f ? 1f : Mathf.Clamp01(spinUpElapsed / spinUpTime);
                enemy.SetOrbitSpeed(Mathf.Lerp(enemy.idleOrbitSpeed, chargeSpinSpeed, Mathf.SmoothStep(0f, 1f, t)));
                if (t >= 1f)
                {
                    chargeState = ChargeState.Accelerating;
                    enemy.SetOrbitSpeed(chargeSpinSpeed);
                }
                break;
            }
            case ChargeState.Accelerating:
                UpdateAccelerating(dt);
                break;
            case ChargeState.Decelerating:
                UpdateDecelerating(dt);
                break;
            case ChargeState.Rebounding:
                UpdateRebounding(dt);
                break;
        }
    }

    private void UpdateAccelerating(float dt)
    {
        float accel = Mathf.Max(0.0001f, chargeAcceleration);
        float maxSpeed = Mathf.Max(0.0001f, chargeMaxSpeed);

        Vector2 pos = transform.position;
        Vector2 targetPos = GetCurrentTargetPosition();
        float distanceToTarget = Vector2.Distance(pos, targetPos);

        Vector2 accelDir = GetAccelerationDirection(pos, targetPos, distanceToTarget);

        // 速度矢量加速：每帧朝当前瞄准方向施加 chargeAcceleration，再限制到 chargeMaxSpeed。
        // 不是瞬间把方向掰向目标，所以远处会有平滑的追踪弧度；
        // 离目标够近时 accelDir 被锁成当前方向，只继续加速、不再转向。
        Vector2 velocity = chargeDir * currentSpeed + accelDir * (accel * dt);
        if (velocity.sqrMagnitude > maxSpeed * maxSpeed)
            velocity = velocity.normalized * maxSpeed;
        currentSpeed = velocity.magnitude;
        if (currentSpeed > 0.0001f)
            chargeDir = velocity / currentSpeed;

        float step;
        if (homingCharge)
        {
            // 追踪冲锋没有固定终点，直到越过玩家或撞到东西
            step = currentSpeed * dt;
        }
        else
        {
            float remaining = Mathf.Max(0f, chargeDistance - chargeTraveled);
            step = Mathf.Min(currentSpeed * dt, remaining);
        }

        if (step > 0f)
        {
            if (TryMove(step)) return; // 撞到东西并已经进入回弹
            chargeTraveled += step;
        }

        if (homingCharge)
        {
            // 已经直接瞄着玩家并越过玩家所在平面时，结束加速、进入惯性滑行。
            if (IsAimingDirectlyAtPlayer())
            {
                Vector2 targetNow = GetCurrentTargetPosition();
                Vector2 toTarget = targetNow - (Vector2)transform.position;
                if (Vector2.Dot(toTarget, chargeDir) <= 0f)
                    BeginDeceleration();
            }
        }
        else if (chargeTraveled >= chargeDistance - 0.0001f)
        {
            BeginDeceleration();
        }
    }

    private Vector2 GetCurrentTargetPosition()
    {
        if (homingTarget != null)
            chargeTargetPoint = homingTarget.position;
        return chargeTargetPoint;
    }

    /// <summary>
    /// 返回这一帧加速度应该指向的方向。
    ///   · 普通追踪：始终朝玩家当前位置加速；距离小于 steerLockDistance 后只沿当前方向加速；
    ///   · PredictJump：先朝玩家上方预测点加速，进入 predictSwitchDistance 后切回玩家位置；
    ///   · GroundSkim：先朝贴地预测点加速，接近后切回玩家位置。
    /// 切回玩家后，同样遵守 steerLockDistance 的方向锁定。
    /// </summary>
    private Vector2 GetAccelerationDirection(Vector2 pos, Vector2 targetPos, float distanceToTarget)
    {
        UpdateAimSwitches(pos, targetPos, distanceToTarget);

        bool direct = IsAimingDirectlyAtPlayer();
        if (direct && distanceToTarget <= steerLockDistance)
            return chargeDir;

        Vector2 aimPoint = targetPos;
        if (aimMode == ChargeAimMode.PredictJump && !predictSwitched)
            aimPoint = targetPos + Vector2.up * predictJumpOffset;
        else if (aimMode == ChargeAimMode.GroundSkim && !groundSwitched)
            aimPoint = GetGroundSkimPoint(targetPos);

        Vector2 dir = aimPoint - pos;
        if (dir.sqrMagnitude < 0.000001f) return chargeDir;
        return dir.normalized;
    }

    private void UpdateAimSwitches(Vector2 pos, Vector2 targetPos, float distanceToTarget)
    {
        if (aimMode == ChargeAimMode.PredictJump && !predictSwitched)
        {
            if (distanceToTarget <= predictSwitchDistance
                || Vector2.Dot(targetPos - pos, chargeDir) <= 0f)
            {
                predictSwitched = true;
            }
        }
        else if (aimMode == ChargeAimMode.GroundSkim && !groundSwitched)
        {
            Vector2 lowPoint = GetGroundSkimPoint(targetPos);
            Vector2 toLow = lowPoint - pos;
            if (toLow.magnitude <= groundSwitchDistance
                || Vector2.Dot(toLow, chargeDir) <= 0f)
            {
                groundSwitched = true;
            }
        }
    }

    private bool IsAimingDirectlyAtPlayer()
    {
        if (aimMode == ChargeAimMode.PredictJump) return predictSwitched;
        if (aimMode == ChargeAimMode.GroundSkim) return groundSwitched;
        return true;
    }

    /// <summary>GroundSkim 的贴地瞄准点：玩家 X 正下方、离地给定高度（不低于碰撞半径）。</summary>
    private Vector2 GetGroundSkimPoint(Vector2 targetPos)
    {
        Vector2 origin = new Vector2(targetPos.x, Mathf.Max(targetPos.y, transform.position.y) + 2f);
        float groundY = BoxEnemyGround.ResolveGroundY(transform, origin, groundMask, float.NaN);
        if (float.IsNaN(groundY)) return targetPos;

        float radius = collisionRadius > 0f
            ? collisionRadius
            : (enemy != null ? Mathf.Max(0.01f, enemy.bodySize) : 0.01f);
        float height = Mathf.Max(groundSkimHeight, radius + 0.05f);
        return new Vector2(targetPos.x, groundY + height);
    }

    private void BeginDeceleration()
    {
        decelStartSpeed = currentSpeed;
        decelSpinStart = enemy.CurrentOrbitSpeed;
        chargeState = ChargeState.Decelerating;

        // 目标点就在脚下、没移动速度时直接结束
        if (currentSpeed <= 0.0001f) CompleteCharge();
    }

    private void UpdateDecelerating(float dt)
    {
        float decel = Mathf.Max(0.0001f, postTargetDeceleration);
        currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, decel * dt);

        // 速度从撞击速度降到 0 的同一段过程里，旋转从快速旋转恢复到待机初速
        float recover = decelStartSpeed > 0.0001f ? 1f - currentSpeed / decelStartSpeed : 1f;
        float spin = Mathf.Lerp(decelSpinStart, enemy.idleOrbitSpeed,
            Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(recover)));
        enemy.SetOrbitSpeed(spin);

        if (currentSpeed <= 0f)
        {
            CompleteCharge();
            return;
        }

        float step = currentSpeed * dt;
        if (step > 0f && TryMove(step)) return;
    }

    private void UpdateRebounding(float dt)
    {
        reboundElapsed += dt;
        float t = reboundTime <= 0.0001f ? 1f : Mathf.Clamp01(reboundElapsed / reboundTime);

        // 快速弹离墙面，然后自然停在终点
        float ease = 1f - Mathf.Pow(1f - t, 2f);
        Vector2 p = Vector2.LerpUnclamped(reboundStart, reboundEnd, ease);
        transform.position = new Vector3(p.x, p.y, transform.position.z);

        enemy.SetOrbitSpeed(Mathf.Lerp(reboundSpinStart, enemy.idleOrbitSpeed,
            Mathf.SmoothStep(0f, 1f, t)));

        if (t >= 1f) CompleteCharge();
    }

    /// <summary>往前移动 step；碰到碰撞体则停在接触点、进入回弹并返回 true。</summary>
    private bool TryMove(float step)
    {
        if (step <= 0f) return false;

        Vector2 origin = transform.position;
        float radius = collisionRadius > 0f
            ? collisionRadius
            : (enemy != null ? Mathf.Max(0.01f, enemy.bodySize) : 0.01f);

        castHits.Clear();
        int count = Physics2D.CircleCast(origin, radius, chargeDir, collisionFilter, castHits, step);

        RaycastHit2D bestHit = default;
        float bestDistance = float.PositiveInfinity;
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            RaycastHit2D hit = castHits[i];
            if (hit.collider == null) continue;

            // 忽略自己（敌人根节点 + 四片 + 核心身上的碰撞体）
            Transform hitTransform = hit.collider.transform;
            if (hitTransform == transform || hitTransform.IsChildOf(transform)) continue;

            // 忽略其他敌人（BE / 其他 FE / 带 EnemyDummy 的敌人），
            // 冲锋不能因为撞到同类而提前停下或回弹。
            if (EnemyAttackDamage.IsEnemyCollider(hit.collider)) continue;

            if (hit.distance < bestDistance)
            {
                bestDistance = hit.distance;
                bestHit = hit;
                found = true;
            }
        }

        if (!found)
        {
            transform.position += (Vector3)chargeDir * step;
            return false;
        }

        // 停在接触点前一点点，避免穿进去
        float travel = Mathf.Clamp(bestHit.distance, 0f, step);
        Vector2 safePos = origin + chargeDir * Mathf.Max(0f, travel - 0.0005f);
        transform.position = new Vector3(safePos.x, safePos.y, transform.position.z);

        // 冲锋是“身体碰撞”型攻击：撞到玩家时先结算一次伤害，再进入回弹。
        PlayerHealth hitPlayer = EnemyAttackDamage.FindPlayer(bestHit.collider);
        if (hitPlayer != null && chargeDamage > 0f)
        {
            hitPlayer.TakeDamage(chargeDamage, transform.position);
            OnHitPlayer?.Invoke(hitPlayer);
        }

        StartRebound(bestHit);
        return true;
    }

    private void StartRebound(RaycastHit2D hit)
    {
        // 回弹方向：把敌人当成一个点，直接按碰撞法线反射冲锋方向
        Vector2 normal = hit.normal;
        if (normal.sqrMagnitude < 0.0000001f) normal = -chargeDir;
        normal.Normalize();

        Vector2 bounceDir = Vector2.Reflect(chargeDir, normal);
        if (bounceDir.sqrMagnitude < 0.0000001f) bounceDir = -chargeDir;
        bounceDir.Normalize();

        // 保证朝离开碰撞面的方向弹（法线方向异常时兜底）
        if (Vector2.Dot(bounceDir, normal) < 0f) bounceDir = -bounceDir;

        // 回弹距离与撞击瞬间的速度成正比
        float distance = Mathf.Max(0f, currentSpeed) * Mathf.Max(0f, reboundDistancePerSpeed);
        Vector2 startPos = transform.position;

        reboundStart = startPos;
        reboundEnd = startPos + bounceDir * distance;
        reboundElapsed = 0f;
        reboundSpinStart = enemy != null ? enemy.CurrentOrbitSpeed : 0f;
        wasBounced = true;
        currentSpeed = 0f;
        chargeState = ChargeState.Rebounding;

        if (reboundTime <= 0.0001f)
        {
            transform.position = new Vector3(reboundEnd.x, reboundEnd.y, transform.position.z);
            CompleteCharge();
        }
    }

    private void CompleteCharge()
    {
        if (enemy != null) enemy.ResetOrbitSpeed();
        currentSpeed = 0f;
        chargeState = ChargeState.None;
        chargeComplete = true;
        OnChargeFinished?.Invoke();
    }

    // ==================== 对外接口 ====================

    /// <summary>
    /// 播放一次纯前摇：重置四片收拢，重新打乱收拢顺序，然后开始颤动并依次收拢。
    /// 前摇结束后会停在完整正方形，不自动冲锋；要完整攻击请用 PlayAttack()。
    /// </summary>
    public void PlayWindup()
    {
        if (enemy == null) enemy = GetComponent<FloatingCrossEnemy>();
        if (enemy == null) return;

        BindTrembles();
        ClearChargeState();
        enemy.ResetOrbitSpeed();

        // 保证从展开待机形态开始前摇；如果外部把敌人收拢过，会先动画展开（默认待机本来就是展开的）。
        enemy.SetDeployed(true);
        enemy.ResetRetraction();

        elapsed = 0f;
        windupPlaying = true;
        windupComplete = false;

        runContract = ContractDuration;
        runRamp = Mathf.Max(0f, trembleRampTime);
        runFade = Mathf.Max(0f, trembleFadeTime);
        runTotal = Lead + 3f * Stagger + runContract;

        // 随机排列四片；rank 越小越早开始、越早完成
        ShuffleOrder();
        for (int rank = 0; rank < 4; rank++)
            contractStart[order[rank]] = Lead + rank * Stagger;

        for (int i = 0; i < 4; i++)
        {
            TrembleEffect tremble = trembles[i];
            if (tremble == null) continue;
            if (!tremble.IsShaking) tremble.StartShaking();
            tremble.SetIntensity(0f);
        }

        if (logOrder)
        {
            Debug.Log("[FloatingCrossEnemyAttack] 前摇收拢顺序：" +
                      PieceNames[order[0]] + " → " +
                      PieceNames[order[1]] + " → " +
                      PieceNames[order[2]] + " → " +
                      PieceNames[order[3]]);
        }
    }

    /// <summary>
    /// 朝当前配置的目标播放完整攻击：attackTarget 不为空时持续追踪它的当前位置，
    /// 否则使用固定的 targetPoint。
    /// </summary>
    public void PlayAttack()
    {
        if (attackTarget != null)
            StartChargeAttack(attackTarget.position, attackTarget);
        else
            StartChargeAttack(targetPoint, null);
    }

    /// <summary>朝一个 Transform 追踪攻击：冲锋加速阶段会持续读取它的当前位置。</summary>
    public void PlayAttack(Transform target)
    {
        if (target == null)
        {
            StartChargeAttack(targetPoint, null);
            return;
        }
        StartChargeAttack(target.position, target);
    }

    /// <summary>
    /// 朝一个固定世界坐标目标点播放完整攻击：
    /// 前摇结束后进入“快速旋转 → 加速冲锋 → 惯性减速 → 停下”，不会追踪移动目标。
    /// </summary>
    public void PlayAttack(Vector2 targetWorldPoint)
    {
        StartChargeAttack(targetWorldPoint, null);
    }

    private void StartChargeAttack(Vector2 targetWorldPoint, Transform liveTarget)
    {
        if (enemy == null) enemy = GetComponent<FloatingCrossEnemy>();
        if (enemy == null) return;

        chargeTargetPoint = targetWorldPoint;
        PlayWindup();
        homingTarget = liveTarget;
        chargeQueued = true;
        chargeComplete = false;
        wasBounced = false;
    }

    /// <summary>停止颤动和冲锋、清除收拢进度、恢复待机转速并回到展开待机。根节点位置保持不变。</summary>
    public void ResetPose()
    {
        windupPlaying = false;
        windupComplete = false;
        elapsed = 0f;

        ClearChargeState();

        if (enemy == null) enemy = GetComponent<FloatingCrossEnemy>();
        if (enemy != null)
        {
            enemy.ResetRetraction();
            enemy.SetDeployed(true);
            enemy.ResetOrbitSpeed();
        }

        StopAllTrembles();
    }

    /// <summary>本次（或上一次）前摇中，第 rank 个完成收拢的是哪一片（0=左上 1=右上 2=左下 3=右下）。</summary>
    public int GetContractionOrder(int rank)
    {
        if (rank < 0 || rank >= 4) return -1;
        return order[rank];
    }

    void OnDrawGizmosSelected()
    {
        // 在 Scene 视图里标出当前配置的冲锋目标点，方便调试
        Vector2 target = attackTarget != null ? (Vector2)attackTarget.position : targetPoint;
        Gizmos.color = new Color(1f, 0.35f, 0.2f, 0.9f);
        Gizmos.DrawWireSphere(target, 0.12f);
        Gizmos.DrawLine(transform.position, target);
    }

    // ==================== 内部 ====================

    private void ClearChargeState()
    {
        chargeState = ChargeState.None;
        chargeQueued = false;
        chargeComplete = false;
        wasBounced = false;
        homingTarget = null;
        homingCharge = false;
        predictSwitched = false;
        groundSwitched = false;
        chargeTraveled = 0f;
        chargeDistance = 0f;
        currentSpeed = 0f;
        spinUpElapsed = 0f;
        reboundElapsed = 0f;
        decelStartSpeed = 0f;
    }

    private void ShuffleOrder()
    {
        for (int i = 0; i < 4; i++) order[i] = i;

        // Fisher–Yates：每次播放都是新的随机顺序
        for (int i = 3; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            int tmp = order[i];
            order[i] = order[j];
            order[j] = tmp;
        }
    }

    private void BindTrembles()
    {
        if (tremblesBound) return;
        if (enemy == null) enemy = GetComponent<FloatingCrossEnemy>();
        if (enemy == null) return;

        bool all = true;
        for (int i = 0; i < 4; i++)
        {
            if (trembles[i] == null) trembles[i] = enemy.GetTremble(i);
            if (trembles[i] == null) all = false;
        }
        tremblesBound = all;
    }

    private void StopAllTrembles()
    {
        for (int i = 0; i < 4; i++)
        {
            if (trembles[i] == null) continue;
            trembles[i].SetIntensity(0f);
            trembles[i].SetShaking(false);
        }
    }
}
