using UnityEngine;

/// <summary>
/// 方块敌人（外观版）—— 纯程序化绘制，零美术资源，挂上就能看。
///
/// 两个状态：
///   · 待机（未展开）：四个角嵌在身体上，整体是一个**完整的长方形**，只有四条斜接缝。
///   · 活跃（已展开）：四个角沿切口法线弹出去，变成手和脚，中间有机械臂连着。
///   · 身体正中有一枚圆形装饰（大圆 + 三个小圆），无论待机还是展开都一直旋转。
///   · 金属材质（拉丝、云状明暗、斜向柔光、描边内侧倒角暗槽）全部在生成贴图时程序化烘焙，
///     仍然零美术资源；材质强度由 surfaceStrength 控制。
///
/// 关于比例（重要）：
///   身体 = 长方形挖掉四个角。横竖两个方向挖掉的长度**可以不一样**：
///     cornerCutX —— 上/下边缘各挖掉多少（决定角块横向宽度）
///     cornerCutY —— 左/右边缘各挖掉多少（决定角块纵向高度）
///   两者相等时切口正好 45°；不相等时角块会比 45° 更宽或更高，
///   这样才配得上手绘草稿里"角块很大"的比例。
///
/// 碰撞、重力与地面：
///   身体一个 BoxCollider2D、四个角各一个 PolygonCollider2D，根上自动补一个
///   **Static** Rigidbody2D 合成复合碰撞体（不参与物理模拟，避免和"脚本每帧摆位置"打架），
///   用来做受击/攻击判定和物理查询。
///   防穿地不靠碰撞体，而是：
///   · 受重力（useGravity）往下落；落地用"脚底最低点"判地面（groundY 或 groundMask
///     射线检测），把根节点（主体）钳制到地面。手脚都是主体子物体，自然跟随下落。
///
/// 行走：
///   下方两个角是"脚"，上方两个角+身体是"身体"。一步三拍：前脚抬起迈出→
///   身体平移到最终位置→后脚抬起迈出；每拍之间可以停顿，模拟机械感。
///   行走方向由 walkDirection 决定（机器人左右对称，方向只决定哪只脚先迈）。
///   外部调用 SetWalking(false) 不会立刻急停：当前这一步会完整走完、脚回到
///   中立位之后才停，避免动画播到一半被硬拉回去产生抽搐。
///
/// 用法：挂到空物体上 → Play，行动完全由外部脚本通过 API 控制：
///   SetDeployed(bool) / SetWalking(bool) / SetWalkDirection(float)。
///   本脚本没有任何内置调试按键。
///   要看到"下落"：把它放在半空（或地面之上），地面层设 groundMask，或用 groundY 指定地面高度。
/// </summary>
public class BoxEnemy : MonoBehaviour
{
    [Header("身体（6 : 8）")]
    [Tooltip("身体总宽度（世界单位）。和高度保持 6:8 → 长方形")]
    public float bodyWidth = 1.20f;
    [Tooltip("身体总高度（世界单位）")]
    public float bodyHeight = 1.60f;

    [Header("四个角（每个都是 2 : 3）")]
    [Tooltip("上/下边缘各挖掉多少 = 角块的横向宽度（2 份）")]
    [Range(0.05f, 0.45f)] public float cornerCutX = 0.40f;
    [Tooltip("左/右边缘各挖掉多少 = 角块的纵向高度（3 份）")]
    [Range(0.05f, 0.60f)] public float cornerCutY = 0.60f;

    [Header("配色")]
    public Color bodyColor = new Color(0.24f, 0.25f, 0.29f, 1f);
    [Tooltip("角块颜色。和身体接近 → 待机时整体读作一块长方形；想强调可拆分可以调亮一点")]
    public Color cornerColor = new Color(0.27f, 0.28f, 0.33f, 1f);
    public Color outlineColor = new Color(0.80f, 0.82f, 0.86f, 1f);
    [Tooltip("描边宽度（世界单位）")]
    public float outlineWidth = 0.026f;
    [Tooltip("机械臂颜色")]
    public Color armColor = new Color(0.62f, 0.64f, 0.70f, 1f);

    [Header("材质（程序化烘焙）")]
    [Tooltip("0 = 原来的纯色渐变；1 = 完整金属材质（拉丝 + 云状明暗 + 斜向柔光 + 描边内侧倒角）。改完重新进 Play 生效")]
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

    [Header("展开（待机 ↔ 活跃）")]
    [Tooltip("四个角沿切口法线弹出去多远")]
    public float deployDistance = 0.55f;
    [Tooltip("展开/收回用多久（秒）")]
    public float deployTime = 0.28f;
    [Tooltip("一开始就是展开状态")]
    public bool startDeployed = false;

    [Header("机械臂")]
    [Tooltip("机械臂粗细")]
    public float armWidth = 0.045f;

    [Header("中央旋转装饰")]
    [Tooltip("在身体正中显示会旋转的圆形装饰")]
    public bool showCoreDecoration = true;
    [Tooltip("大圆直径占身体短边的比例；三个小圆会按这个尺寸自动缩放")]
    [Range(0.20f, 0.85f)] public float coreDiameterRatio = 0.46f;
    [Tooltip("大圆盘的填充色")]
    public Color coreColor = new Color(0.15f, 0.17f, 0.22f, 1f);
    [Tooltip("三个小圆的填充色")]
    public Color coreBeadColor = new Color(0.62f, 0.64f, 0.70f, 1f);
    [Tooltip("持续旋转速度（度/秒）：正数逆时针，负数顺时针，0 = 不转")]
    public float coreSpinSpeed = 45f;
    [Tooltip("初始旋转角度（度）")]
    public float coreStartAngle = 0f;
    [Tooltip("三个小圆的圆心到中心的距离（占大圆半径的比例）")]
    [Range(0.20f, 0.78f)] public float coreBeadOrbit = 0.46f;
    [Tooltip("小圆半径占大圆半径的比例")]
    [Range(0.06f, 0.30f)] public float coreBeadSize = 0.15f;

    [Header("待机小动作")]
    public bool idleAnimation = true;
    [Tooltip("展开时身体轻微的呼吸幅度（0 = 完全静止）")]
    [Range(0f, 0.05f)] public float bodyBreath = 0.006f;
    [Tooltip("展开时手脚轻微浮动的幅度")]
    public float limbBob = 0.006f;

    [Header("渲染")]
    public int sortingOrder = 12;
    [Tooltip("贴图精度：每世界单位多少像素")]
    [Range(32, 256)] public int pixelsPerUnit = 200;

    [Header("碰撞体（2D）")]
    [Tooltip("给身体和四个角自动挂 Collider2D；根节点会自动补一个 Static Rigidbody2D，子碰撞体合成一个复合体")]
    public bool autoColliders = true;
    [Tooltip("角的碰撞体做成 Trigger：适合只做攻击/受击判定；不勾就是实体碰撞")]
    public bool limbCollidersAreTriggers = false;

    [Header("地面 / 重力")]
    [Tooltip("受重力影响，会往下落，直到脚底接触地面")]
    public bool useGravity = true;
    [Tooltip("重力加速度（正值，方向向下）")]
    public float gravity = 30f;
    [Tooltip("最大下落速度")]
    public float maxFallSpeed = 20f;
    [Tooltip("脚底钳制：把脚底贴在地面上，不陷进去")]
    public bool standOnGround = true;
    [Tooltip("地面层：设置后向下打射线检测真实地面高度；没命中则用 groundY")]
    public LayerMask groundMask;
    [Tooltip("地面世界高度（groundMask 未命中时使用）")]
    public float groundY = 0f;

    [Header("行走")]
    [Tooltip("是否请求行走（运行时状态）。建议外部脚本用 SetWalking() 控制；停止会先把当前这一步走完")]
    public bool walking = false;
    [Tooltip("行走方向：+1 向右，-1 向左（机器人左右对称，方向只决定哪只脚先迈）")]
    public float walkDirection = 1f;
    [Tooltip("每步身体前进的距离（世界单位）")]
    public float stepDistance = 0.5f;
    [Tooltip("迈步时脚抬起的最大高度")]
    public float footLiftHeight = 0.25f;
    [Tooltip("前/后脚迈一步用的时间（秒）")]
    public float footStepTime = 0.3f;
    [Tooltip("身体平移用的时间（秒）")]
    public float bodyStepTime = 0.25f;
    [Tooltip("每个过程之间的停顿，模拟机械感（秒）")]
    public float pauseBetweenPhases = 0.12f;
    [Tooltip("自动把行走产生的位移应用到根节点。玩家/外部脚本控制时关掉，由它自己移动根节点")]
    public bool autoAdvance = true;

    // ---------- 运行时 ----------
    private Transform rig;                                   // 外观根：抬高只动它，敌人根节点不动
    private readonly Vector2[][] cornerTris = new Vector2[4][]; // 角块贴图局部三角形（碰撞/落地共用）
    private Transform body;
    private readonly Transform[] corners = new Transform[4];
    private readonly SpriteRenderer[] cornerRenderers = new SpriteRenderer[4];
    private readonly int[] cornerSpriteIndex = new int[4];   // 0=不镜像 1=镜像
    private Sprite[] seamSprites;      // 待机：斜边不描边，接缝只留身体那一条细线
    private Sprite[] solidSprites;     // 展开：三条边都有描边
    private readonly Transform[] arms = new Transform[4];
    private readonly SpriteRenderer[] armRenderers = new SpriteRenderer[4];
    private Transform core;                                 // 中央旋转装饰（大圆 + 三个小圆）
    private float coreAngle;                                // 装饰当前旋转角度（度）
    private bool materialTextureReady;                      // 外部材质贴图是否可用（已开启 Read/Write）
    private float materialTextureMean = 0.5f;               // 贴图平均亮度，用来把贴图调制标准化
    private readonly Vector2[] dirs = new Vector2[4];        // 每个角块"向外"的法线方向
    private readonly Vector2[] cornerRest = new Vector2[4];  // 角块静止位置（三角形重心）
    private readonly Vector2[] armAnchor = new Vector2[4];   // 机械臂在身体上的锚点（切口中点）
    private readonly Vector3[] cornerOffset = new Vector3[4];// 外部施加的偏移（给以后的动作）
    private readonly float[] cornerBaseAngle = new float[4]; // 生成时定下的基础朝向
    private readonly float[] cornerExtraAngle = new float[4];// 外部附加旋转（可单独转每个角）
    private readonly bool[] cornerPinned = new bool[4];      // 钉住：忽略 idle bob 和 walkOffset

    private bool deployedTarget;
    private float deployT;
    private bool collapsePending;         // 收拢请求：等当前这一步走完再收

    // ---- 行走状态机 ----
    private enum WalkPhase { FrontFoot, PauseFront, Body, PauseBody, BackFoot, PauseBack }
    private WalkPhase walkPhase = WalkPhase.FrontFoot;
    private float walkPhaseT;             // 当前阶段计时（秒）
    private float walkPhaseDur;           // 当前阶段总时长
    private int frontFootIdx = 3;         // 前脚 = 行进方向那一侧的下角
    private int backFootIdx = 2;          // 后脚 = 另一侧下角
    private float stepSign = 1f;          // +1 右 / -1 左
    private float footXFront, footXBack;  // 前/后脚相对中立位的额外 x 偏移（rig 局部）
    private float liftFront, liftBack;    // 前/后脚当前抬起高度（瞬态）
    private readonly Vector2[] walkOffset = new Vector2[4];
    private bool walkActive;              // 是否正在走一步（收到停止请求后仍为 true，直到这一步走完）
    private bool movementLocked;          // 攻击等状态锁住移动，防止输入控制器重新请求行走
    private float bodyTPrev;              // 上一帧 Body 阶段的插值进度（算 WalkStep 增量用）
    private Vector2 walkStep;             // 本帧由行走产生的身体位移（世界单位）
    private float velY;                   // 当前下落速度（重力）
    // 当前阶段起止值（进入阶段时快照，用于插值）
    private float mFront0, mFront1, mBack0, mBack1, mRoot0, mRoot1;

    // 供外部移动脚本读取：本帧应前进多少；以及整步的平均速度
    public Vector2 WalkStep => walkStep;
    public float CycleTime => footStepTime + bodyStepTime + footStepTime + pauseBetweenPhases * 3f;
    public float WalkSpeed => stepDistance / Mathf.Max(0.0001f, CycleTime);

    private static readonly Vector2[] Signs =
    {
        new Vector2(-1f,  1f),   // 0 左上
        new Vector2( 1f,  1f),   // 1 右上
        new Vector2(-1f, -1f),   // 2 左下
        new Vector2( 1f, -1f)    // 3 右下
    };

    private float CutX => Mathf.Clamp(cornerCutX, 0.02f, bodyWidth * 0.45f);
    private float CutY => Mathf.Clamp(cornerCutY, 0.02f, bodyHeight * 0.45f);

    // ==================== 生成 ====================

    void Awake()
    {
        deployedTarget = startDeployed;
        deployT = startDeployed ? 1f : 0f;
        coreAngle = coreStartAngle;
        PrepareMaterialTexture();
        Build();
    }

    [ContextMenu("把地面高度设为身体底边")]
    private void SnapGroundToBody()
    {
        groundY = BodyBottomY();
    }

    private float BodyBottomY()
    {
        return transform.position.y - bodyHeight * 0.5f * transform.lossyScale.y;
    }

    // 只在 Awake 构建一次：改尺寸/配色后进 Play 生效。
    // 不提供运行时 Rebuild：它会删掉根节点下的自定义子物体，并不断产生不会自动回收的运行时贴图。
    private void Build()
    {
        float hw = bodyWidth * 0.5f;
        float hh = bodyHeight * 0.5f;
        float cx = CutX;
        float cy = CutY;

        // 清掉场景里可能残留的旧 Rig（比如之前生成过又被保存下来的）
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child.name != "Rig") continue;
            if (Application.isPlaying) Destroy(child.gameObject);
            else DestroyImmediate(child.gameObject);
        }

        // ---- 外观根节点：落地抬高只动它，敌人根节点（玩法位置）保持不动 ----
        var rigGo = new GameObject("Rig");
        rigGo.transform.SetParent(transform, false);
        rig = rigGo.transform;

        // 碰撞体只负责"被查询/被打中"，不参与物理模拟。
        // 必须是 Static 刚体：Kinematic/Dynamic 刚体会在 FixedUpdate 里把自身位置写回
        // Transform，而本脚本是每帧直接摆 Transform 的，两者会打架 → 看起来"不移动/抽搐"。
        if (autoColliders)
        {
            var rb = GetComponent<Rigidbody2D>();
            if (rb == null) rb = gameObject.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Static;

            var bodyCol = rigGo.AddComponent<BoxCollider2D>();
            bodyCol.size = new Vector2(bodyWidth, bodyHeight);
        }

        // ---- 身体：长方形挖掉四个角 ----
        var bodyGo = new GameObject("Body");
        bodyGo.transform.SetParent(rig, false);
        var bodySr = bodyGo.AddComponent<SpriteRenderer>();
        bodySr.sprite = MakeBodySprite();
        bodySr.sortingOrder = sortingOrder + 3;
        body = bodyGo.transform;

        // ---- 身体正中的旋转圆盘：大圆里带三个小圆，整体绕中心旋转 ----
        BuildCoreDecoration();

        // ---- 四角贴图：待机版（斜边不描边，接缝细）/ 展开版（三条边都描边）----
        seamSprites = new[]
        {
            MakeCornerSprite(false, true),
            MakeCornerSprite(true, true)
        };
        solidSprites = new[]
        {
            MakeCornerSprite(false, false),
            MakeCornerSprite(true, false)
        };

        // ---- 四个角块 + 四根机械臂 ----
        for (int i = 0; i < 4; i++)
        {
            Vector2 sign = Signs[i];

            // 长方形原本的角
            Vector2 corner = new Vector2(sign.x * hw, sign.y * hh);
            // 切口这条斜边的两个端点
            Vector2 a = new Vector2(sign.x * (hw - cx), sign.y * hh);
            Vector2 b = new Vector2(sign.x * hw, sign.y * (hh - cy));
            // 斜边中点：角块的枢轴就放在这里
            Vector2 mid = (a + b) * 0.5f;

            // 斜边方向 u，以及指向身体外侧的法线 v
            Vector2 u = (b - a).normalized;
            Vector2 v = new Vector2(-u.y, u.x);
            if (Vector2.Dot(v, corner - mid) < 0f) v = -v;

            // v 一旦翻转，局部坐标系就成了左手系（贴图 +X 实际指向 -u），
            // 直角顶点会跑到斜边的另一侧。这种角必须用水平镜像的那张图。
            Vector2 localRight = new Vector2(v.y, -v.x);   // 贴图 +X 在世界中的方向
            bool mirrored = Vector2.Dot(localRight, u) < 0f;

            // 与 MakeCornerSprite 一致的局部三角形（底边中点坐标系）
            float th = Mathf.Sqrt(cx * cx + cy * cy);
            float tApexY = cx * cy / th;
            float tApexX = (cx * cx - cy * cy) / (2f * th);
            if (mirrored) tApexX = -tApexX;

            var triLocal = new[]
            {
                new Vector2(-th * 0.5f, 0f),
                new Vector2( th * 0.5f, 0f),
                new Vector2(tApexX, tApexY)
            };

            // 让贴图的 +Y 朝外
            float angle = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg - 90f;

            // 机械臂连接点 = 三角形重心：
            // 角块 Transform 的原点放到重心，顶点改成相对重心的坐标；
            // Sprite 子物体反向偏移，贴图看起来仍然在原来的位置。
            Vector2 centroidLocal = (triLocal[0] + triLocal[1] + triLocal[2]) / 3f;
            cornerTris[i] = new[]
            {
                triLocal[0] - centroidLocal,
                triLocal[1] - centroidLocal,
                triLocal[2] - centroidLocal
            };

            Vector2 centroidPos = mid + (Vector2)(Quaternion.Euler(0f, 0f, angle) * (Vector3)centroidLocal);

        dirs[i] = v;
        armAnchor[i] = mid;
        cornerRest[i] = centroidPos;
        cornerOffset[i] = Vector3.zero;
        cornerBaseAngle[i] = angle;
        cornerExtraAngle[i] = 0f;
        cornerPinned[i] = false;

            // 机械臂：1x1 白方块拉长而成
            var armGo = new GameObject("Arm" + i);
            armGo.transform.SetParent(rig, false);
            armGo.transform.localScale = new Vector3(armWidth, 0.0001f, 1f);
            var armSr = armGo.AddComponent<SpriteRenderer>();
            armSr.sprite = MakeSolidSprite();
            armSr.color = armColor;
            armSr.sortingOrder = sortingOrder + 2;   // 画在角块之上，机械臂才能连到重心
            armSr.enabled = false;
            arms[i] = armGo.transform;
            armRenderers[i] = armSr;

            // 角块根节点：原点在三角形重心，机械臂连到这里
            var cornerGo = new GameObject("Corner" + i);
            cornerGo.transform.SetParent(rig, false);
            cornerGo.transform.localPosition = centroidPos;
            cornerGo.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
            corners[i] = cornerGo.transform;

            // 贴图子物体：反向偏移，视觉位置保持原样
            var visualGo = new GameObject("Sprite");
            visualGo.transform.SetParent(cornerGo.transform, false);
            visualGo.transform.localPosition = -centroidLocal;
            var cornerSr = visualGo.AddComponent<SpriteRenderer>();
            cornerSr.sprite = seamSprites[mirrored ? 1 : 0];
            cornerSr.sortingOrder = sortingOrder + 1;
            cornerRenderers[i] = cornerSr;
            cornerSpriteIndex[i] = mirrored ? 1 : 0;

            // 角块碰撞体：精确贴合三角形，挂在角块根节点上，随 Transform 自动走
            if (autoColliders)
            {
                var poly = cornerGo.AddComponent<PolygonCollider2D>();
                poly.isTrigger = limbCollidersAreTriggers;
                poly.pathCount = 1;
                poly.SetPath(0, cornerTris[i]);
            }
        }
    }

    /// <summary>
    /// 中央圆形装饰：一个大圆盘 + 三个均匀分布在内侧的小圆。
    /// 全部挂在 Rig 中心，三个小圆是 Core 的子物体，Core 自转时它们跟着绕中心转。
    /// </summary>
    private void BuildCoreDecoration()
    {
        if (!showCoreDecoration) return;

        float diameter = Mathf.Min(bodyWidth, bodyHeight)
                         * Mathf.Clamp(coreDiameterRatio, 0.20f, 0.85f);
        diameter = Mathf.Max(0.04f, diameter);
        float radius = diameter * 0.5f;
        float orbit = radius * Mathf.Clamp(coreBeadOrbit, 0.20f, 0.78f);
        float beadRadius = Mathf.Max(0.01f, radius * Mathf.Clamp(coreBeadSize, 0.06f, 0.30f));

        // 小圆比较小，描边用细一点，避免描边把填充色完全盖住
        float coreEdge = Mathf.Min(outlineWidth, radius * 0.25f);
        float beadEdge = Mathf.Min(outlineWidth * 0.55f, beadRadius * 0.60f);

        var coreGo = new GameObject("Core");
        coreGo.transform.SetParent(rig, false);
        coreGo.transform.localPosition = Vector3.zero;
        coreGo.transform.localRotation = Quaternion.Euler(0f, 0f, coreAngle);
        core = coreGo.transform;

        var coreSr = coreGo.AddComponent<SpriteRenderer>();
        coreSr.sprite = MakeCircleSprite(diameter, coreColor, coreEdge);
        coreSr.sortingOrder = sortingOrder + 4;

        Sprite beadSprite = MakeCircleSprite(beadRadius * 2f, coreBeadColor, beadEdge);
        for (int i = 0; i < 3; i++)
        {
            float a = (90f + i * 120f) * Mathf.Deg2Rad;
            var beadGo = new GameObject("Bead" + i);
            beadGo.transform.SetParent(core, false);
            beadGo.transform.localPosition =
                new Vector3(Mathf.Cos(a) * orbit, Mathf.Sin(a) * orbit, 0f);

            var beadSr = beadGo.AddComponent<SpriteRenderer>();
            beadSr.sprite = beadSprite;
            beadSr.sortingOrder = sortingOrder + 5;
        }
    }

    // ==================== 对外接口 ====================

    /// <summary>
    /// 展开 / 收拢。
    /// 收拢时会先停止行走；如果当前正在走一步，会等这一步走完再收，
    /// 避免把脚硬拉回中立位造成抽搐。
    /// </summary>
    public void SetDeployed(bool on)
    {
        if (on)
        {
            deployedTarget = true;
            collapsePending = false;
            return;
        }

        SetWalking(false);
        if (walkActive) collapsePending = true;
        else deployedTarget = false;
    }

    public bool IsDeployed => deployedTarget;
    /// <summary>展开动画是否已经播完（deployT ≈ 1）。</summary>
    public bool IsFullyDeployed => deployT >= 0.999f;

    /// <summary>
    /// 外部控制：请求开始/停止行走。
    /// 停止不会立刻急停，而是先把当前这一步完整走完（前脚迈出 → 身体平移 → 后脚收回），
    /// 脚回到中立位后再停；如果正处在步末停顿，则立即停。
    /// </summary>
    public void SetWalking(bool on)
    {
        if (movementLocked) on = false;
        walking = on;
    }

    /// <summary>
    /// 锁住/解锁移动。攻击等动作期间锁住，输入控制器调用 SetWalking(true) 也会被忽略。
    /// 解锁后由控制器重新请求行走。
    /// </summary>
    public void SetMovementLocked(bool locked)
    {
        movementLocked = locked;
        if (locked) walking = false;
    }

    public bool IsMovementLocked => movementLocked;

    /// <summary>外部控制：设置行走方向（+1 向右 / -1 向左）。转向在下一步开头生效。</summary>
    public void SetWalkDirection(float direction)
    {
        walkDirection = direction >= 0f ? 1f : -1f;
    }

    /// <summary>
    /// 是否正在走一步。外部接管移动（autoAdvance = false）时，应持续把 WalkStep
    /// 应用到根节点，直到这个属性变成 false，否则这一步会“原地迈腿”。
    /// </summary>
    public bool IsStepping => walkActive;

    /// <summary>在展开位置基础上再给某个角块加偏移。0=左上 1=右上 2=左下 3=右下。</summary>
    public void SetCornerOffset(int index, Vector2 offset)
    {
        if (index < 0 || index >= cornerOffset.Length) return;
        cornerOffset[index] = offset;
    }

    public Transform GetCorner(int index)
    {
        if (index < 0 || index >= corners.Length) return null;
        return corners[index];
    }

    /// <summary>
    /// 让外观根 Rig 绕 Rig 局部空间中的 pivot 旋转（用于身体后仰/前倾）。
    /// 只影响视觉和碰撞体，不影响根节点的玩法位置；pivot 在根节点空间中保持不动。
    /// </summary>
    public void SetRigLean(float angleDegrees, Vector2 pivotInRig)
    {
        SetRigPose(angleDegrees, pivotInRig, Vector2.zero);
    }

    /// <summary>
    /// 让外观根 Rig 绕 pivot 旋转，并额外平移 extraTranslation（根节点空间）。
    /// 用于“后脚固定、但身体沿后脚臂方向被推开/拉近”的情况。
    /// </summary>
    public void SetRigPose(float angleDegrees, Vector2 pivotInRig, Vector2 extraTranslation)
    {
        if (rig == null) return;

        Quaternion rot = Quaternion.Euler(0f, 0f, angleDegrees);
        Vector3 pivot = pivotInRig;
        Vector3 rotatedPivot = rot * pivot;

        rig.localRotation = rot;
        rig.localPosition = pivot - rotatedPivot + (Vector3)extraTranslation;
    }

    /// <summary>恢复外观根 Rig 的默认姿态（不旋转、不偏移）。</summary>
    public void ResetRigLean()
    {
        if (rig == null) return;
        rig.localRotation = Quaternion.identity;
        rig.localPosition = Vector3.zero;
    }

    /// <summary>
    /// 某个角块三角形最低顶点在 Rig 局部空间中的位置（已去掉 Rig 自身的旋转/偏移）。
    /// 用来给 SetRigLean 提供“后脚着地点”作为旋转轴。
    /// </summary>
    public Vector2 GetLowestCornerPointInRig(int index)
    {
        if (rig == null || index < 0 || index >= 4) return Vector2.zero;

        Transform c = corners[index];
        if (c == null || cornerTris[index] == null) return Vector2.zero;

        float minY = float.PositiveInfinity;
        Vector3 best = Vector3.zero;
        for (int k = 0; k < 3; k++)
        {
            Vector3 world = c.TransformPoint(cornerTris[index][k]);
            if (world.y < minY)
            {
                minY = world.y;
                best = world;
            }
        }

        return rig.InverseTransformPoint(best);
    }

    /// <summary>角块连接臂在 Rig 局部空间的锚点（切口中点）。</summary>
    public Vector2 GetCornerAnchorLocal(int index)
    {
        if (index < 0 || index >= 4) return Vector2.zero;
        return armAnchor[index];
    }

    /// <summary>
    /// 角块当前展开到的基础位置（不含 offset / 行走偏移 / idle bob）。
    /// 缩短机械臂时用它把目标位置换算回 offset。
    /// </summary>
    public Vector2 GetCornerBaseLocal(int index)
    {
        if (index < 0 || index >= 4) return Vector2.zero;
        float e = Mathf.SmoothStep(0f, 1f, deployT);
        return cornerRest[index] + dirs[index] * (deployDistance * e);
    }

    /// <summary>把 Rig 局部坐标转成世界坐标（调试 Gizmo 用）。</summary>
    public Vector3 RigPointToWorld(Vector2 localPoint)
    {
        if (rig == null) return transform.TransformPoint(localPoint);
        return rig.TransformPoint(localPoint);
    }

    /// <summary>给单个角块附加局部旋转（度）。0 = 生成时的朝向。</summary>
    public void SetCornerRotation(int index, float extraAngleDegrees)
    {
        if (index < 0 || index >= 4) return;
        cornerExtraAngle[index] = extraAngleDegrees;
    }

    /// <summary>清掉所有角块的附加旋转。</summary>
    public void ResetCornerRotations()
    {
        for (int i = 0; i < 4; i++) cornerExtraAngle[i] = 0f;
    }

    /// <summary>
    /// 钉住某个角：忽略 idle bob 和 walkOffset，只由 offset / rotation 控制。
    /// 用来把后脚完全钉死在地面（位置和朝向都不动）。
    /// </summary>
    public void SetCornerPinned(int index, bool pinned)
    {
        if (index < 0 || index >= 4) return;
        cornerPinned[index] = pinned;
    }

    /// <summary>取消所有角块的钉住状态。</summary>
    public void ClearCornerPins()
    {
        for (int i = 0; i < 4; i++) cornerPinned[i] = false;
    }

    // ==================== 每帧 ====================

    void Update()
    {
        if (movementLocked) walking = false;

        if (walking)
        {
            deployedTarget = true;   // 走路必须先展开站立
            collapsePending = false;
        }

        float target = deployedTarget ? 1f : 0f;
        if (deployTime <= 0.0001f) deployT = target;
        else deployT = Mathf.MoveTowards(deployT, target, Time.deltaTime / deployTime);

        UpdateWalk();

        // 动画只负责“身体这一拍该前进多少”，真正移动根节点在这里做（可被外部脚本接管）
        if (autoAdvance && walkStep != Vector2.zero)
            transform.position += (Vector3)walkStep;

        // 重力：纵向下落（横向由行走/控制决定，纵向由重力+地面钳制决定）
        if (useGravity)
        {
            velY -= gravity * Time.deltaTime;
            if (velY < -maxFallSpeed) velY = -maxFallSpeed;
            transform.position += Vector3.up * (velY * Time.deltaTime);
        }
    }

    void LateUpdate()
    {
        float e = Mathf.SmoothStep(0f, 1f, deployT);
        float t = Time.time;

        // 中央装饰始终自转；挂在 Rig 上，所以身体呼吸不会把它压扁，倾斜/翻滚时会一起动
        if (core != null)
        {
            coreAngle = Mathf.Repeat(coreAngle + coreSpinSpeed * Time.deltaTime, 360f);
            core.localRotation = Quaternion.Euler(0f, 0f, coreAngle);
        }

        // 接缝贴图切换：一离开身体就换成完整描边的版本
        Sprite[] wanted = deployT > 0.02f ? solidSprites : seamSprites;
        if (wanted != null)
        {
            for (int i = 0; i < 4; i++)
            {
                if (cornerRenderers[i] == null) continue;
                Sprite s = wanted[cornerSpriteIndex[i]];
                if (cornerRenderers[i].sprite != s) cornerRenderers[i].sprite = s;
            }
        }

        if (body != null)
        {
            float b = (idleAnimation ? Mathf.Sin(t * 2f) * bodyBreath : 0f) * e;
            body.localScale = new Vector3(1f - b * 0.5f, 1f + b, 1f);
        }

        for (int i = 0; i < 4; i++)
        {
            if (corners[i] == null) continue;

            if (cornerPinned[i])
            {
                // 钉住的角不参与呼吸和行走摆动，位置/朝向完全由外部 offset + rotation 决定
                corners[i].localPosition =
                    cornerRest[i] + dirs[i] * (deployDistance * e) + (Vector2)cornerOffset[i];
            }
            else
            {
                float bob = (idleAnimation ? Mathf.Sin(t * 2.4f + i * 1.7f) * limbBob : 0f) * e;
                Vector2 pos = cornerRest[i] + dirs[i] * (deployDistance * e + bob)
                              + (Vector2)cornerOffset[i] + walkOffset[i];
                corners[i].localPosition = pos;
            }

            corners[i].localRotation =
                Quaternion.Euler(0f, 0f, cornerBaseAngle[i] + cornerExtraAngle[i]);
        }

        if (standOnGround) ApplyGround();

        for (int i = 0; i < 4; i++)
        {
            if (corners[i] == null) continue;
            UpdateArm(i, armAnchor[i], corners[i].localPosition);
        }
    }

    /// <summary>
    /// 脚底钳制：找出四个角（手和脚）最低的那个顶点，若低于地面就把根节点抬回来，
    /// 同时清掉下落速度（落地）。现在作用在根节点（主体）上，而不是外观子节点，
    /// 所以重力和落地都跟着主体走，动画（手脚）作为子物体自然跟随。
    /// </summary>
    private void ApplyGround()
    {
        float ground = ResolveGroundY();

        float minY = float.PositiveInfinity;
        for (int i = 0; i < 4; i++)
        {
            if (corners[i] == null || cornerTris[i] == null) continue;
            for (int k = 0; k < 3; k++)
                minY = Mathf.Min(minY, corners[i].TransformPoint(cornerTris[i][k]).y);
        }
        if (float.IsPositiveInfinity(minY)) return;

        float penetration = ground - minY;
        if (penetration > 0f)
        {
            Vector3 p = transform.position;
            p.y += penetration;
            transform.position = p;
            velY = 0f;
        }
    }

    /// <summary>
    /// 地面高度：优先用射线检测真实地面碰撞体，否则用 groundY 字段。
    /// 查询会跳过自己、玩家和其他敌人，避免把角色头顶当成地面。
    /// </summary>
    private float ResolveGroundY()
    {
        Vector2 origin = new Vector2(transform.position.x, transform.position.y + bodyHeight * 0.5f + 1f);
        return BoxEnemyGround.ResolveGroundY(transform, origin, groundMask, groundY);
    }

    // ==================== 行走 ====================

    private void UpdateWalk()
    {
        walkStep = Vector2.zero;   // 每帧重置；只有“身体平移”那一拍会产生位移

        // 等完全站好（deployT ≈ 1）才开始迈步，避免脚还在身体里就乱动
        bool canStart = walking && deployT >= 0.999f;

        if (canStart && !walkActive)
        {
            ResetWalk();
            walkActive = true;
        }

        // 停止请求：当前这一步必须完整走完（前脚迈出 → 身体平移 → 后脚收回），
        // 等脚回到中立位再停。PauseBack 阶段脚本来就是中立位，可以立即停。
        if (walkActive && !walking && walkPhase == WalkPhase.PauseBack)
            StopWalk();

        if (walkActive) AdvanceWalk();

        // 把行走偏移写进各角块；手（0/1）始终为 0，跟着身体走
        for (int i = 0; i < 4; i++) walkOffset[i] = Vector2.zero;
        if (walkActive)
        {
            walkOffset[frontFootIdx] = new Vector2(footXFront, liftFront);
            walkOffset[backFootIdx] = new Vector2(footXBack, liftBack);
        }
    }

    /// <summary>在“脚已经回到中立位”的安全点结束行走，不会产生回弹/抽搐。</summary>
    private void StopWalk()
    {
        walkActive = false;
        footXFront = footXBack = 0f;
        liftFront = liftBack = 0f;
        for (int i = 0; i < 4; i++) walkOffset[i] = Vector2.zero;

        // 如果之前请求过收拢，等这一步走完再真正收
        if (collapsePending)
        {
            collapsePending = false;
            deployedTarget = false;
        }
    }

    private void ResetWalk()
    {
        footXFront = footXBack = 0f;
        liftFront = liftBack = 0f;
        EnterWalkPhase(WalkPhase.FrontFoot, footStepTime);
    }

    /// <summary>每一步开头按最新的 walkDirection 重新选前脚/后脚，支持行进中转向。</summary>
    private void RefreshWalkDirection()
    {
        stepSign = walkDirection >= 0f ? 1f : -1f;
        frontFootIdx = stepSign > 0f ? 3 : 2;
        backFootIdx = stepSign > 0f ? 2 : 3;
    }

    private void EnterWalkPhase(WalkPhase p, float dur)
    {
        walkPhase = p;
        walkPhaseDur = Mathf.Max(0.0001f, dur);
        walkPhaseT = 0f;
        if (p == WalkPhase.FrontFoot) RefreshWalkDirection();   // 每一步开头按最新方向选前/后脚
        if (p == WalkPhase.Body) bodyTPrev = 0f;                // 进入身体平移拍，重置增量基准

        mFront0 = footXFront;
        mBack0 = footXBack;
        mRoot0 = transform.position.x;
        float s = stepDistance * stepSign;

        switch (p)
        {
            case WalkPhase.FrontFoot:
                mFront1 = mFront0 + s; mBack1 = mBack0; mRoot1 = mRoot0; break;
            case WalkPhase.Body:
                // 身体前进 s，两只脚各反向退 s，抵消后脚的世界位置保持不变（踩实地面）
                mFront1 = mFront0 - s; mBack1 = mBack0 - s; mRoot1 = mRoot0 + s; break;
            case WalkPhase.BackFoot:
                mFront1 = mFront0; mBack1 = mBack0 + s; mRoot1 = mRoot0; break;
            default:
                mFront1 = mFront0; mBack1 = mBack0; mRoot1 = mRoot0; break;
        }
    }

    private void AdvanceWalk()
    {
        walkPhaseT += Time.deltaTime;
        float t = Mathf.Clamp01(walkPhaseT / walkPhaseDur);

        // 默认本阶段脚不动、不抬
        footXFront = mFront0;
        footXBack = mBack0;
        liftFront = liftBack = 0f;

        switch (walkPhase)
        {
            case WalkPhase.FrontFoot:
                footXFront = Mathf.Lerp(mFront0, mFront1, t);
                liftFront = Mathf.Sin(t * Mathf.PI) * footLiftHeight;   // 提起→落下 的弧线
                if (t >= 1f) EnterWalkPhase(WalkPhase.PauseFront, pauseBetweenPhases);
                break;

            case WalkPhase.PauseFront:
                if (t >= 1f) EnterWalkPhase(WalkPhase.Body, bodyStepTime);
                break;

            case WalkPhase.Body:
            {
                footXFront = Mathf.Lerp(mFront0, mFront1, t);
                footXBack = Mathf.Lerp(mBack0, mBack1, t);
                // 身体这一拍前进多少：只产出“位移量”，不直接写根节点，
                // 由 autoAdvance 或外部脚本来决定谁来移动主体。
                float rootNow = Mathf.Lerp(mRoot0, mRoot1, t);
                float rootPrev = Mathf.Lerp(mRoot0, mRoot1, bodyTPrev);
                walkStep = new Vector2(rootNow - rootPrev, 0f);
                bodyTPrev = t;
                if (t >= 1f) EnterWalkPhase(WalkPhase.PauseBody, pauseBetweenPhases);
                break;
            }

            case WalkPhase.PauseBody:
                if (t >= 1f) EnterWalkPhase(WalkPhase.BackFoot, footStepTime);
                break;

            case WalkPhase.BackFoot:
                footXBack = Mathf.Lerp(mBack0, mBack1, t);
                liftBack = Mathf.Sin(t * Mathf.PI) * footLiftHeight;
                if (t >= 1f)
                {
                    // 后脚已经落回中立位：如果这时有停止请求，就正好停在这里，不再走下一步
                    if (!walking) StopWalk();
                    else EnterWalkPhase(WalkPhase.PauseBack, pauseBetweenPhases);
                }
                break;

            case WalkPhase.PauseBack:
                if (t >= 1f)
                {
                    if (!walking) StopWalk();
                    else EnterWalkPhase(WalkPhase.FrontFoot, footStepTime);
                }
                break;
        }
    }

    private void UpdateArm(int i, Vector2 from, Vector2 to)
    {
        var arm = arms[i];
        if (arm == null) return;

        float len = Vector2.Distance(from, to);
        if (len < 0.004f)
        {
            armRenderers[i].enabled = false;
            return;
        }

        armRenderers[i].enabled = true;
        arm.localPosition = (from + to) * 0.5f;

        float angle = Mathf.Atan2(to.y - from.y, to.x - from.x) * Mathf.Rad2Deg - 90f;
        arm.localRotation = Quaternion.Euler(0f, 0f, angle);
        arm.localScale = new Vector3(armWidth, len, 1f);
    }

    // ==================== 贴图 ====================

    private Sprite MakeBodySprite()
    {
        float hw = bodyWidth * 0.5f;
        float hh = bodyHeight * 0.5f;
        float cx = CutX;
        float cy = CutY;

        var poly = new Vector2[]
        {
            new Vector2(-hw, -hh + cy),
            new Vector2(-hw + cx, -hh),
            new Vector2( hw - cx, -hh),
            new Vector2( hw, -hh + cy),
            new Vector2( hw,  hh - cy),
            new Vector2( hw - cx,  hh),
            new Vector2(-hw + cx,  hh),
            new Vector2(-hw,  hh - cy)
        };

        return Bake(bodyWidth, bodyHeight, new Vector2(0.5f, 0.5f),
                    p => SdPolygon(p, poly),
                    bodyColor, outlineColor, outlineWidth, true);
    }

    /// <summary>
    /// 角块：直角三角形，直角顶点就是长方形原本的角。
    /// 枢轴在斜边中点（贴图底边中点），+Y 指向身体外侧。
    /// 切口不是 45° 时，直角顶点不在斜边中点的正上方，所以按真实投影计算 apex。
    /// </summary>
    private Sprite MakeCornerSprite(bool mirrored, bool seamlessBase)
    {
        float cx = CutX;
        float cy = CutY;
        float h = Mathf.Sqrt(cx * cx + cy * cy);       // 斜边长度
        float apexY = cx * cy / h;                     // 直角顶点到斜边的高
        float apexX = (cx * cx - cy * cy) / (2f * h);  // 直角顶点在斜边方向的偏移
        if (mirrored) apexX = -apexX;

        var tri = new Vector2[]
        {
            new Vector2(-h * 0.5f, 0f),
            new Vector2( h * 0.5f, 0f),
            new Vector2(apexX, apexY)
        };

        // 待机时把斜边中段那一条描边去掉，让接缝只剩下身体那边的一条细线；
        // 两个底角要保留描边，否则腿线会在接缝处断掉一小截。
        System.Func<Vector2, bool> skipEdge = null;
        if (seamlessBase)
        {
            // 倒角会从描边内沿继续向里延伸一段，所以跳过区域也要把倒角宽度算进去；
            // 否则接缝旁边会露出一条“多出来的”倒角暗槽/亮边。
            float limit = h * 0.5f - outlineWidth * 1.2f;
            float skipDepth = outlineWidth + BevelDepth(outlineWidth) + 0.002f;
            skipEdge = p => p.y < skipDepth && Mathf.Abs(p.x) < limit;
        }

        return Bake(h, apexY, new Vector2(0.5f, 0f),
                    p => SdPolygon(p, tri),
                    cornerColor, outlineColor, outlineWidth, true, skipEdge);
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

    private Sprite MakeCircleSprite(float diameter, Color fill, float edgeWidth)
    {
        float radius = diameter * 0.5f;
        return Bake(diameter, diameter, new Vector2(0.5f, 0.5f),
                    p => p.magnitude - radius,
                    fill, outlineColor, edgeWidth, false);
    }

    // ==================== 光栅化 ====================

    private Sprite Bake(float worldW, float worldH, Vector2 pivot,
                        System.Func<Vector2, float> sdf,
                        Color fill, Color edge, float edgeWidth, bool shaded,
                        System.Func<Vector2, bool> skipEdge = null)
    {
        int pw = Mathf.Max(4, Mathf.RoundToInt(worldW * pixelsPerUnit));
        int ph = Mathf.Max(4, Mathf.RoundToInt(worldH * pixelsPerUnit));

        var tex = new Texture2D(pw, ph, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        var px = new Color32[pw * ph];
        float pxSize = 1f / pixelsPerUnit;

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

                Color face = fill;
                if (shaded)
                {
                    face = SurfaceFill(fill, p, d, edgeWidth, skipped,
                                       p.y / worldH + pivot.y, worldW, worldH, 101);
                    face = ApplyMaterialTexture(face, p);
                }

                Color c = face;
                bool isEdge = edgeWidth > 0f && d > -edgeWidth && !skipped;
                if (isEdge)
                {
                    // 描边用 alpha 叠加到表面色上：alpha = 0 等同于“没有描边”，
                    // 不会像以前那样把边缘一圈直接写成透明像素、在接缝处留下永久空隙。
                    float ea = Mathf.Clamp01(edge.a);
                    c.r = Mathf.LerpUnclamped(face.r, edge.r, ea);
                    c.g = Mathf.LerpUnclamped(face.g, edge.g, ea);
                    c.b = Mathf.LerpUnclamped(face.b, edge.b, ea);
                    c.a = face.a;
                }

                c.a *= alpha;
                px[y * pw + x] = c;
            }
        }

        tex.SetPixels32(px);
        tex.Apply(false, false);

        return Sprite.Create(tex, new Rect(0, 0, pw, ph), pivot, pixelsPerUnit);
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
    ///   · 纵向明暗渐变：让块面有一点体积，而不是一张纯色纸片；
    ///   · 低对比云状明暗：避免大面积平涂的塑料感；
    ///   · 拉丝纹：横向频率高、纵向频率低，形成细密的金属丝纹；
    ///   · 斜向柔光：模拟金属表面的宽高光；
    ///   · 描边内侧倒角：先压暗一道暗槽，再补一条柔和的内侧亮边，产生板材厚度。
    /// skippedEdge 表示这条边故意不画描边（待机接缝），这时也不做倒角，保持接缝干净。
    /// </summary>
    private Color SurfaceFill(Color fill, Vector2 p, float d, float edgeWidth, bool skippedEdge,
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

        // 描边内侧倒角：暗槽 + 柔和内侧高光
        if (edgeWidth > 0f && !skippedEdge)
        {
            float bevelWidth = BevelDepth(edgeWidth);
            float t = Mathf.Clamp01((-d - edgeWidth) / bevelWidth);
            float groove = 0.62f + 0.38f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.62f));
            float ridgeT = t - 0.64f;
            float ridge = 0.09f * Mathf.Exp(-(ridgeT * ridgeT) / (0.17f * 0.17f));
            k = Mathf.Lerp(k, k * groove, s) + ridge * s;
        }

        Color c = fill * Mathf.Clamp(k, 0.35f, 1.35f);
        c.a = fill.a;
        return c;
    }

    /// <summary>描边内侧倒角的宽度（世界单位）；SurfaceFill 和接缝跳过区域共用这个公式。</summary>
    private static float BevelDepth(float edgeWidth)
    {
        return edgeWidth * 1.8f + 0.008f;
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
            Debug.LogWarning("[BoxEnemy] 外部材质贴图没有开启 Read/Write，本次已忽略材质贴图。请在贴图的 Import Settings 中勾选 Read/Write。", this);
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
    /// 在程序化表面之上叠加外部材质贴图：按世界单位采样（所以身体和角块的纹理密度一致），
    /// 用贴图相对平均亮度的颜色去调制原填充色；描边、alpha 和倒角结构不受影响。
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
