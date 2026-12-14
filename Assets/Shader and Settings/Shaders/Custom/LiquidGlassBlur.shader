Shader "Hidden/Endowment/LiquidGlassBlur"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        LOD 100
        ZTest Always
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        float4 _BlurDir;
        float _FlipY;
        ENDHLSL

        Pass
        {
            Name "CopyNormalize"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragCopy

            half4 FragCopy(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                if (_FlipY > 0.5)
                {
                    uv.y = 1.0 - uv.y;
                }
                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv));
            }
            ENDHLSL
        }

        Pass
        {
            Name "GaussianBlur9Tap"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragBlur

            half4 FragBlur(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float2 dir = _BlurDir.xy;

                half4 s  = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv)) * 0.227027h;
                s += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + dir * 1.0)) * 0.194594h;
                s += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv - dir * 1.0)) * 0.194594h;
                s += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + dir * 2.0)) * 0.121622h;
                s += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv - dir * 2.0)) * 0.121622h;
                s += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + dir * 3.0)) * 0.054054h;
                s += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv - dir * 3.0)) * 0.054054h;
                s += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv + dir * 4.0)) * 0.016216h;
                s += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv - dir * 4.0)) * 0.016216h;
                return s;
            }
            ENDHLSL
        }
    }
}
