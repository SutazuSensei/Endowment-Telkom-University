Shader "Custom/URPWebGL/UnderwaterBubble"
{
    Properties
    {
        [MainTexture] _BaseMap ("Bubble Sprite", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint Color", Color) = (0.78, 0.95, 1.0, 0.75)
    }
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
        }

        Pass
        {
            Name "ForwardParticles"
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
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float fogFactor : TEXCOORD1;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.color = input.color * _BaseColor;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                // Support both alpha-masked and luminance bubble textures
                half mask = max(tex.a, dot(tex.rgb, half3(0.333, 0.333, 0.333)));
                // Procedural crisp spherical rim fallback if texture is solid
                float2 d = input.uv * 2.0 - 1.0;
                float r2 = dot(d, d);
                half circleMask = saturate((1.0 - r2) * 3.0);
                half rim = smoothstep(0.25, 0.92, sqrt(saturate(r2))) * circleMask;
                half spec = smoothstep(0.28, 0.0, length(d - float2(-0.32, 0.35))) * circleMask;

                half finalAlpha = saturate((tex.a < 0.98 ? tex.a : (rim * 0.65 + spec * 0.9 + circleMask * 0.15)) * mask * input.color.a);
                half3 col = lerp(input.color.rgb * tex.rgb, half3(1.0, 1.0, 1.0), spec * 0.85);
                col = MixFog(col, input.fogFactor);
                return half4(col, finalAlpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
