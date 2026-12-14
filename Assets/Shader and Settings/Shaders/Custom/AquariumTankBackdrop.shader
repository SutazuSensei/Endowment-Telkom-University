Shader "Custom/URPWebGL/AquariumTankBackdrop"
{
    Properties
    {
        _TopCenterColor ("Top Center Glow Color", Color) = (0.028, 0.095, 0.165, 1)
        _MidWaterColor ("Mid Water Teal Color", Color) = (0.016, 0.058, 0.108, 1)
        _DeepEdgeColor ("Deep Edge / Corner Color", Color) = (0.007, 0.024, 0.048, 1)
        _LampUV ("Overhead Lamp UV", Vector) = (0.50, 0.88, 0, 0)
        _ConeSpreadX ("Cone Horizontal Spread", Float) = 0.52
        _ConeFalloffY ("Vertical Falloff Power", Float) = 1.05
        _StreakStrength ("Subtle Light Streak Strength", Range(0, 0.35)) = 0.01
    }
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Background+50"
        }

        Pass
        {
            Name "AquariumBackdrop"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _TopCenterColor;
                half4 _MidWaterColor;
                half4 _DeepEdgeColor;
                float4 _LampUV;
                float _ConeSpreadX;
                float _ConeFalloffY;
                float _StreakStrength;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float2 delta = uv - _LampUV.xy;

                // Wide, ultra-smooth ambient underwater dome gradient (calm deep navy, no harsh spotlight beam)
                float depthDown = saturate(1.0 - uv.y);
                float spreadX = max(0.20, _ConeSpreadX * lerp(0.85, 1.35, depthDown));
                float dx = delta.x / spreadX;
                float dy = delta.y / 0.78;

                float domeDist = sqrt(dx * dx * 0.75 + dy * dy * 0.85);
                float domeGlow = exp(-domeDist * domeDist * 0.95);
                float midPlume = exp(-(dx * dx * 0.35 + pow(depthDown, _ConeFalloffY) * 0.95));

                float rayAngle = delta.x / lerp(0.45, 0.95, depthDown);
                float t = _Time.y;
                float waveA = sin(rayAngle * 14.0 + t * 0.22 + depthDown * 1.1);
                float waveB = cos(rayAngle * 23.0 - t * 0.16 - depthDown * 1.6);
                float streaks = pow(saturate((waveA + waveB) * 0.25 + 0.5), 2.0) * _StreakStrength * domeGlow;

                float2 edgeD = abs(uv - float2(0.50, 0.48)) * float2(1.75, 1.65);
                float cornerFade = saturate(1.0 - pow(length(edgeD) * 0.62, 2.0));

                half3 col = lerp(_DeepEdgeColor.rgb, _MidWaterColor.rgb, saturate(midPlume * 0.72 * cornerFade + 0.14 * cornerFade));
                col = lerp(col, _TopCenterColor.rgb, saturate(domeGlow * 0.68 + streaks));

                // 8-bit dither to prevent gradient banding in WebGL
                float dither = frac(sin(dot(input.positionCS.xy, float2(12.9898, 78.233))) * 43758.5453) - 0.5;
                col += dither / 255.0;

                return half4(max(col, half3(0.0, 0.0, 0.0)), 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
