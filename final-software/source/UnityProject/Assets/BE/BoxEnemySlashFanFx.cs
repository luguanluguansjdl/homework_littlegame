using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 前手劈砍的扇形刀光特效。
///
/// 形状：
///   · 圆心是肩锚点；
///   · 外弧半径 = 前手尖端到肩锚点的距离，外弧和尖端细轨迹完全重合；
///   · 厚度只向内延伸：厚度 = maxWidth × 宽度曲线(t)，不会向外越过尖端轨迹；
///   · 宽度曲线由调用方传入，默认两端收尖；把端点值调到非 0 即可取消收窄。
///
/// 材质使用 RibbonMesh.CreateMaterial(RibbonLook)（默认 ArcDefault），
/// 和玩家 RibbonSlash 的填充带共用同一套加色 / 横向渐变 / 噪声破碎 / 斑驳 shader。
/// 顶点直接由本类生成（而不是 RibbonMesh.Build），这样外弧可以精确贴在尖端轨迹上。
///
/// 只负责画面，不参与命中判定。由 BoxEnemyAttackFinisher 驱动：
/// Begin() / UpdateSweep() / End() / Tick()，IsFinished 后由调用方 Dispose()。
/// </summary>
public class BoxEnemySlashFanFx
{
    private readonly List<Vector3> vertices = new List<Vector3>(64);
    private readonly List<Vector2> uvs = new List<Vector2>(64);
    private readonly List<Color> colors = new List<Color>(64);
    private readonly List<int> triangles = new List<int>(192);

    private readonly Color tailColor;
    private readonly Color headColor;
    private readonly float maxWidth;
    private readonly AnimationCurve widthCurve;
    private readonly float fadeTime;
    private readonly int segments;

    private GameObject root;
    private Mesh mesh;
    private Material material;

    private Vector2 center;
    private float outerRadius = 1f;
    private float startAngle;
    private float endAngle;
    private float currentAngle;
    private float fadeElapsed;
    private bool started;
    private bool fading;
    private bool finished;
    private bool disposed;

    public bool IsFinished => finished;
    public bool IsFading => fading;

    public BoxEnemySlashFanFx(RibbonLook look, Color tailColor, Color headColor,
                              float maxWidth, AnimationCurve widthCurve, int segments,
                              int sortingOrder, float fadeTime)
    {
        this.tailColor = tailColor;
        this.headColor = headColor;
        this.maxWidth = Mathf.Max(0f, maxWidth);
        this.widthCurve = widthCurve != null
            ? widthCurve
            : new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0f));
        this.segments = Mathf.Max(2, segments);
        this.fadeTime = Mathf.Max(0f, fadeTime);

        root = new GameObject("BoxEnemySlashFanFx");
        mesh = new Mesh { name = "BoxEnemySlashFanMesh" };
        mesh.MarkDynamic();
        root.AddComponent<MeshFilter>().sharedMesh = mesh;

        MeshRenderer renderer = root.AddComponent<MeshRenderer>();
        material = RibbonMesh.CreateMaterial(look);
        renderer.sharedMaterial = material;
        renderer.sortingOrder = sortingOrder;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    /// <summary>
    /// 挥动开始：设定完整扇形的范围。
    /// 角度是世界角度，顶点使用世界坐标，所以特效物体自身保持在原点。
    /// </summary>
    public void Begin(Vector2 worldCenter, float worldOuterRadius,
                      float worldStartAngle, float worldEndAngle)
    {
        if (disposed) return;

        center = worldCenter;
        outerRadius = Mathf.Max(0.01f, worldOuterRadius);
        startAngle = worldStartAngle;
        endAngle = worldEndAngle;
        currentAngle = worldStartAngle;
        fadeElapsed = 0f;
        fading = false;
        finished = false;
        started = true;
        Rebuild(1f);
    }

    /// <summary>
    /// 挥动中每帧调用：更新圆心和前手尖端当前角度，只显示 startAngle→currentAngle
    /// 之间已经扫过的部分。圆心每帧重算，所以身体前冲/前倾时扇形会跟着前手走。
    /// </summary>
    public void UpdateSweep(Vector2 worldCenter, float worldOuterRadius,
                            float worldStartAngle, float worldCurrentAngle, float worldEndAngle)
    {
        if (disposed || finished || fading || !started) return;

        center = worldCenter;
        outerRadius = Mathf.Max(0.01f, worldOuterRadius);
        startAngle = worldStartAngle;
        currentAngle = worldCurrentAngle;
        endAngle = worldEndAngle;
        Rebuild(1f);
    }

    /// <summary>挥动结束，开始整体淡出。</summary>
    public void End()
    {
        if (disposed || finished || !started) return;

        fading = true;
        fadeElapsed = 0f;
        if (fadeTime <= 0.0001f)
        {
            finished = true;
            if (mesh != null) mesh.Clear();
        }
    }

    /// <summary>淡出推进；dt 应使用攻击时间（Time.deltaTime * playbackSpeed）。</summary>
    public void Tick(float dt)
    {
        if (disposed || finished || !started || !fading) return;

        fadeElapsed += Mathf.Max(0f, dt);
        float u = fadeTime > 0.0001f ? Mathf.Clamp01(fadeElapsed / fadeTime) : 1f;
        if (u >= 1f)
        {
            finished = true;
            if (mesh != null) mesh.Clear();
            return;
        }

        Rebuild(1f - Mathf.SmoothStep(0f, 1f, u));
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        finished = true;

        if (root != null) UnityEngine.Object.Destroy(root);
        if (mesh != null) UnityEngine.Object.Destroy(mesh);
        if (material != null) UnityEngine.Object.Destroy(material);
        root = null;
        mesh = null;
        material = null;
    }

    // ==================== 网格 ====================

    private void Rebuild(float alpha)
    {
        if (mesh == null) return;

        float total = endAngle - startAngle;
        if (Mathf.Abs(total) < 0.0001f)
        {
            mesh.Clear();
            return;
        }

        // 当前扫到完整扇形的百分之几（角度连续增加或减小，不会回绕）
        float visibleT = (currentAngle - startAngle) / total;

        vertices.Clear();
        uvs.Clear();
        colors.Clear();
        triangles.Clear();

        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            float ang = Mathf.LerpUnclamped(startAngle, endAngle, t) * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));

            float thickness = maxWidth * Mathf.Max(0f, widthCurve.Evaluate(t));
            thickness = Mathf.Min(thickness, outerRadius); // 最厚不超过肩锚点

            Vector2 outerPoint = center + dir * outerRadius;
            Vector2 innerPoint = center + dir * (outerRadius - thickness);

            // 每个角度贡献两个顶点：外弧顶点在尖端轨迹上，内弧顶点向肩方向收
            vertices.Add(outerPoint);
            vertices.Add(innerPoint);
            uvs.Add(new Vector2(t, 0f));
            uvs.Add(new Vector2(t, 1f));

            Color c = Color.LerpUnclamped(tailColor, headColor, t);
            float reveal = Mathf.Clamp01((visibleT - t) * segments + 1f);
            c.a *= alpha * reveal;
            colors.Add(c);
            colors.Add(c);

            if (i < segments)
            {
                int a = i * 2;
                triangles.Add(a);
                triangles.Add(a + 2);
                triangles.Add(a + 1);
                triangles.Add(a + 1);
                triangles.Add(a + 2);
                triangles.Add(a + 3);
            }
        }

        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
    }
}
