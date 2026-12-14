Shader "Endowment/LiquidGlassUI"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)

        [Header(Geometry and Bevel)]
        _PanelSizePx ("Panel Size (px)", Vector) = (320, 120, 0, 0)
        _CornerRadius ("Corner Radius (px)", Float) = 40
        _ZRadius ("Z Radius / Bevel Depth (px)", Float) = 40
        _ShadowPad ("Shadow Padding (px)", Float) = 24
        _BevelMode ("Bevel Mode (0=Biconvex, 1=Dome)", Float) = 0
        _Dpr ("UI Scale / DPR", Float) = 1.0

        [Header(Optics and Refraction)]
        _BlurAmount ("Blur Amount", Range(0, 1)) = 0.0
        _Refraction ("Refraction", Range(0, 2)) = 0.69
        _ChromAberration ("Chromatic Aberration", Range(0, 0.3)) = 0.05
        _Distortion ("Micro Distortion", Range(0, 1)) = 0.0

        [Header(Lighting and Glass Tint)]
        _EdgeHighlight ("Edge Highlight", Range(0, 1)) = 0.05
        _Specular ("Specular", Range(0, 1)) = 0.0
        _Fresnel ("Fresnel", Range(0, 2)) = 1.0
        _GlassOpacity ("Glass Opacity", Range(0, 1)) = 1.0
        _Saturation ("Saturation", Range(-1, 1)) = 0.0
        _TintStrength ("Tint Strength", Range(0, 1)) = 0.0
        _TintColor ("Tint Color", Color) = (1, 1, 1, 1)
        _Brightness ("Brightness", Range(-0.5, 0.5)) = 0.0
        _HoverBoost ("Hover Boost", Range(0, 1)) = 0.0

        [Header(Drop Shadow)]
        _ShadowOpacity ("Shadow Opacity", Range(0, 1)) = 0.30
        _ShadowSpread ("Shadow Spread (px)", Float) = 10
        _ShadowOffsetY ("Shadow Offset Y (px)", Float) = 1

        [Header(UI Stencil)]
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "LiquidGlassUI"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex        : SV_POSITION;
                fixed4 color         : COLOR;
                float2 texcoord      : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                float4 screenPos     : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            float4 _ClipRect;

            sampler2D _LiquidGlassBgTex;
            sampler2D _LiquidGlassBlur1Tex;
            sampler2D _LiquidGlassBlur2Tex;
            sampler2D _LiquidGlassBlur3Tex;
            float4 _LiquidGlassScreenParams; // (width, height, 1/width, 1/height)

            float4 _PanelSizePx;
            float _CornerRadius;
            float _ZRadius;
            float _ShadowPad;
            float _BevelMode;
            float _Dpr;

            float _BlurAmount;
            float _Refraction;
            float _ChromAberration;
            float _Distortion;

            float _EdgeHighlight;
            float _Specular;
            float _Fresnel;
            float _GlassOpacity;
            float _Saturation;
            float _TintStrength;
            fixed4 _TintColor;
            float _Brightness;
            float _HoverBoost;

            float _ShadowOpacity;
            float _ShadowSpread;
            float _ShadowOffsetY;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.screenPos = ComputeScreenPos(OUT.vertex);
                OUT.texcoord = v.texcoord;
                OUT.color = v.color * _Color;
                return OUT;
            }

            // Rounded-rect signed distance (exact port of ybouane/liquidglass rrSDF)
            float rrSDF(float2 p, float2 b, float r)
            {
                float2 q = abs(p) - b + float2(r, r);
                return min(max(q.x, q.y), 0.0) + length(max(q, float2(0.0, 0.0))) - r;
            }

            // Bevel height field (exact port of ybouane/liquidglass bevelHeight)
            float bevelHeight(float d, float zR)
            {
                if (d <= 0.0) return 0.0;
                if (d >= zR) return zR;
                return sqrt(d * (2.0 * zR - d));
            }

            float hash21(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            float3 SamplePyramidRGB(float2 uvR, float2 uvG, float2 uvB, float blurAmt)
            {
                float b = saturate(blurAmt);
                if (b <= 0.001)
                {
                    return float3(
                        tex2D(_LiquidGlassBgTex, uvR).r,
                        tex2D(_LiquidGlassBgTex, uvG).g,
                        tex2D(_LiquidGlassBgTex, uvB).b
                    );
                }
                if (b < 0.28)
                {
                    float t = b / 0.28;
                    float3 c0 = float3(
                        tex2D(_LiquidGlassBgTex, uvR).r,
                        tex2D(_LiquidGlassBgTex, uvG).g,
                        tex2D(_LiquidGlassBgTex, uvB).b
                    );
                    float3 c1 = float3(
                        tex2D(_LiquidGlassBlur1Tex, uvR).r,
                        tex2D(_LiquidGlassBlur1Tex, uvG).g,
                        tex2D(_LiquidGlassBlur1Tex, uvB).b
                    );
                    return lerp(c0, c1, t);
                }
                if (b < 0.60)
                {
                    float t = (b - 0.28) / 0.32;
                    float3 c1 = float3(
                        tex2D(_LiquidGlassBlur1Tex, uvR).r,
                        tex2D(_LiquidGlassBlur1Tex, uvG).g,
                        tex2D(_LiquidGlassBlur1Tex, uvB).b
                    );
                    float3 c2 = float3(
                        tex2D(_LiquidGlassBlur2Tex, uvR).r,
                        tex2D(_LiquidGlassBlur2Tex, uvG).g,
                        tex2D(_LiquidGlassBlur2Tex, uvB).b
                    );
                    return lerp(c1, c2, t);
                }
                float t = (b - 0.60) / 0.40;
                float3 c2 = float3(
                    tex2D(_LiquidGlassBlur2Tex, uvR).r,
                    tex2D(_LiquidGlassBlur2Tex, uvG).g,
                    tex2D(_LiquidGlassBlur2Tex, uvB).b
                );
                float3 c3 = float3(
                    tex2D(_LiquidGlassBlur3Tex, uvR).r,
                    tex2D(_LiquidGlassBlur3Tex, uvG).g,
                    tex2D(_LiquidGlassBlur3Tex, uvB).b
                );
                return lerp(c2, c3, t);
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                float dpr = max(_Dpr, 0.25);
                float2 panelSize = max(_PanelSizePx.xy, float2(4.0, 4.0));
                float pad = max(_ShadowPad, 0.0);
                float2 total = panelSize + float2(pad * 2.0, pad * 2.0);

                // Local pixel coords (+X right, +Y UP, origin at panel center — matches WebGL ybouane/liquidglass)
                float2 localPx = float2((IN.texcoord.x - 0.5) * total.x, (IN.texcoord.y - 0.5) * total.y);

                float2 halfSize = panelSize * 0.5;
                float r = min(_CornerRadius, min(halfSize.x, halfSize.y));
                float sdf = rrSDF(localPx, halfSize, r);

                float clipAlpha = 1.0;
                #ifdef UNITY_UI_CLIP_RECT
                clipAlpha = UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                // ── Drop Shadow outside panel ──
                if (sdf > 0.0)
                {
                    float sdfShadow = rrSDF(localPx + float2(0.0, _ShadowOffsetY), halfSize, r);
                    float d = max(sdfShadow - 1.0 * dpr, 0.0);
                    float spread = max(_ShadowSpread, 1.0 * dpr);
                    float falloff = 1.0 / (spread * spread);
                    float outerShadow = exp(-d * d * falloff) * 0.65;
                    float contactShadow = exp(-d * 0.08 / max(spread * 0.04, 0.01 * dpr)) * 0.35;
                    float shadow = (outerShadow + contactShadow) * _ShadowOpacity * IN.color.a * clipAlpha;
                    #if !defined(UNITY_COLORSPACE_GAMMA)
                    shadow = 1.0 - pow(saturate(1.0 - shadow), 2.2);
                    #endif
                    #ifdef UNITY_UI_ALPHACLIP
                    clip(shadow - 0.001);
                    #endif
                    return fixed4(0.0, 0.0, 0.0, shadow);
                }

                // ── Anti-aliased mask ──
                float mask = 1.0 - smoothstep(-1.5 * dpr, 0.5 * dpr, sdf);
                float maxD = min(halfSize.x, halfSize.y);
                float inside = -sdf;
                float edge = smoothstep(maxD * 0.35, 0.0, inside);

                // ── Surface normal via bevel height field ──
                float zR = max(_ZRadius, 1.0);
                float e = 2.0 * dpr;
                float dC = inside;
                float dR = -rrSDF(localPx + float2(e, 0.0), halfSize, r);
                float dL = -rrSDF(localPx - float2(e, 0.0), halfSize, r);
                float dU = -rrSDF(localPx + float2(0.0, e), halfSize, r);
                float dD = -rrSDF(localPx - float2(0.0, e), halfSize, r);

                float hC = bevelHeight(dC, zR);
                float hR = bevelHeight(dR, zR);
                float hL = bevelHeight(dL, zR);
                float hU = bevelHeight(dU, zR);
                float hD = bevelHeight(dD, zR);

                float2 hGrad = float2(hR - hL, hU - hD) / (2.0 * e);
                float3 N = normalize(float3(-hGrad, 1.0));
                float depth = smoothstep(0.0, zR, inside);

                // ── Screen UV & Refraction ──
                float2 res = max(_LiquidGlassScreenParams.xy, float2(1.0, 1.0));
                float2 invRes = 1.0 / res;
                float2 pxToUV = float2(invRes.x, invRes.y * _ProjectionParams.x);
                float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 1e-5);

                float ior = 1.5;
                float refrPow = 1.0 - 1.0 / ior;
                float thickness = hC * 2.0;
                float thickNorm = thickness / max(zR * 2.0, 1.0);

                float2 refrPx;
                if (_BevelMode < 0.5)
                {
                    // Biconvex pill: dual-surface refraction
                    float2 exitRefr = hGrad * refrPow;
                    float2 entryRefr = hGrad * refrPow;
                    float2 throughRefr = entryRefr * thickNorm * 0.5;
                    refrPx = (exitRefr + entryRefr + throughRefr) * _Refraction * 30.0 * dpr;
                    float2 centerDir = -localPx / max(halfSize, float2(1.0, 1.0));
                    refrPx += centerDir * _Refraction * 4.0 * dpr * depth;
                }
                else
                {
                    // Dome magnifier (plano-convex)
                    refrPx = -localPx * _Refraction * depth * 0.35;
                }
                float2 refr = refrPx * pxToUV;

                // ── Micro-distortion noise ──
                float2 ns = (localPx / dpr) * 0.08;
                float2 micro = (float2(hash21(ns), hash21(ns + float2(37.0, 37.0))) - 0.5) * _Distortion * 4.0 * dpr * invRes;

                // ── Chromatic aberration ──
                float caS = _ChromAberration * 18.0 * dpr * (edge * 0.7 + 0.3) * 2.0;
                float2 caD = N.xy * caS * pxToUV;
                float2 baseUV = screenUV + refr + micro;

                float2 uvR = saturate(baseUV + caD);
                float2 uvG = saturate(baseUV);
                float2 uvB = saturate(baseUV - caD);

                // Multi-level blur pyramid sampling (no sharp+blur double-ghosting, crisp rim via edge*0.15)
                float effectiveBlur = (_BlurAmount > 0.001) ? _BlurAmount * (1.0 - edge * 0.15) : 0.0;
                float3 col = SamplePyramidRGB(uvR, uvG, uvB, effectiveBlur);

                // Run ybouane/liquidglass perceptual shading math in sRGB space so highlights & brightness match WebGL 1:1
                float3 tintRgb = _TintColor.rgb;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                col = LinearToGammaSpace(max(col, float3(0.0, 0.0, 0.0)));
                tintRgb = LinearToGammaSpace(max(tintRgb, float3(0.0, 0.0, 0.0)));
                #endif

                // ── Brightness, Saturation & Tint ──
                col *= 1.0 + _Brightness + _HoverBoost * 0.06;
                float lum = dot(col, float3(0.299, 0.587, 0.114));
                col = lerp(float3(lum, lum, lum), col, 1.0 + _Saturation);
                col = lerp(col, col * tintRgb, _TintStrength);
                col *= 1.0 + 0.06 * depth;

                // ── Fresnel ──
                float fres = pow(1.0 - abs(N.z), 4.0) * _Fresnel;

                // ── Multi-light Blinn-Phong Specular ──
                float3 V = float3(0.0, 0.0, 1.0);
                float3 L1 = normalize(float3(0.4, 0.7, 1.0));
                float3 H1 = normalize(L1 + V);
                float sp1 = pow(max(dot(N, H1), 0.0), 90.0);

                float3 L2 = normalize(float3(-0.3, -0.5, 1.0));
                float3 H2 = normalize(L2 + V);
                float sp2 = pow(max(dot(N, H2), 0.0), 50.0) * 0.3;

                float3 L3 = normalize(float3(0.1, 0.3, 1.0));
                float spB = pow(max(dot(N, L3), 0.0), 6.0) * 0.1;

                float3 L4 = normalize(float3(0.0, 0.9, 0.4));
                float3 H4 = normalize(L4 + V);
                float sp4 = pow(max(dot(N, H4), 0.0), 120.0) * 0.6;

                float totalSpec = (sp1 + sp2 + spB + sp4) * (_Specular + _HoverBoost * 0.18);

                // ── Inner border / stroke highlight ──
                float borderWidth = 1.5 * dpr;
                float innerStroke = smoothstep(-borderWidth - 1.0 * dpr, -borderWidth, sdf)
                                  * (1.0 - smoothstep(-1.0 * dpr, 0.0, sdf));
                float topBias = 0.5 + 0.5 * (localPx.y / max(halfSize.y, 1.0));
                innerStroke *= (0.4 + 0.6 * topBias);

                // ── Edge highlight & inner glow ──
                float rim = edge * _EdgeHighlight * 0.22;
                float innerGlow = smoothstep(5.0 * dpr, 0.0, -sdf) * _EdgeHighlight * 0.15;

                // ── Environment reflection ──
                float envRefl = (N.y * 0.5 + 0.5) * fres * 0.08;

                // ── Composite (exact ybouane FS_GLASS) ──
                float3 fin = col;
                fin += float3(totalSpec, totalSpec, totalSpec);
                fin += float3(rim + innerGlow, rim + innerGlow, rim + innerGlow);
                float strokeVal = innerStroke * (_EdgeHighlight + _HoverBoost * 0.22) * 0.55;
                fin += float3(strokeVal, strokeVal, strokeVal);
                fin += float3(envRefl, envRefl, envRefl);
                fin = lerp(fin, float3(1.0, 1.0, 1.0), saturate(fres * 0.20));

                #if !defined(UNITY_COLORSPACE_GAMMA)
                fin = GammaToLinearSpace(saturate(fin));
                #endif

                float outAlpha = mask * _GlassOpacity * IN.color.a * clipAlpha;
                #ifdef UNITY_UI_ALPHACLIP
                clip(outAlpha - 0.001);
                #endif

                return fixed4(fin, outAlpha);
            }
            ENDCG
        }
    }
}
