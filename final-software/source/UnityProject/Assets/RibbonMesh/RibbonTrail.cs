using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 跟随物体的拖尾（Trail）。
///
/// 用法：挂到会移动的物体上（比如那颗球），Play 后移动就能看到尾巴。
/// 它就是"条带"的实时版本：每帧记录一个点，按寿命淘汰旧点，然后交给 RibbonMesh 生成网格。
///
/// 三个关键参数：
///   Min Point Distance：按"距离"采点而不是按帧采点。按帧采点的话，
///                       帧率一变拖尾长度就变，60fps 和 144fps 完全是两种效果。
///   Point Lifetime    ：每个点活多久。这个直接决定尾巴"长不长"。
///   Width Curve       ：0 = 头，1 = 尾。默认头粗尾细，这是"笔锋"的来源。
///
/// 挂载注意：这个物体自身的缩放要保持 1（宽度是按本地单位算的）。
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class RibbonTrail : MonoBehaviour
{
    [Header("跟随目标（留空 = 跟随自己）")]
    public Transform target;

    [Header("采样")]
    [Tooltip("最多保留多少个采样点")]
    public int maxPoints = 24;
    [Tooltip("头部移动超过这个距离才记录新点（按距离采点，保证不同帧率下长度一致）")]
    public float minPointDistance = 0.06f;
    [Tooltip("每个点存活多久（秒）")]
    public float pointLifetime = 0.22f;

    [Header("外观")]
    public float baseWidth = 0.5f;
    [Tooltip("宽度沿长度变化：x=0 是头，x=1 是尾")]
    public AnimationCurve widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0.06f);
    [Tooltip("颜色沿长度变化：时间 0 是头，1 是尾（alpha 由寿命单独控制，这里的 alpha 建议保持 1）")]
    public Gradient colorOverLength = DefaultGradient();
    [Range(0f, 1f)] public float opacity = 0.85f;
    public int sortingOrder = 20;

    [Header("材质外观（加色 / 横向渐变 / 噪声破碎）")]
    public RibbonLook look = RibbonLook.TrailDefault();

    [Header("发射条件（速度阈值）")]
    [Tooltip("低于这个速度完全不留拖尾。注意：球正常移动约 7，冲刺约 18，所以默认值必须设在 7 以上，否则站着也能划出痕迹")]
    public float minSpeed = 10f;
    [Tooltip("达到这个速度时拖尾拉满。介于 minSpeed 和它之间时，痕迹会按比例变细变淡，不会突然出现")]
    public float fullSpeed = 16f;

    // ---------- 内部 ----------
    private struct Point
    {
        public Vector3 pos;      // 世界坐标
        public float time;       // 记录时刻
        public float intensity;  // 记录这个点时的速度强度（0~1），决定这个点的粗细和浓淡
    }

    private readonly List<Point> points = new List<Point>();
    private readonly List<Vector3> path = new List<Vector3>();
    private readonly List<float> widths = new List<float>();
    private readonly List<Color> colors = new List<Color>();

    private Mesh mesh;
    private MeshRenderer meshRenderer;
    private Vector3 lastPos;
    private float noiseSeed;   // 每条拖尾一个随机相位，避免所有尾巴的浓淡图案一模一样

    private static Gradient DefaultGradient()
    {
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.55f, 0.82f, 1f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return g;
    }

    void Awake()
    {
        // 旧版本（v2）的默认亮度是 1.8，超过 1 会被裁成纯白。
        // 只修正"还停在旧默认值"的情况，你调过的数值一律保留。
        if (look.version < 3)
        {
            if (Mathf.Approximately(look.glow, 1.8f)) look.glow = 0.95f;
            look.version = 3;
        }

        mesh = new Mesh { name = "RibbonTrailMesh" };
        mesh.MarkDynamic(); // 告诉引擎这张网格每帧都在变
        GetComponent<MeshFilter>().mesh = mesh;

        meshRenderer = GetComponent<MeshRenderer>();
        meshRenderer.material = RibbonMesh.CreateMaterial(look);
        meshRenderer.sortingOrder = sortingOrder;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;

        // 顶点色噪声的相位跟着同一个开关走：固定模式用 seed，随机模式重新掷一次
        noiseSeed = look.RollNoiseSeed();
        lastPos = target != null ? target.position : transform.position;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        float now = Time.time;
        Vector3 head = target != null ? target.position : transform.position;

        // ---- 1. 用速度算一个 0~1 的"发射强度" ----
        float speed = dt > 0.0001f ? Vector3.Distance(head, lastPos) / dt : 0f;
        lastPos = head;

        float intensity;
        if (fullSpeed > minSpeed + 0.001f)
            intensity = Mathf.Clamp01((speed - minSpeed) / (fullSpeed - minSpeed));
        else
            intensity = speed >= minSpeed ? 1f : 0f;

        // SmoothStep：刚过阈值时痕迹几乎看不见，接近满速才完整出现
        intensity = Mathf.SmoothStep(0f, 1f, intensity);

        // ---- 2. 采点：速度够快、且移动距离够了，才记一个新点 ----
        if (intensity > 0.01f &&
            (points.Count == 0 || Vector3.Distance(head, points[0].pos) >= minPointDistance))
        {
            points.Insert(0, new Point { pos = head, time = now, intensity = intensity });
        }

        // ---- 3. 淘汰：太老的、超量的，都从尾部丢掉 ----
        while (points.Count > 0 && now - points[points.Count - 1].time > pointLifetime)
        {
            points.RemoveAt(points.Count - 1);
        }
        while (points.Count > maxPoints)
        {
            points.RemoveAt(points.Count - 1);
        }

        // ---- 4. 重新生成网格 ----
        Rebuild(now);
    }

    private void Rebuild(float now)
    {
        if (points.Count < 2)
        {
            mesh.Clear();
            return;
        }

        path.Clear();
        widths.Clear();
        colors.Clear();

        int n = points.Count;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / (n - 1); // 0 = 头，1 = 尾
            float age = Mathf.Clamp01((now - points[i].time) / Mathf.Max(0.0001f, pointLifetime));

            // 世界坐标转成本地坐标：这样即使本组件挂在会动的物体上，
            // 条带依然"钉"在世界里，不会跟着物体一起平移。
            path.Add(transform.InverseTransformPoint(points[i].pos));

            // 宽度同时受两件事影响：沿长度的笔锋曲线，以及"这个点出生时的速度"
            // 于是加速时尾巴会自然由细变粗，而不是整条一样粗
            widths.Add(baseWidth * widthCurve.Evaluate(t) * points[i].intensity);

            Color c = colorOverLength.Evaluate(t);
            c.a *= opacity * (1f - age) * points[i].intensity; // 越老越淡，越慢也越淡

            // 顶点色低频噪声：让长度方向有浓淡起伏。
            // 这一层不依赖贴图、成本几乎为零，负责"大尺度"的不均匀；
            // shader 里那张噪声贴图负责"细碎"的镂空，两者分工。
            float ln = Mathf.PerlinNoise(t * 5.5f + noiseSeed, 0.37f);
            c.a *= Mathf.Lerp(1f - look.lengthNoise, 1f, ln);

            colors.Add(c);
        }

        RibbonMesh.Build(mesh, path, widths, colors);
    }

    /// <summary>
    /// 在 Inspector 里改"材质外观"参数时，立刻套到材质上（Play 中也生效）。
    /// 没有这段的话，材质是 Awake 时建好的，之后怎么改都不会动，看起来就像"参数无效"。
    /// </summary>
    void OnValidate()
    {
        if (!Application.isPlaying || meshRenderer == null) return;
        Material mat = meshRenderer.sharedMaterial;
        if (mat != null) look.ApplyTo(mat);
    }

    void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
        if (meshRenderer != null && meshRenderer.material != null) Destroy(meshRenderer.material);
    }
}
