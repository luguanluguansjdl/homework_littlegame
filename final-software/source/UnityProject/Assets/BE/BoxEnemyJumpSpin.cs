using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// BoxEnemy「起跳接下砸」的完整动作（起跳前摇 + 第 ② 步 + 下砸前摇 + 最后一步）：
///   ① 起跳前摇：微微下蹲，身体微微倾斜，同时上方两个角回缩一点点；
///   ② 起跳 → 空中旋转 → 四角排成正方形，停在落点正上方；
///   ③ 下砸前摇：四角位置不动，只把朝向转回初始姿态（为收缩回长方体做准备）。
///   ④ 最后一步：极快收缩回长方体 → 快速下砸到地面 → 保持收缩状态不展开。
/// ③ 和 ④ 之间没有停顿；③ 结束时仍会触发 ReadyForSlam 事件（可挂特效/音效）。
///
/// 空中四角（脚本会实时把下面这些关系摆出来）：
///   · 四个角块的重心正好落在同一个正方形的四个顶点上；
///   · 四角相对身体的朝向 = 各自中立朝向 + cornerTwist（统一旋转角），
///     还可用 cornerExtraRotations 给四个角各自再加一点角度；
///   · 正方形可以相对身体整体旋转 squareRotation（重心位置和四角朝向一起转）。
/// 四个角都是 BoxEnemy 的角块三角形，重心 = 角块 Transform 的原点，
/// 所以这里说的“重心位置”就是 box.GetCorner(i).position。
///
/// 做法：
///   · 用 BoxEnemy 现有的公开接口（SetCornerOffset / SetCornerRotation / SetCornerPinned /
///     SetRigPose）摆姿势，不修改 BoxEnemy 本身；
///   · 攻击期间接管根节点：临时关掉 BoxEnemy 的重力与地面钳制，让根节点真的升到
///     落点正上方（碰撞体也跟着走）；
///   · ①、③ 两段前摇的时长都可以在 Inspector 里设置（anticipationTime / cornerResetTime）；
///   · ④ 的收缩/下砸时长分别是 collapseTime / slamTime，收缩会在下砸开始前完成；
///   · 播完停在落点地面上、保持长方体收缩状态；要重新看一遍就再按一次 testKey /
///     调用 Play()（会先重新展开再起跳）。
///
/// 命中判定：
///   · 跳起 / 滞空 / 收缩阶段：以根节点（身体中心）为圆心的圆形命中区，半径 jumpHitRadius；
///   · 下砸阶段：使用敌人自身的身体碰撞体积（BoxEnemy 在 Rig 上生成的 BoxCollider2D）；
///   · 两种判定都只对带 PlayerHealth 的玩家生效，同一玩家每次攻击最多受到一次伤害，
///     命中时触发 OnHitPlayer；preview 预览不会造成伤害。
///
/// 用法：把本组件挂到已经有 BoxEnemy 的物体上 → Play → 按 testKey（默认数字键 3），
/// 或者勾 previewScrub 拖 previewProgress 逐帧看。
/// </summary>
[RequireComponent(typeof(BoxEnemy))]
public class BoxEnemyJumpSpin : MonoBehaviour
{
    [Header("播放")]
    [Tooltip("调试按键；None = 不绑定，完全由外部调用 Play()")]
    public KeyCode testKey = KeyCode.Alpha3;

    [Tooltip("播放时在 Console 打一条时间轴（确认脚本真的重新编译、参数真的生效）")]
    public bool logTimeline = true;

    [Header("① 起跳前摇（下蹲 + 倾斜 + 上方两角回缩）")]
    [Tooltip("起跳前摇时长（秒）；0 = 跳过前摇")]
    [Min(0f)] public float anticipationTime = 0.16f;

    [Tooltip("下蹲：身体（根节点）往下沉多少（世界单位），两只脚保持贴地")]
    [Min(0f)] public float crouchDepth = 0.10f;

    [Tooltip("身体倾斜角（度）。正值 = 朝攻击方向倾斜；负值 = 向后仰")]
    public float anticipationLean = 5f;

    [Tooltip("上方两个角（左上、右上）沿机械臂方向回缩多少（世界单位）")]
    [Min(0f)] public float topCornerRetract = 0.06f;

    [Header("② 起跳 + 旋转")]
    [Tooltip("滞空高度：根节点相对起跳位置上升多少（世界单位）")]
    [Min(0.01f)] public float jumpHeight = 1.6f;

    [Tooltip("没有目标时，落点在起跳点前方多远（沿攻击方向，世界单位）；0 = 原地起跳")]
    public float landingForward = 0.6f;

    [Tooltip("从起跳到滞空点用多久（秒）")]
    [Min(0.01f)] public float jumpTime = 0.45f;

    [Tooltip("跳跃过程中整体旋转的角度（度，正 = 逆时针；360 = 转一整圈，结束时身体回正）")]
    public float spinAngle = 360f;

    [Header("跳起后四角 · 重心组成正方形")]
    [Tooltip("正方形半边长（身体局部/世界单位）。0 = 自动取中立展开时四角重心的平均外扩距离")]
    [Min(0f)] public float squareHalfSide = 0f;

    [Tooltip("整个正方形相对身体旋转的角度（度）：重心位置与四角朝向一起转")]
    public float squareRotation = 0f;

    [Tooltip("四个角相对各自中立朝向的统一旋转角（度，正 = 逆时针）。例如 90 = 每个角都转四分之一圈")]
    public float cornerTwist = 90f;

    [Tooltip("可选：四个角各自再额外转一点（左上, 右上, 左下, 右下，度），叠加在 cornerTwist 上")]
    public Vector4 cornerExtraRotations = Vector4.zero;

    [Header("③ 下砸前摇：四角复位朝向（位置不变）")]
    [Tooltip("旋转完成后，四角位置不动、朝向转回初始姿态用多久（秒）；0 = 立即复位")]
    [Min(0f)] public float cornerResetTime = 0.14f;

    [Header("④ 最后一步：收缩回长方体 + 快速下砸")]
    [Tooltip("收缩回长方体用多久（秒）；会在下砸开始前完成，建议比 slamTime 短")]
    [Min(0f)] public float collapseTime = 0.06f;

    [Tooltip("下砸到地面用多久（秒）；越短越快、越有力量感（下落用加速曲线）")]
    [Min(0.0001f)] public float slamTime = 0.10f;

    [Header("方向")]
    [Tooltip("true = 朝左（默认）；false = 朝右，只影响落点在起跳点哪一侧")]
    public bool attackLeft = true;

    [Header("目标 / 悬停追踪")]
    [Tooltip("可选追踪目标（通常由 AI 适配器设为玩家）。设置后：空中位置改为目标 X 轴正上方，悬停阶段沿 X 轴跟随目标")]
    public Transform target;
    [Tooltip("悬停阶段沿 X 轴跟随目标的最大速度（世界单位/秒）；0 = 不跟随")]
    [Min(0f)] public float hoverTrackSpeed = 2f;

    [Header("命中与伤害")]
    [Tooltip("跳起 / 下砸命中玩家时造成的伤害；0 = 不造成伤害")]
    [Min(0f)] public float attackDamage = 10f;
    [Tooltip("跳起过程中的圆形命中判定半径（世界单位）；<= 0 时自动取身体长边的一半")]
    [Min(0f)] public float jumpHitRadius = 0.75f;

    [Header("调参预览")]
    [Tooltip("Play 中勾上：把时间轴停在下面进度处，拖进度条逐帧看姿势")]
    public bool previewScrub = false;

    [Tooltip("预览进度：0 = 起跳前摇前（站立），1 = 下砸落地完成（保持收缩状态）")]
    [Range(0f, 1f)] public float previewProgress = 1f;

    [Tooltip("在 Scene 视图画出四角重心的目标正方形、落点、根节点轨迹")]
    public bool drawGizmos = true;

    // ==================== 内部数据 ====================

    private BoxEnemy box;
    private Coroutine routine;
    private Coroutine previewRoutine;
    private bool busy;
    private bool holding;
    private bool prepared;

    private bool savedUseGravity;
    private bool savedStandOnGround;
    private float savedDeployTime;
    private bool flagsSaved;

    private Vector2 rootStart;
    private Vector2 targetRoot;
    private Vector2 crouchRoot;
    private Vector2 slamRoot;
    private float groundY;
    private float landingGroundY;
    private float actualSquareHalfSide;
    private float crouchLean;

    private readonly Vector2[] baseLocal = new Vector2[4];
    private readonly Vector2[] squareLocal = new Vector2[4];
    private readonly Vector2[] crouchLocal = new Vector2[4];
    private readonly Vector2[] collapsedLocal = new Vector2[4];
    private readonly Vector2[] outwardLocal = new Vector2[4];
    private readonly Vector2[] dirLocal = new Vector2[4];
    private readonly float[] baseAngles = new float[4];
    private readonly float[] targetExtras = new float[4];
    private readonly float[] crouchExtra = new float[4];

    private static readonly Vector2[] signs =
    {
        new Vector2(-1f, 1f),   // 0 左上
        new Vector2(1f, 1f),    // 1 右上
        new Vector2(-1f, -1f),  // 2 左下
        new Vector2(1f, -1f)    // 3 右下
    };

    private readonly List<Collider2D> hitResults = new List<Collider2D>(16);
    private BoxCollider2D slamBodyCollider;
    private ContactFilter2D hitFilter;
    private readonly HashSet<PlayerHealth> damagedPlayers = new HashSet<PlayerHealth>();

    private float Dir => attackLeft ? -1f : 1f;

    /// <summary>是否正在播起跳动作。</summary>
    public bool IsPlaying => busy;
    /// <summary>是否已经停在落点正上方、四角已复位（等最后一步接手）。</summary>
    public bool IsHolding => holding;
    /// <summary>下砸前摇是否已经结束、可以立刻开始“收缩 + 下砸”。</summary>
    public bool IsReadyForSlam => holding;
    /// <summary>下砸前摇结束（四角复位完成）时触发；可用于挂特效/音效或外部联动（脚本随后立即自行收缩+下砸）。</summary>
    public event System.Action ReadyForSlam;
    /// <summary>本次跳起 / 下砸命中玩家时触发（同一玩家每次攻击最多一次）。</summary>
    public event System.Action<PlayerHealth> OnHitPlayer;

    /// <summary>整段（起跳前摇 + 起跳旋转 + 下砸前摇 + 收缩 + 下砸）的总时长（秒）。</summary>
    public float StepTime => Mathf.Max(0f, anticipationTime)
                             + Mathf.Max(0.0001f, jumpTime)
                             + Mathf.Max(0f, cornerResetTime)
                             + Mathf.Max(0f, collapseTime)
                             + Mathf.Max(0.0001f, slamTime);

    // ==================== 生命周期 ====================

    private void Awake()
    {
        box = GetComponent<BoxEnemy>();
        hitFilter = new ContactFilter2D();
        hitFilter.SetLayerMask(Physics2D.AllLayers);
        hitFilter.useTriggers = true;
    }

    private void Update()
    {
        if (previewScrub)
        {
            if (previewRoutine == null && !busy)
                previewRoutine = StartCoroutine(PreviewRoutine());
            return;
        }

        if (previewRoutine != null)
        {
            StopCoroutine(previewRoutine);
            previewRoutine = null;
            busy = false;
            holding = false;
            RestoreRig();
            return;
        }

        if (testKey != KeyCode.None && Input.GetKeyDown(testKey))
            Play();
    }

    private void OnDisable()
    {
        StopRoutines();
        busy = false;
        holding = false;
        if (box != null) RestoreRig();
    }

    // ==================== 对外 ====================

    /// <summary>
    /// 播放第 ② 步：起跳 + 旋转 + 四角变正方形，停在落点正上方。
    /// 播完会保持滞空姿势（不自动落下）；再次调用会先恢复重力让它落回地面再重新起跳。
    /// </summary>
    public void Play()
    {
        if (busy || previewScrub || previewRoutine != null) return;
        routine = StartCoroutine(PlayRoutine());
    }

    /// <summary>立刻中断/结束滞空，清掉姿势/钉住/旋转，把重力和地面钳制还回去。</summary>
    public void ResetPose()
    {
        StopRoutines();
        previewScrub = false;
        busy = false;
        holding = false;
        damagedPlayers.Clear();
        RestoreRig();
    }

    [ContextMenu("播放第②步（运行时）")]
    private void PlayMenu()
    {
        if (Application.isPlaying) Play();
    }

    [ContextMenu("重置姿势（运行时）")]
    private void ResetPoseMenu()
    {
        if (Application.isPlaying) ResetPose();
    }

    private void StopRoutines()
    {
        if (routine != null) { StopCoroutine(routine); routine = null; }
        if (previewRoutine != null) { StopCoroutine(previewRoutine); previewRoutine = null; }
    }

    // ==================== 播放 ====================

    private IEnumerator PlayRoutine()
    {
        busy = true;
        holding = false;
        prepared = false;
        damagedPlayers.Clear();
        RestoreRig();                    // 如果上次停在半空，这里先把重力还回去让它落下

        yield return PrepareRoutine();

        if (logTimeline)
        {
            Debug.Log($"[BoxEnemyJumpSpin] 起跳前摇 {anticipationTime:0.###}s（下蹲 {crouchDepth:0.###}，倾斜 {anticipationLean:0.###}°，" +
                      $"上角回缩 {topCornerRetract:0.###}）→ 起跳 {jumpTime:0.###}s（上升 {jumpHeight:0.###}，旋转 {spinAngle:0.###}°，" +
                      $"{(target != null ? "空中位置：目标正上方" : $"落点前方 {landingForward:0.###}")}，" +
                      $"悬停追踪 {hoverTrackSpeed:0.##}/s）→ 四角复位朝向 {cornerResetTime:0.###}s → " +
                      $"收缩 {collapseTime:0.###}s → 下砸 {slamTime:0.###}s；" +
                      $"四角重心正方形 半边长 {actualSquareHalfSide:0.###}，squareRotation={squareRotation:0.###}°，cornerTwist={cornerTwist:0.###}°", this);
        }

        // ① 起跳前摇
        float tAnt = Mathf.Max(0f, anticipationTime);
        if (tAnt > 0.0001f)
        {
            float t = 0f;
            while (t < tAnt)
            {
                t += Time.deltaTime;
                ApplyAnticipation(Mathf.Clamp01(t / tAnt));
                yield return null;
            }
        }
        ApplyAnticipation(1f);

        // 起跳瞬间再按玩家当前位置锁定一次空中 X，确保滞空点在玩家正上方；
        // 如果玩家在跳跃过程中继续移动，后面的悬停阶段会按 hoverTrackSpeed 慢慢追。
        if (target != null)
            targetRoot = new Vector2(target.position.x, targetRoot.y);

        // ② 起跳 + 旋转 + 四角排成正方形
        float tJump = Mathf.Max(0.0001f, jumpTime);
        {
            float t = 0f;
            while (t < tJump)
            {
                t += Time.deltaTime;
                ApplyJump(Mathf.Clamp01(t / tJump));
                CheckJumpCircleHit();
                yield return null;
            }
        }
        ApplyJump(1f);
        CheckJumpCircleHit();

        // ③ 下砸前摇：四角位置不变，只把朝向复位
        float tReset = Mathf.Max(0f, cornerResetTime);
        if (tReset > 0.0001f)
        {
            float t = 0f;
            while (t < tReset)
            {
                t += Time.deltaTime;
                TrackHoverX();
                ApplyCornerReset(Mathf.Clamp01(t / tReset));
                CheckJumpCircleHit();
                yield return null;
            }
        }
        TrackHoverX();
        ApplyCornerReset(1f);
        CheckJumpCircleHit();

        // ③ 结束 → 同一帧立刻可以接最后一步（不额外等待）
        holding = true;
        ReadyForSlam?.Invoke();

        // ④ 收缩回长方体：要快，并且在下砸前完成
        float tCollapse = Mathf.Max(0f, collapseTime);
        if (tCollapse > 0.0001f)
        {
            float t = 0f;
            while (t < tCollapse)
            {
                t += Time.deltaTime;
                TrackHoverX();
                ApplyCollapse(Mathf.Clamp01(t / tCollapse));
                CheckJumpCircleHit();
                yield return null;
            }
        }
        TrackHoverX();
        ApplyCollapse(1f);
        CheckJumpCircleHit();

        // 把 BoxEnemy 本身切到“未展开”状态（deployTime=0 立即生效，角块贴图同时换成接缝版）。
        // 当前四角已经在长方体角上，切换时位置不跳。
        box.deployTime = 0f;
        box.SetDeployed(false);

        // 悬停结束，按最终的 X 重新算下砸地面，砸向目标最后所在位置
        ComputeSlamRoot();

        // ④ 下砸：加速下落，直接砸到地面
        float tSlam = Mathf.Max(0.0001f, slamTime);
        {
            float t = 0f;
            while (t < tSlam)
            {
                t += Time.deltaTime;
                ApplySlam(Mathf.Clamp01(t / tSlam));
                CheckSlamVolumeHit();
                yield return null;
            }
        }
        ApplySlam(1f);
        CheckSlamVolumeHit();
        yield return null;

        RestoreRig();                    // 还回重力/地面钳制/移动控制；deployTime 还原，但保持收缩状态
        busy = false;
        holding = false;
        yield return null;
    }

    private IEnumerator PreviewRoutine()
    {
        busy = true;
        prepared = false;
        RestoreRig();
        yield return PrepareRoutine();

        while (previewScrub)
        {
            ApplyTimeline(previewProgress * StepTime);
            yield return null;
        }

        previewRoutine = null;
        busy = false;
        holding = false;
        RestoreRig();
    }

    // ==================== 准备 ====================

    private IEnumerator PrepareRoutine()
    {
        box.SetMovementLocked(true);
        box.SetWalking(false);
        while (box.IsStepping) yield return null;

        box.SetDeployed(true);
        while (!box.IsFullyDeployed) yield return null;
        yield return null;

        // 四角回到中立展开位置，并钉住（去掉 idle bob / 行走偏移），方便量出中立最低点
        box.ResetRigLean();
        box.ResetCornerRotations();
        for (int i = 0; i < 4; i++)
        {
            box.SetCornerPinned(i, true);
            box.SetCornerOffset(i, Vector2.zero);
        }
        yield return null;

        // 中立展开姿势下最低点（rig 局部 y）
        float lowest = float.PositiveInfinity;
        for (int i = 0; i < 4; i++)
        {
            Vector2 p = box.GetLowestCornerPointInRig(i);
            if (p.y < lowest) lowest = p.y;
        }
        if (float.IsPositiveInfinity(lowest)) lowest = -box.bodyHeight * 0.5f;

        groundY = ResolveGroundY();
        float standingY = groundY - lowest;

        // 等它真正落到地面（从空中/上一次滞留处回来时不会在半空起跳）
        float waited = 0f;
        while (box.transform.position.y > standingY + 0.05f && waited < 3f)
        {
            waited += Time.deltaTime;
            yield return null;
        }

        CaptureTargets();

        // 攻击期间接管根节点：关掉重力和地面钳制，避免“我摆世界姿势 / 它每帧抬根节点”打架
        if (!flagsSaved)
        {
            savedUseGravity = box.useGravity;
            savedStandOnGround = box.standOnGround;
            savedDeployTime = box.deployTime;
            flagsSaved = true;
        }
        box.useGravity = false;
        box.standOnGround = false;

        // 下砸命中判定使用敌人自身的身体碰撞盒（BoxEnemy 在 Rig 上生成的 BoxCollider2D）
        slamBodyCollider = box.GetComponentInChildren<BoxCollider2D>(true);

        prepared = true;
    }

    private void CaptureTargets()
    {
        rootStart = box.transform.position;
        float airX = target != null ? target.position.x : rootStart.x + Dir * landingForward;
        targetRoot = new Vector2(airX, rootStart.y + jumpHeight);

        ComputeBaseAngles();

        for (int i = 0; i < 4; i++)
        {
            baseLocal[i] = box.GetCornerBaseLocal(i);
            Vector2 outward = baseLocal[i] - box.GetCornerAnchorLocal(i);
            outwardLocal[i] = outward.sqrMagnitude > 1e-8f ? outward.normalized : Vector2.zero;
            // 完全展开时 baseLocal = 收缩位置 + 外法线 * deployDistance，反推收缩（长方体）位置
            collapsedLocal[i] = baseLocal[i] - dirLocal[i] * box.deployDistance;
        }

        if (squareHalfSide > 0f)
        {
            actualSquareHalfSide = squareHalfSide;
        }
        else
        {
            // 自动：取四角重心中立时 x、y 外扩距离的平均值（把长方形“扶正”成正方形）
            float ax = 0f, ay = 0f;
            for (int i = 0; i < 4; i++)
            {
                ax += Mathf.Abs(baseLocal[i].x);
                ay += Mathf.Abs(baseLocal[i].y);
            }
            actualSquareHalfSide = ((ax / 4f) + (ay / 4f)) * 0.5f;
        }

        for (int i = 0; i < 4; i++)
        {
            Vector2 s = signs[i];
            Vector2 squarePos = new Vector2(s.x * actualSquareHalfSide, s.y * actualSquareHalfSide);
            squareLocal[i] = Rot(squarePos, squareRotation);

            float perCorner = i == 0 ? cornerExtraRotations.x
                            : i == 1 ? cornerExtraRotations.y
                            : i == 2 ? cornerExtraRotations.z
                            : cornerExtraRotations.w;
            float targetAngle = baseAngles[i] + squareRotation + cornerTwist + perCorner;
            targetExtras[i] = Norm(targetAngle - baseAngles[i]);
        }

        ComputeCrouchPose();

        // 落点（下砸着地点）的地面高度，以及长方体收缩后贴地时的根节点位置
        ComputeSlamRoot();
    }

    /// <summary>按当前悬停 X 坐标重新计算下砸落点（地面高度可能随目标移动而变化）。</summary>
    private void ComputeSlamRoot()
    {
        landingGroundY = ResolveGroundYAt(targetRoot.x);
        float theta = spinAngle * Mathf.Deg2Rad;
        float halfExtentY = Mathf.Abs(Mathf.Sin(theta)) * box.bodyWidth * 0.5f
                          + Mathf.Abs(Mathf.Cos(theta)) * box.bodyHeight * 0.5f;
        slamRoot = new Vector2(targetRoot.x, landingGroundY + halfExtentY);
    }

    /// <summary>
    /// 悬停期间沿 X 轴缓慢跟随目标：每帧最多移动 hoverTrackSpeed * dt，
    /// 只改根节点的 X，Y 保持滞空高度。目标移动太快时敌人会滞后，这是有意的手感。
    /// </summary>
    private void TrackHoverX()
    {
        if (target == null || hoverTrackSpeed <= 0f) return;

        float newX = Mathf.MoveTowards(targetRoot.x, target.position.x, hoverTrackSpeed * Time.deltaTime);
        if (Mathf.Approximately(newX, targetRoot.x)) return;

        targetRoot = new Vector2(newX, targetRoot.y);
        SetRootPosition(targetRoot);
    }

    /// <summary>
    /// 起跳前摇的下蹲姿势：
    ///   · 根节点下沉 crouchDepth（身体蹲下），两只脚（下方两个角）在 rig 局部反向补偿，保持在原地贴地；
    ///   · rig 绕身体中心倾斜 anticipationLean（正值 = 朝攻击方向）；
    ///   · 上方两个角沿机械臂方向回缩 topCornerRetract；
    ///   · 脚保持世界朝向不变（额外旋转 -lean），上方两个角跟着身体一起倾斜。
    /// anticipationTime = 0 时前摇被跳过，起跳直接从中立姿势开始。
    /// </summary>
    private void ComputeCrouchPose()
    {
        if (anticipationTime <= 0.0001f)
        {
            crouchRoot = rootStart;
            crouchLean = 0f;
            for (int i = 0; i < 4; i++)
            {
                crouchLocal[i] = baseLocal[i];
                crouchExtra[i] = 0f;
            }
            return;
        }

        float drop = Mathf.Max(0f, crouchDepth);
        float lean = anticipationLean * (attackLeft ? 1f : -1f);
        crouchRoot = new Vector2(rootStart.x, rootStart.y - drop);
        crouchLean = lean;

        for (int i = 0; i < 4; i++)
        {
            if (i == 2 || i == 3)   // 下方两个角 = 脚，留在原地贴地
            {
                crouchLocal[i] = Rot(baseLocal[i] + new Vector2(0f, drop), -lean);
                crouchExtra[i] = -lean;
            }
            else                    // 上方两个角 = 手，沿机械臂方向回缩
            {
                crouchLocal[i] = baseLocal[i] - outwardLocal[i] * Mathf.Max(0f, topCornerRetract);
                crouchExtra[i] = 0f;
            }
        }
    }

    /// <summary>按 BoxEnemy.Build() 的公式算出每个角中立时的基础朝向（度）。</summary>
    private void ComputeBaseAngles()
    {
        float hw = box.bodyWidth * 0.5f;
        float hh = box.bodyHeight * 0.5f;
        float cx = Mathf.Clamp(box.cornerCutX, 0.02f, box.bodyWidth * 0.45f);
        float cy = Mathf.Clamp(box.cornerCutY, 0.02f, box.bodyHeight * 0.45f);

        for (int i = 0; i < 4; i++)
        {
            Vector2 s = signs[i];
            Vector2 corner = new Vector2(s.x * hw, s.y * hh);
            Vector2 a = new Vector2(s.x * (hw - cx), s.y * hh);
            Vector2 b = new Vector2(s.x * hw, s.y * (hh - cy));
            Vector2 mid = (a + b) * 0.5f;
            Vector2 u = (b - a).normalized;
            Vector2 v = new Vector2(-u.y, u.x);
            if (Vector2.Dot(v, corner - mid) < 0f) v = -v;

            dirLocal[i] = v;
            baseAngles[i] = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg - 90f;
        }
    }

    private float ResolveGroundY()
    {
        return ResolveGroundYAt(box.transform.position.x);
    }

    private float ResolveGroundYAt(float x)
    {
        Vector2 origin = new Vector2(x, box.transform.position.y + box.bodyHeight * 0.5f + 1f);
        return BoxEnemyGround.ResolveGroundY(box.transform, origin, box.groundMask, box.groundY);
    }

    // ==================== 摆姿势 ====================

    /// <summary>按整段时间轴摆姿势（秒）。</summary>
    private void ApplyTimeline(float t)
    {
        float tAnt = Mathf.Max(0f, anticipationTime);
        if (t < tAnt)
        {
            ApplyAnticipation(Mathf.Clamp01(t / Mathf.Max(tAnt, 1e-4f)));
            return;
        }

        float tJump = Mathf.Max(0.0001f, jumpTime);
        float tj = t - tAnt;
        if (tj < tJump)
        {
            ApplyJump(Mathf.Clamp01(tj / tJump));
            return;
        }

        float tReset = Mathf.Max(0f, cornerResetTime);
        float tr = tj - tJump;
        if (tr < tReset)
        {
            ApplyCornerReset(Mathf.Clamp01(tr / Mathf.Max(tReset, 1e-4f)));
            return;
        }
        if (tReset > 0.0001f)
            ApplyCornerReset(1f);

        float tc = Mathf.Max(0f, collapseTime);
        float tFinal = tr - tReset;
        if (tFinal < tc)
        {
            ApplyCollapse(Mathf.Clamp01(tFinal / Mathf.Max(tc, 1e-4f)));
            return;
        }

        float ts = Mathf.Max(0.0001f, slamTime);
        ApplySlam(Mathf.Clamp01((tFinal - tc) / ts));
    }

    /// <summary>p = 0 站立中立姿势，p = 1 下蹲完成。</summary>
    private void ApplyAnticipation(float p)
    {
        p = Mathf.Clamp01(p);
        float e = Smooth(p);
        float lean = crouchLean * e;
        float drop = Mathf.Max(0f, crouchDepth) * e;

        SetRootPosition(new Vector2(rootStart.x, rootStart.y - drop));
        box.SetRigPose(lean, Vector2.zero, Vector2.zero);

        for (int i = 0; i < 4; i++)
        {
            Vector2 targetLocal;
            float extra;
            if (i == 2 || i == 3)
            {
                // 脚：抵消身体下沉和 rig 倾斜，保持中立时的世界位置与贴地朝向
                targetLocal = Rot(baseLocal[i] + new Vector2(0f, drop), -lean);
                extra = -lean;
            }
            else
            {
                targetLocal = baseLocal[i] - outwardLocal[i] * (Mathf.Max(0f, topCornerRetract) * e);
                extra = 0f;
            }

            box.SetCornerOffset(i, targetLocal - baseLocal[i]);
            box.SetCornerRotation(i, extra);
        }
    }

    /// <summary>u = 0 刚离开下蹲姿势，u = 1 到达滞空点（四角已排成正方形）。</summary>
    private void ApplyJump(float u)
    {
        u = Mathf.Clamp01(u);

        // 根节点：起跳快、到顶时速度降到 0（缓出）
        float rootEase = 1f - (1f - u) * (1f - u);
        Vector2 root = Vector2.LerpUnclamped(crouchRoot, targetRoot, rootEase);
        SetRootPosition(root);

        // 整体旋转：缓入缓出，停在落点正上方时旋转速度也为 0
        float spinEase = Smooth(u);
        box.SetRigPose(Mathf.LerpUnclamped(crouchLean, spinAngle, spinEase), Vector2.zero, Vector2.zero);

        // 四角：从下蹲姿势 → 正方形顶点；同时带上相对身体的旋转
        float morphEase = Smooth(u);
        for (int i = 0; i < 4; i++)
        {
            Vector2 cornerPos = Vector2.LerpUnclamped(crouchLocal[i], squareLocal[i], morphEase);
            box.SetCornerOffset(i, cornerPos - baseLocal[i]);
            box.SetCornerRotation(i, Mathf.LerpUnclamped(crouchExtra[i], targetExtras[i], morphEase));
        }
    }

    /// <summary>q = 0 正方形 + 空中姿态，q = 1 四角位置不变、朝向转回初始姿态。</summary>
    private void ApplyCornerReset(float q)
    {
        q = Mathf.Clamp01(q);
        float e = Smooth(q);

        SetRootPosition(targetRoot);
        box.SetRigPose(spinAngle, Vector2.zero, Vector2.zero);

        for (int i = 0; i < 4; i++)
        {
            box.SetCornerOffset(i, squareLocal[i] - baseLocal[i]);
            box.SetCornerRotation(i, Mathf.LerpUnclamped(targetExtras[i], 0f, e));
        }
    }

    /// <summary>c = 0 四角在正方形顶点（朝向已复位），c = 1 四角贴回长方体角上。</summary>
    private void ApplyCollapse(float c)
    {
        c = Mathf.Clamp01(c);
        float e = Smooth(c);

        SetRootPosition(targetRoot);
        box.SetRigPose(spinAngle, Vector2.zero, Vector2.zero);

        for (int i = 0; i < 4; i++)
        {
            Vector2 cornerPos = Vector2.LerpUnclamped(squareLocal[i], collapsedLocal[i], e);
            box.SetCornerOffset(i, cornerPos - box.GetCornerBaseLocal(i));
            box.SetCornerRotation(i, 0f);
        }
    }

    /// <summary>s = 0 悬停在落点上方，s = 1 长方体砸到地面。下落用加速曲线。</summary>
    private void ApplySlam(float s)
    {
        s = Mathf.Clamp01(s);
        float e = s * s;                 // 起跳后下砸：前慢后快，砸地瞬间速度最快

        Vector2 root = Vector2.LerpUnclamped(targetRoot, slamRoot, e);
        SetRootPosition(root);
        box.SetRigPose(spinAngle, Vector2.zero, Vector2.zero);

        for (int i = 0; i < 4; i++)
        {
            box.SetCornerOffset(i, collapsedLocal[i] - box.GetCornerBaseLocal(i));
            box.SetCornerRotation(i, 0f);
        }
    }

    private void SetRootPosition(Vector2 root)
    {
        Vector3 pos = box.transform.position;
        box.transform.position = new Vector3(root.x, root.y, pos.z);
    }

    /// <summary>恢复默认姿态、钉住/旋转/偏移、移动锁，并把重力和地面钳制还回去。</summary>
    private void RestoreRig()
    {
        prepared = false;
        if (box == null) return;

        for (int i = 0; i < 4; i++)
        {
            box.SetCornerPinned(i, false);
            box.SetCornerOffset(i, Vector2.zero);
        }
        box.ClearCornerPins();
        box.ResetCornerRotations();
        box.ResetRigLean();
        box.SetMovementLocked(false);

        if (flagsSaved)
        {
            box.useGravity = savedUseGravity;
            box.standOnGround = savedStandOnGround;
            box.deployTime = savedDeployTime;
            flagsSaved = false;
        }
    }

    // ==================== 命中判定 ====================

    /// <summary>
    /// 跳起过程中的圆形命中判定：以根节点（身体中心）为圆心。
    /// 只在 Play 时调用；preview 预览不会造成伤害。
    /// </summary>
    private void CheckJumpCircleHit()
    {
        if (box == null || attackDamage <= 0f) return;

        float radius = jumpHitRadius > 0f
            ? jumpHitRadius
            : Mathf.Max(box.bodyWidth, box.bodyHeight) * 0.5f;

        hitResults.Clear();
        Physics2D.OverlapCircle((Vector2)box.transform.position, radius, hitFilter, hitResults);
        DamageOverlappingPlayers();
    }

    /// <summary>
    /// 下砸过程中的命中判定：使用敌人自身的身体碰撞体积。
    /// 用当前 Transform 的几何信息直接做 OverlapBox，而不是查询物理引擎里可能
    /// 还没同步的碰撞体位置，避免下砸很快时判定慢一帧。
    /// </summary>
    private void CheckSlamVolumeHit()
    {
        if (box == null || attackDamage <= 0f) return;

        Vector2 center = box.transform.position;
        Vector2 size = new Vector2(Mathf.Abs(box.bodyWidth), Mathf.Abs(box.bodyHeight));
        float angle = box.transform.eulerAngles.z + spinAngle;

        if (slamBodyCollider != null)
        {
            Transform t = slamBodyCollider.transform;
            center = t.TransformPoint(slamBodyCollider.offset);
            Vector3 scale = t.lossyScale;
            size = new Vector2(
                Mathf.Abs(slamBodyCollider.size.x * scale.x),
                Mathf.Abs(slamBodyCollider.size.y * scale.y));
            angle = t.eulerAngles.z;
        }

        hitResults.Clear();
        Physics2D.OverlapBox(center, size, angle, hitFilter, hitResults);
        DamageOverlappingPlayers();
    }

    private void DamageOverlappingPlayers()
    {
        for (int i = 0; i < hitResults.Count; i++)
        {
            PlayerHealth player = EnemyAttackDamage.FindPlayer(hitResults[i]);
            if (player == null) continue;
            if (!damagedPlayers.Add(player)) continue;

            player.TakeDamage(attackDamage, box.transform.position);
            OnHitPlayer?.Invoke(player);
        }
    }

    // ==================== 工具 ====================

    private static float Smooth(float t) => t * t * (3f - 2f * t);

    private static float Norm(float deg)
    {
        deg %= 360f;
        if (deg > 180f) deg -= 360f;
        if (deg <= -180f) deg += 360f;
        return deg;
    }

    private static Vector2 Rot(Vector2 v, float deg)
    {
        float r = deg * Mathf.Deg2Rad;
        float c = Mathf.Cos(r), s = Mathf.Sin(r);
        return new Vector2(c * v.x - s * v.y, s * v.x + c * v.y);
    }

    // ==================== Gizmo ====================

    private void OnDrawGizmosSelected()
    {
        if (!drawGizmos || !Application.isPlaying || !prepared || box == null) return;

        // 根节点轨迹：起跳点 → 滞空点
        Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.9f);
        Gizmos.DrawLine(rootStart, targetRoot);
        Gizmos.DrawWireSphere(targetRoot, 0.05f);

        // 地面上的落点
        Gizmos.color = new Color(1f, 0.35f, 0.35f, 0.9f);
        Gizmos.DrawWireSphere(new Vector3(slamRoot.x, landingGroundY, 0f), 0.06f);

        // 四角重心的目标正方形（已经把最终整体旋转 spinAngle 算进去）
        Vector3[] w = new Vector3[4];
        Gizmos.color = new Color(0.2f, 1f, 0.6f, 0.9f);
        for (int i = 0; i < 4; i++)
        {
            Vector2 p = Rot(squareLocal[i], spinAngle);
            w[i] = new Vector3(targetRoot.x + p.x, targetRoot.y + p.y, 0f);
            Gizmos.DrawSphere(w[i], 0.035f);
        }

        int[] order = { 0, 1, 3, 2, 0 };   // 左上 → 右上 → 右下 → 左下 → 左上
        for (int k = 0; k < 4; k++)
            Gizmos.DrawLine(w[order[k]], w[order[k + 1]]);
    }
}
