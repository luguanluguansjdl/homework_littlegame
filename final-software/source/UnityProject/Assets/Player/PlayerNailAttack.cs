using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 空洞骑士式普通攻击（骨钉）：
///   · 默认按 J 攻击；按住上（W / ↑）上劈，空中按住下（S / ↓）下劈；
///   · 命中敌人造成 nailDamage 伤害，每个被命中的敌人给一次灵魂；
///   · 空中下劈命中敌人会触发骨钉弹跳（Pogo），由 SquashBall.PogoBounce 实现；
///   · 每次挥砍对同一个敌人只结算一次伤害；
///   · 凝聚回血期间不能攻击。
///
/// 本脚本不做法术/技能，也不负责刀光动画；它只管命中判定、伤害和灵魂。
/// </summary>
[RequireComponent(typeof(SquashBall), typeof(PlayerHealth))]
public class PlayerNailAttack : MonoBehaviour
{
    public enum SlashDirection { Forward, Up, Down }

    [Header("按键")]
    public KeyCode attackKey = KeyCode.J;
    public KeyCode upKey = KeyCode.W;
    public KeyCode downKey = KeyCode.S;
    public bool alsoOnLeftMouse = true;

    [Header("攻击判定")]
    [Tooltip("攻击盒从玩家中心向前（或向上/下）延伸的距离")]
    [Min(0.1f)] public float attackReach = 1.5f;
    [Tooltip("攻击盒的横向/纵向宽度")]
    [Min(0.05f)] public float attackWidth = 1.0f;
    [Tooltip("命中哪些层；实际还会过滤掉没有 IDamageable 的物体")]
    public LayerMask enemyMask = ~0;

    [Header("数值")]
    [Min(0f)] public float nailDamage = 5f;
    [Tooltip("两次挥砍之间的最短间隔（秒）")]
    [Min(0.02f)] public float attackCooldown = 0.28f;
    [Tooltip("每次命中敌人获得的灵魂")]
    [Min(0f)] public float soulPerHit = 11f;
    [Tooltip("空中下劈命中敌人后的弹跳速度")]
    [Min(0f)] public float pogoSpeed = 8f;

    [Header("调试")]
    [Tooltip("在 Console 打印每次挥砍的方向、是否命中敌人和是否落地")]
    public bool debugLog = false;

    /// <summary>命中一个目标时触发（目标、伤害）。后续接统计/特效可以使用。</summary>
    public event Action<IDamageable, float> OnHitEnemy;
    /// <summary>每次实际挥出一次攻击时触发（未命中也会触发），用于战斗统计。</summary>
    public event Action OnAttack;

    private SquashBall movement;
    private PlayerHealth health;
    private PlayerFocusHeal focus;
    private RibbonSlash ribbonSlash;
    private float cooldownTimer;
    private readonly Collider2D[] overlapBuffer = new Collider2D[16];
    private readonly HashSet<IDamageable> damagedThisSwing = new HashSet<IDamageable>();
    private readonly HashSet<EnemyHitFlash> flashedThisSwing = new HashSet<EnemyHitFlash>();

    private void Awake()
    {
        movement = GetComponent<SquashBall>();
        health = GetComponent<PlayerHealth>();
        focus = GetComponent<PlayerFocusHeal>();
        ribbonSlash = GetComponent<RibbonSlash>();
        if (ribbonSlash != null) ribbonSlash.useBuiltInInput = false;
    }

    private void Update()
    {
        if (cooldownTimer > 0f) cooldownTimer -= Time.deltaTime;
        if (health == null || health.IsDead) return;
        if (focus != null && focus.IsFocusing) return;

        bool pressed = Input.GetKeyDown(attackKey) || (alsoOnLeftMouse && Input.GetMouseButtonDown(0));
        if (pressed && cooldownTimer <= 0f)
            PerformSlash(ChooseDirection());
    }

    private SlashDirection ChooseDirection()
    {
        bool up = Input.GetKey(upKey) || Input.GetKey(KeyCode.UpArrow);
        bool down = Input.GetKey(downKey) || Input.GetKey(KeyCode.DownArrow);

        if (down && !movement.IsGrounded) return SlashDirection.Down;
        if (up) return SlashDirection.Up;
        return SlashDirection.Forward;
    }

    private void PerformSlash(SlashDirection direction)
    {
        cooldownTimer = Mathf.Max(0.02f, attackCooldown);
        OnAttack?.Invoke();

        float facing = movement.Facing >= 0f ? 1f : -1f;

        // 交给场景里已有的 RibbonSlash 播刀光：上劈/下劈通过旋转刀光实现
        if (ribbonSlash != null)
        {
            float rotation = 0f;
            // 原刀光的弧心约在 +30°（0°=正右）；转到正上/正下分别是 +60° / -120°
            if (direction == SlashDirection.Up) rotation = 60f;
            else if (direction == SlashDirection.Down) rotation = -120f;
            float visualFacing = direction == SlashDirection.Forward ? facing : 1f;
            ribbonSlash.PlaySlash(visualFacing, rotation);
        }

        Vector2 center = transform.position;
        Vector2 size;

        switch (direction)
        {
            case SlashDirection.Up:
                center.y += attackReach * 0.5f;
                size = new Vector2(attackWidth, attackReach);
                break;

            case SlashDirection.Down:
                center.y -= attackReach * 0.5f;
                size = new Vector2(attackWidth, attackReach);
                break;

            default:
                center.x += facing * attackReach * 0.5f;
                size = new Vector2(attackReach, attackWidth);
                break;
        }

        int count = Physics2D.OverlapBoxNonAlloc(center, size, 0f, overlapBuffer, enemyMask);
        damagedThisSwing.Clear();
        flashedThisSwing.Clear();
        bool hitAny = false;
        bool hitEnemyBody = false;

        for (int i = 0; i < count; i++)
        {
            Collider2D c = overlapBuffer[i];
            if (c == null) continue;
            if (c.transform == transform || c.transform.IsChildOf(transform)) continue;

            IDamageable damageable = c.GetComponentInParent<IDamageable>();
            if (damageable is PlayerHealth) damageable = null; // 不攻击玩家自己

            // BE/FE 目前不一定挂了 EnemyDummy，但它们的碰撞体仍然应该算“命中敌人”：
            // 用于受击闪白和下劈 Pogo，不会因为没有 IDamageable 就漏掉。
            bool isEnemyBody = EnemyAttackDamage.IsEnemyCollider(c) || damageable != null;
            if (!isEnemyBody) continue;
            hitEnemyBody = true;

            if (damageable != null && damagedThisSwing.Add(damageable))
            {
                damageable.TakeDamage(nailDamage);
                health.AddSoul(soulPerHit);
                OnHitEnemy?.Invoke(damageable, nailDamage);
                hitAny = true;
            }

            // 通用受击闪白：优先闪伤害组件所在根节点；没有 EnemyDummy 时用碰撞体往上找 BE/FE 根节点。
            Component flashTarget = damageable as Component;
            if (flashTarget == null) flashTarget = c;
            EnemyHitFlash flash = EnemyHitFlash.GetOrCreate(flashTarget);
            if (flash != null && flashedThisSwing.Add(flash))
                flash.Flash();
        }

        if (debugLog)
        {
            Debug.Log($"[PlayerNailAttack] 方向={direction} 命中敌人={hitEnemyBody} 造成伤害={hitAny} 落地={movement.IsGrounded}");
        }

        // 空中下劈命中任何敌人（包括还没挂生命组件的 BE/FE）：骨钉弹跳，并刷新空中二段跳/冲刺
        if (hitEnemyBody && direction == SlashDirection.Down && !movement.IsGrounded)
            movement.PogoBounce(pogoSpeed);
    }
}
