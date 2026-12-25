using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController : MonoBehaviour
{
    [Header("移动与跳跃设置")]
    public float moveSpeed = 5f;
    public float jumpForce = 7f;
    [Tooltip("长按跳跃键可持续上升的最长时间（秒）。松开早于此→立即截断下落；持续到此→重力自然减速到顶")]
    public float maxJumpHoldTime = 0.2f;

    [Header("按键设置（全部可在 Inspector 自定义）")]
    public KeyCode leftKey = KeyCode.A;       // 左移
    public KeyCode rightKey = KeyCode.D;      // 右移
    public KeyCode jumpKey = KeyCode.Space;   // 跳跃

    [Header("奔跑设置")]
    [Tooltip("奔跑速度倍率（地面按住冲刺键+方向键进入奔跑，两键都保持按住才维持）")]
    public float runSpeedMultiplier = 1.6f;
    private bool isRunning = false;
    /// <summary>是否处于奔跑状态（供 PlayerCombat 派生奔跑攻击 Element 5）</summary>
    public bool IsRunning => isRunning;

    private bool isGrounded; // 是否在地面
    /// <summary>是否在地面（供 PlayerCombat 进阶蓄力的 requireGrounded 判断）</summary>
    public bool IsGrounded => isGrounded;
    private bool jumpRequested; // 是否按下了跳跃键
    private bool hasDoubleJump; // 二段跳跃
    private bool isVariableJumping; // 变速跳跃维持中（按住跳跃键期间持续上升）
    private float jumpHoldTimer;   // 跳跃键已按住的时长

    [Header("冲刺设置")]
    public KeyCode dashKey = KeyCode.LeftShift; // 自由调整按键
    public float dashSpeed = 15f;               // 冲刺速度
    public float dashDuration = 0.2f;           // 冲刺持续时间
    public float dashCooldown = 1.0f;           // 冷却时间

    private bool isDashing = false;
    /// <summary>是否处于冲刺中（供 PlayerCombat 进阶蓄力检测中断判断）</summary>
    public bool IsDashing => isDashing;
    private float dashTimeCounter;
    private float cooldownCounter;
    private float originalGravityScale = 1f;   // 记录原始重力比例，冲刺后恢复

    [Header("地面检测设置")]
    public Transform groundCheck;
    public float groundCheckRadius = 0.1f;
    public LayerMask groundLayer;

    [Header("攻击手感")]
    [Range(0f, 1f)] public float attackGravityScale = 0.5f; // 攻击时重力比例（相对原始重力），越小越"飘"，手感更轻盈

    private Rigidbody2D rb;
    private PlayerCombat combat;

    void Start()
    {
        rb = GetComponent<Rigidbody2D>();
        combat = GetComponent<PlayerCombat>();
        originalGravityScale = rb.gravityScale;
    }

    void Update()
    {
        if (Input.GetKeyDown(dashKey))// 捕获冲刺
        {
            StartDash();
        }
        // 奔跑状态：地面 + 冲刺键与水平方向键同时按住；两键任一松开/离地/进阶蓄力占用即退出。
        // 攻击中不更新，保持出招前的状态（供奔跑攻击判定，并在收招后若键仍按住可无缝继续跑）
        if (combat == null || !combat.IsAttacking)
        {
            bool advBlocked = combat != null && combat.IsAdvRooted;
            isRunning = isGrounded && !isDashing && !advBlocked
                       && Input.GetKey(dashKey)
                       && Mathf.Abs(GetHorizontalInput()) > 0.01f;
        }
        if (groundCheck != null)// 地面检测
        {
            isGrounded = Physics2D.OverlapCircle(groundCheck.position, groundCheckRadius, groundLayer);
            if (isGrounded) { hasDoubleJump=true; }
        }
        else
        {
            isGrounded = false; // 未配置 groundCheck 时视为不在地面，避免无限跳跃
        }
        if (Input.GetKeyDown(jumpKey))// 捕获跳跃
        {
            // 进阶蓄力期间禁止跳跃（原地蓄力，锁定一切位移）
            if (combat == null || !combat.IsAdvRooted)
            {
                jumpRequested = true;
            }
        }

        if (isDashing)
        {
            dashTimeCounter -= Time.deltaTime;
            if (dashTimeCounter <= 0)
            {
                isDashing = false;
                rb.velocity = new Vector2(0, rb.velocity.y); // 冲刺结束，水平速度归零
                rb.gravityScale = originalGravityScale; // 恢复原始重力比例
            }
        }
        // 冷却时间倒计时
        if (cooldownCounter > 0)
        {
            cooldownCounter -= Time.deltaTime;
        }
    }

    void FixedUpdate()
    {
        // 统一管理重力，优先级：冲刺 > 攻击 > 正常（集中一处，避免多处写 gravityScale 互相覆盖）
        if (isDashing)
        {
            rb.gravityScale = 0.1f;
        }
        else if (combat != null && combat.IsAttacking)
        {
            rb.gravityScale = originalGravityScale * attackGravityScale;
        }
        else
        {
            rb.gravityScale = originalGravityScale;
        }

        // 水平移动 (直接赋值速度，保持移动稳定)
        // 进阶蓄力期间：水平速度强制清零，原地不动也不能转向
        // 攻击期间由 PlayerCombat 接管水平速度，同时锁定移动与转向
        if (!isDashing && combat != null && combat.IsAdvRooted)
        {
            rb.velocity = new Vector2(0f, rb.velocity.y);
        }
        else if (!isDashing && (combat == null || !combat.IsAttacking))
        {
            float horizontalInput = GetHorizontalInput();
            float speed = moveSpeed * (isRunning ? runSpeedMultiplier : 1f);
            rb.velocity = new Vector2(horizontalInput * speed, rb.velocity.y);

            // 根据水平输入翻转面朝方向（PlayerCombat 与冲刺均依赖 localScale.x）
            if (horizontalInput > 0 && transform.localScale.x < 0)
            {
                transform.localScale = new Vector3(1, transform.localScale.y, transform.localScale.z);
            }
            else if (horizontalInput < 0 && transform.localScale.x > 0)
            {
                transform.localScale = new Vector3(-1, transform.localScale.y, transform.localScale.z);
            }
        }

        //  处理跳跃 (在固定物理帧中执行)
        if (jumpRequested){
            if (isGrounded)
            {
                rb.velocity = new Vector2(rb.velocity.x, jumpForce);// 赋予向上的瞬时速度
                jumpRequested = false; // 执行后立刻重置标记
                hasDoubleJump=true; // 可以二段跳
                isVariableJumping = true; // 进入变速跳跃维持
                jumpHoldTimer = 0f;
            }
            else if (hasDoubleJump)// 二段跳
            {
                rb.velocity = new Vector2(rb.velocity.x, jumpForce);
                jumpRequested = false;
                hasDoubleJump = false;
                isVariableJumping = true;
                jumpHoldTimer = 0f;
            }
            else
            {
                jumpRequested = false;// 直接作废这次按键请求
            }
        }

        // 变速跳跃：按住期间维持上升速度，松开早→立即截断；到时→保留向上速度让重力自然减速到顶
        if (isVariableJumping)
        {
            if (Input.GetKey(jumpKey) && jumpHoldTimer < maxJumpHoldTime && rb.velocity.y > 0f)
            {
                rb.velocity = new Vector2(rb.velocity.x, jumpForce);
                jumpHoldTimer += Time.fixedDeltaTime;
            }
            else if (!Input.GetKey(jumpKey) && jumpHoldTimer < maxJumpHoldTime)
            {
                rb.velocity = new Vector2(rb.velocity.x, 0f); // 提前松开：截断
                isVariableJumping = false;
            }
            else
            {
                isVariableJumping = false; // 到时或已停上升：重力自然接管
            }
        }

    }

    void StartDash()
    {
        // 任何时候按冲刺都立刻冲刺（仅冷却中/正在冲刺/进阶蓄力组合占用时除外）。
        // 冲刺结束后若冲刺键+方向键仍按住，isRunning 的每帧状态计算会自动衔接奔跑（丝之歌手感）
        if (isDashing || cooldownCounter > 0) return;
        if (combat != null && combat.IsDashInputBlocked) return;

        isDashing = true;
        dashTimeCounter = dashDuration;
        cooldownCounter = dashCooldown;
        rb.gravityScale = 0.1f;

        // 决定冲刺方向：按着方向键就朝方向冲，没按就朝当前面朝的方向冲
        float h = GetHorizontalInput();
        float direction = transform.localScale.x >= 0 ? 1 : -1;
        if (h != 0)
        {
            direction = h;
        }

        // 赋予瞬间高速度
        rb.velocity = new Vector2(direction * dashSpeed, 0);
    }

    /// <summary>水平输入：右键+1，左键-1，都不按或同按=0</summary>
    private float GetHorizontalInput()
    {
        return (Input.GetKey(rightKey) ? 1f : 0f) - (Input.GetKey(leftKey) ? 1f : 0f);
    }

    // 调试用：在 Scene 视图中画出检测圈
    void OnDrawGizmosSelected()
    {
        if (groundCheck != null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(groundCheck.position, groundCheckRadius);
        }
    }
}