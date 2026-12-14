Shader "Custom/URP_SeaweedSway"
{
    Properties
    {
        _BaseMap ("Base Map (Albedo)", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1.0
        _Smoothness ("Smoothness", Range(0.0, 1.0)) = 0.25
        _AlphaClip ("Alpha Clipping", Float) = 1
        _Cutoff ("Alpha Cutoff", Range(0.0, 1.0)) = 0.68

        [Header(Seaweed Sway)]
        _SwaySpeed ("Sway Speed", Float) = 1.8
        _SwayAmplitude ("Sway Amplitude", Float) = 0.25
        _WaveFrequency ("Wave Frequency (Rope)", Float) = 2.5
        _HeightScale ("Height Scale", Float) = 1.0
        _PhaseOffset ("World Phase Offset", Float) = 0.5
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "AlphaTest"
        }

        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _BumpScale;
            half _Smoothness;
            half _AlphaClip;
            half _Cutoff;
            float _SwaySpeed;
            float _SwayAmplitude;
            float _WaveFrequency;
            float _HeightScale;
            float _PhaseOffset;
        CBUFFER_END

        float3 ApplySeaweedSway(float3 positionOS)
        {
            if (abs(_SwayAmplitude) < 0.0001)
                return positionOS;

            float heightFactor = saturate(positionOS.y / max(_HeightScale, 0.001));
            float weight = heightFactor * heightFactor;

            float3 worldOrigin = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
            float instancePhase = (worldOrigin.x + worldOrigin.z) * _PhaseOffset;

            float t = _Time.y * _SwaySpeed + instancePhase;
            float wave = sin(t + positionOS.y * _WaveFrequency);
            float secondaryWave = cos(t * 0.7 + positionOS.y * _WaveFrequency * 1.3);

            positionOS.x += wave * _SwayAmplitude * weight;
            positionOS.z += secondaryWave * (_SwayAmplitude * 0.4) * weight;
            return positionOS;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            AlphaToMask On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 tangentWS : TEXCOORD2;
                float3 positionWS : TEXCOORD3;
                float fogFactor : TEXCOORD4;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 swayedOS = ApplySeaweedSway(IN.positionOS.xyz);
                VertexPositionInputs posInputs = GetVertexPositionInputs(swayedOS);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);

                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.tangentWS = float4(normInputs.tangentWS, IN.tangentOS.w * GetOddNegativeScale());
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN, half facing : VFACE) : SV_Target
            {
                half4 rawTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                half alpha = rawTex.a * _BaseColor.a;

                if (_AlphaClip > 0.5)
                {
                    clip(alpha - _Cutoff);
                }

                // Un-premultiply edge RGB to remove dark/black border bleeding along cutout fringes
                half3 cleanRgb = (rawTex.rgb / max(rawTex.a, 0.55)) * _BaseColor.rgb;
                cleanRgb = min(cleanRgb, _BaseColor.rgb * 1.15);

                float3 geomNormalWS = normalize(IN.normalWS) * (facing > 0 ? 1.0 : -1.0);
                float3 tangentWS = normalize(IN.tangentWS.xyz);
                float3 bitangentWS = cross(geomNormalWS, tangentWS) * IN.tangentWS.w;
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, IN.uv), _BumpScale);
                float3 normalWS = normalize(tangentWS * normalTS.x + bitangentWS * normalTS.y + geomNormalWS * normalTS.z);

                Light mainLight = GetMainLight(TransformWorldToShadowCoord(IN.positionWS));

                // Underwater two-sided subsurface wrap lighting so undersides & curved blades never turn black
                half frontNdotL = saturate(dot(normalWS, mainLight.direction));
                half backTranslucency = saturate(dot(-normalWS, mainLight.direction)) * 0.45;
                half litFactor = max(frontNdotL, backTranslucency);

                half shadow = lerp(0.58, 1.0, mainLight.shadowAttenuation);
                half3 diffuse = cleanRgb * mainLight.color * (litFactor * 0.78 + 0.22) * shadow;
                half3 ambient = max(SampleSH(normalWS), half3(0.20, 0.28, 0.34)) * cleanRgb;

                half3 color = ambient + diffuse;
                color = MixFog(color, IN.fogFactor);

                half coverageAlpha = saturate((alpha - _Cutoff) / max(1.0 - _Cutoff, 0.05) * 2.5 + 0.5);
                return half4(color, coverageAlpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            float3 _LightDirection;

            Varyings ShadowVert(Attributes IN)
            {
                Varyings OUT;
                float3 swayedOS = ApplySeaweedSway(IN.positionOS.xyz);
                float3 positionWS = TransformObjectToWorld(swayedOS);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 ShadowFrag(Varyings IN) : SV_Target
            {
                if (_AlphaClip > 0.5)
                {
                    half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).a * _BaseColor.a;
                    clip(alpha - _Cutoff);
                }
                return 0;
            }
            ENDHLSL
        }
    }
}
