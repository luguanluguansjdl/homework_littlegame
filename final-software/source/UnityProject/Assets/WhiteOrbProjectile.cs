using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 白色光球子弹（独立脚本，可单独挂到物体上复用）。
///
/// 职责：
///   · 发射后沿固定方向匀速移动；
///   · 发射后经过 lifeTime（默认 3 秒）自动销毁；
///   · 移动路径上碰到任何碰撞体立即销毁；
///   · 如果指定了 Owner，会忽略 Owner 自己（含子物体）身上的碰撞体；
///   · 命中带 PlayerHealth 的玩家时按 damage 造成伤害；撞到墙壁等非玩家物体只销毁、不伤害；
///   · 默认自己生成一张白色径向光球贴图，不依赖任何美术资源；也可以把已有 SpriteRenderer 放在物体或子物体上用自己的外观。
///
/// 独立使用：直接挂到空物体上，设置 initialDirection，Play 后会自动发射。
/// 由其它脚本生成/控制：设置 autoLaunch = false，等需要时调用 Launch(direction)。
/// 本脚本的 speed / lifeTime / visualDiameter / 颜色 / 碰撞设置都是自己的默认值，
/// 想改子弹表现直接改这里，或者在场景/预制体里调这个组件的 Inspector。
/// </summary>
public class WhiteOrbProjectile : MonoBehaviour
{
    [Header("发射")]
    [Tooltip("启用时在 Start 自动发射；由远程攻击生成时会先关掉它，等攻击脚本调用 Launch")]
    public bool autoLaunch = true;
    [Tooltip("自动发射 / Launch 方向为零时使用的方向")]
    public Vector2 initialDirection = Vector2.right;
    [Tooltip("发射后的移动速度（世界单位/秒）")]
    [Min(0f)] public float speed = 10f;
    [Tooltip("发射后存活多少秒自动销毁")]
    [Min(0.01f)] public float lifeTime = 3f;

    [Header("碰撞")]
    [Tooltip("碰到哪些层的碰撞体会销毁；默认全部层（会忽略 Owner）")]
    public LayerMask hitMask = ~0;
    [Tooltip("是否把 Trigger 碰撞体也算作命中")]
    public bool hitTriggers = true;
    [Tooltip("命中判定半径；0 = 自动使用 visualDiameter × 0.5")]
    [Min(0f)] public float hitRadius = 0f;
    [Tooltip("忽略其他敌人的碰撞体：子弹会穿过 BE/FE 等其他敌人，不被它们挡下或提前销毁")]
    public bool ignoreOtherEnemies = true;

    [Header("伤害")]
    [Tooltip("命中玩家时造成的伤害；0 = 不造成伤害")]
    [Min(0f)] public float damage = 10f;

    [Header("外观")]
    public Color visualColor = Color.white;
    [Tooltip("自动生成的白球最大直径（世界单位）")]
    [Min(0.05f)] public float visualDiameter = 0.55f;
    public int sortingOrder = 20;
    [Tooltip("没有现成 SpriteRenderer 时，自动生成白色径向光球贴图")]
    public bool autoBuildVisual = true;
    [Range(32, 256)] public int textureSize = 128;

    /// <summary>命中时触发，参数是被撞到的碰撞体（可用于结算伤害等）。</summary>
    public event Action<Collider2D> OnHit;
    /// <summary>存活时间用完时触发。</summary>
    public event Action OnExpired;

    public GameObject Owner { get; private set; }
    public bool IsLaunched { get; private set; }
    public bool HasHit { get; private set; }
    public Collider2D HitCollider { get; private set; }
    public Vector2 Direction { get; private set; } = Vector2.right;
    public float LifeLeft { get; private set; }

    private Vector2 moveDirection = Vector2.right;
    private float moveSpeed;
    private float moveRadius;
    private ContactFilter2D filter;
    private readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(16);
    private bool visualBuilt;
    private bool dead;
    private Sprite generatedSprite;
    private Texture2D generatedTexture;

    void Start()
    {
        EnsureVisual();
        if (autoLaunch && !IsLaunched)
            Launch(initialDirection, speed);
    }

    void Update()
    {
        if (!IsLaunched || dead) return;

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        LifeLeft -= dt;
        if (LifeLeft <= 0f)
        {
            Expire();
            return;
        }

        float step = moveSpeed * dt;
        if (step <= 0f) return;

        Vector2 origin = transform.position;
        hits.Clear();
        int count = Physics2D.CircleCast(origin, moveRadius, moveDirection, filter, hits, step);

        Collider2D hitCollider = null;
        for (int i = 0; i < count; i++)
        {
            Collider2D c = hits[i].collider;
            if (c == null) continue;
            if (IsOwnerCollider(c)) continue;
            if (ignoreOtherEnemies && EnemyAttackDamage.IsEnemyCollider(c)) continue;
            hitCollider = c;
            break;
        }

        if (hitCollider != null)
        {
            Hit(hitCollider);
            return;
        }

        transform.position += (Vector3)moveDirection * step;
    }

    // ==================== 对外接口 ====================

    /// <summary>设置发射者；子弹会忽略它及其子物体上的碰撞体。</summary>
    public void SetOwner(GameObject owner)
    {
        Owner = owner;
    }

    /// <summary>
    /// 开始飞行并开始计算存活时间。direction 为零时退回 initialDirection / 右方向。
    /// speedOverride &lt; 0 使用本组件的 speed。
    /// </summary>
    public void Launch(Vector2 direction, float speedOverride = -1f)
    {
        Vector2 dir = direction;
        if (dir.sqrMagnitude < 0.0000001f) dir = initialDirection;
        if (dir.sqrMagnitude < 0.0000001f) dir = Vector2.right;

        moveDirection = dir.normalized;
        Direction = moveDirection;
        moveSpeed = Mathf.Max(0f, speedOverride >= 0f ? speedOverride : speed);

        filter = new ContactFilter2D();
        filter.SetLayerMask(hitMask);
        filter.useTriggers = hitTriggers;

        float baseRadius = hitRadius > 0f ? hitRadius : visualDiameter * 0.5f;
        Vector3 ls = transform.lossyScale;
        float scale = Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.y));
        moveRadius = Mathf.Max(0.01f, baseRadius * scale);

        LifeLeft = Mathf.Max(0.01f, lifeTime);
        IsLaunched = true;
        dead = false;
        HasHit = false;
        HitCollider = null;

        // 极端情况下可能在 Start 之前就被 Launch，这里保证外观已生成
        EnsureVisual();
    }

    // ==================== 内部 ====================

    private bool IsOwnerCollider(Collider2D c)
    {
        if (Owner == null) return false;
        Transform t = c.transform;
        return t == Owner.transform || t.IsChildOf(Owner.transform);
    }

    private void Hit(Collider2D collider)
    {
        if (dead) return;
        dead = true;
        HasHit = true;
        HitCollider = collider;
        EnemyAttackDamage.TryDamage(collider, damage, transform.position);
        OnHit?.Invoke(collider);
        Destroy(gameObject);
    }

    private void Expire()
    {
        if (dead) return;
        dead = true;
        OnExpired?.Invoke();
        Destroy(gameObject);
    }

    private void EnsureVisual()
    {
        if (visualBuilt || !autoBuildVisual) return;
        visualBuilt = true;

        // 已有现成外观（例如预制体自带的 SpriteRenderer）就不再自动生成
        if (GetComponentInChildren<SpriteRenderer>(true) != null) return;

        int size = Mathf.Clamp(textureSize, 32, 256);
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
                float nx = ((x + 0.5f) / size) * 2f - 1f;
                float ny = ((y + 0.5f) / size) * 2f - 1f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);

                // 中心保持纯白，外圈柔和衰减到透明
                float a = Mathf.Clamp01((1f - r) / 0.55f);
                a = a * a * (3f - 2f * a);
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }

        tex.SetPixels32(px);
        tex.Apply(false, false);

        float ppu = size / Mathf.Max(0.05f, visualDiameter);
        generatedTexture = tex;
        generatedSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), ppu);

        var visualGo = new GameObject("Visual");
        visualGo.layer = gameObject.layer;
        visualGo.transform.SetParent(transform, false);

        var sr = visualGo.AddComponent<SpriteRenderer>();
        sr.sprite = generatedSprite;
        sr.color = visualColor;
        sr.sortingOrder = sortingOrder;
    }

    void OnDestroy()
    {
        if (generatedSprite != null) Destroy(generatedSprite);
        if (generatedTexture != null) Destroy(generatedTexture);
    }
}
