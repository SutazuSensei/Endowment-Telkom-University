using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Endowment.UI
{
    /// <summary>
    /// URP ScriptableRendererFeature that captures the rendered scene color after post-processing
    /// into _LiquidGlassBgTex and generates a multi-pass 9-tap Gaussian blurred _LiquidGlassBlurTex
    /// for all Endowment/LiquidGlassUI panels. Supports both Compatibility Mode and RenderGraph.
    /// </summary>
    public class LiquidGlassBackdropFeature : ScriptableRendererFeature
    {
        [Serializable]
        public class Settings
        {
            public RenderPassEvent renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            [Range(1, 4)] public int downsample = 2;
            [Range(1, 8)] public int blurIterations = 4;
            [Range(0.5f, 4f)] public float blurSpread = 1.85f;
            public bool flipVertical = false;
            public Shader blurShader;
        }

        public Settings settings = new Settings();

        private Material blurMaterial;
        private LiquidGlassBackdropPass pass;

        public override void Create()
        {
            if (settings.blurShader == null)
            {
                settings.blurShader = Shader.Find("Hidden/Endowment/LiquidGlassBlur");
            }

            if (settings.blurShader != null && blurMaterial == null)
            {
                blurMaterial = CoreUtils.CreateEngineMaterial(settings.blurShader);
            }

            pass = new LiquidGlassBackdropPass(settings);
        }

        protected override void Dispose(bool disposing)
        {
            pass?.Dispose();
            pass = null;
            if (blurMaterial != null)
            {
                CoreUtils.Destroy(blurMaterial);
                blurMaterial = null;
            }
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (settings.blurShader == null)
            {
                settings.blurShader = Shader.Find("Hidden/Endowment/LiquidGlassBlur");
            }
            if (blurMaterial == null && settings.blurShader != null)
            {
                blurMaterial = CoreUtils.CreateEngineMaterial(settings.blurShader);
            }
            if (blurMaterial == null || pass == null) return;

            Camera cam = renderingData.cameraData.camera;
            if (cam == null) return;
            if (cam.targetTexture != null)
            {
                return;
            }
            if (renderingData.cameraData.cameraType == CameraType.Reflection ||
                renderingData.cameraData.cameraType == CameraType.Preview)
            {
                return;
            }

            // Skip overlay cameras, reflection/preview cameras, 2D UI cameras, or when no LiquidGlassUI is active in Play mode
            if (renderingData.cameraData.renderType == CameraRenderType.Overlay)
            {
                return;
            }
            if (cam.orthographic || cam.name.IndexOf("2d", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return;
            }
            if (Application.isPlaying && LiquidGlassUI.ActiveCount <= 0)
            {
                return;
            }
            int uiMask = LayerMask.GetMask("UI");
            if (cam.cullingMask == uiMask || cam.clearFlags == CameraClearFlags.Nothing)
            {
                return;
            }

            pass.Setup(blurMaterial, settings);
            renderer.EnqueuePass(pass);
        }

        private class LiquidGlassBackdropPass : ScriptableRenderPass
        {
            private static readonly int BgTexId = Shader.PropertyToID("_LiquidGlassBgTex");
            private static readonly int BlurTexId = Shader.PropertyToID("_LiquidGlassBlurTex");
            private static readonly int Blur1TexId = Shader.PropertyToID("_LiquidGlassBlur1Tex");
            private static readonly int Blur2TexId = Shader.PropertyToID("_LiquidGlassBlur2Tex");
            private static readonly int Blur3TexId = Shader.PropertyToID("_LiquidGlassBlur3Tex");
            private static readonly int ScreenParamsId = Shader.PropertyToID("_LiquidGlassScreenParams");
            private static readonly int BlurDirId = Shader.PropertyToID("_BlurDir");
            private static readonly int FlipYId = Shader.PropertyToID("_FlipY");

            private Settings settings;
            private Material material;

            private RTHandle bgHandle;
            private RTHandle blur1Handle;
            private RTHandle blur2Handle;
            private RTHandle blurHalfTempHandle;
            private RTHandle blur3Handle;
            private RTHandle blurQuarterTempHandle;

            private int fullW;
            private int fullH;
            private int halfW;
            private int halfH;
            private int quarterW;
            private int quarterH;

            public LiquidGlassBackdropPass(Settings settings)
            {
                this.settings = settings;
                profilingSampler = new ProfilingSampler("LiquidGlassBackdropPass");
                renderPassEvent = settings.renderPassEvent;
            }

            public void Setup(Material mat, Settings cfg)
            {
                material = mat;
                settings = cfg;
                renderPassEvent = cfg.renderPassEvent;
            }

            public void Dispose()
            {
                bgHandle?.Release();
                blur1Handle?.Release();
                blur2Handle?.Release();
                blurHalfTempHandle?.Release();
                blur3Handle?.Release();
                blurQuarterTempHandle?.Release();
                bgHandle = null;
                blur1Handle = null;
                blur2Handle = null;
                blurHalfTempHandle = null;
                blur3Handle = null;
                blurQuarterTempHandle = null;
            }

            [Obsolete("Compatibility Mode path for URP when RenderGraph is disabled.")]
            public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
            {
                RenderTextureDescriptor desc = renderingData.cameraData.cameraTargetDescriptor;
                desc.msaaSamples = 1;
                desc.depthBufferBits = 0;

                fullW = Mathf.Max(1, desc.width);
                fullH = Mathf.Max(1, desc.height);
                halfW = Mathf.Max(1, fullW / 2);
                halfH = Mathf.Max(1, fullH / 2);
                quarterW = Mathf.Max(1, fullW / 4);
                quarterH = Mathf.Max(1, fullH / 4);

                RenderingUtils.ReAllocateHandleIfNeeded(ref bgHandle, desc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_LiquidGlassBgTex");

                RenderTextureDescriptor halfDesc = desc;
                halfDesc.width = halfW;
                halfDesc.height = halfH;
                RenderingUtils.ReAllocateHandleIfNeeded(ref blur1Handle, halfDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_LiquidGlassBlur1Tex");
                RenderingUtils.ReAllocateHandleIfNeeded(ref blur2Handle, halfDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_LiquidGlassBlur2Tex");
                RenderingUtils.ReAllocateHandleIfNeeded(ref blurHalfTempHandle, halfDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_LiquidGlassBlurHalfTemp");

                RenderTextureDescriptor quarterDesc = desc;
                quarterDesc.width = quarterW;
                quarterDesc.height = quarterH;
                RenderingUtils.ReAllocateHandleIfNeeded(ref blur3Handle, quarterDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_LiquidGlassBlur3Tex");
                RenderingUtils.ReAllocateHandleIfNeeded(ref blurQuarterTempHandle, quarterDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_LiquidGlassBlurQuarterTemp");
            }

            [Obsolete("Compatibility Mode path for URP when RenderGraph is disabled.")]
            public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
            {
                if (material == null || bgHandle == null || blur1Handle == null || blur2Handle == null || blurHalfTempHandle == null || blur3Handle == null || blurQuarterTempHandle == null) return;

                RTHandle camColor = renderingData.cameraData.renderer.cameraColorTargetHandle;
                if (camColor == null) return;

                CommandBuffer cmd = CommandBufferPool.Get("LiquidGlassBackdropPass");
                using (new ProfilingScope(cmd, profilingSampler))
                {
                    // Level 0: Sharp full-res scene
                    cmd.SetGlobalFloat(FlipYId, settings.flipVertical ? 1f : 0f);
                    Blitter.BlitCameraTexture(cmd, camColor, bgHandle, material, 0);

                    // Level 1: 1/2-res light frost (1 H+V iteration, spread = 1.25)
                    cmd.SetGlobalFloat(FlipYId, 0f);
                    Blitter.BlitCameraTexture(cmd, bgHandle, blur1Handle, material, 0);
                    RunBlurPassesCompat(cmd, blur1Handle, blurHalfTempHandle, halfW, halfH, 1, 1.25f);

                    // Level 2: 1/2-res medium frost (+1 progressive H+V iteration, spread = 1.95)
                    Blitter.BlitCameraTexture(cmd, blur1Handle, blur2Handle, material, 0);
                    RunBlurPassesCompat(cmd, blur2Handle, blurHalfTempHandle, halfW, halfH, 1, 1.95f);

                    // Level 3: 1/4-res deep frost (+2 progressive H+V iterations, spread = 2.35)
                    Blitter.BlitCameraTexture(cmd, blur2Handle, blur3Handle, material, 0);
                    RunBlurPassesCompat(cmd, blur3Handle, blurQuarterTempHandle, quarterW, quarterH, 2, 2.35f);

                    cmd.SetGlobalTexture(BgTexId, bgHandle);
                    cmd.SetGlobalTexture(Blur1TexId, blur1Handle);
                    cmd.SetGlobalTexture(Blur2TexId, blur2Handle);
                    cmd.SetGlobalTexture(Blur3TexId, blur3Handle);
                    cmd.SetGlobalTexture(BlurTexId, blur2Handle);
                    cmd.SetGlobalVector(ScreenParamsId, new Vector4(fullW, fullH, 1f / fullW, 1f / fullH));
                }
                context.ExecuteCommandBuffer(cmd);
                cmd.Clear();
                CommandBufferPool.Release(cmd);
            }

            private void RunBlurPassesCompat(CommandBuffer cmd, RTHandle target, RTHandle temp, int w, int h, int iterations, float spread)
            {
                for (int i = 0; i < iterations; i++)
                {
                    cmd.SetGlobalVector(BlurDirId, new Vector4(spread / w, 0f, 0f, 0f));
                    Blitter.BlitCameraTexture(cmd, target, temp, material, 1);

                    cmd.SetGlobalVector(BlurDirId, new Vector4(0f, spread / h, 0f, 0f));
                    Blitter.BlitCameraTexture(cmd, temp, target, material, 1);
                }
            }

            private class PassData
            {
                internal TextureHandle source;
                internal TextureHandle dest;
                internal Material material;
                internal int passIndex;
                internal Vector4 blurDir;
                internal float flipY;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                if (material == null) return;

                UniversalResourceData resourcesData = frameData.Get<UniversalResourceData>();
                if (!resourcesData.activeColorTexture.IsValid()) return;

                TextureDesc camDesc = renderGraph.GetTextureDesc(resourcesData.activeColorTexture);
                int w = Mathf.Max(1, camDesc.width);
                int h = Mathf.Max(1, camDesc.height);
                int hw = Mathf.Max(1, w / 2);
                int hh = Mathf.Max(1, h / 2);
                int qw = Mathf.Max(1, w / 4);
                int qh = Mathf.Max(1, h / 4);

                RenderTextureDescriptor rtDesc = new RenderTextureDescriptor(w, h, camDesc.colorFormat, 0)
                {
                    msaaSamples = 1
                };
                RenderingUtils.ReAllocateHandleIfNeeded(ref bgHandle, rtDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_LiquidGlassBgTex");

                RenderTextureDescriptor halfDesc = rtDesc;
                halfDesc.width = hw;
                halfDesc.height = hh;
                RenderingUtils.ReAllocateHandleIfNeeded(ref blur1Handle, halfDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_LiquidGlassBlur1Tex");
                RenderingUtils.ReAllocateHandleIfNeeded(ref blur2Handle, halfDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_LiquidGlassBlur2Tex");
                RenderingUtils.ReAllocateHandleIfNeeded(ref blurHalfTempHandle, halfDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_LiquidGlassBlurHalfTemp");

                RenderTextureDescriptor quarterDesc = rtDesc;
                quarterDesc.width = qw;
                quarterDesc.height = qh;
                RenderingUtils.ReAllocateHandleIfNeeded(ref blur3Handle, quarterDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_LiquidGlassBlur3Tex");
                RenderingUtils.ReAllocateHandleIfNeeded(ref blurQuarterTempHandle, quarterDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_LiquidGlassBlurQuarterTemp");

                TextureHandle bgTex = renderGraph.ImportTexture(bgHandle);
                TextureHandle blur1Tex = renderGraph.ImportTexture(blur1Handle);
                TextureHandle blur2Tex = renderGraph.ImportTexture(blur2Handle);
                TextureHandle blurHalfTempTex = renderGraph.ImportTexture(blurHalfTempHandle);
                TextureHandle blur3Tex = renderGraph.ImportTexture(blur3Handle);
                TextureHandle blurQuarterTempTex = renderGraph.ImportTexture(blurQuarterTempHandle);

                // Level 0: Sharp
                AddBlitPass(renderGraph, "LiquidGlass_CopyBg", resourcesData.activeColorTexture, bgTex, 0, Vector4.zero, settings.flipVertical ? 1f : 0f);

                // Level 1: 1/2-res light frost (1 pass, spread 1.25)
                AddBlitPass(renderGraph, "LiquidGlass_Downsample1", bgTex, blur1Tex, 0, Vector4.zero, 0f);
                RunBlurPassesRG(renderGraph, blur1Tex, blurHalfTempTex, hw, hh, 1, 1.25f, "L1");

                // Level 2: 1/2-res medium frost (+1 pass, spread 1.95)
                AddBlitPass(renderGraph, "LiquidGlass_CopyL2", blur1Tex, blur2Tex, 0, Vector4.zero, 0f);
                RunBlurPassesRG(renderGraph, blur2Tex, blurHalfTempTex, hw, hh, 1, 1.95f, "L2");

                // Level 3: 1/4-res deep frost (+2 passes, spread 2.35)
                AddBlitPass(renderGraph, "LiquidGlass_Downsample3", blur2Tex, blur3Tex, 0, Vector4.zero, 0f);
                RunBlurPassesRG(renderGraph, blur3Tex, blurQuarterTempTex, qw, qh, 2, 2.35f, "L3");

                Shader.SetGlobalTexture(BgTexId, bgHandle);
                Shader.SetGlobalTexture(Blur1TexId, blur1Handle);
                Shader.SetGlobalTexture(Blur2TexId, blur2Handle);
                Shader.SetGlobalTexture(Blur3TexId, blur3Handle);
                Shader.SetGlobalTexture(BlurTexId, blur2Handle);
                Shader.SetGlobalVector(ScreenParamsId, new Vector4(w, h, 1f / w, 1f / h));
            }

            private void RunBlurPassesRG(RenderGraph rg, TextureHandle target, TextureHandle temp, int w, int h, int iterations, float spread, string tag)
            {
                for (int i = 0; i < iterations; i++)
                {
                    AddBlitPass(rg, $"LiquidGlass_{tag}_BlurH_{i}", target, temp, 1, new Vector4(spread / w, 0f, 0f, 0f), 0f);
                    AddBlitPass(rg, $"LiquidGlass_{tag}_BlurV_{i}", temp, target, 1, new Vector4(0f, spread / h, 0f, 0f), 0f);
                }
            }

            private void AddBlitPass(RenderGraph rg, string passName, TextureHandle src, TextureHandle dst, int passIdx, Vector4 blurDir, float flipY)
            {
                using (var builder = rg.AddRasterRenderPass<PassData>(passName, out var passData, profilingSampler))
                {
                    passData.source = src;
                    passData.dest = dst;
                    passData.material = material;
                    passData.passIndex = passIdx;
                    passData.blurDir = blurDir;
                    passData.flipY = flipY;

                    builder.UseTexture(passData.source, AccessFlags.Read);
                    builder.SetRenderAttachment(passData.dest, 0, AccessFlags.Write);
                    builder.SetRenderFunc((PassData data, RasterGraphContext ctx) =>
                    {
                        data.material.SetFloat(FlipYId, data.flipY);
                        data.material.SetVector(BlurDirId, data.blurDir);
                        Blitter.BlitTexture(ctx.cmd, data.source, new Vector4(1f, 1f, 0f, 0f), data.material, data.passIndex);
                    });
                }
            }
        }
    }
}
