Shader "Endowment/AlgaeCollectUI"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        _FlashColor ("Collect Flash Color", Color) = (0.55, 1.0, 0.78, 1)
        _FlashAmount ("Flash Amount", Range(0, 1)) = 0
        _DissolveProgress ("Dissolve Progress", Range(0, 1)) = 0
        _EdgeColor ("Dissolve Edge Glow Color", Color) = (0.45, 1.0, 0.85, 1)
        _EdgeWidth ("Dissolve Edge Width", Range(0.02, 0.3)) = 0.14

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
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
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
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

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
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float4 _MainTex_ST;

            fixed4 _FlashColor;
            float _FlashAmount;
            float _DissolveProgress;
            fixed4 _EdgeColor;
            float _EdgeWidth;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                OUT.color = v.color * _Color;
                return OUT;
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                half4 color = (tex2D(_MainTex, IN.texcoord) + _TextureSampleAdd) * IN.color;

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                // Flash highlight toward aqua/mint bioluminescence on collect
                color.rgb = lerp(color.rgb, _FlashColor.rgb * 1.25, saturate(_FlashAmount) * 0.85);

                // Stylized upward bubble-noise dissolve when collected
                if (_DissolveProgress > 0.001)
                {
                    float2 uv = IN.texcoord;
                    float noise = hash21(floor(uv * 28.0));
                    float threshold = uv.y * 0.65 + noise * 0.35;
                    float cutoff = _DissolveProgress * (1.0 + _EdgeWidth);

                    float edge = smoothstep(cutoff - _EdgeWidth, cutoff, threshold);
                    if (threshold < cutoff - _EdgeWidth)
                    {
                        color.a = 0;
                    }
                    else if (edge < 0.99)
                    {
                        float rim = 1.0 - edge;
                        color.rgb = lerp(color.rgb, _EdgeColor.rgb * 1.4, rim * 0.9);
                        color.a *= saturate(edge * 1.35 + 0.15);
                    }
                }

                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif

                return color;
            }
            ENDCG
        }
    }
}
