using UnityEngine;

namespace Endowment.UI
{
    /// <summary>
    /// Master scene controller exposing the ybouane/liquidglass Playground presets
    /// (Regular Glass, Frosted Glass, Dark Glass, Playground Default) and all 15 sliders
    /// in the Unity Inspector for applying to all LiquidGlassUI widgets at once.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class LiquidGlassPlayground : MonoBehaviour
    {
        public LiquidGlassUI.GlassPreset activePreset = LiquidGlassUI.GlassPreset.RegularGlass;
        public bool liveSyncAllInScene = false;

        [Range(0f, 1f)] public float blurAmount = 0.00f;
        [Range(0f, 2f)] public float refraction = 0.69f;
        [Range(0f, 0.3f)] public float chromAberration = 0.05f;
        [Range(0f, 1f)] public float edgeHighlight = 0.05f;
        [Range(0f, 1f)] public float specular = 0.00f;
        [Range(0f, 2f)] public float fresnel = 1.00f;
        [Range(0f, 1f)] public float distortion = 0.00f;
        [Range(0f, 100f)] public float cornerRadius = 40f;
        [Range(1f, 100f)] public float zRadius = 40f;
        [Range(0f, 1f)] public float opacity = 1.00f;
        [Range(-1f, 1f)] public float saturation = 0.00f;
        [Range(-0.5f, 0.5f)] public float brightness = 0.00f;
        [Range(0f, 1f)] public float shadowOpacity = 0.30f;
        [Range(0f, 40f)] public float shadowSpread = 10f;
        public LiquidGlassUI.BevelMode bevelMode = LiquidGlassUI.BevelMode.BiconvexPill;

        public float shadowOffsetY = 1f;
        [Range(0f, 1f)] public float tintStrength = 0.00f;
        public Color tintColor = Color.white;

        private void OnValidate()
        {
            if (liveSyncAllInScene)
            {
                ApplyToAllInScene();
            }
        }

        public void LoadPreset(LiquidGlassUI.GlassPreset preset)
        {
            activePreset = preset;
            if (preset == LiquidGlassUI.GlassPreset.Custom) return;

            LiquidGlassUI.PresetValues v = LiquidGlassUI.GetPresetValues(preset);
            blurAmount = v.blurAmount;
            refraction = v.refraction;
            chromAberration = v.chromAberration;
            edgeHighlight = v.edgeHighlight;
            specular = v.specular;
            fresnel = v.fresnel;
            distortion = v.distortion;
            cornerRadius = v.cornerRadius;
            zRadius = v.zRadius;
            opacity = v.opacity;
            saturation = v.saturation;
            brightness = v.brightness;
            shadowOpacity = v.shadowOpacity;
            shadowSpread = v.shadowSpread;
            shadowOffsetY = v.shadowOffsetY;
            bevelMode = v.bevelMode;
            tintStrength = v.tintStrength;
            tintColor = v.tintColor;
        }

        public void ApplyToAllInScene()
        {
            LiquidGlassUI[] widgets = FindObjectsByType<LiquidGlassUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (LiquidGlassUI w in widgets)
            {
                if (w == null) continue;
                ApplyToWidget(w);
            }
        }

        public void ApplyToWidget(LiquidGlassUI w)
        {
            if (w == null) return;
            w.preset = activePreset;
            w.blurAmount = blurAmount;
            w.refraction = refraction;
            w.chromAberration = chromAberration;
            w.edgeHighlight = edgeHighlight;
            w.specular = specular;
            w.fresnel = fresnel;
            w.distortion = distortion;
            w.cornerRadius = cornerRadius;
            w.zRadius = zRadius;
            w.opacity = opacity;
            w.saturation = saturation;
            w.brightness = brightness;
            w.shadowOpacity = shadowOpacity;
            w.shadowSpread = shadowSpread;
            w.bevelMode = bevelMode;
            w.shadowOffsetY = shadowOffsetY;
            w.tintStrength = tintStrength;
            w.tintColor = tintColor;
            w.SyncMaterialProperties();
        }
    }
}
