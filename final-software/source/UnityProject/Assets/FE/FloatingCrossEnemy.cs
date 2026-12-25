using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 第二个敌人：浮空十字圆角方块 —— 纯程序化绘制，零美术资源，挂上就能看。
///
/// 外观：
///   · 四片收拢后整体是一个圆角正方形，沿十字分成四片（0 左上 / 1 右上 / 2 左下 / 3 右下）；
///   · 正中间是一个独立的圆，四片的内角按圆的轮廓挖空；
///   · 待机时四片分开，围着中心圆持续旋转（中心圆自己留在原地）；
///   · 四片收拢到一起时拼成圆角正方形，四片之间保留原有缝隙，中心圆独立；
///   · 没有任何机械臂或连接件，四片与中心圆各自悬浮。
///   · 四片金属材质（拉丝、云状明暗、斜向柔光、边缘内侧倒角暗槽）程序化烘焙进贴图，
///     仍然零美术资源；材质强度由 surfaceStrength 控制。
///   · 没有外描边，也没有额外的十字缝线；材质直接铺到每片边缘。
///   · 中心圆默认用自定义无光照 Shader 画成能量球：径向渐变 + 流动等离子噪声 + 白热中心 + 外圈加色光晕，
///     HDR 亮度交给相机 Bloom 扩散；参数在 Inspector 的“核心能量球（程序化材质）”区域调，改完重新进 Play 生效。
///     找不到 Shader 时自动退回原来的纯色烘焙贴图。
///
/// 收拢与颤动（给攻击前摇等动作使用）：
///   · SetPieceRetract(i, 0..1) 让第 i 片从展开位置收回正方形；每片可以单独控制进度；
///   · 每个角的视觉子物体上都自动挂了一个 TrembleEffect，可用 GetTremble(i) 单独开关/调强度；
///   · 收拢期间旋转照常进行，不会被打断；收拢过程和待机时都可以绕核心转。
///
/// 浮空：
///   不吃重力、不检测地面；根节点是玩法位置，上下浮动只作用于外观根 Rig，
///   不会把碰撞体和外部移动逻辑带偏。
///
/// 用法：
///   挂到空物体上 → Play，默认是四片展开的待机状态；
///   用 SetDeployed(bool) 切换“展开待机 / 收拢成正方形”（展开会清除逐片收拢进度）。
///   需要前摇/攻击时再挂 FloatingCrossEnemyAttack；每个角的颤动可用 GetTremble(i) 单独控制。
///   本脚本没有内置调试按键。
/// </summary>
public class FloatingCrossEnemy : MonoBehaviour
{
    [Header("身体（圆角正方形）")]
    [Tooltip("圆角正方形的边长（世界单位）")]
    [Min(0.1f)] public float bodySize = 1.20f;
    [Tooltip("外圈四个角的圆角半径")]
    [Min(0f)] public float cornerRadius = 0.18f;
    [Tooltip("中心圆的半径")]
    [Min(0.02f)] public float coreRadius = 0.20f;

    [Header("配色")]
    public Color bodyColor = new Color(0.24f, 0.25f, 0.29f, 1f);
    public Color coreColor = new Color(0.86f, 0.42f, 0.30f, 1f);

    [Header("核心能量球（程序化材质）")]
    [Tooltip("开启：中心圆用无光照 Shader 画成能量球（渐变 + 等离子噪声 + 加色光晕）；关闭：退回原来的纯色烘焙贴图")]
    public bool coreEnergyMaterial = true;
    [Tooltip("中心白热色")]
    public Color coreHotColor = new Color(1f, 0.92f, 0.78f, 1f);
    [Tooltip("球体外沿的深色")]
    public Color coreRimColor = new Color(0.52f, 0.12f, 0.05f, 1f);
    [Tooltip("外圈加色光晕的颜色")]
    public Color coreHaloColor = new Color(0.90f, 0.34f, 0.14f, 1f);
    [Tooltip("球体 HDR 亮度倍数。大于 1 才会被 Bloom 明显提取；和 Bloom 的 Intensity / Threshold 一起调")]
    [Range(0f, 8f)] public float coreBrightness = 2.2f;
    [Tooltip("外圈光晕亮度（加色叠加，不遮挡背景）")]
    [Range(0f, 4f)] public float coreHaloBrightness = 0.6f;
    [Tooltip("光晕半径是核心半径的多少倍；改完重新进 Play 生效")]
    [Range(1.05f, 4f)] public float coreHaloSize = 2.4f;
    [Tooltip("亮度呼吸幅度；与现有核心缩放呼吸同频，0 = 不呼吸")]
    [Range(0f, 0.9f)] public float coreGlowPulse = 0.22f;
    [Tooltip("等离子噪声密度，越大纹理越碎")]
    [Range(0.5f, 10f)] public float coreNoiseScale = 3.2f;
    [Tooltip("等离子流动速度")]
    [Range(0f, 4f)] public float coreNoiseSpeed = 0.5f;
    [Tooltip("噪声扭曲强度，越大越像翻涌的能量")]
    [Range(0f, 4f)] public float coreSwirl = 0.9f;

    [Header("材质（程序化烘焙）")]
    [Tooltip("0 = 原来的纯色渐变；1 = 完整金属材质（拉丝 + 云状明暗 + 斜向柔光 + 边缘内侧倒角）。改完重新进 Play 生效")]
    [Range(0f, 1f)] public float surfaceStrength = 1f;

    [Header("外部材质贴图（可选）")]
    [Tooltip("可平铺的材质贴图（BaseColor）。留空就只用上面的程序化金属。导入时勾选 Read/Write，Wrap Mode 建议 Repeat；进入 Play 时读取一次，换图后重新进 Play")]
    public Texture2D materialTexture;
    [Tooltip("一张材质贴图覆盖多少世界单位：越小纹理越密，越大纹理越粗")]
    [Min(0.05f)] public float materialWorldSize = 1f;
    [Tooltip("外部贴图叠加到表面上的强度：0 = 不使用贴图，1 = 完全按贴图调制")]
    [Range(0f, 1f)] public float materialTextureStrength = 1f;
    [Tooltip("贴图采样偏移（世界单位），用来移动纹理位置")]
    public Vector2 materialTextureOffset = Vector2.zero;
    [Tooltip("贴图旋转角度（度），正数逆时针，用来调整拉丝/纹路方向")]
    public float materialTextureRotation = 0f;

    [Header("展开 / 收拢（待机默认展开）")]
    [Tooltip("四片沿各自对角线方向离开正方形中心的距离（世界单位）")]
    [Min(0f)] public float deployDistance = 0.32f;
    [Tooltip("展开/收回用多久（秒）")]
    [Min(0f)] public float deployTime = 0.28f;
    [Tooltip("一开始就是四片分开的展开待机状态；关掉则一开始就是收拢的正方形")]
    public bool startExpanded = true;
    [Tooltip("展开时四片各自转过的角度（度）。正数逆时针，0 = 只平移不旋转")]
    public float deployTwist = 8f;

    [Header("待机旋转")]
    [Tooltip("四片绕中心圆旋转的速度（度/秒）。正数逆时针，负数反向，0 = 停止旋转")]
    public float idleOrbitSpeed = 30f;

    [Header("独立颤动（自动挂到四个角的视觉子物体上）")]
    [Tooltip("颤动速度（每秒噪声推进量）；越大越急促")]
    [Min(0f)] public float trembleFrequency = 26f;
    [Tooltip("每片在 X / Y 方向的最大颤动位移（未收拢时的世界单位）")]
    [Min(0f)] public float tremblePositionAmplitude = 0.010f;
    [Tooltip("每片的最大颤动旋转（度）")]
    [Min(0f)] public float trembleRotationAmplitude = 4.5f;

    [Header("浮空动画")]
    public bool hoverAnimation = true;
    [Tooltip("整体上下浮动的幅度（世界单位）")]
    [Range(0f, 0.25f)] public float hoverAmplitude = 0.045f;
    [Tooltip("整体上下浮动的速度")]
    [Min(0f)] public float hoverSpeed = 1.6f;
    [Tooltip("四片分开时每一片自己的轻微浮动幅度；拼成正方形时自动归零")]
    [Min(0f)] public float pieceFloatAmplitude = 0.010f;
    [Tooltip("四片分开时中心圆自己的浮动幅度；拼成正方形时自动归零")]
    [Min(0f)] public float coreFloatAmplitude = 0.014f;
    [Tooltip("四片分开时中心圆的呼吸缩放幅度；拼成正方形时自动归零")]
    [Range(0f, 0.1f)] public float corePulse = 0.025f;

    [Header("渲染")]
    public int sortingOrder = 12;
    [Tooltip("贴图精度：每世界单位多少像素")]
    [Range(32, 256)] public int pixelsPerUnit = 200;

    [Header("碰撞体（2D）")]
    [Tooltip("给四片和中心圆自动挂 Collider2D；根节点会自动补一个 Static Rigidbody2D 合成复合碰撞体")]
    public bool autoColliders = true;
    [Tooltip("碰撞体做成 Trigger：适合只做攻击/受击判定；不勾就是实体碰撞")]
    public bool collidersAreTriggers = false;

    // ---------- 常量 ----------
    private static readonly Vector2[] Signs =
    {
        new Vector2(-1f,  1f),   // 0 左上
        new Vector2( 1f,  1f),   // 1 右上
        new Vector2(-1f, -1f),   // 2 左下
        new Vector2( 1f, -1f)    // 3 右下
    };

    private const int ArcSegments = 16;
    // 贴图四周留几个像素的透明边，抗锯齿不会被贴图边界裁掉
    private const float TexturePaddingPixels = 3f;
    // 外轮廓内侧倒角的宽度（世界单位）。没有描边后，材质自己靠这一圈明暗表现板材厚度。
    private const float EdgeBevelWidth = 0.045f;

    // ---------- 运行时 ----------
    private Transform rig;                          // 外观根：整体浮空只动它，根节点不动
    private Transform core;                         // 中心圆（中心圆浮动/碰撞体）
    private Transform coreVisual;                   // 中心圆的贴图子物体（呼吸缩放只动它）
    private readonly Transform[] pieces = new Transform[4];
    private readonly TrembleEffect[] trembles = new TrembleEffect[4];
    private TrembleEffect coreTremble;

    private Sprite pieceSprite;                     // 四片共用；内侧接缝和中心圆弧位置不做倒角
    private Sprite coreSprite;
    private Material coreOrbMaterial;               // 核心能量球的运行时材质（找不到 Shader 时为 null）

    private readonly float[] baseAngle = new float[4];     // 每片的基础朝向
    private readonly Vector2[] restPos = new Vector2[4];   // 每片拼合时的中心位置
    private readonly Vector2[] outDirs = new Vector2[4];   // 每片展开的对角线方向
    private readonly Vector2[] pieceOffset = new Vector2[4]; // 外部附加偏移
    private readonly float[] pieceExtraAngle = new float[4]; // 外部附加旋转
    private readonly float[] pieceRetract = new float[4];    // 0 = 保持展开，1 = 回到正方形
    private readonly List<UnityEngine.Object> generatedAssets = new List<UnityEngine.Object>();

    private bool deployedTarget;
    private float deployT;
    private float builtAtTime;
    private float orbitAngle;
    private float currentOrbitSpeed;
    private bool materialTextureReady;              // 外部材质贴图是否可用（已开启 Read/Write）
    private float materialTextureMean = 0.5f;       // 贴图平均亮度，用来把贴图调制标准化

    // 旧场景里已经挂好的组件没有后来新增的字段；有些情况下它们会被当成 0 读进来。
    // 用一个隐藏版本号补一次默认值，保证旧的场景对象也能直接获得新版本的待机状态和颤动参数。
    [SerializeField, HideInInspector] private int dataVersion = 4;

    // ==================== 对外接口 ====================

    /// <summary>
    /// 展开 / 收拢。展开时四片回到展开待机位置，并清掉逐片的收拢进度；
    /// 收拢时四片一起回到正方形。动画由 Update 推进。
    /// </summary>
    public void SetDeployed(bool on)
    {
        deployedTarget = on;
        if (on) ResetRetraction();
    }

    /// <summary>在展开 / 收拢之间切换。</summary>
    public void ToggleDeployed()
    {
        SetDeployed(!deployedTarget);
    }

    /// <summary>目标状态（不一定已经播完动画）。</summary>
    public bool IsDeployed => deployedTarget;

    /// <summary>展开动画是否已经播完（deployT ≈ 1）。</summary>
    public bool IsFullyDeployed => deployT >= 0.999f;

    /// <summary>当前展开进度：0 = 完全收拢，1 = 完全展开。</summary>
    public float DeployProgress => deployT;

    /// <summary>当前待机公转角度（度）。</summary>
    public float OrbitAngleDegrees => orbitAngle;

    /// <summary>当前实际使用的公转速度（度/秒），攻击可以临时覆盖它。</summary>
    public float CurrentOrbitSpeed => currentOrbitSpeed;

    /// <summary>临时设置公转速度（度/秒），不会改动 Inspector 里的 idleOrbitSpeed。</summary>
    public void SetOrbitSpeed(float degreesPerSecond)
    {
        currentOrbitSpeed = degreesPerSecond;
    }

    /// <summary>恢复到 Inspector 里的待机转速 idleOrbitSpeed。</summary>
    public void ResetOrbitSpeed()
    {
        currentOrbitSpeed = idleOrbitSpeed;
    }

    /// <summary>
    /// 设置某一片的收拢进度：0 = 保持展开位置，1 = 完全收回正方形。
    /// 收拢只是把沿对角线展开的那段位移收回去，贴图大小不变；公转仍会继续。
    /// </summary>
    public void SetPieceRetract(int index, float amount01)
    {
        if (index < 0 || index >= pieceRetract.Length) return;
        pieceRetract[index] = Mathf.Clamp01(amount01);
    }

    public float GetPieceRetract(int index)
    {
        if (index < 0 || index >= pieceRetract.Length) return 0f;
        return pieceRetract[index];
    }

    /// <summary>把四片的收拢进度全部清零（回到展开待机位置）。</summary>
    public void ResetRetraction()
    {
        for (int i = 0; i < pieceRetract.Length; i++) pieceRetract[i] = 0f;
    }

    /// <summary>
    /// 在 Rig 局部空间里给某一片再加一个偏移（不随待机公转旋转，在收拢后的位置上叠加）。
    /// 0=左上 1=右上 2=左下 3=右下。
    /// </summary>
    public void SetPieceOffset(int index, Vector2 offset)
    {
        if (index < 0 || index >= pieceOffset.Length) return;
        pieceOffset[index] = offset;
    }

    public Transform GetPiece(int index)
    {
        if (index < 0 || index >= pieces.Length) return null;
        return pieces[index];
    }

    public Transform GetCore()
    {
        return core;
    }

    /// <summary>核心圆自己的颤动组件（平时不抖，可由远程攻击等脚本控制）。</summary>
    public TrembleEffect GetCoreTremble()
    {
        return coreTremble;
    }

    /// <summary>取某一片的独立颤动组件（0=左上 1=右上 2=左下 3=右下）。</summary>
    public TrembleEffect GetTremble(int index)
    {
        if (index < 0 || index >= trembles.Length) return null;
        return trembles[index];
    }

    /// <summary>
    /// 某一片当前的基础位置（已包含展开/收拢和待机公转，不含外部 offset、颤动和浮空小动作）。
    /// 供以后制作攻击/受击动作时换算姿势用。
    /// </summary>
    public Vector2 GetPieceBaseLocal(int index)
    {
        if (index < 0 || index >= 4) return Vector2.zero;
        float e = Mathf.SmoothStep(0f, 1f, deployT);
        float ed = e * (1f - Mathf.Clamp01(pieceRetract[index]));
        Vector2 local = restPos[index] + outDirs[index] * (Mathf.Max(0f, deployDistance) * ed);
        return (Vector2)(Quaternion.Euler(0f, 0f, orbitAngle) * (Vector3)local);
    }

    /// <summary>给单片附加局部旋转（度）。0 = 生成时的朝向。</summary>
    public void SetPieceRotation(int index, float extraAngleDegrees)
    {
        if (index < 0 || index >= 4) return;
        pieceExtraAngle[index] = extraAngleDegrees;
    }

    /// <summary>清掉四片的附加旋转。</summary>
    public void ResetPieceRotations()
    {
        for (int i = 0; i < 4; i++) pieceExtraAngle[i] = 0f;
    }

    // ==================== 构建 ====================

    void Awake()
    {
        MigrateLegacyDefaults();
        deployedTarget = startExpanded;
        deployT = startExpanded ? 1f : 0f;
        currentOrbitSpeed = idleOrbitSpeed;
        builtAtTime = Time.time;
        PrepareMaterialTexture();
        Build();
    }

    private void MigrateLegacyDefaults()
    {
        if (dataVersion >= 4) return;

        if (dataVersion < 2)
        {
            if (idleOrbitSpeed == 0f) idleOrbitSpeed = 30f;
            if (trembleFrequency <= 0f) trembleFrequency = 26f;
            if (tremblePositionAmplitude <= 0f) tremblePositionAmplitude = 0.010f;
            if (trembleRotationAmplitude <= 0f) trembleRotationAmplitude = 4.5f;
        }

        // v3：待机从“拼成正方形”改成“四片展开、绕核心旋转”，
        // 前摇再把四片依次收回正方形。旧场景里的对象自动切到新的待机形态。
        if (dataVersion < 3)
        {
            startExpanded = true;
        }

        // v4：新增核心能量球材质参数。旧组件里这些字段可能被读成 0，统一补成默认值。
        if (dataVersion < 4)
        {
            coreEnergyMaterial = true;
            coreHotColor = new Color(1f, 0.92f, 0.78f, 1f);
            coreRimColor = new Color(0.52f, 0.12f, 0.05f, 1f);
            coreHaloColor = new Color(0.90f, 0.34f, 0.14f, 1f);
            coreBrightness = 2.2f;
            coreHaloBrightness = 0.6f;
            coreHaloSize = 2.4f;
            coreGlowPulse = 0.22f;
            coreNoiseScale = 3.2f;
            coreNoiseSpeed = 0.5f;
            coreSwirl = 0.9f;
        }

        dataVersion = 4;
    }

    void OnDestroy()
    {
        for (int i = 0; i < generatedAssets.Count; i++)
        {
            UnityEngine.Object asset = generatedAssets[i];
            if (asset == null) continue;
            if (Application.isPlaying) Destroy(asset);
            else DestroyImmediate(asset);
        }
        generatedAssets.Clear();
    }

    private float Side => Mathf.Max(0.1f, bodySize);
    private float CornerR => Mathf.Clamp(cornerRadius, 0f, Side * 0.5f);
    private float CoreR => Mathf.Clamp(coreRadius, 0.02f, Side * 0.5f);

    // 只在 Awake 构建一次：改尺寸/配色后进 Play 生效。
    // 不提供运行时 Rebuild：它会删掉根节点下的自定义子物体，并不断产生不会自动回收的运行时贴图。
    private void Build()
    {
        float h = Side;
        float ha = h * 0.5f;
        float cr = CoreR;

        // 清掉场景里可能残留的旧 Rig（比如之前生成过又被保存下来的）
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child.name != "Rig") continue;
            if (Application.isPlaying) Destroy(child.gameObject);
            else DestroyImmediate(child.gameObject);
        }

        // ---- 先烘焙贴图 ----
        Vector2[] piecePoly = BuildPiecePolygon();
        float pad = TexturePaddingPixels / Mathf.Max(1, pixelsPerUnit);
        float pieceSpriteSize = h + pad * 2f;

        pieceSprite = MakePieceSprite(piecePoly, pieceSpriteSize);

        // 核心：优先用自定义材质（渐变 + 等离子 + 加色光晕）；Shader 不可用时退回纯色烘焙贴图。
        bool useOrbMaterial = coreEnergyMaterial && TryCreateCoreOrbMaterial();
        Sprite coreQuadSprite = null;
        if (useOrbMaterial)
        {
            float haloExtent = Mathf.Max(1.05f, coreHaloSize);
            coreQuadSprite = MakeOrbQuadSprite(cr * 2f * haloExtent);
            coreSprite = null;
        }
        else
        {
            coreSprite = MakeCoreSprite(cr, pad);
        }

        // ---- 外观根节点：整体浮空只动它，根节点（玩法位置）保持不动 ----
        var rigGo = new GameObject("Rig");
        rigGo.layer = gameObject.layer;
        rigGo.transform.SetParent(transform, false);
        rig = rigGo.transform;

        // 碰撞体只负责“被查询/被打中”，不参与物理模拟。
        // Static 刚体避免在 FixedUpdate 里把自身位置写回 Transform，和脚本每帧摆位置打架。
        if (autoColliders)
        {
            var rb = GetComponent<Rigidbody2D>();
            if (rb == null) rb = gameObject.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Static;
        }

        // ---- 四片 ----
        for (int i = 0; i < 4; i++)
        {
            Vector2 sign = Signs[i];
            float dirAngle = Mathf.Atan2(sign.y, sign.x) * Mathf.Rad2Deg;
            float angle = dirAngle - 45f;                 // 统一贴图是右上方那一块，旋转出另外三块
            Vector2 dir = new Vector2(sign.x, sign.y).normalized;
            Vector2 rest = new Vector2(sign.x * ha, sign.y * ha);

            baseAngle[i] = angle;
            restPos[i] = rest;
            outDirs[i] = dir;
            pieceOffset[i] = Vector2.zero;
            pieceExtraAngle[i] = 0f;
            pieceRetract[i] = 0f;

            var pieceGo = new GameObject("Piece" + i);
            pieceGo.layer = gameObject.layer;
            pieceGo.transform.SetParent(rig, false);
            pieceGo.transform.localPosition = rest;
            pieceGo.transform.localRotation = Quaternion.Euler(0f, 0f, angle);

            pieces[i] = pieceGo.transform;

            if (autoColliders)
            {
                var poly = pieceGo.AddComponent<PolygonCollider2D>();
                poly.isTrigger = collidersAreTriggers;
                poly.pathCount = 1;
                poly.SetPath(0, piecePoly);
            }

            // 贴图和颤动放在子物体上：
            //   Piece 父级只负责公转/展开/收拢，Visual 子物体只负责自己的颤动，互不覆盖。
            var visualGo = new GameObject("Visual");
            visualGo.layer = gameObject.layer;
            visualGo.transform.SetParent(pieceGo.transform, false);

            var sr = visualGo.AddComponent<SpriteRenderer>();
            sr.sprite = pieceSprite;
            sr.sortingOrder = sortingOrder + 1;

            var tremble = visualGo.AddComponent<TrembleEffect>();
            tremble.playOnEnable = false;
            tremble.SetShaking(false);
            tremble.frequency = trembleFrequency;
            tremble.positionAmplitude = new Vector2(tremblePositionAmplitude, tremblePositionAmplitude);
            tremble.rotationAmplitude = trembleRotationAmplitude;
            tremble.seed = 101 + i * 137;   // 四片各自独立的噪声轨迹
            trembles[i] = tremble;
        }

        // ---- 中心圆 ----
        var coreGo = new GameObject("Core");
        coreGo.layer = gameObject.layer;
        coreGo.transform.SetParent(rig, false);
        core = coreGo.transform;

        var coreVisualGo = new GameObject("Visual");
        coreVisualGo.layer = gameObject.layer;
        coreVisualGo.transform.SetParent(core, false);
        coreVisual = coreVisualGo.transform;

        var coreRenderer = coreVisualGo.AddComponent<SpriteRenderer>();
        coreRenderer.sprite = useOrbMaterial ? coreQuadSprite : coreSprite;
        if (useOrbMaterial) coreRenderer.sharedMaterial = coreOrbMaterial;
        coreRenderer.sortingOrder = sortingOrder + 3;

        // 核心也挂一个独立的颤动组件，平时关闭；远程攻击等需要时用 GetCoreTremble() 控制。
        var coreTrembleEffect = coreVisualGo.AddComponent<TrembleEffect>();
        coreTrembleEffect.playOnEnable = false;
        coreTrembleEffect.SetShaking(false);
        coreTrembleEffect.frequency = trembleFrequency;
        coreTrembleEffect.positionAmplitude = new Vector2(tremblePositionAmplitude, tremblePositionAmplitude);
        coreTrembleEffect.rotationAmplitude = trembleRotationAmplitude;
        coreTrembleEffect.seed = 733;
        coreTremble = coreTrembleEffect;

        if (autoColliders)
        {
            var circle = coreGo.AddComponent<CircleCollider2D>();
            circle.isTrigger = collidersAreTriggers;
            circle.radius = cr;
        }
    }

    // ==================== 每帧 ====================

    void Update()
    {
        // 待机公转是常态：不依赖展开状态，攻击收拢/颤动期间也照常转。
        if (Mathf.Abs(currentOrbitSpeed) > 0.0001f)
            orbitAngle = Mathf.Repeat(orbitAngle + currentOrbitSpeed * Time.deltaTime, 360f);

        float target = deployedTarget ? 1f : 0f;
        if (deployTime <= 0.0001f) deployT = target;
        else deployT = Mathf.MoveTowards(deployT, target, Time.deltaTime / deployTime);
    }

    void LateUpdate()
    {
        if (rig == null) return;

        float e = Mathf.SmoothStep(0f, 1f, deployT);
        float t = Time.time - builtAtTime;
        float dist = Mathf.Max(0f, deployDistance);

        // 每片还剩多少“展开量”：0 = 已拼成正方形，>0 = 还分着。
        float open = 0f;
        for (int i = 0; i < 4; i++)
        {
            float ed = e * (1f - Mathf.Clamp01(pieceRetract[i]));
            if (ed > open) open = ed;
        }

        // 四片：待机公转 + 展开/收拢 + 附加偏移 + 分开时各自的独立小浮动
        Quaternion orbitRot = Quaternion.Euler(0f, 0f, orbitAngle);
        for (int i = 0; i < 4; i++)
        {
            if (pieces[i] == null) continue;

            float ed = e * (1f - Mathf.Clamp01(pieceRetract[i]));
            Vector2 local = restPos[i] + outDirs[i] * (dist * ed);
            Vector2 pos = (Vector2)(orbitRot * (Vector3)local) + pieceOffset[i];
            if (hoverAnimation)
                pos += Vector2.up * (Mathf.Sin(t * 1.35f + i * 1.7f) * Mathf.Max(0f, pieceFloatAmplitude) * ed);

            pieces[i].localPosition = pos;
            pieces[i].localRotation =
                Quaternion.Euler(0f, 0f, baseAngle[i] + orbitAngle + deployTwist * ed + pieceExtraAngle[i]);
            pieces[i].localScale = Vector3.one;
        }

        // 中心圆：四片分开时可以自己上下漂一点、呼吸；拼成正方形时自动归零
        if (core != null)
        {
            float bob = hoverAnimation
                ? Mathf.Sin(t * 1.8f + 0.7f) * Mathf.Max(0f, coreFloatAmplitude) * open
                : 0f;
            core.localPosition = new Vector3(0f, bob, 0f);
        }

        if (coreVisual != null)
        {
            float pulse = 1f;
            if (hoverAnimation)
                pulse += Mathf.Sin(t * 2.2f) * Mathf.Clamp(corePulse, 0f, 0.1f) * open;
            coreVisual.localScale = new Vector3(pulse, pulse, 1f);
        }

        // 能量球亮度呼吸：和上面的缩放呼吸同频，让“光”也跟着呼吸
        if (coreOrbMaterial != null)
        {
            float glowPulse = 1f;
            if (hoverAnimation)
                glowPulse += Mathf.Sin(t * 2.2f) * Mathf.Clamp01(coreGlowPulse);
            coreOrbMaterial.SetFloat("_Pulse", glowPulse);
        }

        // 整体浮空：只动 Rig，不动玩法根节点
        float hover = hoverAnimation
            ? Mathf.Sin(t * Mathf.Max(0f, hoverSpeed)) * Mathf.Max(0f, hoverAmplitude)
            : 0f;
        rig.localPosition = new Vector3(0f, hover, 0f);
    }

    // ==================== 几何 / 贴图 ====================

    /// <summary>
    /// 右上方那一片的轮廓，坐标以这一片的贴图中心为原点。
    /// 外轮廓只在右上角做圆角；左下角（整体正方形中心）按中心圆挖掉四分之一圆。
    /// 顶点顺序：底边 → 右边 → 右上圆角 → 顶边 → 左边 → 中心圆弧。
    /// </summary>
    private Vector2[] BuildPiecePolygon()
    {
        float h = Side;
        float ha = h * 0.5f;
        float rc = CornerR;
        float cr = CoreR;

        var q = new List<Vector2>(ArcSegments * 2 + 6);   // 先按 [0, h] × [0, h] 生成
        q.Add(new Vector2(cr, 0f));                     // 中心圆弧接到底边
        q.Add(new Vector2(h, 0f));                      // 底边右端

        if (rc > 0.0001f)
        {
            // 右上圆角：从右边 (h, h - rc) 绕到顶边 (h - rc, h)
            for (int k = 1; k <= ArcSegments; k++)
            {
                float a = (k / (float)ArcSegments) * Mathf.PI * 0.5f;
                q.Add(new Vector2(h - rc + Mathf.Cos(a) * rc, h - rc + Mathf.Sin(a) * rc));
            }
        }
        else
        {
            q.Add(new Vector2(h, h));
        }

        q.Add(new Vector2(0f, h));                      // 顶边左端（整体正方形的上边中点）
        q.Add(new Vector2(0f, cr));                     // 左边下端，接到中心圆弧

        // 中心圆弧：从 (0, cr) 回到 (cr, 0)，向内凹
        for (int k = 1; k < ArcSegments; k++)
        {
            float a = Mathf.PI * 0.5f - (k / (float)ArcSegments) * Mathf.PI * 0.5f;
            q.Add(new Vector2(Mathf.Cos(a) * cr, Mathf.Sin(a) * cr));
        }

        Vector2 offset = new Vector2(ha, ha);
        Vector2[] result = new Vector2[q.Count];
        for (int i = 0; i < q.Count; i++) result[i] = q[i] - offset;
        return result;
    }

    private Sprite MakePieceSprite(Vector2[] polygon, float worldSize)
    {
        float h = Side;
        float half = h * 0.5f;

        // 两条内侧接缝边和贴着中心圆的圆弧不做倒角：没有描边后如果这里再画倒角，
        // 四片之间和中心孔外面会多出一圈像描边一样的明暗环。
        // 同时避开外轮廓，外轮廓的倒角要保留。
        float skipDepth = EdgeBevelWidth + 0.002f;
        float outer = h - skipDepth;
        Func<Vector2, bool> skipEdge = p =>
        {
            float qx = p.x + half;
            float qy = p.y + half;
            if (qx < skipDepth && qy < outer) return true;
            if (qy < skipDepth && qx < outer) return true;
            return qx < outer && qy < outer &&
                   qx * qx + qy * qy < (CoreR + skipDepth) * (CoreR + skipDepth);
        };

        return Bake(worldSize, worldSize, new Vector2(0.5f, 0.5f),
                    p => SdPolygon(p, polygon),
                    bodyColor, true, skipEdge);
    }

    /// <summary>
    /// 创建核心能量球的运行时材质，并把 Inspector 里的颜色/亮度/噪声参数写进去。
    /// Shader 放在 Assets/Resources 下，所以运行时 Shader.Find 一定能找到；找不到就返回 false 让核心退回烘焙贴图。
    /// </summary>
    private bool TryCreateCoreOrbMaterial()
    {
        Shader shader = Shader.Find("FloatingCross/EnergyOrb");
        if (shader == null)
        {
            Debug.LogWarning("[FloatingCrossEnemy] 找不到 FloatingCross/EnergyOrb Shader，核心改用纯色烘焙贴图。请检查 Assets/Resources/FloatingCrossOrb.shader 是否能正常编译。", this);
            return false;
        }

        coreOrbMaterial = new Material(shader) { name = "FloatingCrossEnergyOrb (Runtime)" };
        generatedAssets.Add(coreOrbMaterial);

        coreOrbMaterial.SetColor("_HotColor", coreHotColor);
        coreOrbMaterial.SetColor("_CoreColor", coreColor);
        coreOrbMaterial.SetColor("_RimColor", coreRimColor);
        coreOrbMaterial.SetColor("_HaloColor", coreHaloColor);
        coreOrbMaterial.SetFloat("_Brightness", Mathf.Max(0f, coreBrightness));
        coreOrbMaterial.SetFloat("_HaloBrightness", Mathf.Max(0f, coreHaloBrightness));
        coreOrbMaterial.SetFloat("_HaloExtent", Mathf.Max(1.05f, coreHaloSize));
        coreOrbMaterial.SetFloat("_NoiseScale", Mathf.Max(0.5f, coreNoiseScale));
        coreOrbMaterial.SetFloat("_NoiseSpeed", Mathf.Max(0f, coreNoiseSpeed));
        coreOrbMaterial.SetFloat("_Swirl", Mathf.Max(0f, coreSwirl));
        coreOrbMaterial.SetFloat("_Seed", 0f);
        coreOrbMaterial.SetFloat("_Pulse", 1f);
        return true;
    }

    /// <summary>
    /// 核心材质只需要一个“UV 铺满整张方片”的精灵；颜色和形状全部由 Shader 用 UV 算出来。
    /// worldSize 是方片的世界边长（核心直径 × 光晕倍数），Shader 里 r=1 对应核心半径。
    /// </summary>
    private Sprite MakeOrbQuadSprite(float worldSize)
    {
        var tex = NewTexture(4, 4);
        var px = new Color32[16];
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
        tex.SetPixels32(px);
        tex.Apply(false, false);

        float ppu = 4f / Mathf.Max(0.001f, worldSize);
        return NewSprite(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), ppu);
    }

    private Sprite MakeCoreSprite(float radius, float pad)
    {
        float worldSize = radius * 2f + pad * 2f;
        return Bake(worldSize, worldSize, new Vector2(0.5f, 0.5f),
                    p => p.magnitude - radius,
                    coreColor, false);
    }

    // ==================== 光栅化 ====================

    private Sprite Bake(float worldW, float worldH, Vector2 pivot,
                        Func<Vector2, float> sdf,
                        Color fill, bool shaded,
                        Func<Vector2, bool> skipEdge = null)
    {
        int pw = Mathf.Max(4, Mathf.RoundToInt(worldW * Mathf.Max(1, pixelsPerUnit)));
        int ph = Mathf.Max(4, Mathf.RoundToInt(worldH * Mathf.Max(1, pixelsPerUnit)));

        var tex = NewTexture(pw, ph);
        var px = new Color32[pw * ph];
        float pxSize = 1f / Mathf.Max(1, pixelsPerUnit);

        for (int y = 0; y < ph; y++)
        {
            for (int x = 0; x < pw; x++)
            {
                Vector2 p = new Vector2(
                    ((x + 0.5f) / pw - pivot.x) * worldW,
                    ((y + 0.5f) / ph - pivot.y) * worldH);

                float d = sdf(p);

                float alpha = Mathf.Clamp01((pxSize * 0.5f - d) / pxSize);
                if (alpha <= 0.001f) continue;

                bool skipped = skipEdge != null && skipEdge(p);

                Color c = fill;
                if (shaded)
                {
                    c = SurfaceFill(fill, p, d, skipped,
                                    p.y / worldH + pivot.y, worldW, worldH, 101);
                    c = ApplyMaterialTexture(c, p);
                }

                c.a *= alpha;
                px[y * pw + x] = c;
            }
        }

        tex.SetPixels32(px);
        tex.Apply(false, false);
        return NewSprite(tex, new Rect(0, 0, pw, ph), pivot, pixelsPerUnit);
    }

    private Texture2D NewTexture(int width, int height)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        generatedAssets.Add(tex);
        return tex;
    }

    private Sprite NewSprite(Texture2D tex, Rect rect, Vector2 pivot, float ppu)
    {
        Sprite sprite = Sprite.Create(tex, rect, pivot, ppu);
        generatedAssets.Add(sprite);
        return sprite;
    }

    private static Color Shade(Color fill, float uy)
    {
        float k = 0.88f + 0.16f * Mathf.Clamp01(uy);
        Color c = fill * k;
        c.a = fill.a;
        return c;
    }

    /// <summary>
    /// 程序化金属表面：把“材质”直接烘进贴图，不依赖任何图片或 Shader。
    /// 纵向渐变、云状明暗、拉丝纹、斜向柔光、边缘内侧倒角暗槽共同产生板材厚度。
    /// skippedEdge 表示这条边是接缝/中心孔边，不做倒角，保持空隙干净。
    /// </summary>
    private Color SurfaceFill(Color fill, Vector2 p, float d, bool skippedEdge,
                              float uy, float worldW, float worldH, int seed)
    {
        float s = Mathf.Clamp01(surfaceStrength);
        if (s <= 0.001f) return Shade(fill, uy);

        // 接了外部材质贴图时，自动减弱程序化纹理，避免两套纹理叠加得又脏又碎；倒角仍保留
        float pattern = s;
        if (materialTextureReady && materialTextureStrength > 0.001f)
            pattern *= 1f - 0.65f * Mathf.Clamp01(materialTextureStrength);

        float k = 0.82f + 0.24f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(uy));
        float minDim = Mathf.Min(worldW, worldH);

        // 大块云状明暗
        float mottle = Fbm(p.x * 4.3f + 11.7f, p.y * 4.3f + 5.1f, seed);
        k *= 1f + (mottle - 0.5f) * 0.15f * pattern;

        // 拉丝金属：两层不同频率的细长噪声叠在一起
        float brush = ValueNoise(p.x * 55f + p.y * 13f, p.y * 6f, seed + 31) * 0.6f
                    + ValueNoise(p.x * 130f - p.y * 30f, p.y * 14f, seed + 47) * 0.4f;
        k += (brush - 0.5f) * 0.11f * pattern;

        // 斜向宽高光
        float q = p.x * 0.62f + p.y * 0.78f + minDim * 0.04f;
        float bandWidth = 0.24f * minDim;
        k += Mathf.Exp(-(q * q) / (bandWidth * bandWidth)) * 0.085f * pattern;

        // 边缘内侧倒角：暗槽 + 柔和内侧高光（从真实外轮廓 d=0 开始向里延伸）
        if (EdgeBevelWidth > 0f && !skippedEdge)
        {
            float bevelWidth = EdgeBevelWidth;
            float t = Mathf.Clamp01(-d / bevelWidth);
            float groove = 0.62f + 0.38f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.62f));
            float ridgeT = t - 0.64f;
            float ridge = 0.09f * Mathf.Exp(-(ridgeT * ridgeT) / (0.17f * 0.17f));
            k = Mathf.Lerp(k, k * groove, s) + ridge * s;
        }

        Color c = fill * Mathf.Clamp(k, 0.35f, 1.35f);
        c.a = fill.a;
        return c;
    }

    /// <summary>
    /// 读取外部材质贴图的平均亮度（只做少量均匀采样，不读整张贴图）。
    /// 采样时用“相对平均亮度”调制原填充色，所以贴图整体偏暗/偏亮不会把敌人整体压黑或洗白，
    /// 贴图自带的色彩倾向仍会按比例保留。
    /// </summary>
    private void PrepareMaterialTexture()
    {
        materialTextureReady = false;
        materialTextureMean = 0.5f;
        if (materialTexture == null) return;

        if (!materialTexture.isReadable)
        {
            Debug.LogWarning("[FloatingCrossEnemy] 外部材质贴图没有开启 Read/Write，本次已忽略材质贴图。请在贴图的 Import Settings 中勾选 Read/Write。", this);
            return;
        }

        const int grid = 64;
        double sum = 0d;
        double weight = 0d;
        for (int y = 0; y < grid; y++)
        {
            float v = (y + 0.5f) / grid;
            for (int x = 0; x < grid; x++)
            {
                float u = (x + 0.5f) / grid;
                Color sample = materialTexture.GetPixelBilinear(u, v);
                double a = sample.a;
                if (a <= 0.0001d) continue;
                double lum = 0.2126f * sample.r + 0.7152f * sample.g + 0.0722f * sample.b;
                sum += lum * a;
                weight += a;
            }
        }

        if (weight > 0d)
            materialTextureMean = Mathf.Clamp((float)(sum / weight), 0.08f, 0.92f);
        materialTextureReady = true;
    }

    /// <summary>
    /// 在程序化表面之上叠加外部材质贴图：按世界单位采样（四片之间纹理密度一致），
    /// 用贴图相对平均亮度的颜色去调制原填充色；alpha 和倒角结构不受影响。
    /// </summary>
    private Color ApplyMaterialTexture(Color c, Vector2 p)
    {
        if (!materialTextureReady || materialTextureStrength <= 0.001f) return c;

        float size = Mathf.Max(0.01f, materialWorldSize);
        Vector2 q = p + materialTextureOffset;

        // 正数角度 = 贴图视觉上逆时针旋转
        if (Mathf.Abs(materialTextureRotation) > 0.0001f)
        {
            float rad = materialTextureRotation * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            q = new Vector2(q.x * cos + q.y * sin,
                            -q.x * sin + q.y * cos);
        }

        float u = q.x / size;
        float v = q.y / size;

        // 按导入设置的 Wrap Mode 处理越界：Repeat 平铺、Mirror 镜像，其余按 Clamp
        TextureWrapMode wrap = materialTexture.wrapMode;
        if (wrap == TextureWrapMode.Repeat)
        {
            u = Mathf.Repeat(u, 1f);
            v = Mathf.Repeat(v, 1f);
        }
        else if (wrap == TextureWrapMode.Mirror)
        {
            u = Mathf.PingPong(u, 1f);
            v = Mathf.PingPong(v, 1f);
        }
        else
        {
            u = Mathf.Clamp01(u);
            v = Mathf.Clamp01(v);
        }

        Color texel = materialTexture.GetPixelBilinear(u, v);
        float invMean = 1f / materialTextureMean;
        float s = Mathf.Clamp01(materialTextureStrength);

        c.r *= Mathf.Lerp(1f, Mathf.Clamp(texel.r * invMean, 0.15f, 2.5f), s);
        c.g *= Mathf.Lerp(1f, Mathf.Clamp(texel.g * invMean, 0.15f, 2.5f), s);
        c.b *= Mathf.Lerp(1f, Mathf.Clamp(texel.b * invMean, 0.15f, 2.5f), s);
        return c;
    }

    private static float Fbm(float x, float y, int seed)
    {
        return ValueNoise(x, y, seed) * 0.55f
             + ValueNoise(x * 2.03f + 17.3f, y * 2.03f + 9.1f, seed + 1) * 0.28f
             + ValueNoise(x * 4.1f + 3.7f, y * 4.1f + 8.1f, seed + 2) * 0.17f;
    }

    private static float ValueNoise(float x, float y, int seed)
    {
        int ix = Mathf.FloorToInt(x);
        int iy = Mathf.FloorToInt(y);
        float fx = x - ix;
        float fy = y - iy;
        float ux = fx * fx * (3f - 2f * fx);
        float uy = fy * fy * (3f - 2f * fy);
        float a = Hash01(ix, iy, seed);
        float b = Hash01(ix + 1, iy, seed);
        float c = Hash01(ix, iy + 1, seed);
        float d = Hash01(ix + 1, iy + 1, seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy);
    }

    private static float Hash01(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0x00FFFFFFu) / 16777215f;
        }
    }

    // ==================== SDF ====================

    private static float SdPolygon(Vector2 p, Vector2[] v)
    {
        float d = Vector2.Dot(p - v[0], p - v[0]);
        float s = 1f;

        for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
        {
            Vector2 e = v[j] - v[i];
            Vector2 w = p - v[i];
            float t = Mathf.Clamp01(Vector2.Dot(w, e) / Mathf.Max(1e-6f, Vector2.Dot(e, e)));
            Vector2 b = w - e * t;
            d = Mathf.Min(d, Vector2.Dot(b, b));

            bool c1 = p.y >= v[i].y;
            bool c2 = p.y < v[j].y;
            bool c3 = e.x * w.y > e.y * w.x;
            if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
        }

        return s * Mathf.Sqrt(d);
    }
}
