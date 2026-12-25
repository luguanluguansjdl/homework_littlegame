using UnityEngine;

/// <summary>
/// 浮空十字敌人的普通移动组件。
///
/// 职责：
///   · 让根节点（玩法位置）在 2D 平面内自由移动，速度不会超过 maxSpeed；
///   · 提供“朝某方向飞 / 飞向某点 / 设置速度 / 停止”几种指令，后续 AI 状态机只需要调这些接口；
///   · 冲锋或远程攻击播放期间自动暂停，把根节点控制权让给攻击脚本（冲锋会直接写根节点位置）；
///   · 可选把移动限制在一个矩形范围内，适合封闭房间。
///
/// 浮空视觉、旋转、展开/收拢仍然由 FloatingCrossEnemy 负责，本组件只移动根节点。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(FloatingCrossEnemy))]
public class FloatingCrossEnemyMotor : MonoBehaviour
{
    [Header("速度")]
    [Tooltip("移动速度上限（世界单位/秒）")]
    [Min(0f)] public float maxSpeed = 4f;
    [Tooltip("最大加速度（世界单位/秒²）：速度会按这个上限逐渐变化，不会瞬间达到目标速度；0 = 立即达到目标速度")]
    [Min(0f)] public float maxAcceleration = 8f;
    [Tooltip("减速到停止的减速度（世界单位/秒²）；0 = 立即停止")]
    [Min(0f)] public float deceleration = 40f;
    [Tooltip("MoveTo 到达目标点的判定半径")]
    [Min(0.0001f)] public float arriveRadius = 0.05f;

    [Header("与攻击脚本的配合")]
    [Tooltip("任一个攻击脚本播放时暂停普通移动，避免和冲锋抢根节点")]
    public bool pauseDuringAttacks = true;

    [Header("活动范围（可选）")]
    [Tooltip("勾上后普通移动不会离开下面的矩形区域")]
    public bool useBounds = false;
    [Tooltip("世界坐标下的可移动矩形（xMin, yMin, width, height）")]
    public Rect bounds = new Rect(-8f, -4f, 16f, 8f);

    private FloatingCrossEnemyAttack meleeAttack;
    private FloatingCrossEnemyRangedAttack rangedAttack;

    private Vector2 currentVelocity;
    private Vector2 desiredVelocity;
    private Vector2 targetPoint;
    private bool hasTarget;

    /// <summary>当前速度（世界单位/秒）。</summary>
    public Vector2 CurrentVelocity => currentVelocity;
    /// <summary>当前速度大小（世界单位/秒）。</summary>
    public float CurrentSpeed => currentVelocity.magnitude;
    /// <summary>是否还有移动指令（有目标点、期望速度或惯性）。</summary>
    public bool IsMoving => hasTarget || desiredVelocity.sqrMagnitude > 0.000001f || currentVelocity.sqrMagnitude > 0.000001f;
    public bool HasTarget => hasTarget;
    /// <summary>当前是否因为攻击脚本正在播放而暂停普通移动。</summary>
    public bool IsPausedByAttack { get; private set; }

    void Awake()
    {
        meleeAttack = GetComponent<FloatingCrossEnemyAttack>();
        rangedAttack = GetComponent<FloatingCrossEnemyRangedAttack>();
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        bool attackPlaying = pauseDuringAttacks && AttackIsPlaying();
        IsPausedByAttack = attackPlaying;
        if (attackPlaying)
        {
            // 攻击脚本在控制根节点（例如冲锋会直接写 transform.position），
            // 普通移动必须完全让出控制权；速度清零，避免攻击结束时突然冲出去。
            currentVelocity = Vector2.zero;
            return;
        }

        Vector2 wanted;
        if (hasTarget)
        {
            Vector2 toTarget = targetPoint - (Vector2)transform.position;
            float distance = toTarget.magnitude;
            if (distance <= arriveRadius)
            {
                hasTarget = false;
                wanted = Vector2.zero;
            }
            else
            {
                wanted = toTarget / distance * maxSpeed;
            }
        }
        else
        {
            wanted = desiredVelocity;
        }

        if (wanted.sqrMagnitude > maxSpeed * maxSpeed)
            wanted = wanted.normalized * maxSpeed;

        float rate = wanted.sqrMagnitude >= currentVelocity.sqrMagnitude ? maxAcceleration : deceleration;
        currentVelocity = rate <= 0f
            ? wanted
            : Vector2.MoveTowards(currentVelocity, wanted, rate * dt);

        if (currentVelocity.sqrMagnitude > maxSpeed * maxSpeed)
            currentVelocity = currentVelocity.normalized * maxSpeed;

        Vector2 next = (Vector2)transform.position + currentVelocity * dt;
        if (useBounds)
        {
            float clampedX = Mathf.Clamp(next.x, bounds.xMin, bounds.xMax);
            float clampedY = Mathf.Clamp(next.y, bounds.yMin, bounds.yMax);
            if (!Mathf.Approximately(clampedX, next.x)) currentVelocity.x = 0f;
            if (!Mathf.Approximately(clampedY, next.y)) currentVelocity.y = 0f;
            next = new Vector2(clampedX, clampedY);
        }

        transform.position = new Vector3(next.x, next.y, transform.position.z);
    }

    // ==================== 对外接口 ====================

    /// <summary>
    /// 朝一个方向飞。direction 的长度表示该方向的强度（0..1），
    /// 实际速度不会超过 maxSpeed。传入零向量等于 Stop()。
    /// </summary>
    public void MoveInDirection(Vector2 direction)
    {
        hasTarget = false;
        desiredVelocity = Vector2.ClampMagnitude(direction, 1f) * maxSpeed;
    }

    /// <summary>
    /// 直接设置期望速度（世界单位/秒），会自动限制到 maxSpeed。
    /// 适合状态机自己计算“追踪 / 绕飞 / 后撤”的速度向量。
    /// </summary>
    public void SetDesiredVelocity(Vector2 velocity)
    {
        hasTarget = false;
        desiredVelocity = Vector2.ClampMagnitude(velocity, maxSpeed);
    }

    /// <summary>
    /// 持续飞向一个世界坐标点，进入 arriveRadius 后自动停下。
    /// 方向每帧按当前位置重新计算，所以目标在移动时也能跟上。
    /// </summary>
    public void MoveTo(Vector2 worldPoint)
    {
        targetPoint = worldPoint;
        hasTarget = true;
        desiredVelocity = Vector2.zero;
    }

    /// <summary>停止移动（按 deceleration 减速到 0）。</summary>
    public void Stop()
    {
        hasTarget = false;
        desiredVelocity = Vector2.zero;
    }

    /// <summary>立刻停止并清空速度（瞬移 / 重生 / 切换状态时使用）。</summary>
    public void StopImmediate()
    {
        hasTarget = false;
        desiredVelocity = Vector2.zero;
        currentVelocity = Vector2.zero;
    }

    /// <summary>攻击脚本当前是否正在播放。</summary>
    private bool AttackIsPlaying()
    {
        if (meleeAttack == null) meleeAttack = GetComponent<FloatingCrossEnemyAttack>();
        if (rangedAttack == null) rangedAttack = GetComponent<FloatingCrossEnemyRangedAttack>();

        bool melee = meleeAttack != null && meleeAttack.IsAttackPlaying;
        bool ranged = rangedAttack != null && rangedAttack.IsPlaying;
        return melee || ranged;
    }
}
