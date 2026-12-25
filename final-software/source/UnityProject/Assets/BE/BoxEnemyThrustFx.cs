using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// BoxEnemy 突刺的一次性加色刀光，只负责画面，不参与命中判定。
///
/// 路径 = 前脚尖端在突刺期间的真实世界坐标（由 BoxEnemyAttackFinisher 每帧采样传入）。
/// 同一条路径生成两层带状网格：
///   · 细亮芯：窄、亮、靠尖端的颜色最亮，带轻微噪声破碎和一条核心脊线；
///   · 宽光晕：更宽、低亮度、无噪声的加色带，让轨迹在没有 Bloom 的场景里也有柔光。
/// 几何用 RibbonMesh.Build 生成，材质用 Ribbon/Additive；突刺结束后整条轨迹整体淡出。
/// 特效物体不挂在敌人下面、顶点用世界坐标，所以敌人后续移动或收招不会带着已画出的轨迹跑。
/// </summary>
public class BoxEnemyThrustFx
{
    private readonly List<Vector3> points = new List<Vector3>(32);
    private readonly List<float> coreWidths = new List<float>(32);
    private readonly List<Color> coreColors = new List<Color>(32);
    private readonly List<float> haloWidths = new List<float>(32);
    private readonly List<Color> haloColors = new List<Color>(32);

    private readonly Color coreHeadColor;
    private readonly Color coreTailColor;
    private readonly Color haloColor;
    private readonly float coreWidth;
    private readonly float haloWidth;
    private readonly float fadeTime;
    private readonly float sampleStep;

    private GameObject root;
    private Mesh coreMesh;
    private Mesh haloMesh;
    private Material coreMaterial;
    private Material haloMaterial;

    private float fadeElapsed;
    private bool fading;
    private bool finished;
    private bool disposed;

    /// <summary>是否已经进入淡出阶段。</summary>
    public bool IsFading => fading;

    /// <summary>是否已经结束（淡出完毕或 fadeTime 为 0），外部可以调用 Dispose。</summary>
    public bool IsFinished => finished;

    public BoxEnemyThrustFx(Color coreHeadColor, Color coreTailColor, Color haloColor,
                            float coreWidth, float haloWidth,
                            float coreGlow, float haloGlow,
                            int sortingOrder, float fadeTime, float sampleStep)
    {
        this.coreHeadColor = coreHeadColor;
        this.coreTailColor = coreTailColor;
        this.haloColor = haloColor;
        this.coreWidth = Mathf.Max(0.005f, coreWidth);
        this.haloWidth = Mathf.Max(0.005f, haloWidth);
        this.fadeTime = Mathf.Max(0f, fadeTime);
        this.sampleStep = Mathf.Max(0.004f, sampleStep);

        root = new GameObject("BoxEnemyThrustFx");

        // 宽光晕层（压在亮芯下面）
        haloMaterial = RibbonMesh.CreateMaterial(CreateHaloLook(haloGlow));
        CreateLayer(root.transform, "Halo", "ThrustHaloMesh", haloMaterial, sortingOrder, out haloMesh);

        // 细亮芯层
        coreMaterial = RibbonMesh.CreateMaterial(CreateCoreLook(coreGlow));
        CreateLayer(root.transform, "Core", "ThrustCoreMesh", coreMaterial, sortingOrder + 1, out coreMesh);
    }

    /// <summary>开始记录轨迹；tipWorld 是突刺起点的尖端世界坐标。</summary>
    public void Begin(Vector3 tipWorld)
    {
        if (disposed) return;
        points.Clear();
        points.Add(tipWorld);
        fadeElapsed = 0f;
        fading = false;
        finished = false;
        Rebuild(1f, 1f);
    }

    /// <summary>突刺进行中每帧调用，追加尖端走过的位置并重建网格。</summary>
    public void SampleTip(Vector3 tipWorld)
    {
        if (disposed || fading || finished) return;
        if (points.Count == 0)
        {
            points.Add(tipWorld);
            Rebuild(1f, 1f);
            return;
        }

        Vector3 last = points[points.Count - 1];
        Vector3 delta = tipWorld - last;
        float dist = delta.magnitude;
        if (dist < sampleStep) return;

        // 一帧里尖端可能冲出去很远（突刺很快，strikeTime 甚至只有 0.08s）。
        // 按 sampleStep 在两点之间补点，保证网格密度和宽度曲线不受帧率影响。
        int steps = Mathf.Max(1, Mathf.FloorToInt(dist / sampleStep));
        for (int k = 1; k <= steps; k++)
            points.Add(Vector3.Lerp(last, tipWorld, (float)k / steps));

        Rebuild(1f, 1f);
    }

    /// <summary>突刺结束，开始淡出；会顺带把终点补进路径。</summary>
    public void End(Vector3 finalTip)
    {
        if (disposed || fading || finished) return;
        if (points.Count == 0) points.Add(finalTip);
        else if ((finalTip - points[points.Count - 1]).sqrMagnitude > 1e-8f) points.Add(finalTip);

        fading = true;
        fadeElapsed = 0f;
        if (fadeTime <= 0f)
        {
            finished = true;
            return;
        }
        Rebuild(1f, 1f);
    }

    /// <summary>没有终点坐标时使用：只标记进入淡出。</summary>
    public void End()
    {
        if (disposed || fading || finished) return;
        fading = true;
        fadeElapsed = 0f;
        if (fadeTime <= 0f) finished = true;
    }

    /// <summary>淡出阶段每帧调用；dt 应使用攻击时间（Time.deltaTime * playbackSpeed）。</summary>
    public void Tick(float dt)
    {
        if (disposed || finished || !fading) return;
        fadeElapsed += Mathf.Max(0f, dt);
        float u = fadeTime > 0f ? Mathf.Clamp01(fadeElapsed / fadeTime) : 1f;
        if (u >= 1f)
        {
            finished = true;
            return;
        }

        float e = u * u * (3f - 2f * u);
        Rebuild(1f - e, Mathf.Lerp(1f, 0.55f, e));
    }

    /// <summary>销毁网格、材质和渲染物体。</summary>
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        finished = true;

        if (root != null) UnityEngine.Object.Destroy(root);
        if (coreMesh != null) UnityEngine.Object.Destroy(coreMesh);
        if (haloMesh != null) UnityEngine.Object.Destroy(haloMesh);
        if (coreMaterial != null) UnityEngine.Object.Destroy(coreMaterial);
        if (haloMaterial != null) UnityEngine.Object.Destroy(haloMaterial);

        root = null;
        coreMesh = null;
        haloMesh = null;
        coreMaterial = null;
        haloMaterial = null;
    }

    // ==================== 内部 ====================

    private static MeshRenderer CreateLayer(Transform parent, string goName, string meshName, Material material,
                                            int sortingOrder, out Mesh mesh)
    {
        var go = new GameObject(goName);
        go.transform.SetParent(parent, false);
        mesh = new Mesh { name = meshName };
        mesh.MarkDynamic();

        var filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;

        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.sortingOrder = sortingOrder;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    private static RibbonLook CreateCoreLook(float glow)
    {
        RibbonLook look = RibbonLook.ArcDefault();
        look.glow = Mathf.Max(0f, glow);
        look.noiseStrength = 0.28f;   // 轻微破碎，保留利落的刃形
        look.noiseScale = 6f;
        look.seed = 21.7f;
        look.randomSeed = false;
        look.noiseSpeed = 0.6f;
        look.edgePow = 2.8f;
        look.edgeFloor = 0f;
        look.holeCut = 0.45f;
        look.mottle = 0.12f;
        look.core = 0.5f;             // 中间一条连续亮脊
        look.lengthNoise = 0f;
        look.version = 3;
        return look;
    }

    private static RibbonLook CreateHaloLook(float glow)
    {
        RibbonLook look = RibbonLook.ArcDefault();
        look.glow = Mathf.Max(0f, glow);
        look.noiseStrength = 0f;      // 光晕保持平滑
        look.noiseScale = 4f;
        look.seed = 12f;
        look.randomSeed = false;
        look.noiseSpeed = 0f;
        look.edgePow = 1.55f;         // 更平缓的横向衰减，像一层雾
        look.edgeFloor = 0f;
        look.holeCut = 0f;
        look.mottle = 0f;
        look.core = 0f;
        look.lengthNoise = 0f;
        look.version = 3;
        return look;
    }

    /// <summary>
    /// 按当前采样点重建两层网格。
    /// fadeAlpha 是整体透明度（淡出用）；widthScale 是整体宽度缩放。
    /// </summary>
    private void Rebuild(float fadeAlpha, float widthScale)
    {
        int n = points.Count;
        if (n < 2)
        {
            if (coreMesh != null) coreMesh.Clear();
            if (haloMesh != null) haloMesh.Clear();
            return;
        }

        float total = 0f;
        for (int i = 1; i < n; i++) total += Vector3.Distance(points[i], points[i - 1]);
        if (total < 0.0001f)
        {
            coreMesh.Clear();
            haloMesh.Clear();
            return;
        }

        coreWidths.Clear();
        coreColors.Clear();
        haloWidths.Clear();
        haloColors.Clear();

        float travelled = 0f;
        for (int i = 0; i < n; i++)
        {
            if (i > 0) travelled += Vector3.Distance(points[i], points[i - 1]);
            float t = Mathf.Clamp01(travelled / total);

            // 两端收尖、中间最宽的月牙形截面（按路径长度计算，和帧率无关）
            float taper = Mathf.Sin(Mathf.PI * t);
            if (taper < 0f) taper = 0f;
            taper = Mathf.Pow(taper, 0.65f);

            float h = t * t * (3f - 2f * t);

            Color cc = Color.Lerp(coreTailColor, coreHeadColor, h);
            // 尾部略淡，靠近尖端的部分最亮
            cc.a = Mathf.Lerp(coreTailColor.a, coreHeadColor.a, h) * Mathf.Lerp(0.45f, 1f, h) * fadeAlpha;
            coreColors.Add(cc);
            coreWidths.Add(coreWidth * taper * widthScale);

            Color hc = haloColor;
            hc.a = haloColor.a * Mathf.Lerp(0.04f, 0.8f, h) * fadeAlpha;
            haloColors.Add(hc);
            haloWidths.Add(haloWidth * taper * widthScale);
        }

        RibbonMesh.Build(coreMesh, points, coreWidths, coreColors);
        RibbonMesh.Build(haloMesh, points, haloWidths, haloColors);
    }
}
