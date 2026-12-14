Shader "Custom/URPWebGL/UnderwaterKelp"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (0.45, 0.82, 0.48, 1.0)
        _Cutoff ("Alpha Cutoff", Range(0.0, 1.0)) = 0.25
        _SwayAmplitude ("Sway Amplitude", Float) = 0.14
        _SwaySpeed ("Sway Speed", Float) = 1.35
        _SwayFrequency ("Sway Frequency", Float) = 1.6
    }
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float fogFactor : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _Cutoff;
                float _SwayAmplitude;
                float _SwaySpeed;
                float _SwayFrequency;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 originWS = TransformObjectToWorld(float3(0, 0, 0));
                float heightAboveRoot = max(0.0, posWS.y - originWS.y);
                float weight = saturate(heightAboveRoot * 0.85);
                float phase = originWS.x * 1.7 + originWS.z * 2.3;

                float waveX = sin(_Time.y * _SwaySpeed + heightAboveRoot * _SwayFrequency + phase);
                float waveZ = cos(_Time.y * (_SwaySpeed * 0.83) + heightAboveRoot * (_SwayFrequency * 1.15) + phase);
                posWS.xz += float2(waveX, waveZ) * (_SwayAmplitude * weight);

                output.positionWS = posWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.positionCS = TransformWorldToHClip(posWS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input, half facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                clip(tex.a - _Cutoff);

                float3 normalWS = normalize(input.normalWS) * (facing >= 0 ? 1.0 : -1.0);
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half ndotl = saturate(dot(normalWS, mainLight.direction) * 0.65 + 0.35);
                // Subtle translucent subsurface glow through kelp fronds
                half translucency = saturate(dot(-normalWS, mainLight.direction)) * 0.3;
                half3 ambient = SampleSH(normalWS);

                half3 lighting = ambient + mainLight.color * (mainLight.shadowAttenuation * (ndotl + translucency));
                half3 color = tex.rgb * lighting;
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0);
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
            Cull Off

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _Cutoff;
                float _SwayAmplitude;
                float _SwaySpeed;
                float _SwayFrequency;
            CBUFFER_END

            Varyings ShadowVert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 originWS = TransformObjectToWorld(float3(0, 0, 0));
                float h = max(0.0, posWS.y - originWS.y);
                float w = saturate(h * 0.85);
                float phase = originWS.x * 1.7 + originWS.z * 2.3;
                posWS.xz += float2(sin(_Time.y * _SwaySpeed + h * _SwayFrequency + phase),
                                   cos(_Time.y * (_SwaySpeed * 0.83) + h * (_SwayFrequency * 1.15) + phase)) * (_SwayAmplitude * w);
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return o;
            }

            half4 ShadowFrag(Varyings i) : SV_Target
            {
                half a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a;
                clip(a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
