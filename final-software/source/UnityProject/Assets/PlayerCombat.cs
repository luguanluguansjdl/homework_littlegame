using UnityEngine;
using System.Collections.Generic;

// 确保该脚本挂载的物体上必须有 Animator 和 Rigidbody2D
[RequireComponent(typeof(Animator)), RequireComponent(typeof(Rigidbody2D))]
public class PlayerCombat : MonoBehaviour
{
    [Header("武器系统")]
    // TODO: 实现武器切换，通过 alt+W / alt+S 在剑与其他武器间切换
    public Weapon[] weapons;           // 可用武器列表（0 号默认为剑）
    public int currentWeaponIndex = 0; // 当前武器索引

    [Header("攻击判定")]
    public LayerMask enemyLayer;       // 敌人所在 Layer，攻击判定只检测该层

    [Header("按键设置")]
    public KeyCode attackKey = KeyCode.J;         // 攻击键：点按=普攻，长按=蓄力重击
    public KeyCode comboCancelKey = KeyCode.None; // 连招决策窗口内按下此键立即结束连招（None = 不启用）
    public KeyCode upKey = KeyCode.W;             // 上劈方向键（地面/空中均可）
    public KeyCode downKey = KeyCode.S;           // 下劈方向键（仅空中=下劈；地面长按=进阶蓄力）

    [Header("普攻/重击区分（共用攻击键）")]
    [Tooltip("按住攻击键达到该时长进入蓄力状态（IsCharging 变为 true）")]
    public float chargeEnterTime = 0.3f;
    [Tooltip("按住攻击键达到该时长后松开 = 重击；未达到 = 普攻（重击槽为空时始终降级为普攻）")]
    public float heavyChargeTime = 0.8f;
    [Tooltip("已进入蓄力但未达重击阈值就松开：本次普攻的伤害倍率强化（固定值，1 = 不强化）")]
    public float chargedLightMultiplier = 1.5f;

    [Header("进阶蓄力（地面长按下键）")]
    [Tooltip("地面长按下键多久进入进阶蓄力状态")]
    public float advEnterTime = 0.3f;
    [Tooltip("进入蓄力后继续按住多久才算蓄满；蓄满后按 攻击/跳跃/冲刺 键释放对应三招")]
    public float advFullChargeTime = 1f;
    [Tooltip("蓄力取消（未满松开，或蓄满后直接松开下键）后的原地硬直时间")]
    public float advCancelLockTime = 0.3f;

    [Header("战斗手感")]
    [Tooltip("地面奔跑中攻击：攻击前水平速度保留的比例（0=急停，1=不减速）。仅地面生效；moveDelta 显式配置的位移不受影响")]
    [Range(0f, 1f)] public float groundAttackInertiaScale = 0.3f;

    // 连招执行状态：当前技能 + 技能内段索引（连招分支只在同一技能内跳转）
    private bool isAttacking = false;
    /// <summary>是否处于攻击动作中（供 PlayerController 门控移动与转向）</summary>
    public bool IsAttacking => isAttacking;
    private Skill currentSkill = null;
    private int currentStepIndex = -1;
    private float moveTimer = 0f;       // 当前段已进行时间
    private bool windowOpen = false;    // 决策窗口是否已开启

    // 攻击键蓄力状态（普攻/重击）
    private bool attackKeyHeld = false;
    private float attackPressTime = 0f;
    private float lastChargeDuration = 0f;
    /// <summary>最近一次重击的实际蓄力时长（秒）</summary>
    public float LastChargeDuration => lastChargeDuration;
    /// <summary>是否处于重击蓄力状态（按住攻击键达到 chargeEnterTime；供表现层使用）</summary>
    public bool IsCharging => attackKeyHeld && !isAttacking && Time.time - attackPressTime >= chargeEnterTime;
    private float currentDamageBoost = 1f; // 本次攻击的临时伤害加成（蓄力强化普攻用）

    // 进阶蓄力状态机：检测中 → 蓄力中 →（释放三招 或 取消+硬直）
    private bool advDetecting = false;   // 下键按住中，正在累积 enterTime（此阶段松开=什么都没发生）
    private bool advCharging = false;    // 已进入蓄力（锁定全部移动；蓄满后按键选招）
    private bool advLocking = false;     // 取消后的原地硬直
    private float advDownStartTime = 0f; // 下键本次开始按住的时刻
    private float advChargeStartTime = 0f;
    private float advLockTimer = 0f;
    /// <summary>是否处于"扎根"状态（蓄力中 或 取消硬直中）：锁定移动/跳跃/转向/冲刺</summary>
    public bool IsAdvRooted => advCharging || advLocking;
    /// <summary>冲刺输入是否被屏蔽（与扎根同步；检测阶段不屏蔽，长按下键时仍可冲刺并中断检测）</summary>
    public bool IsDashInputBlocked => IsAdvRooted;

    // 组件引用
    private Animator animator;
    private Rigidbody2D rb;
    private PlayerController controller;
    // 多边形查询工具：动态创建的隐藏 PolygonCollider2D，每次攻击时设置顶点+位置后查询重叠
    private PolygonCollider2D hitboxTool;

    /// <summary>当前武器（越界/未配置时返回 null）</summary>
    private Weapon CurrentWeapon
    {
        get
        {
            if (weapons == null || weapons.Length == 0) return null;
            if (currentWeaponIndex < 0 || currentWeaponIndex >= weapons.Length) return null;
            return weapons[currentWeaponIndex];
        }
    }

    void Awake()
    {
        animator = GetComponent<Animator>();
        rb = GetComponent<Rigidbody2D>();
        controller = GetComponent<PlayerController>();

        if (CurrentWeapon == null)
        {
            Debug.LogWarning("[PlayerCombat] weapons 未配置，攻击功能不可用。请在 Inspector 中配置至少一把武器及其槽位技能。");
        }

        // 创建一个隐藏子物体作为多边形查询工具（与角色绑定，Player 销毁时自动清理）
        GameObject toolObj = new GameObject("HitboxQueryTool");
        toolObj.transform.SetParent(transform, false);
        hitboxTool = toolObj.AddComponent<PolygonCollider2D>();
        hitboxTool.isTrigger = true; // 不参与物理响应
        hitboxTool.enabled = false;  // OverlapCollider 是即时几何查询，无需 enabled
    }

    void Update()
    {
        if (isAttacking)
        {
            UpdateCombo();
            return;
        }

        // 取消硬直倒计时（期间屏蔽一切攻击输入）
        if (advLocking)
        {
            advLockTimer -= Time.deltaTime;
            if (advLockTimer <= 0f) advLocking = false;
            return;
        }

        // 进阶蓄力优先处理；蓄力期间屏蔽攻击键的普攻/重击输入
        UpdateAdvancedCharge();
        if (!advDetecting && !advCharging)
        {
            UpdateAttackKeyInput();
        }
    }

    void FixedUpdate()
    {
        // 攻击位移（下劈下坠、突刺前冲等）：x 随面朝翻转；moveDelta 为 0 时该轴不干预，保留重力/惯性
        AttackStep step = CurrentStep;
        if (step == null) return;
        Vector2 moveDelta = step.moveDelta;
        float facingDir = transform.localScale.x >= 0 ? 1 : -1;
        float vx = moveDelta.x != 0f ? moveDelta.x * facingDir : rb.velocity.x;
        float vy = moveDelta.y != 0f ? moveDelta.y : rb.velocity.y;
        rb.velocity = new Vector2(vx, vy);
    }

    /// <summary>当前正在执行的攻击段（无则 null）</summary>
    private AttackStep CurrentStep
    {
        get
        {
            if (!isAttacking || currentSkill == null || currentSkill.steps == null) return null;
            if (currentStepIndex < 0 || currentStepIndex >= currentSkill.steps.Length) return null;
            return currentSkill.steps[currentStepIndex];
        }
    }

    private bool IsPlayerGrounded()
    {
        return controller == null || controller.IsGrounded;
    }

    // ============================== 进阶蓄力 ==============================

    /// <summary>
    /// 进阶蓄力状态机（地面长按下键）：
    /// 检测中：地面按住下键累积 advEnterTime，期间松开/离地/冲刺 → 作废（无硬直）；
    /// 蓄力中：锁定移动；未满 advFullChargeTime 松开下键 = 取消+硬直；
    ///         蓄满后直接松开下键 = 取消+硬直；蓄满按住下键时按 攻/跳/冲 = 释放对应三招。
    /// </summary>
    private void UpdateAdvancedCharge()
    {
        // —— 蓄力中 ——
        if (advCharging)
        {
            // 蓄满后三选一（必须仍按住下键）
            if (Time.time - advChargeStartTime >= advFullChargeTime)
            {
                AttackSlot? slot = null;
                if (Input.GetKeyDown(attackKey)) slot = AttackSlot.AdvAttack;
                else if (controller != null && Input.GetKeyDown(controller.jumpKey)) slot = AttackSlot.AdvJump;
                else if (controller != null && Input.GetKeyDown(controller.dashKey)) slot = AttackSlot.AdvDashAttack;

                if (slot.HasValue)
                {
                    ResetAdvState(); // 先复位再触发，保证不残留站桩
                    TriggerSlot(slot.Value);
                    return;
                }
            }

            // 任何时刻松开下键 = 取消（蓄满后直接松开也算取消）
            if (Input.GetKeyUp(downKey))
            {
                bool full = Time.time - advChargeStartTime >= advFullChargeTime;
                ResetAdvState();
                BeginAdvLock(full ? "蓄力已满但直接松开" : "蓄力不足");
            }
            return;
        }

        // —— 检测中 / 开始检测 ——
        bool groundDown = IsPlayerGrounded()
                          && Input.GetKey(downKey)
                          && (controller == null || !controller.IsDashing);
        if (!groundDown)
        {
            advDetecting = false; // 条件中断：松开/离地/冲刺，检测作废（进入蓄力前的松开无硬直）
            return;
        }

        if (!advDetecting)
        {
            advDetecting = true;
            advDownStartTime = Time.time;
        }
        else if (Time.time - advDownStartTime >= advEnterTime)
        {
            advDetecting = false;
            advCharging = true;
            advChargeStartTime = Time.time;
            Debug.Log($"[PlayerCombat] 进入进阶蓄力，维持 {advFullChargeTime:F1}s 后按 攻击/跳跃/冲刺 释放");
        }
    }

    /// <summary>取消后进入原地硬直</summary>
    private void BeginAdvLock(string reason)
    {
        advLocking = true;
        advLockTimer = advCancelLockTime;
        Debug.Log($"[PlayerCombat] 进阶蓄力取消（{reason}），原地硬直 {advCancelLockTime:F1}s");
    }

    /// <summary>复位进阶蓄力状态（释放/中断都走这里）</summary>
    private void ResetAdvState()
    {
        advDetecting = false;
        advCharging = false;
    }

    // ============================== 普攻/重击/方向劈砍 ==============================

    /// <summary>
    /// 攻击键输入：按住方向键时按下 = 方向劈砍（立即触发，不蓄力）；
    /// 奔跑中按下 = 奔跑攻击；否则按下开始计时，松开时按蓄力时长分流普攻/强化普攻/重击。
    /// </summary>
    private void UpdateAttackKeyInput()
    {
        if (Input.GetKeyDown(attackKey))
        {
            // 下劈：必须在空中（地面长按下键属于进阶蓄力）；上劈：地面/空中均可
            if (Input.GetKey(downKey) && !IsPlayerGrounded())
            {
                TriggerSlot(AttackSlot.DownSlashAir);
                return;
            }
            if (Input.GetKey(upKey))
            {
                TriggerSlot(AttackSlot.UpSlash);
                return;
            }
            // 奔跑派生攻击（立即触发，不蓄力）
            if (controller != null && controller.IsRunning)
            {
                TriggerSlot(AttackSlot.RunAttack);
                return;
            }
            attackKeyHeld = true;
            attackPressTime = Time.time;
        }
        if (attackKeyHeld && Input.GetKeyUp(attackKey))
        {
            attackKeyHeld = false;
            float holdTime = Time.time - attackPressTime;

            if (holdTime >= heavyChargeTime && CurrentWeapon != null && CurrentWeapon.GetSlotSkill(AttackSlot.Heavy) != null)
            {
                lastChargeDuration = holdTime;
                TriggerSlot(AttackSlot.Heavy);
            }
            else
            {
                // 未达重击阈值（或武器无重击槽）= 普攻；已进入蓄力状态则附加固定倍率强化
                float boost = holdTime >= chargeEnterTime ? chargedLightMultiplier : 1f;
                TriggerSlot(AttackSlot.Light, boost);
            }
        }
    }

    // ============================== 连招推进 ==============================

    private void UpdateCombo()
    {
        AttackStep step = CurrentStep;
        if (step == null)
        {
            ResetCombo();
            return;
        }

        moveTimer += Time.deltaTime;
        float duration = Mathf.Max(0.01f, step.moveDuration);
        float progress = moveTimer / duration;

        // 决策窗口 [cancelStart, cancelEnd]（占招式时长比例）
        if (!windowOpen && progress >= step.cancelStart) windowOpen = true;
        if (windowOpen && progress <= step.cancelEnd)
        {
            if (step.nextMoves != null)
            {
                foreach (ComboLink link in step.nextMoves)
                {
                    if (!link.triggerImmediately && link.triggerKey != KeyCode.None
                        && Input.GetKeyDown(link.triggerKey))
                    {
                        TriggerStep(currentSkill, link.nextStepIndex);
                        return;
                    }
                }
            }
            // 自定义取消键：窗口内按下立即结束连招
            if (comboCancelKey != KeyCode.None && Input.GetKeyDown(comboCancelKey))
            {
                ResetCombo();
                return;
            }
        }

        // 招式计时到点：结算
        if (moveTimer >= duration)
        {
            ResolveMoveEnd();
        }
    }

    /// <summary>
    /// 招式结束结算：有"立刻触发"的下一段则接上，否则结束连招。
    /// 计时器到点与动画事件 OnAttackAnimationEnd 共用此逻辑。
    /// </summary>
    private void ResolveMoveEnd()
    {
        AttackStep step = CurrentStep;
        if (step != null && step.nextMoves != null)
        {
            foreach (ComboLink link in step.nextMoves)
            {
                if (link.triggerImmediately)
                {
                    TriggerStep(currentSkill, link.nextStepIndex);
                    return;
                }
            }
        }
        ResetCombo();
    }

    /// <summary>供动画事件调用：动画播放结束提前结算（无动画阶段由计时器结算）</summary>
    public void OnAttackAnimationEnd()
    {
        ResolveMoveEnd();
    }

    // ============================== 触发入口 ==============================

    /// <summary>按通用槽位触发技能（从第 0 段开始）；槽为空直接忽略</summary>
    private void TriggerSlot(AttackSlot slot, float damageBoost = 1f)
    {
        Weapon weapon = CurrentWeapon;
        if (weapon == null) return;
        Skill skill = weapon.GetSlotSkill(slot);
        if (skill == null) return;
        TriggerSkill(skill, damageBoost);
    }

    /// <summary>触发一个技能（从第 0 段开始）</summary>
    private void TriggerSkill(Skill skill, float damageBoost = 1f)
    {
        if (skill == null || skill.steps == null || skill.steps.Length == 0) return;
        TriggerStep(skill, 0, damageBoost);
    }

    /// <summary>执行指定技能的指定段（本地索引）</summary>
    private void TriggerStep(Skill skill, int stepIndex, float damageBoost = 1f)
    {
        if (skill == null || skill.steps == null
            || stepIndex < 0 || stepIndex >= skill.steps.Length) return;

        currentSkill = skill;
        AttackStep step = skill.steps[stepIndex];
        Debug.Log($"[PlayerCombat] 触发技能 [{skill.skillName}] 第 {stepIndex} 段：{step.animTrigger}（调试用，之后可删）");

        // 地面攻击惯性：无显式攻击位移时，把攻击前的奔跑速度按比例削减（避免全速→锁死的突兀感）
        if (step.moveDelta.x == 0f && controller != null && controller.IsGrounded)
        {
            rb.velocity = new Vector2(rb.velocity.x * groundAttackInertiaScale, rb.velocity.y);
        }

        // 1. 触发动画
        if (animator != null && !string.IsNullOrEmpty(step.animTrigger))
        {
            animator.SetTrigger(step.animTrigger);
        }

        // 2. 更新状态
        isAttacking = true;
        currentStepIndex = stepIndex;
        moveTimer = 0f;
        windowOpen = false;
        currentDamageBoost = damageBoost;

        // 3. 攻击判定
        PerformHitCheck(step);
    }

    /// <summary>重置连招状态</summary>
    public void ResetCombo()
    {
        isAttacking = false;
        currentSkill = null;
        currentStepIndex = -1;
        moveTimer = 0f;
        windowOpen = false;
    }

    // ============================== 伤害判定 ==============================

    /// <summary>
    /// 攻击判定：遍历所有判定区域（多边形顶点 + 偏移，x 随面朝方向翻转），
    /// 命中 enemyLayer 内的目标并造成伤害（武器基础伤害 × 区域倍率 × 临时加成）。
    /// 同一敌人命中多个区域时只结算一次，取倍率最高值。
    /// </summary>
    private void PerformHitCheck(AttackStep step)
    {
        if (step.hitRegions == null || step.hitRegions.Length == 0 || hitboxTool == null) return;
        Weapon weapon = CurrentWeapon;
        if (weapon == null) return;

        float facingDir = transform.localScale.x >= 0 ? 1 : -1;
        Dictionary<Collider2D, float> damageMap = null;

        foreach (HitRegion region in step.hitRegions)
        {
            if (region.points == null || region.points.Length < 3) continue;

            Vector2 origin = (Vector2)transform.position
                           + new Vector2(region.offset.x * facingDir, region.offset.y);
            Vector2[] localPoints = new Vector2[region.points.Length];
            for (int i = 0; i < region.points.Length; i++)
            {
                localPoints[i] = new Vector2(region.points[i].x * facingDir, region.points[i].y);
            }

            hitboxTool.transform.position = origin;
            hitboxTool.points = localPoints;

            ContactFilter2D filter = new ContactFilter2D();
            filter.SetLayerMask(enemyLayer);
            filter.useTriggers = true;
            List<Collider2D> results = new List<Collider2D>();
            hitboxTool.OverlapCollider(filter, results);

            foreach (Collider2D target in results)
            {
                if (damageMap == null) damageMap = new Dictionary<Collider2D, float>();
                if (!damageMap.ContainsKey(target) || damageMap[target] < region.damageMultiplier)
                {
                    damageMap[target] = region.damageMultiplier;
                }
            }
        }

        if (damageMap == null) return;
        foreach (KeyValuePair<Collider2D, float> kv in damageMap)
        {
            IDamageable damageable = kv.Key.GetComponent<IDamageable>();
            if (damageable != null)
            {
                float damage = weapon.baseDamage * kv.Value * currentDamageBoost;
                damageable.TakeDamage(damage);
                Debug.Log($"[PlayerCombat] 命中 {kv.Key.name}，伤害 {damage}");
            }
        }
    }

    // 在 Scene 视图中绘制当前攻击的判定区域（多色闭合线框）
    void OnDrawGizmosSelected()
    {
        AttackStep step = CurrentStep;
        if (step == null || step.hitRegions == null) return;

        float facingDir = transform.localScale.x >= 0 ? 1 : -1;
        Color[] palette = { Color.red, new Color(1f, 0.5f, 0f), Color.yellow, Color.green, Color.cyan, new Color(0.5f, 0f, 1f) };

        for (int r = 0; r < step.hitRegions.Length; r++)
        {
            HitRegion region = step.hitRegions[r];
            if (region.points == null || region.points.Length < 3) continue;

            Gizmos.color = palette[r % palette.Length];
            Vector2 origin = (Vector2)transform.position
                           + new Vector2(region.offset.x * facingDir, region.offset.y);
            Vector2 prev = Vector2.zero;
            for (int i = 0; i <= region.points.Length; i++)
            {
                Vector2 p = region.points[i % region.points.Length];
                Vector2 world = origin + new Vector2(p.x * facingDir, p.y);
                if (i > 0) Gizmos.DrawLine(prev, world);
                prev = world;
            }
        }
    }
}

// 可被攻击的目标接口：敌人脚本实现它即可被攻击命中
public interface IDamageable
{
    void TakeDamage(float damage);
}
