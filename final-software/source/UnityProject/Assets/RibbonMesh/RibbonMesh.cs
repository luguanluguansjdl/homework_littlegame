using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 条带（Ribbon）几何生成器 —— 纯静态工具，不需要挂载。
///
/// 它只做一件事：给一串"中心线上的点" + 每点的宽度 + 每点的颜色，
/// 生成一条三角带网格（Triangulated Strip）。
///
/// 原理（这也是整个条带效果的地基）：
///   对每个中心点，算出路径在该点的切线方向，再取它的垂直方向（法线），
///   沿着法线左右各偏移半个宽度，得到一对顶点；
///   相邻两对顶点之间连两个三角形，就成了一条带子。
///
///   ┌──────────── 中心线 ────────────┐
///   ●───────●───────●───────●───────●   ← 每个点向左偏移 w/2
///   │       │       │       │       │
///   ●───────●───────●───────●───────●   ← 每个点向右偏移 w/2
///
/// 宽度沿路径变化 → 有笔锋；颜色沿路径变化 → 有浓淡。
/// 这两件事加起来就是"毛笔"。
///
/// 本文件还定义了 RibbonLook（材质参数），以及创建材质的入口。
/// </summary>
public static class RibbonMesh
{
    // 复用缓冲区，避免每帧 new（条带通常 20 段左右，这点量完全够）
    private static readonly List<Vector3> _verts = new List<Vector3>(256);
    private static readonly List<Color> _colors = new List<Color>(256);
    private static readonly List<Vector2> _uvs = new List<Vector2>(256);
    private static readonly List<int> _tris = new List<int>(512);

    /// <summary>
    /// 生成三角带网格。path / widths / colors 三者按"头 → 尾"顺序一一对应。
    /// 顶点写在 mesh 所属物体的本地空间（调用方负责把世界坐标转进来）。
    ///
    /// UV 约定：u 沿长度（0 = 头，1 = 尾），v 沿宽度（0 = 一侧，1 = 另一侧）。
    /// Ribbon.shader 就是靠 v 做横向渐变、靠 u 做长度方向的噪声。
    /// </summary>
    public static void Build(Mesh mesh, IList<Vector3> path, IList<float> widths, IList<Color> colors)
    {
        mesh.Clear();

        int n = path.Count;
        if (n < 2 || widths.Count < n || colors.Count < n) return;

        _verts.Clear();
        _colors.Clear();
        _uvs.Clear();
        _tris.Clear();

        for (int i = 0; i < n; i++)
        {
            // ---- 1. 求该点的切线方向 ----
            // 内部点取"前一段"和"后一段"方向的平均，这样拐弯处的法线是平滑过渡的，
            // 不会出现锯齿或翻面；两个端点没有前后两段，直接用相邻段。
            Vector3 dir;
            if (i == 0)
            {
                dir = path[1] - path[0];
            }
            else if (i == n - 1)
            {
                dir = path[n - 1] - path[n - 2];
            }
            else
            {
                dir = (path[i] - path[i - 1]).normalized + (path[i + 1] - path[i]).normalized;
            }

            if (dir.sqrMagnitude < 1e-8f) dir = Vector3.right; // 退化（两点重合）时的兜底
            dir.Normalize();

            // ---- 2. 法线 = 切线绕 Z 转 90° ----
            Vector3 normal = new Vector3(-dir.y, dir.x, 0f);

            // ---- 3. 左右各偏移半个宽度 ----
            // 这里再兜一次底：!(w > 0) 这个写法同时挡掉负数、0 和 NaN
            //（NaN 参与的比较永远为 false，所以取反就是 true）。
            // 只要有一个顶点是 NaN，整张网格的包围盒就废了，Unity 会一直报 Invalid AABB。
            float w = widths[i];
            if (!(w > 0f)) w = 0f;
            float half = w * 0.5f;
            _verts.Add(path[i] - normal * half);
            _verts.Add(path[i] + normal * half);

            _colors.Add(colors[i]);
            _colors.Add(colors[i]);

            float u = (float)i / (n - 1);
            _uvs.Add(new Vector2(u, 0f));
            _uvs.Add(new Vector2(u, 1f));

            // ---- 4. 连三角形 ----
            // 每个点贡献 2 个顶点，第 i 段用 i 和 i+1 的四个顶点拼两个三角形
            if (i < n - 1)
            {
                int a = i * 2;
                _tris.Add(a);     _tris.Add(a + 2); _tris.Add(a + 1);
                _tris.Add(a + 1); _tris.Add(a + 2); _tris.Add(a + 3);
            }
        }

        mesh.SetVertices(_verts);
        mesh.SetColors(_colors);
        mesh.SetUVs(0, _uvs);
        mesh.SetTriangles(_tris, 0);
        mesh.RecalculateBounds(); // 不重算的话，包围盒可能把网格剔掉（看不到）
    }

    /// <summary>
    /// 生成一段圆弧路径（世界坐标），并给每个点配一个"两端细、中间粗"的宽度。
    /// 角度单位是度，0° 指向正右，逆时针为正。
    /// </summary>
    public static void BuildArc(List<Vector3> path, List<float> widths,
                                Vector2 center, float radius,
                                float startDeg, float endDeg,
                                int segments, float maxWidth, float taperPow)
    {
        path.Clear();
        widths.Clear();

        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            float ang = Mathf.Lerp(startDeg, endDeg, t) * Mathf.Deg2Rad;
            path.Add(center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radius);

            // sin(pi*t)：t=0 和 t=1 处为 0，中间最粗 —— 这就是"月牙"截面
            // 注意：Mathf.Sin(Mathf.PI) 在 float 下是 -8.7e-8（负数！），
            // 而 Mathf.Pow(负数, 小数) 会返回 NaN。必须先夹到 0，否则末点宽度是 NaN，
            // 整个网格的顶点跟着变 NaN，Unity 就会刷 "Invalid AABB / abnormal mesh bounds"。
            float taper = Mathf.Sin(Mathf.PI * t);
            if (taper < 0f) taper = 0f;
            widths.Add(maxWidth * Mathf.Pow(taper, taperPow));
        }
    }

    /// <summary>
    /// 建一个条带材质。
    /// 优先用自定义的 "Ribbon/Additive"（加色 + 横向渐变 + 噪声破碎）；
    /// 万一 shader 没找到（还没导入 / 打包被裁掉），退回内置 Sprites/Default，
    /// 至少还能看到东西，不会变成粉色。
    /// </summary>
    public static Material CreateMaterial(RibbonLook look)
    {
        Shader shader = Shader.Find("Ribbon/Additive");
        if (shader != null)
        {
            var mat = new Material(shader);
            mat.SetTexture("_MainTex", RibbonNoise.Texture);
            look.ApplyTo(mat);
            return mat;
        }

        var fallback = new Material(Shader.Find("Sprites/Default"));
        fallback.color = Color.white;
        return fallback;
    }
}

/// <summary>
/// 条带的材质参数。拖尾和刀光共用一套，但默认值分别取，因为两者想要的"干净程度"不同。
/// 放在 MonoBehaviour 的 public 字段里，Inspector 会显示成一个折叠面板。
/// </summary>
[System.Serializable]
public struct RibbonLook
{
    [Tooltip("亮度。≤1 是安全区：渐变完整可见。>1 只有开了 Bloom 才有意义，否则超过 1 的部分会被直接裁成纯白（白花钱）")]
    [Range(0.5f, 4f)] public float glow;

    [Tooltip("破碎强度（洞的深度）：1 = 打穿到完全透明，0.5 = 只打薄一半")]
    [Range(0f, 1f)] public float noiseStrength;

    [Tooltip("噪声密度，越大碎块越细")]
    public float noiseScale;

    [Tooltip("固定的噪声种子。换一个值 = 换一种固定花纹；同一个值的图案永远一致")]
    public float seed;

    [Tooltip("勾上 = 每次创建材质时随机换一张噪声图案（每次刀光花纹不同，但面积也会跟着变）；不勾 = 固定用上面的 Seed")]
    public bool randomSeed;

    [Tooltip("噪声流动速度。0 = 完全静止（每次施放图案一致）；大于 0 会随时间滚动，但会重新引入不稳定")]
    public float noiseSpeed;

    [Tooltip("横向收束：越大边缘收得越急，越像一束光而不是一条纸带")]
    [Range(1f, 6f)] public float edgePow;

    [Tooltip("边缘最低亮度。0 = 边缘完全透明（普通条带）；0.25~0.4 = 边缘保留一点亮度，线不会看起来像一块均匀实心")]
    [Range(0f, 1f)] public float edgeFloor;

    [Tooltip("镂空阈值：越大洞越多。噪声贴图已归一化，0.5 附近意味着大约一半面积被打穿")]
    [Range(0f, 1f)] public float holeCut;

    [Tooltip("斑驳：让带子的某一段整体更容易被打穿。0 = 破碎均匀（像贴了张纹理），0.2 左右 = 有疏有密")]
    [Range(0f, 0.6f)] public float mottle;

    [Tooltip("核心脊线：在破碎中保留一条中心亮线。刀光建议保留，否则形状会散掉")]
    [Range(0f, 1f)] public float core;

    [Tooltip("顶点色低频噪声：让长度方向有浓淡起伏，不依赖贴图")]
    [Range(0f, 1f)] public float lengthNoise;

    [Tooltip("参数版本号。旧版本序列化的组件会自动升级到新默认值，避免拿着过时的阈值看不到镂空")]
    [HideInInspector] public int version;

    /// <summary>拖尾的默认外观：打得比较碎，亮度中等，不保留脊线（拖尾本来就细）。</summary>
    public static RibbonLook TrailDefault()
    {
        return new RibbonLook
        {
            // 亮度压在 1 以下：加色混合下超过 1 的部分在显示端被裁掉，
            // 值再大也只是让"边缘还亮着的地方"一起变白，横向渐变就没了。
            glow = 0.95f,
            noiseStrength = 1.0f,   // 洞打穿到全透明
            noiseScale = 4.0f,
            seed = 12f,
            noiseSpeed = 0f,
            edgePow = 2.2f,
            holeCut = 0.52f,
            mottle = 0.18f,
            core = 0f,
            lengthNoise = 0.45f,
            version = 3
        };
    }

    /// <summary>刀光的默认外观：更亮、留一条核心脊线，否则破碎之后形状会散掉。</summary>
    public static RibbonLook ArcDefault()
    {
        return new RibbonLook
        {
            // 刀光比拖尾亮一点，但一样不超过 1：真正的"过曝"留给以后开 Bloom 时的边界线
            glow = 1.0f,
            noiseStrength = 0.9f,
            noiseScale = 4.5f,
            seed = 12f,
            noiseSpeed = 0f,
            edgePow = 3.0f,
            holeCut = 0.60f,
            mottle = 0.15f,
            core = 0.45f,
            lengthNoise = 0.30f,
            version = 3
        };
    }

    public void ApplyTo(Material mat)
    {
        if (mat == null) return;

        mat.SetColor("_Color", new Color(glow, glow, glow, 1f));
        mat.SetFloat("_EdgePow", edgePow);
        mat.SetFloat("_EdgeFloor", edgeFloor);
        mat.SetFloat("_NoiseScale", noiseScale);
        mat.SetFloat("_NoiseStrength", noiseStrength);
        mat.SetFloat("_Cut", holeCut);
        mat.SetFloat("_CutVar", mottle);
        mat.SetFloat("_Core", core);

        // 噪声固定 vs 随机：由 randomSeed 决定。
        // 注意：随机种子只能"换一整张图案"，做不到"轻微不同"——因为种子会被乘以 1.7~7.3
        // 变成 UV 偏移，一点点变化就已经跳到图案的另一个完全不同的区域了。
        mat.SetFloat("_Seed", randomSeed ? Random.Range(0f, 60f) : seed);
        mat.SetFloat("_NoiseSpeed", noiseSpeed);
    }

    /// <summary>
    /// 给 CPU 侧的顶点色噪声取一个相位。跟 shader 的种子共用一个开关：
    /// 固定模式下两者都用 seed，随机模式下各自重新掷一次。
    /// </summary>
    public float RollNoiseSeed()
    {
        return randomSeed ? Random.Range(0f, 100f) : seed;
    }
}
