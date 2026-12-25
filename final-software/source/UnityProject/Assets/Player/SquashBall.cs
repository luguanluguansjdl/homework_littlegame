using System;
using UnityEngine;

/// <summary>
/// 挤压拉伸测试球 —— 单文件、零美术资源、挂上就能跑。
///
/// 用法：
///   1. 新建场景，Create Empty，把本脚本拖到该物体上
///   2. 按 Play：A/D 或 ←/→ 移动，空格跳跃（空中可再跳一次），Shift 冲刺，
///      J 攻击（按住 W/↑ 上劈；空中按住 S/↓ 下劈），按住 F 凝聚回血，R 复位
///   3. 如果下方 14 米内没有地面，脚本会自动生成一条测试地板（可在 Inspector 关掉）
///
/// 玩家相关脚本分工（都在 Assets/Player 下）：
///   · SquashBall：移动、跳跃、冲刺、贴墙滑行/蹬墙跳、受击击退、挤压视觉、镜头跟随；
///   · PlayerHealth：面具生命、无敌帧、灵魂数值；
///   · PlayerFocusHeal：按住回血键消耗灵魂回血（没有法术/技能）；
///   · PlayerNailAttack：骨钉前/上/下劈、命中回魂、空中下劈 Pogo；
///   · RibbonSlash：刀光视觉，由 PlayerNailAttack 调用并支持上/下劈旋转。
///
/// 设计要点（对应之前讨论的结论）：
///   · 渲染与碰撞彻底分离：碰撞体是固定的 BoxCollider2D，挤压只作用在子物体 "Visual" 上，
///     所以外观怎么压怎么拉，判定尺寸永远不变。
///   · 挤压由弹簧（速度积分）驱动，落地/起跳只施加冲量，自动产生"过冲 → 回弹 → 稳定"。
///   · 体积守恒 + 底部锚定：压扁时横向自动撑开，且脚底不会离地或陷进地板。
///   · 眼睛朝向来表达面朝方向，弥补"球没有朝向"的可读性问题。
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class SquashBall : MonoBehaviour
{
    [Header("外观")]
    [Tooltip("球的视觉半径（世界单位）")]
    public float radius = 0.5f;
    public Color bodyColor = new Color(0.93f, 0.95f, 1f, 1f);
    public Color eyeColor = new Color(0.10f, 0.11f, 0.16f, 1f);
    public bool showEyes = true;
    [Range(32, 256)] public int textureSize = 128;

    [Header("移动")]
    public KeyCode leftKey = KeyCode.A;
    public KeyCode rightKey = KeyCode.D;
    public KeyCode jumpKey = KeyCode.Space;
    public KeyCode dashKey = KeyCode.LeftShift;

    public float moveSpeed = 7f;
    public float groundAccel = 120f;
    public float airAccel = 60f;
    public float jumpForce = 10f;
    [Range(0.1f, 0.9f)] public float jumpCut = 0.45f;   // 松开跳跃键时上升速度保留比例
    public float coyoteTime = 0.10f;                     // 离开平台后仍可起跳的宽限
    public float jumpBufferTime = 0.10f;                 // 落地前提前按跳跃的缓冲
    public int maxAirJumps = 1;                          // 二段跳次数

    [Header("重力")]
    public float gravityRising = 1.7f;    // 上升阶段重力倍率（小 → 起跳更飘）
    public float gravityFalling = 2.6f;   // 下落阶段重力倍率（大 → 落地更脆）

    [Header("冲刺")]
    public float dashSpeed = 18f;
    public float dashDuration = 0.15f;
    public float dashCooldown = 0.55f;

    [Header("下劈 Pogo")]
    [Tooltip("下劈回弹后的极短保护：期间同时受到接触伤害也不会把向上的回弹速度覆盖掉")]
    [Min(0f)] public float pogoGraceTime = 0.08f;

    [Header("受击 / 无敌帧（空洞骑士式）")]
    [Tooltip("受击后失去控制的时间（秒）")]
    [Min(0f)] public float hurtLockTime = 0.20f;
    [Tooltip("受击时水平击退速度")]
    [Min(0f)] public float knockbackX = 7f;
    [Tooltip("受击时向上的弹起速度")]
    [Min(0f)] public float knockbackY = 4f;
    [Tooltip("无敌帧闪烁间隔（秒）")]
    [Min(0.01f)] public float invincibleFlashInterval = 0.08f;

    [Header("贴墙滑行 / 蹬墙跳")]
    [Tooltip("开启后可在空中贴墙滑行并蹬墙跳")]
    public bool enableWallSlide = true;
    [Tooltip("哪些碰撞体算墙；会自动忽略玩家自己和敌人角色")]
    public LayerMask wallMask = ~0;
    [Tooltip("贴墙滑行时的最大下落速度")]
    [Min(0f)] public float wallSlideSpeed = 2f;
    [Tooltip("蹬墙跳的水平速度")]
    [Min(0f)] public float wallJumpForceX = 8f;
    [Tooltip("蹬墙跳的向上速度")]
    [Min(0f)] public float wallJumpForceY = 10.5f;
    [Tooltip("蹬墙跳后强制保持离墙方向的时长（秒）")]
    [Min(0f)] public float wallJumpLockTime = 0.16f;
    [Tooltip("检测墙面用的探针厚度")]
    [Min(0.01f)] public float wallProbeThickness = 0.08f;

    [Header("联动（留空会自动用 GetComponent 查找）")]
    [SerializeField] private PlayerHealth health;
    [SerializeField] private PlayerFocusHeal focusHeal;

    [Header("挤压弹簧")]
    public float stiffness = 320f;        // 越大回弹越快
    public float damping = 20f;           // 越大越不晃（20 配合 320 是欠阻尼，有回弹）
    [Range(0.1f, 0.7f)] public float compressLimit = 0.45f;
    [Range(0.1f, 0.7f)] public float stretchLimit = 0.55f;
    [Tooltip("落地压缩：落地速度 × 该系数")]
    public float landSquash = 0.30f;
    [Tooltip("起跳拉长冲量")]
    public float jumpStretch = 3.0f;
    [Tooltip("空中按竖直速度轻微拉长")]
    public float airStretch = 0.016f;

    [Header("倾斜")]
    public float leanAngle = 13f;         // 移动时的最大倾角
    public float dashLean = 20f;          // 冲刺时额外前倾

    [Header("辅助")]
    public bool followCamera = true;
    public bool spawnGroundIfMissing = true;
    public LayerMask groundMask = ~0;

    // ---------- 运行时 ----------
    private Rigidbody2D rb;
    private Collider2D col;
    private Transform visual;
    private SpriteRenderer eyeLeft;
    private SpriteRenderer eyeRight;

    private readonly Collider2D[] overlapBuffer = new Collider2D[8];

    private float squash = 1f;      // 1 = 原始，<1 压扁，>1 拉长
    private float squashVel;        // 弹簧速度
    private float lean;             // 当前倾角（度）
    private float facing = 1f;

    private bool grounded;
    private bool isJumpRising;
    private float coyoteTimer;
    private float bufferTimer;
    private float dashTimer;
    private float dashCdTimer;
    private bool dashRequested;
    private int airJumpsUsed;
    private float lastAirVy;
    private Vector3 spawnPos;

    private float hurtTimer;
    private float knockbackDirX;
    private float pogoGraceTimer;
    private float wallJumpLockTimer;
    private float wallJumpDir;
    private SpriteRenderer[] visualRenderers;

    /// <summary>冲刺真正开始时触发，参数为冲刺方向（+1 右，-1 左）。供战斗统计使用。</summary>
    public event Action<float> OnDashStarted;

    /// <summary>当前面朝方向（+1 右，-1 左）。</summary>
    public float Facing => facing;
    /// <summary>是否站在地面上（每帧由 FixedUpdate 更新）。</summary>
    public bool IsGrounded => grounded;
    public bool IsDashing => dashTimer > 0f;

    // ==================== 初始化 ====================

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.gravityScale = gravityFalling;
        rb.freezeRotation = true;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

        // 碰撞体：只用它决定"站哪、撞哪"，和外观完全解耦
        col = GetComponent<Collider2D>();
        if (col == null)
        {
            var box = gameObject.AddComponent<BoxCollider2D>();
            float d = radius * 2f;
            box.size = new Vector2(d * 0.90f, d * 0.95f); // 略窄：视觉比碰撞体宽一点更宽容
            box.edgeRadius = radius * 0.30f;             // 圆角：贴着墙滑走，不挂边
            col = box;
        }

        // 根节点如果本来就有 SpriteRenderer，关掉它，避免和程序生成的球重复绘制
        var rootSr = GetComponent<SpriteRenderer>();
        if (rootSr != null) rootSr.enabled = false;

        BuildVisual();
        if (visual != null)
            visualRenderers = visual.GetComponentsInChildren<SpriteRenderer>(true);
        if (health == null) health = GetComponent<PlayerHealth>();
        if (focusHeal == null) focusHeal = GetComponent<PlayerFocusHeal>();
        spawnPos = transform.position;
    }

    void OnEnable()
    {
        if (health == null) health = GetComponent<PlayerHealth>();
        if (health != null) health.OnDamaged += HandleDamaged;
    }

    void OnDisable()
    {
        if (health != null) health.OnDamaged -= HandleDamaged;
    }

    void Start()
    {
        // 摄像机先对准球（否则球可能出生在画面外）
        var cam = Camera.main;
        if (followCamera && cam != null)
        {
            cam.transform.position = new Vector3(
                transform.position.x, transform.position.y + 1.2f, cam.transform.position.z);
        }

        if (spawnGroundIfMissing) TryCreateDemoGround();
    }

    void BuildVisual()
    {
        var go = new GameObject("Visual");
        go.transform.SetParent(transform, false);
        visual = go.transform;

        float diameter = radius * 2f;

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = MakeBallSprite(textureSize, bodyColor, diameter);
        sr.sortingOrder = 10;

        if (showEyes)
        {
            var eyeSprite = MakeDiscSprite(textureSize / 2, eyeColor, radius * 0.26f);
            eyeLeft = MakeEye("EyeL", eyeSprite, sr);
            eyeRight = MakeEye("EyeR", eyeSprite, sr);
        }
    }

    private SpriteRenderer MakeEye(string name, Sprite sprite, SpriteRenderer parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent.transform, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingOrder = 11;
        return sr;
    }

    // ==================== 输入 ====================

    void Update()
    {
        if (health != null && health.IsDead)
        {
            bufferTimer = 0f;
            dashRequested = false;
            return;
        }

        bool focusing = focusHeal != null && focusHeal.IsFocusing;
        if (focusing)
        {
            bufferTimer = 0f;
            dashRequested = false;
        }
        else
        {
            if (Input.GetKeyDown(jumpKey)) bufferTimer = jumpBufferTime;
            if (Input.GetKeyDown(dashKey)) dashRequested = true;
        }

        if (Input.GetKeyDown(KeyCode.R)) ResetBall();

        if (bufferTimer > 0f) bufferTimer -= Time.deltaTime;
    }

    private float ReadHorizontal()
    {
        float h = 0f;
        if (Input.GetKey(leftKey) || Input.GetKey(KeyCode.LeftArrow)) h -= 1f;
        if (Input.GetKey(rightKey) || Input.GetKey(KeyCode.RightArrow)) h += 1f;
        return h;
    }

    private bool JumpHeld()
    {
        return Input.GetKey(jumpKey) || Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow);
    }

    // ==================== 物理 ====================

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        if (pogoGraceTimer > 0f) pogoGraceTimer -= dt;

        if (health != null && health.IsDead)
        {
            dashTimer = 0f;
            dashRequested = false;
            bufferTimer = 0f;
            rb.gravityScale = gravityFalling;
            Vector2 deadVelocity = rb.velocity;
            deadVelocity.x = 0f;
            rb.velocity = deadVelocity;
            return;
        }

        UpdateGrounded();

        // 受击硬直：不读取移动/跳跃/冲刺输入，保留击退和重力
        if (hurtTimer > 0f)
        {
            hurtTimer -= dt;
            if (dashCdTimer > 0f) dashCdTimer -= dt;
            bufferTimer = 0f;
            dashRequested = false;
            dashTimer = 0f;
            rb.gravityScale = rb.velocity.y > 0f ? gravityRising : gravityFalling;
            return;
        }

        // 凝聚回血中：锁住水平速度、跳跃和冲刺，只保留重力
        if (focusHeal != null && focusHeal.IsFocusing)
        {
            if (dashCdTimer > 0f) dashCdTimer -= dt;
            bufferTimer = 0f;
            dashRequested = false;
            dashTimer = 0f;
            wallJumpLockTimer = 0f;
            Vector2 focusVelocity = rb.velocity;
            focusVelocity.x = 0f;
            rb.velocity = focusVelocity;
            rb.gravityScale = focusVelocity.y > 0f ? gravityRising : gravityFalling;
            return;
        }

        // —— 冲刺中：锁死重力，匀速平移 ——
        if (dashTimer > 0f)
        {
            dashTimer -= dt;
            rb.gravityScale = 0f;
            rb.velocity = new Vector2(facing * dashSpeed, 0f);

            if (dashTimer <= 0f)
            {
                rb.gravityScale = gravityFalling;
                Vector2 v = rb.velocity;
                v.x *= 0.5f; // 冲刺结束保留一半速度，避免急停
                rb.velocity = v;
            }
            return;
        }

        if (dashCdTimer > 0f) dashCdTimer -= dt;

        MoveAndJump(dt);
        TryStartDash();
    }

    private void UpdateGrounded()
    {
        bool was = grounded;
        grounded = CheckGrounded();

        if (grounded)
        {
            coyoteTimer = coyoteTime;
            airJumpsUsed = 0;

            if (!was)
            {
                // 落地：按落下的速度压缩
                float impact = Mathf.Max(0f, -lastAirVy);
                AddSquash(-Mathf.Clamp(impact * landSquash, 0.5f, 6f));
            }
            lastAirVy = 0f;
        }
        else
        {
            coyoteTimer -= Time.fixedDeltaTime;
            lastAirVy = rb.velocity.y;
        }
    }

    private bool CheckGrounded()
    {
        Bounds b = col.bounds;
        Vector2 feet = new Vector2(b.center.x, b.min.y + 0.02f);

        int n = Physics2D.OverlapCircleNonAlloc(feet, 0.10f, overlapBuffer, groundMask);
        for (int i = 0; i < n; i++)
        {
            Collider2D c = overlapBuffer[i];
            if (c == null || c == col) continue;
            if (c.transform.IsChildOf(transform)) continue;
            if (c.isTrigger) continue;
            if (IsCharacterCollider(c)) continue;
            return true;
        }
        return false;
    }

    private static bool IsCharacterCollider(Collider2D c)
    {
        if (c == null) return false;
        if (c.GetComponentInParent<PlayerHealth>() != null) return true;
        if (c.GetComponentInParent<BoxEnemy>() != null) return true;
        if (c.GetComponentInParent<FloatingCrossEnemy>() != null) return true;
        if (c.GetComponentInParent<EnemyDummy>() != null) return true;
        return false;
    }

    private int CheckWallContact()
    {
        if (!enableWallSlide || col == null) return 0;

        Bounds b = col.bounds;
        float probe = Mathf.Max(0.01f, wallProbeThickness);
        Vector2 size = new Vector2(probe, Mathf.Max(0.05f, b.size.y * 0.6f));
        Vector2 leftCenter = new Vector2(b.min.x - probe * 0.5f, b.center.y);
        Vector2 rightCenter = new Vector2(b.max.x + probe * 0.5f, b.center.y);

        bool left = HasSolidAt(leftCenter, size);
        bool right = HasSolidAt(rightCenter, size);
        if (!left && !right) return 0;

        float h = ReadHorizontal();
        if (h > 0.01f && right) return 1;
        if (h < -0.01f && left) return -1;
        if (right && !left) return 1;
        if (left && !right) return -1;
        return 0;
    }

    private bool HasSolidAt(Vector2 center, Vector2 size)
    {
        int n = Physics2D.OverlapBoxNonAlloc(center, size, 0f, overlapBuffer, wallMask);
        for (int i = 0; i < n; i++)
        {
            Collider2D c = overlapBuffer[i];
            if (c == null || c == col) continue;
            if (c.transform.IsChildOf(transform)) continue;
            if (c.isTrigger) continue;
            if (IsCharacterCollider(c)) continue;
            return true;
        }
        return false;
    }

    private void MoveAndJump(float dt)
    {
        Vector2 v = rb.velocity;
        float h = ReadHorizontal();

        if (Mathf.Abs(h) > 0.01f) facing = Mathf.Sign(h);

        int wallDir = (!grounded && enableWallSlide) ? CheckWallContact() : 0;
        bool pressingWall = wallDir != 0 && Mathf.Abs(h) > 0.01f && Mathf.Sign(h) == wallDir;

        // 水平移动：加速度逼近目标速度，比直接赋值更有重量感
        float targetX;
        if (wallJumpLockTimer > 0f)
        {
            wallJumpLockTimer -= dt;
            targetX = wallJumpDir * moveSpeed;
        }
        else
        {
            targetX = h * moveSpeed;
        }

        float a = grounded ? groundAccel : airAccel;
        v.x = Mathf.MoveTowards(v.x, targetX, a * dt);

        // 跳跃（带缓冲 + 土狼时间 + 蹬墙跳 + 二段跳）
        if (bufferTimer > 0f)
        {
            if (grounded || coyoteTimer > 0f)
            {
                v.y = jumpForce;
                bufferTimer = 0f;
                coyoteTimer = 0f;
                grounded = false;
                airJumpsUsed = 0;
                isJumpRising = true;
                wallJumpLockTimer = 0f;
                AddSquash(jumpStretch);
            }
            else if (wallDir != 0)
            {
                // 蹬墙跳：向离墙方向弹开，并短暂锁定输入，避免立刻被拉回墙上
                v.y = wallJumpForceY;
                v.x = -wallDir * wallJumpForceX;
                bufferTimer = 0f;
                coyoteTimer = 0f;
                grounded = false;
                airJumpsUsed = 0;
                isJumpRising = true;
                wallJumpDir = -wallDir;
                wallJumpLockTimer = wallJumpLockTime;
                AddSquash(jumpStretch * 1.1f);
            }
            else if (airJumpsUsed < maxAirJumps)
            {
                airJumpsUsed++;
                v.y = jumpForce * 0.9f;
                bufferTimer = 0f;
                isJumpRising = true;
                AddSquash(jumpStretch * 1.15f); // 二段跳拉得更狠一点
            }
        }

        // 贴墙滑行：朝墙按住且正在下落时，限制最大下落速度
        if (!grounded && wallDir != 0 && pressingWall && v.y < -wallSlideSpeed)
            v.y = -wallSlideSpeed;

        // 松开按键 → 截断上升（可变跳跃高度）
        if (isJumpRising && v.y > 0f && !JumpHeld())
        {
            v.y *= jumpCut;
            isJumpRising = false;
        }
        if (v.y <= 0f) isJumpRising = false;

        rb.velocity = v;

        // 上升轻、下落重：这是"手感"里最便宜也最有效的一档
        rb.gravityScale = v.y > 0f ? gravityRising : gravityFalling;
    }

    private void TryStartDash()
    {
        if (!dashRequested) return;
        dashRequested = false;

        if (dashTimer > 0f || dashCdTimer > 0f) return;

        float h = ReadHorizontal();
        if (Mathf.Abs(h) > 0.01f) facing = Mathf.Sign(h);

        dashTimer = dashDuration;
        dashCdTimer = dashCooldown;
        wallJumpLockTimer = 0f;
        rb.gravityScale = 0f;
        rb.velocity = new Vector2(facing * dashSpeed, 0f);

        AddSquash(-1.8f); // 压扁 = 体积守恒下变宽，配合前倾读作"前扑"
        OnDashStarted?.Invoke(facing);
    }

    // ==================== 外观（每帧） ====================

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        UpdateSquash(dt);

        float sy = squash;
        float sx = 1f / Mathf.Sqrt(sy); // 体积守恒：压扁就横向撑开

        // 倾斜：移动时朝运动方向倾，冲刺时更狠（Unity 里正值是逆时针，所以取负）
        float targetLean = -Mathf.Clamp(rb.velocity.x / Mathf.Max(0.01f, moveSpeed), -1.2f, 1.2f) * leanAngle;
        if (dashTimer > 0f) targetLean = -facing * dashLean;
        lean = Mathf.Lerp(lean, targetLean, 1f - Mathf.Exp(-16f * dt));

        visual.localScale = new Vector3(sx, sy, 1f);
        // 以"脚底"为锚压缩：否则球会被压得悬空
        visual.localPosition = new Vector3(0f, -(1f - sy) * radius, 0f);
        visual.localRotation = Quaternion.Euler(0f, 0f, lean);

        if (showEyes && eyeLeft != null)
        {
            const float sep = 0.15f;
            eyeLeft.transform.localPosition = new Vector3(facing * 0.06f - sep, 0.11f, 0f);
            eyeRight.transform.localPosition = new Vector3(facing * 0.06f + sep, 0.11f, 0f);
        }

        UpdateInvincibleFlash();
        FollowCamera(dt);
    }

    /// <summary>弹簧积分：冲量只改速度，位置由弹簧自己收敛，所以永远有余韵。</summary>
    private void UpdateSquash(float dt)
    {
        float rest = 1f;
        if (!grounded)
        {
            // 空中：按竖直速度轻微拉长，读作"被速度拽长"
            rest = 1f + Mathf.Clamp(rb.velocity.y * airStretch, -0.10f, 0.18f);
        }

        float accel = -stiffness * (squash - rest) - damping * squashVel;
        squashVel += accel * dt;
        squash += squashVel * dt;
        squash = Mathf.Clamp(squash, 1f - compressLimit, 1f + stretchLimit);
    }

    private void AddSquash(float impulse)
    {
        squashVel += impulse;
    }

    private void UpdateInvincibleFlash()
    {
        if (visualRenderers == null || visualRenderers.Length == 0) return;

        bool invincible = health != null && health.IsInvincible && !health.IsDead;
        bool visible = true;
        if (invincible)
            visible = ((int)(Time.time / Mathf.Max(0.01f, invincibleFlashInterval)) & 1) == 0;

        for (int i = 0; i < visualRenderers.Length; i++)
        {
            SpriteRenderer sr = visualRenderers[i];
            if (sr != null && sr.enabled != visible)
                sr.enabled = visible;
        }
    }

    private void FollowCamera(float dt)
    {
        if (!followCamera) return;
        var cam = Camera.main;
        if (cam == null) return;

        Vector3 target = new Vector3(transform.position.x, transform.position.y + 1.2f, cam.transform.position.z);
        cam.transform.position = Vector3.Lerp(cam.transform.position, target, 1f - Mathf.Exp(-6f * dt));
    }

    private void ResetBall()
    {
        rb.velocity = Vector2.zero;
        rb.angularVelocity = 0f;
        transform.position = spawnPos;
        squash = 1f;
        squashVel = 0f;
        Debug.Log("[SquashBall] 已复位");
    }

    /// <summary>空中下劈命中敌人时由 PlayerNailAttack 调用：把人弹起来，并刷新二段跳/冲刺。</summary>
    public void PogoBounce(float bounceSpeed)
    {
        Vector2 v = rb.velocity;
        v.y = Mathf.Max(v.y, Mathf.Max(0f, bounceSpeed));
        rb.velocity = v;

        pogoGraceTimer = Mathf.Max(0f, pogoGraceTime);
        dashTimer = 0f;
        dashCdTimer = 0f;
        wallJumpLockTimer = 0f;
        airJumpsUsed = 0;
        isJumpRising = false;
        rb.gravityScale = gravityRising;
        AddSquash(jumpStretch * 0.8f);
    }

    /// <summary>受击事件：取消冲刺/蓄力状态，向远离伤害来源的方向击退，并进入短暂硬直。</summary>
    private void HandleDamaged(Vector2 awayDirection, float damage)
    {
        if (rb == null) return;

        float preservedUpward = rb.velocity.y;

        dashTimer = 0f;
        dashRequested = false;
        bufferTimer = 0f;
        wallJumpLockTimer = 0f;
        isJumpRising = false;

        float dirX = Mathf.Abs(awayDirection.x) > 0.01f ? Mathf.Sign(awayDirection.x) : -facing;
        knockbackDirX = dirX;
        hurtTimer = Mathf.Max(0f, hurtLockTime);

        rb.gravityScale = gravityRising;
        rb.velocity = new Vector2(
            knockbackDirX * Mathf.Max(0f, knockbackX),
            Mathf.Max(0f, knockbackY));
        if (pogoGraceTimer > 0f)
        {
            // 刚用下劈命中敌人并弹起时，不让同一帧/下一帧的接触伤害把回弹压回去
            Vector2 bounceVelocity = rb.velocity;
            bounceVelocity.y = Mathf.Max(bounceVelocity.y, preservedUpward);
            rb.velocity = bounceVelocity;
        }
        AddSquash(-2.5f);
    }

    // ==================== 程序化贴图（不需要任何美术资源） ====================

    /// <summary>软边圆球：径向明暗 + 左上高光，避免纯色椭圆看起来像煎饼。</summary>
    private Sprite MakeBallSprite(int size, Color tint, float worldDiameter)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(u * u + v * v);

                // 边缘 1 像素抗锯齿
                float alpha = Mathf.Clamp01((1f - d) * size * 0.5f + 0.5f);
                if (alpha <= 0f)
                {
                    px[y * size + x] = new Color32(0, 0, 0, 0);
                    continue;
                }

                float ao = Mathf.Clamp01(1.10f - 0.60f * d);                       // 中心亮、边缘暗
                float hx = u + 0.34f, hy = v - 0.36f;
                float highlight = Mathf.Clamp01(1f - Mathf.Sqrt(hx * hx + hy * hy) * 2.6f);

                float k = Mathf.Clamp01(0.72f + 0.30f * ao + 0.30f * highlight);
                Color c = tint * k;
                c.a = tint.a * alpha;
                px[y * size + x] = c;
            }
        }

        tex.SetPixels32(px);
        tex.Apply(false, false);

        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size / worldDiameter);
    }

    /// <summary>纯色圆片（眼睛用）。</summary>
    private Sprite MakeDiscSprite(int size, Color color, float worldDiameter)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(u * u + v * v);
                float alpha = Mathf.Clamp01((1f - d) * size * 0.5f + 0.5f);

                Color c = color;
                c.a = color.a * alpha;
                px[y * size + x] = c;
            }
        }

        tex.SetPixels32(px);
        tex.Apply(false, false);

        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size / worldDiameter);
    }

    // ==================== 场景兜底 ====================

    private void TryCreateDemoGround()
    {
        // 从球下方一点开始向下探测，避免射线一开始就打到自己身上
        Vector2 origin = (Vector2)transform.position + Vector2.down * (radius + 0.05f);
        RaycastHit2D hit = Physics2D.Raycast(origin, Vector2.down, 14f, groundMask);
        if (hit.collider != null) return;

        var go = new GameObject("DemoGround");
        go.transform.position = new Vector3(transform.position.x, transform.position.y - 3.5f, 0f);
        go.transform.localScale = new Vector3(30f, 1f, 1f);

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = MakeSolidSprite();
        sr.color = new Color(0.24f, 0.26f, 0.31f, 1f);
        sr.sortingOrder = -10;

        go.AddComponent<BoxCollider2D>();

        Debug.Log("[SquashBall] 下方没有检测到地面，已自动生成一条 30x1 的测试地板（可在 Inspector 关闭）。");
    }

    private Sprite MakeSolidSprite()
    {
        var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        tex.SetPixel(0, 0, Color.white);
        tex.Apply(false, false);
        return Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
    }
}
