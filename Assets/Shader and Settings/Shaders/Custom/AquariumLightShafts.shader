Shader "Custom/URPWebGL/AquariumLightShafts"
{
    Properties
    {
        _RayColor ("Ray Color", Color) = (0.35, 0.86, 1.0, 0.085)
        _RaySpeed ("Animation Speed", Float) = 0.28
        _RayDensity ("Ray Frequency", Float) = 18.0
    }
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent-5"
        }

        Pass
        {
            Name "AquariumLightShafts"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha One
            ZWrite Off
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
                half4 _RayColor;
                float _RaySpeed;
                float _RayDensity;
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
                float down = saturate(1.0 - uv.y);

                // Fan-shaped beam expanding slightly as it descends toward driftwood and sand
                float halfWidth = lerp(0.18, 0.44, down);
                float normX = (uv.x - 0.5) / halfWidth;
                float radialMask = exp(-normX * normX * 2.2);

                // Smooth fade out to 0 at all 4 UV edges so no quad edge is ever visible
                float topFade = smoothstep(1.0, 0.86, uv.y);
                float bottomFade = smoothstep(0.02, 0.42, uv.y);
                float sideFade = smoothstep(0.0, 0.12, uv.x) * smoothstep(1.0, 0.88, uv.x);

                float t = _Time.y * _RaySpeed;
                float rayCoord = normX * lerp(0.65, 1.15, down);
                float beamA = sin(rayCoord * _RayDensity + t) * 0.5 + 0.5;
                float beamB = cos(rayCoord * (_RayDensity * 1.63) - t * 0.72 + 1.1) * 0.5 + 0.5;
                float beamMask = pow(saturate(beamA * 0.6 + beamB * 0.4), 2.0);

                float alpha = radialMask * topFade * bottomFade * sideFade * lerp(0.35, 1.0, beamMask) * _RayColor.a;
                return half4(_RayColor.rgb, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
