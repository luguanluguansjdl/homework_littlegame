using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 挥砍刀光 —— 一次性弧形条带。
///
/// 用法：挂到那颗球上，Play 后按 J（或鼠标左键）就能在面前划出一道弧。
///
/// 它和拖尾用的是同一个几何生成器（RibbonMesh），区别只在"路径从哪来"：
///   拖尾  ：路径来自物体运动的历史（实时采样）
///   刀光  ：路径来自一组参数（半径 + 起始角 + 扫过角），跟物体怎么动无关
///
/// 播放方式不是"把网格拉长"，而是**只显示前 N 个点**：
/// 随着进度推进，可见的点越来越多，看起来就是一笔"写"出来。
/// 这样形状永远不变，快放慢放都是同一笔。
/// </summary>
public class RibbonSlash : MonoBehaviour
{
    [Header("按键")]
    public KeyCode key = KeyCode.J;
    public bool alsoOnLeftMouse = true;
    [Tooltip("由 PlayerNailAttack 接管后关闭，避免同一次按键生成两道刀光")]
    public bool useBuiltInInput = true;

    [Header("弧线形状")]
    public float radius = 1.1f;          // 弧的中心到笔画的半径
    public float startAngle = 110f;      // 起笔角度（0°=正右，逆时针为正）
    public float endAngle = -50f;        // 收笔角度
    public int segments = 20;            // 采样点数，20 已经很顺了
    public float maxWidth = 0.55f;       // 最宽处
    [Range(0.2f, 2f)] public float taperPow = 0.8f; // 越大两端越尖

    [Header("时间（刀光一定要快）")]
    [Tooltip("把整条弧划完用多久")]
    public float growTime = 0.09f;
    [Tooltip("每一段笔画从被划出来、到完全淡没，用多久。大于 growTime 才会出现\"前面已经淡了、后面还在画\"的层次")]
    public float fadeTime = 0.18f;

    [Header("颜色")]
    public Color headColor = Color.white;                      // 前沿
    public Color tailColor = new Color(0.55f, 0.82f, 1f);      // 尾端

    public int sortingOrder = 21;

    [Header("材质外观（加色 / 横向渐变 / 噪声破碎）")]
    public RibbonLook look = RibbonLook.ArcDefault();

    [Header("边界线（把攻击范围画出来）")]
    [Tooltip("在填充带的外缘再画一条细亮线，直接表示攻击范围。它和填充带用的是同一条路径，所以不会说谎")]
    public bool showBorder = true;
    [Tooltip("边界线粗细（世界单位）。0.02~0.05 比较合适")]
    public float borderWidth = 0.035f;
    [Tooltip("边界线亮度。不开 Bloom 时请保持 ≤1.2：再高只是被裁成纯白，边缘渐变会消失；以后开了 Bloom 可以抬到 2 以上，让它成为画面里唯一发光的东西")]
    public float borderGlow = 1.1f;
    [Tooltip("边界线核心到边缘的陡峭度。越大 → 中间一根亮芯、两边迅速变暗；越小 → 整条更平均")]
    public float borderEdgePow = 2.2f;
    [Tooltip("边界线边缘的最低亮度。0 = 边缘完全透明（会显得发虚）；0.25~0.4 = 边缘保留一点亮度，线才实")]
    [Range(0f, 1f)] public float borderEdgeFloor = 0.3f;

    private float facing = 1f;

    void Update()
    {
        if (!useBuiltInInput) return;

        // 自己判朝向，不依赖别的脚本：按左右键就记住面朝哪边
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) facing = -1f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) facing = 1f;

        bool pressed = Input.GetKeyDown(key) || (alsoOnLeftMouse && Input.GetMouseButtonDown(0));
        if (pressed) PlaySlash(facing, 0f);
    }

    /// <summary>
    /// 朝指定方向播放一次刀光。facingOverride：水平朝向（+1 右 / -1 左）；
    /// rotationDeg：在水平刀光基础上额外旋转多少度（上劈 +90，下劈 -90）。
    /// </summary>
    public void PlaySlash(float facingOverride, float rotationDeg)
    {
        // 旧版本（v2）的默认亮度是 2.6 / 3.2，超过 1 之后在显示端会被裁成纯白。
        // 这里只修正"还停在旧默认值"的那两个数——你自己调过的亮度、以及整块材质外观参数一律原样保留。
        // （上一版直接 look = ArcDefault()，等于每进一次 Play 就把面板清空，那个写法已经删掉了）
        if (look.version < 3)
        {
            if (Mathf.Approximately(look.glow, 2.6f))
            {
                look.glow = 1.0f;
                Debug.Log("[Ribbon] 检测到旧默认亮度 2.6，已改成 1.0（>1 会被裁成纯白，渐变就没了）", this);
            }
            if (Mathf.Approximately(borderGlow, 3.2f))
            {
                borderGlow = 1.1f;
                Debug.Log("[Ribbon] 检测到旧默认边界线亮度 3.2，已改成 1.1", this);
            }
            look.version = 3;
        }

        var go = new GameObject("RibbonSlashArc");

        // RibbonSlashArc 是同一个文件里的第二个类，不需要手动挂载，代码 AddComponent 就行
        var arc = go.AddComponent<RibbonSlashArc>();
        arc.radius = radius;
        arc.startAngle = startAngle;
        arc.endAngle = endAngle;
        arc.segments = segments;
        arc.maxWidth = maxWidth;
        arc.taperPow = taperPow;
        arc.growTime = growTime;
        arc.fadeTime = fadeTime;
        arc.headColor = headColor;
        arc.tailColor = tailColor;
        arc.sortingOrder = sortingOrder;
        arc.look = look;
        arc.showBorder = showBorder;
        arc.borderWidth = borderWidth;
        arc.borderGlow = borderGlow;
        arc.borderEdgePow = borderEdgePow;
        arc.borderEdgeFloor = borderEdgeFloor;

        arc.Play(transform.position, facingOverride, rotationDeg);
    }
}

/// <summary>
/// 一道刀光的生命周期：生成路径 → 按进度"写"出来 → 淡出 → 自毁。
/// 由 RibbonSlash 创建，不需要手动挂载。
/// </summary>
public class RibbonSlashArc : MonoBehaviour
{
    [HideInInspector] public float radius = 1.1f;
    [HideInInspector] public float startAngle = 110f;
    [HideInInspector] public float endAngle = -50f;
    [HideInInspector] public int segments = 20;
    [HideInInspector] public float maxWidth = 0.55f;
    [HideInInspector] public float taperPow = 0.8f;
    [HideInInspector] public float growTime = 0.09f;
    [HideInInspector] public float fadeTime = 0.18f;
    [HideInInspector] public Color headColor = Color.white;
    [HideInInspector] public Color tailColor = new Color(0.55f, 0.82f, 1f);
    [HideInInspector] public int sortingOrder = 21;
    [HideInInspector] public RibbonLook look = RibbonLook.ArcDefault();
    [HideInInspector] public bool showBorder = true;
    [HideInInspector] public float borderWidth = 0.035f;
    [HideInInspector] public float borderGlow = 1.1f;
    [HideInInspector] public float borderEdgePow = 2.2f;
    [HideInInspector] public float borderEdgeFloor = 0.3f;

    private float noiseSeed;
    private static bool loggedLook;   // 诊断日志整个 Play 会话只打一次，免得每刀刷屏

    // 完整路径（固定不变）
    private readonly List<Vector3> fullPath = new List<Vector3>();
    private readonly List<float> fullWidths = new List<float>();
    private readonly List<Color> fullColors = new List<Color>();

    // 这一帧实际要画的部分（完整路径的前 N 个点）
    private readonly List<Vector3> path = new List<Vector3>();
    private readonly List<float> widths = new List<float>();
    private readonly List<Color> colors = new List<Color>();

    // 边界线（外缘那条细亮线）：用第二张网格 + 第二个 MeshRenderer 画
    private readonly List<Vector3> fullBorderPath = new List<Vector3>();
    private readonly List<float> fullBorderWidths = new List<float>();
    private readonly List<Vector3> borderPath = new List<Vector3>();
    private readonly List<float> borderWidths = new List<float>();
    private readonly List<Color> borderColors = new List<Color>();
    private Mesh borderMesh;
    private MeshRenderer borderRenderer;

    private Mesh mesh;
    private MeshRenderer meshRenderer;
    private float[] birth;      // 每个点的"出生时刻"
    private float elapsed;
    private bool ready;

    /// <summary>由 RibbonSlash 调用：生成路径并开始播放。</summary>
    public void Play(Vector3 center, float facing, float rotationDeg = 0f)
    {
        // ---- 1. 生成整条弧 ----
        RibbonMesh.BuildArc(fullPath, fullWidths, center, radius,
                            startAngle + rotationDeg, endAngle + rotationDeg,
                            segments, maxWidth, taperPow);

        // ---- 2. 朝左时沿竖直轴镜像（关于角色的 x 坐标翻转）----
        if (facing < 0f)
        {
            for (int i = 0; i < fullPath.Count; i++)
            {
                Vector3 p = fullPath[i];
                p.x = 2f * center.x - p.x;
                fullPath[i] = p;
            }
        }

        // ---- 3. 颜色：尾端冷色 → 前沿白色 ----
        fullColors.Clear();
        int n = fullPath.Count;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / (n - 1);
            fullColors.Add(Color.Lerp(tailColor, headColor, t));
        }

        // ---- 3.5 边界线路径：沿每个点的径向向外偏移半个宽度，正好落在填充带的外缘 ----
        // 径向就是从弧心指向该点的方向。填充带的宽度是沿这个方向铺开的，
        // 所以"中心 + 径向 × 半宽"就是外缘，不需要额外估算法线。
        fullBorderPath.Clear();
        fullBorderWidths.Clear();
        if (showBorder)
        {
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / (n - 1);
                float ang = Mathf.Lerp(startAngle + rotationDeg, endAngle + rotationDeg, t) * Mathf.Deg2Rad;
                Vector3 radial = new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f);
                if (facing < 0f) radial.x = -radial.x; // 和整条弧一起镜像

                fullBorderPath.Add(fullPath[i] + radial * (fullWidths[i] * 0.5f));

                // 线宽跟着填充带一起收尖，否则两端会戳出填充范围
                float norm = Mathf.Clamp01(fullWidths[i] / Mathf.Max(0.0001f, maxWidth));
                fullBorderWidths.Add(borderWidth * (0.25f + 0.75f * norm));
            }
        }

        // ---- 4. 建渲染组件 ----
        if (mesh == null)        {
            mesh = new Mesh { name = "RibbonSlashMesh" };
            mesh.MarkDynamic();
        }

        var mf = GetComponent<MeshFilter>();
        if (mf == null) mf = gameObject.AddComponent<MeshFilter>();
        mf.mesh = mesh;

        meshRenderer = GetComponent<MeshRenderer>();
        if (meshRenderer == null) meshRenderer = gameObject.AddComponent<MeshRenderer>();
        meshRenderer.material = RibbonMesh.CreateMaterial(look);
        meshRenderer.sortingOrder = sortingOrder;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;

        // 诊断（每次 Play 只打一条）：确认"材质外观"面板里的值真的进了材质。
        // 如果你在 Inspector 里改了某个数字、而这里打出来的没变，那就是改到了另一个组件的 look 上。
        if (!loggedLook)
        {
            loggedLook = true;
            Material fm = meshRenderer.material;
            Debug.Log("[Ribbon] 填充带 亮度=" + fm.GetColor("_Color").r.ToString("F2")
                      + " EdgePow=" + fm.GetFloat("_EdgePow").ToString("F2")
                      + " 镂空=" + fm.GetFloat("_NoiseStrength").ToString("F2")
                      + " Cut=" + fm.GetFloat("_Cut").ToString("F2")
                      + " Core=" + fm.GetFloat("_Core").ToString("F2"));
        }

        // 边界线：另起一个子物体 + 第二个 MeshRenderer，材质参数单独一套
        if (showBorder)
        {
            var borderGo = new GameObject("RibbonSlashBorder");
            borderGo.transform.SetParent(transform, false); // 父物体在原点，子物体也就在原点，顶点直接用世界坐标

            var bmf = borderGo.AddComponent<MeshFilter>();
            borderMesh = new Mesh { name = "RibbonSlashBorderMesh" };
            borderMesh.MarkDynamic();
            bmf.mesh = borderMesh;

            borderRenderer = borderGo.AddComponent<MeshRenderer>();
            borderRenderer.material = RibbonMesh.CreateMaterial(BorderLook());
            borderRenderer.sortingOrder = sortingOrder + 1; // 压在填充带上面
            borderRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            borderRenderer.receiveShadows = false;

            // 诊断：确认参数真的进了材质、以及用的是不是我们的 shader
            Material bm = borderRenderer.material;
            Texture2D nt = RibbonNoise.Texture;
            Color s1 = nt.GetPixel(3, 3), s2 = nt.GetPixel(60, 60), s3 = nt.GetPixel(100, 20);
            Debug.Log("[Ribbon] 边界线 shader=" + bm.shader.name
                      + " EdgePow=" + bm.GetFloat("_EdgePow")
                      + " EdgeFloor=" + bm.GetFloat("_EdgeFloor")
                      + " 亮度=" + bm.GetColor("_Color").r
                      + " | 噪声贴图 " + nt.width + "x" + nt.height
                      + " 采样=(" + s1.r.ToString("F2") + "," + s2.r.ToString("F2") + "," + s3.r.ToString("F2") + ")");
        }

        // 顶点色噪声的相位跟着同一个开关走：固定模式用 seed，随机模式重新掷一次
        noiseSeed = look.RollNoiseSeed();

        elapsed = 0f;
        ready = true;

        // 每个点的"出生时刻"：整条弧在 growTime 内均匀画完，
        // 第 i 个点在第 (i / (n-1)) * growTime 秒被划出来。
        // 之后每个点各自按"自己活了多久"淡出，就形成了头的亮、尾的暗。
        birth = new float[n];
        for (int i = 0; i < n; i++)
        {
            birth[i] = growTime * i / Mathf.Max(1, n - 1);
        }
    }

    /// <summary>边界线的材质：在填充带的基础上关掉所有噪声，只留一条干净、连续的亮线。</summary>
    private RibbonLook BorderLook()
    {
        RibbonLook b = look;
        b.glow = borderGlow;
        b.noiseStrength = 0f;  // 不做镂空：判定边界必须连续可读
        b.holeCut = 0f;
        b.mottle = 0f;
        b.core = 0f;
        b.lengthNoise = 0f;
        b.edgePow = borderEdgePow;      // 核心到边缘的陡峭度
        b.edgeFloor = borderEdgeFloor;  // 边缘保底亮度：不然细线要么发虚，要么像一块均匀实心的板子
        b.noiseSpeed = 0f;
        b.randomSeed = false;
        return b;
    }

    void Update()
    {
        if (!ready) return;

        elapsed += Time.deltaTime;

        // 最后一个点出生后再过 fadeTime，整段就淡完了
        if (elapsed >= growTime + fadeTime)
        {
            Destroy(gameObject);
            return;
        }

        int count = fullPath.Count;

        // ---- 核心：每一段笔画按"自己的年龄"淡出，而不是整体一起淡 ----
        // 已经淡完的点从头部裁掉（start 往后挪），还没画到的点从尾部裁掉（end 往前收），
        // 中间剩下的就是这一帧要画的滑动窗口：头部最亮，尾部已经淡掉大半。
        int start = 0;
        while (start < count && elapsed - birth[start] >= fadeTime) start++;

        int end = count - 1;
        while (end >= 0 && elapsed - birth[end] < 0f) end--;

        if (end - start < 1)
        {
            mesh.Clear();
            if (borderMesh != null) borderMesh.Clear();
            return;
        }

        path.Clear();
        widths.Clear();
        colors.Clear();

        for (int i = start; i <= end; i++)
        {
            float age = elapsed - birth[i];
            float a = Mathf.Clamp01(1f - age / Mathf.Max(0.0001f, fadeTime));
            a = Mathf.SmoothStep(0f, 1f, a); // 尾巴收得更柔，不是一刀切

            path.Add(fullPath[i]);
            widths.Add(fullWidths[i]);
            Color c = fullColors[i];
            c.a *= a;

            // 顶点色低频噪声：沿弧长让浓淡不均匀（刀光比拖尾克制一些）
            float tn = (float)i / Mathf.Max(1, count - 1);
            float ln = Mathf.PerlinNoise(tn * 6f + noiseSeed, 0.61f);
            c.a *= Mathf.Lerp(1f - look.lengthNoise, 1f, ln);

            colors.Add(c);
        }

        RibbonMesh.Build(mesh, path, widths, colors);

        // ---- 边界线：同一个时间窗口、同样的淡出，只是没有噪声、更亮 ----
        if (borderMesh != null)
        {
            borderPath.Clear();
            borderWidths.Clear();
            borderColors.Clear();

            for (int i = start; i <= end; i++)
            {
                float age = elapsed - birth[i];
                float a = Mathf.Clamp01(1f - age / Mathf.Max(0.0001f, fadeTime));
                a = Mathf.SmoothStep(0f, 1f, a);

                borderPath.Add(fullBorderPath[i]);
                borderWidths.Add(fullBorderWidths[i]);

                Color c = Color.white;
                c.a = a;
                borderColors.Add(c);
            }

            RibbonMesh.Build(borderMesh, borderPath, borderWidths, borderColors);
        }
    }

    void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
        if (meshRenderer != null && meshRenderer.material != null) Destroy(meshRenderer.material);
        if (borderMesh != null) Destroy(borderMesh);
        if (borderRenderer != null && borderRenderer.material != null) Destroy(borderRenderer.material);
    }
}
