// 浮空十字敌人 —— 核心能量球材质（无光照、程序化，零外部贴图）
//
// 一个 Pass 里同时画两层：
//   · 球体本体：中心白热 → coreColor → 深色外沿的径向渐变，叠加两层缓慢旋转/扭曲的噪声（等离子感），
//     外沿留一圈细亮边；按预乘 alpha 输出，能正常遮挡背景。
//   · 外圈光晕：比本体大的径向渐隐 + 噪声云，直接用加色方式加到背景上（不遮挡背景）。
// 输出颜色是 HDR（支持 >1），所以会被相机 HDR 缓冲保留，Bloom 能按阈值把亮部提出来再扩散。
//
// 混合模式 Blend One OneMinusSrcAlpha（预乘 alpha）：
//   结果 = 输出.rgb + 背景 * (1 - 输出.a)
//   本体区域 输出.a≈1，覆盖背景；本体外 输出.a=0，只剩下加色的光晕叠在背景上。
//
// UV：SpriteRenderer 的方形精灵 UV 为 0..1；以中心为原点，映射到 [-HaloExtent, HaloExtent]，
// 本体半径对应 r=1，光晕延伸到 r=HaloExtent。
Shader "FloatingCross/EnergyOrb"
{
    Properties
    {
        [HDR] _HotColor ("中心白热色", Color) = (1, 0.92, 0.78, 1)
        [HDR] _CoreColor ("球体主色", Color) = (0.86, 0.42, 0.30, 1)
        [HDR] _RimColor ("外沿深色", Color) = (0.52, 0.12, 0.05, 1)
        [HDR] _HaloColor ("光晕颜色", Color) = (0.90, 0.34, 0.14, 1)
        _Brightness ("球体 HDR 亮度", Range(0, 8)) = 2.2
        _HaloBrightness ("光晕亮度", Range(0, 4)) = 0.6
        _HaloExtent ("光晕半径倍数（相对核心半径）", Range(1.05, 4)) = 2.4
        _NoiseScale ("噪声密度", Range(0.5, 10)) = 3.2
        _NoiseSpeed ("流动速度", Range(0, 4)) = 0.5
        _Swirl ("噪声扭曲", Range(0, 4)) = 0.9
        _Seed ("噪声种子", Float) = 0
        _Pulse ("亮度呼吸", Float) = 1
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }

        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv     : TEXCOORD0;
                float4 color  : COLOR;
            };

            struct v2f
            {
                float4 pos   : SV_POSITION;
                float2 uv    : TEXCOORD0;
                float4 color : COLOR;
            };

            float4 _HotColor;
            float4 _CoreColor;
            float4 _RimColor;
            float4 _HaloColor;
            float _Brightness;
            float _HaloBrightness;
            float _HaloExtent;
            float _NoiseScale;
            float _NoiseSpeed;
            float _Swirl;
            float _Seed;
            float _Pulse;

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float n = ValueNoise(p) * 0.55;
                n += ValueNoise(p * 2.03 + float2(17.3, 9.1)) * 0.28;
                n += ValueNoise(p * 4.10 + float2(3.7, 8.1)) * 0.17;
                return n;
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float extent = max(1.05, _HaloExtent);

                // q 的半径 r=1 正好对应核心半径；r 到 extent 为止是光晕区域
                float2 q = (i.uv * 2.0 - 1.0) * extent;
                float r = length(q);

                float t = _Time.y * _NoiseSpeed;
                float phase = t + _Seed;

                // 噪声坐标整体慢慢旋转
                float cs = cos(phase * 0.75);
                float sn = sin(phase * 0.75);
                float2 nq = q * _NoiseScale;
                float2 rot = float2(nq.x * cs - nq.y * sn, nq.x * sn + nq.y * cs);

                // 低频噪声把坐标拧一下，再叠两层不同速度的噪声 = 翻涌的等离子
                float warpN = Fbm(rot * 0.55 + float2(_Seed * 1.73, phase * 0.17));
                float2 warp = float2(warpN - 0.5, 0.5 - warpN) * _Swirl;
                float n1 = Fbm(rot + warp + float2(phase * 0.35, -phase * 0.27) + 11.3);
                float n2 = Fbm(rot * 2.1 - warp * 0.6 + float2(-phase * 0.42, phase * 0.33) + 27.9);
                float plasma = saturate(n1 * 0.62 + n2 * 0.38);

                // ---- 球体本体 ----
                float rr = saturate(r);
                float3 body = lerp(_CoreColor.rgb, _RimColor.rgb, smoothstep(0.22, 0.98, rr));
                body *= 0.78 + plasma * 0.55;

                // 明亮的能量丝（只在中外圈明显，避免把白热中心弄花）
                float vein = smoothstep(0.52, 0.80, plasma);
                body += _CoreColor.rgb * vein * 0.35 * smoothstep(0.10, 0.45, rr);

                // 白热中心
                float center = saturate(1.0 - rr * 1.25);
                center = center * center * center;
                body = lerp(body, _HotColor.rgb, center);

                // 外沿细亮边
                float rimD = (rr - 0.86) / 0.07;
                body += _CoreColor.rgb * exp(-rimD * rimD) * 0.30;

                body *= _Brightness * _Pulse;

                float bodyAlpha = 1.0 - smoothstep(0.93, 1.0, r);

                // ---- 外圈光晕（加色，不遮挡背景）----
                float haloStart = 0.78;
                float h = saturate(1.0 - (r - haloStart) / max(extent - haloStart, 0.01));
                float halo = pow(h, 2.6) * smoothstep(0.70, 1.0, r);
                float haloNoise = 0.70 + 0.55 * Fbm(rot * 0.75 + float2(phase * 0.22, phase * 0.15) + 41.0);
                float3 haloCol = _HaloColor.rgb * halo * haloNoise * _HaloBrightness * _Pulse;

                float3 tint = i.color.rgb * i.color.a;
                float3 rgb = (body * bodyAlpha + haloCol) * tint;
                float alpha = bodyAlpha * i.color.a;
                return float4(rgb, alpha);
            }
            ENDCG
        }
    }

    Fallback "Sprites/Default"
}
