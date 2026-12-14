Shader "Custom/URPWebGL/UnderwaterSurface"
{
    Properties
    {
        _ShallowColor ("Shallow Aqua Color", Color) = (0.18, 0.74, 0.86, 0.78)
        _DeepColor ("Deep Ocean Color", Color) = (0.03, 0.22, 0.34, 0.90)
        _EdgeDarkColor ("Outer Edge Dark Color", Color) = (0.008, 0.035, 0.055, 0.96)
        _SunGlowColor ("Sun Window Color", Color) = (0.78, 0.97, 1.0, 1.0)
        _RippleTex ("Ripple / Caustics Tex", 2D) = "white" {}
        _WaveSpeed ("Wave Speed", Float) = 0.08
        _WaveScale ("Wave Scale", Float) = 0.24
        _LampCenterXZ ("Lamp Center XZ", Vector) = (-0.20, 0.25, 0, 0)
        _LampRadius ("Lamp Radius", Float) = 2.2
    }
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent-10"
        }

        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float fogFactor : TEXCOORD1;
            };

            TEXTURE2D(_RippleTex);
            SAMPLER(sampler_RippleTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _EdgeDarkColor;
                half4 _SunGlowColor;
                float4 _RippleTex_ST;
                float4 _LampCenterXZ;
                float _WaveSpeed;
                float _WaveScale;
                float _LampRadius;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float t = _Time.y;
                posWS.y += sin(posWS.x * 1.15 + t * 1.3) * 0.025 + cos(posWS.z * 1.45 + t * 1.05) * 0.025;

                output.positionWS = posWS;
                output.positionCS = TransformWorldToHClip(posWS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // Subtle low-contrast horizontal water surface shimmer along top edge
                float2 anisoXZ = input.positionWS.xz * float2(0.55, 1.85);
                float2 uv1 = anisoXZ * _WaveScale + float2(_Time.y * _WaveSpeed, _Time.y * _WaveSpeed * 0.65);
                float2 uv2 = anisoXZ * (_WaveScale * 1.42) - float2(_Time.y * _WaveSpeed * 0.78, _Time.y * _WaveSpeed * 0.52);

                half r1 = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, uv1).r;
                half r2 = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, uv2).r;
                half ripple = saturate((r1 + r2) * 0.50);
                half crest = pow(saturate(ripple * 0.95 - 0.15), 2.8) * 0.25;

                // Soft localized overhead lamp reflection window
                float2 dLamp = (input.positionWS.xz - _LampCenterXZ.xy) / max(0.35, _LampRadius * float2(1.15, 0.88));
                float lampWindow = exp(-dot(dLamp, dLamp) * 1.15);

                float3 viewDirWS = normalize(GetCameraPositionWS() - input.positionWS);
                half angleMask = smoothstep(0.04, 0.50, saturate(abs(viewDirWS.y)));

                half3 col = lerp(_EdgeDarkColor.rgb, _DeepColor.rgb, saturate(lampWindow * 0.75 + 0.15 * angleMask));
                col = lerp(col, _ShallowColor.rgb, saturate(lampWindow * 0.70));
                col = lerp(col, _SunGlowColor.rgb, saturate(lampWindow * (0.20 + crest * 0.65) + crest * 0.15 * angleMask));

                half alpha = lerp(_EdgeDarkColor.a, _ShallowColor.a, lampWindow * 0.65);
                // Soft distance + lateral vignette fade so surface melts imperceptibly into navy water
                float farFade = smoothstep(2.05, 0.55, input.positionWS.z);
                float sideFade = smoothstep(5.5, 1.4, abs(input.positionWS.x));
                alpha *= farFade * sideFade;
                col = MixFog(col, input.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
