// 条带专用 Shader：加色发光 + 横向渐变 + 噪声破碎 + 局部镂空 + 斑驳
//
// 为什么需要自己写一个：
//   · 内置的 Sprites/Default 只能做"透明混合 + 顶点色"，没有横向渐变，也没有噪声。
//   · 而我们横向只有两个顶点（v=0 / v=1），所以"中间亮、两边透明"必须在片元着色器里算，
//     靠顶点色是表达不出来的。
//
// 混合模式 Blend SrcAlpha One = 加色：
//   结果 = 目标色 * alpha + 背景。重叠处会越来越亮，这就是"发光"的来源。
//   注意加色下不存在"变暗"，只有"变透明"——所以"暗部"是靠 alpha 掉到 0、透出背景实现的。
Shader "Ribbon/Additive"
{
    Properties
    {
        _MainTex ("噪声贴图 (RGB)", 2D) = "white" {}
        _Color ("颜色 / 亮度 (HDR)", Color) = (1, 1, 1, 1)

        _EdgePow ("横向收束（核心到边缘的陡峭度）", Range(0.5, 8)) = 2.5
        _EdgeFloor ("边缘最低亮度", Range(0, 1)) = 0
        _Core ("核心脊线（保形，0=不要）", Range(0, 1)) = 0

        _NoiseScale ("噪声密度", Float) = 4
        _NoiseStrength ("镂空深度（1=打穿到全透明）", Range(0, 1)) = 1
        _NoiseSpeed ("噪声流动速度", Float) = 0.6
        _Cut ("镂空阈值（越大洞越多）", Range(0, 1)) = 0.55
        _CutVar ("斑驳（局部更容易被打穿）", Range(0, 0.6)) = 0.18
        _Soft ("镂空柔和度", Range(0.01, 0.5)) = 0.16
        _Warp ("噪声扭曲", Range(0, 0.5)) = 0.12
        _Seed ("随机种子", Float) = 0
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

        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _Color;
            float _EdgePow;
            float _EdgeFloor;
            float _Core;
            float _NoiseScale;
            float _NoiseStrength;
            float _NoiseSpeed;
            float _Cut;
            float _CutVar;
            float _Soft;
            float _Warp;
            float _Seed;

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

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float t = _Time.y * _NoiseSpeed;

                // ---- 1. 三套频率：大块斑驳 / 中等块面 / 细颗粒 ----
                // 贴图在 RibbonNoise 里已经归一化到 0~1，所以这里的值有足够的对比度
                float big = tex2D(_MainTex,
                    i.uv * float2(_NoiseScale * 0.35, _NoiseScale * 0.5)
                    + float2(_Seed * 5.1 + t * 0.3, _Seed * 2.9)).r;

                // ---- 2. 用另一层噪声扭曲采样坐标，打破 value noise 的格子感 ----
                float2 warp = (tex2D(_MainTex,
                    i.uv * 0.6 + float2(_Seed * 3.7 + t * 0.2, _Seed * 1.9)).rb - 0.5) * _Warp;

                float mid = tex2D(_MainTex,
                    i.uv * float2(_NoiseScale, _NoiseScale * 2.2)
                    + warp + float2(_Seed * 1.7 + t, _Seed * 1.1)).g;

                float fine = tex2D(_MainTex,
                    i.uv * float2(_NoiseScale * 3.0, _NoiseScale * 5.0)
                    + float2(_Seed * 7.3 + t * 2.1, _Seed * 4.4)).b;

                // ---- 3. 密度：三层加权，得到大小混杂的斑块 ----
                float density = saturate(mid * 0.55 + fine * 0.25 + big * 0.20);

                // ---- 4. 斑驳：低频噪声决定"这一段整体有多容易被吃穿" ----
                // 没有这一行的话，整条带子的破碎是均匀的，看起来像纹理贴图而不是"残破"。
                float cut = _Cut + (1.0 - big) * _CutVar;

                // ---- 5. 镂空：低于阈值的地方直接透明 ----
                float mask = smoothstep(cut, cut + _Soft, density);

                // 关键：这里是"从 0 往上补"，而不是"从 1 往下削"。
                // 旧写法 lerp(1, mask, strength) 会给透明度留一个地板值，
                // 所以洞最多只能到 45%，永远打不穿——那正是"一整片纯亮色"的来源。
                float breakup = saturate(1.0 - (1.0 - mask) * _NoiseStrength);

                // ---- 6. 横向渐变：中间亮、两边暗 ----
                // _EdgePow 决定"核心到边缘"有多陡（越大越像一根细芯），
                // _EdgeFloor 是边缘保留的最低亮度（0 = 边缘完全透明，0.3 = 边缘还留三成）。
                // 用 lerp 把整条曲线抬到 [floor, 1] 区间，而不是把边缘硬压到 0：
                // 这样细线不会变成"均匀实心"的一块，也不会有硬边。
                float coreProfile = pow(saturate(1.0 - abs(i.uv.y * 2.0 - 1.0)), _EdgePow);
                float edge = lerp(_EdgeFloor, 1.0, coreProfile);

                // ---- 7. 可选的核心脊线：让形状在破碎中依然可读 ----
                float spine = saturate(1.0 - abs(i.uv.y * 2.0 - 1.0) * 6.0) * _Core;

                float alpha = i.color.a * max(edge * breakup, spine) * _Color.a;
                return float4(i.color.rgb * _Color.rgb, alpha);
            }
            ENDCG
        }
    }

    Fallback "Sprites/Default"
}
