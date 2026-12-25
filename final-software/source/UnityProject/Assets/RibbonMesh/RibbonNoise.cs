using UnityEngine;

/// <summary>
/// 程序化噪声贴图 —— 不需要任何美术资源，运行时生成一张就够全项目用。
///
/// 一张图里塞三个不同频率的 fBm 噪声，分别存进 R / G / B：
///   R：低频（大块浓淡）
///   G：中频
///   B：高频（细碎颗粒）
/// shader 里可以按需组合，一张图当三张用。
///
/// 为什么不用 Mathf.PerlinNoise：
///   Perlin 噪声不是可平铺的。我们在 shader 里会按 UV 缩放并滚动采样，
///   一旦超出 0~1 就会在接缝处出现一条明显的直线。
/// 所以这里手写了一个"晶格环绕"的 value noise：x0 / x1 都对晶格尺寸取模，
/// 于是纹理左右、上下都能无缝衔接。
/// </summary>
public static class RibbonNoise
{
    private static Texture2D _texture;

    public static Texture2D Texture
    {
        get
        {
            if (_texture == null) _texture = Build(128);
            return _texture;
        }
    }

    private static Texture2D Build(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true)
        {
            name = "RibbonNoise(Runtime)",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };

        var px = new Color32[size * size];

        // fBm 的输出会向中值集中（多个倍频相加，接近正态分布），
        // 直接存成贴图的话大部分像素都挤在 0.4~0.6，shader 里怎么调阈值都切不出洞。
        // 所以先算完、统计每个通道的极值，再线性拉伸到 0~1。
        int count = size * size;
        float[] r = new float[count];
        float[] g = new float[count];
        float[] b = new float[count];

        float rMin = float.MaxValue, rMax = float.MinValue;
        float gMin = float.MaxValue, gMax = float.MinValue;
        float bMin = float.MaxValue, bMax = float.MinValue;

        int idx = 0;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size;
                float v = (y + 0.5f) / size;

                r[idx] = Fbm(u, v, 3, 3, 11);   // 低频：大块浓淡
                g[idx] = Fbm(u, v, 8, 3, 37);   // 中频：撕开的块面
                b[idx] = Fbm(u, v, 22, 2, 71);  // 高频：细颗粒

                if (r[idx] < rMin) rMin = r[idx];
                if (r[idx] > rMax) rMax = r[idx];
                if (g[idx] < gMin) gMin = g[idx];
                if (g[idx] > gMax) gMax = g[idx];
                if (b[idx] < bMin) bMin = b[idx];
                if (b[idx] > bMax) bMax = b[idx];

                idx++;
            }
        }

        float rRange = Mathf.Max(0.0001f, rMax - rMin);
        float gRange = Mathf.Max(0.0001f, gMax - gMin);
        float bRange = Mathf.Max(0.0001f, bMax - bMin);

        for (int i = 0; i < count; i++)
        {
            px[i] = new Color(
                (r[i] - rMin) / rRange,
                (g[i] - gMin) / gRange,
                (b[i] - bMin) / bRange,
                1f);
        }

        tex.SetPixels32(px);
        tex.Apply(false, false);
        return tex;
    }

    // ---------------- 可平铺的 value noise ----------------

    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            int h = x * 374761393 + y * 668265263 + seed * 1274126177;
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0x7FFFFFFF) / 2147483647f;
        }
    }

    private static float ValueNoise(float u, float v, int freq, int seed)
    {
        float fx = u * freq;
        float fy = v * freq;

        int x0 = Mathf.FloorToInt(fx);
        int y0 = Mathf.FloorToInt(fy);
        float tx = fx - x0;
        float ty = fy - y0;

        // 平滑插值曲线，避免格子感
        tx = tx * tx * (3f - 2f * tx);
        ty = ty * ty * (3f - 2f * ty);

        // 关键：对晶格尺寸取模，保证左右/上下边缘能接上
        int x1 = (x0 + 1) % freq;
        int y1 = (y0 + 1) % freq;
        x0 = ((x0 % freq) + freq) % freq;
        y0 = ((y0 % freq) + freq) % freq;

        float a = Hash(x0, y0, seed);
        float b = Hash(x1, y0, seed);
        float c = Hash(x0, y1, seed);
        float d = Hash(x1, y1, seed);

        return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
    }

    /// <summary>分形噪声：多个倍频叠加，细节更自然。</summary>
    private static float Fbm(float u, float v, int baseFreq, int octaves, int seed)
    {
        float sum = 0f;
        float amp = 1f;
        float norm = 0f;
        int f = baseFreq;

        for (int o = 0; o < octaves; o++)
        {
            sum += ValueNoise(u, v, f, seed + o * 97) * amp;
            norm += amp;
            amp *= 0.5f;
            f *= 2;
        }

        return Mathf.Clamp01(sum / norm);
    }
}
