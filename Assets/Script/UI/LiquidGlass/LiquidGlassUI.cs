using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Endowment.UI
{
    /// <summary>
    /// Expands the UI Image quad vertices outward by padding so analytical SDF drop shadows
    /// render outside the RectTransform bounds without modifying RectTransform.sizeDelta.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class LiquidGlassPaddingMesh : BaseMeshEffect
    {
        [SerializeField] private float padding = 26f;

        public float Padding
        {
            get => padding;
            set
            {
                if (!Mathf.Approximately(padding, value))
                {
                    padding = Mathf.Max(0f, value);
                    if (graphic != null) graphic.SetVerticesDirty();
                }
            }
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh == null || vh.currentVertCount < 4 || padding <= 0.01f) return;

            var verts = new List<UIVertex>(vh.currentVertCount);
            vh.GetUIVertexStream(verts);

            Vector3 center = Vector3.zero;
            for (int i = 0; i < verts.Count; i++)
            {
                center += verts[i].position;
            }
            center /= verts.Count;

            for (int i = 0; i < verts.Count; i++)
            {
                UIVertex v = verts[i];
                bool isRight = v.position.x >= center.x;
                bool isTop = v.position.y >= center.y;

                v.position.x += isRight ? padding : -padding;
                v.position.y += isTop ? padding : -padding;
                v.uv0 = new Vector4(isRight ? 1f : 0f, isTop ? 1f : 0f, 0f, 0f);
                verts[i] = v;
            }

            vh.Clear();
            vh.AddUIVertexTriangleStream(verts);
        }
    }

    /// <summary>
    /// Unity UI port of ybouane/liquidglass with the 3 site presets (Regular Glass, Frosted Glass, Dark Glass),
    /// Playground Default (0.25 blur), Dome Magnifier, Custom tuning, and interactive button/drag response.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Image))]
    [DisallowMultipleComponent]
    public class LiquidGlassUI : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        public enum BevelMode
        {
            BiconvexPill = 0,
            DomeMagnifier = 1
        }

        public enum GlassPreset
        {
            RegularGlass = 0,
            FrostedGlass = 1,
            DarkGlass = 2,
            PlaygroundDefault = 3,
            DomeMagnifier = 4,
            Custom = 5
        }

        public struct PresetValues
        {
            public float blurAmount;
            public float refraction;
            public float chromAberration;
            public float edgeHighlight;
            public float specular;
            public float fresnel;
            public float distortion;
            public float cornerRadius;
            public float zRadius;
            public float opacity;
            public float saturation;
            public float brightness;
            public float shadowOpacity;
            public float shadowSpread;
            public float shadowOffsetY;
            public BevelMode bevelMode;
            public float tintStrength;
            public Color tintColor;
        }

        public static PresetValues GetPresetValues(GlassPreset preset)
        {
            // Exact ybouane/liquidglass DEFAULTS + hero panel presets (#glass-fp1, #glass-fp2, #glass-fp3)
            var v = new PresetValues
            {
                blurAmount = 0.00f,
                refraction = 0.69f,
                chromAberration = 0.05f,
                edgeHighlight = 0.05f,
                specular = 0.00f,
                fresnel = 1.00f,
                distortion = 0.00f,
                cornerRadius = 40f,
                zRadius = 40f,
                opacity = 1.00f,
                saturation = 0.00f,
                brightness = 0.00f,
                shadowOpacity = 0.30f,
                shadowSpread = 10f,
                shadowOffsetY = 1f,
                bevelMode = BevelMode.BiconvexPill,
                tintStrength = 0.00f,
                tintColor = Color.white
            };

            switch (preset)
            {
                case GlassPreset.FrostedGlass:
                    v.blurAmount = 0.50f;
                    break;
                case GlassPreset.DarkGlass:
                    v.blurAmount = 0.40f;
                    v.brightness = -0.30f;
                    break;
                case GlassPreset.PlaygroundDefault:
                    v.blurAmount = 0.25f;
                    break;
                case GlassPreset.DomeMagnifier:
                    v.bevelMode = BevelMode.DomeMagnifier;
                    v.refraction = 0.80f;
                    v.edgeHighlight = 0.08f;
                    v.specular = 0.15f;
                    v.cornerRadius = 100f;
                    v.zRadius = 80f;
                    break;
            }
            return v;
        }

        [Header("Shader Reference")]
        [SerializeField] private Shader glassShader;

        [Header("Active Preset")]
        public GlassPreset preset = GlassPreset.RegularGlass;

        [Header("Playground Parameters (ybouane/liquidglass)")]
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
        public BevelMode bevelMode = BevelMode.BiconvexPill;

        [Header("Advanced & Interaction")]
        public bool autoPillRadius = false;
        public float shadowOffsetY = 1f;
        public float shadowPad = 24f;
        [Range(0f, 1f)] public float tintStrength = 0.00f;
        public Color tintColor = Color.white;
        public bool floating = false;
        public bool buttonInteraction = false;

        private static readonly int PanelSizePxId = Shader.PropertyToID("_PanelSizePx");
        private static readonly int CornerRadiusId = Shader.PropertyToID("_CornerRadius");
        private static readonly int ZRadiusId = Shader.PropertyToID("_ZRadius");
        private static readonly int ShadowPadId = Shader.PropertyToID("_ShadowPad");
        private static readonly int BevelModeId = Shader.PropertyToID("_BevelMode");
        private static readonly int DprId = Shader.PropertyToID("_Dpr");
        private static readonly int BlurAmountId = Shader.PropertyToID("_BlurAmount");
        private static readonly int RefractionId = Shader.PropertyToID("_Refraction");
        private static readonly int ChromAberrationId = Shader.PropertyToID("_ChromAberration");
        private static readonly int DistortionId = Shader.PropertyToID("_Distortion");
        private static readonly int EdgeHighlightId = Shader.PropertyToID("_EdgeHighlight");
        private static readonly int SpecularId = Shader.PropertyToID("_Specular");
        private static readonly int FresnelId = Shader.PropertyToID("_Fresnel");
        private static readonly int GlassOpacityId = Shader.PropertyToID("_GlassOpacity");
        private static readonly int SaturationId = Shader.PropertyToID("_Saturation");
        private static readonly int TintStrengthId = Shader.PropertyToID("_TintStrength");
        private static readonly int TintColorId = Shader.PropertyToID("_TintColor");
        private static readonly int BrightnessId = Shader.PropertyToID("_Brightness");
        private static readonly int HoverBoostId = Shader.PropertyToID("_HoverBoost");
        private static readonly int ShadowOpacityId = Shader.PropertyToID("_ShadowOpacity");
        private static readonly int ShadowSpreadId = Shader.PropertyToID("_ShadowSpread");
        private static readonly int ShadowOffsetYId = Shader.PropertyToID("_ShadowOffsetY");

        private Image targetImage;
        private RectTransform rectTransform;
        private Canvas parentCanvas;
        private LiquidGlassPaddingMesh paddingMesh;
        private Material runtimeMaterial;

        private bool isHovered = false;
        private bool isPressed = false;
        private float hoverBoost = 0f;
        private float currentScaleMult = 1f;
        private Vector3 baseLocalScale = Vector3.one;
        private bool capturedBaseScale = false;
        private Vector2 dragOffset;
        private Vector2 lastSyncedSize;
        private float lastSyncedDpr = -1f;

        private void Awake()
        {
            EnsureSetup();
            if (!capturedBaseScale && transform != null)
            {
                baseLocalScale = transform.localScale;
                capturedBaseScale = true;
            }
            SyncMaterialProperties();
        }

        private void OnEnable()
        {
            EnsureSetup();
            SyncMaterialProperties();
        }

        private void OnValidate()
        {
            EnsureSetup();
            SyncMaterialProperties();
        }

        private void OnTransformParentChanged()
        {
            parentCanvas = null;
            SyncMaterialProperties();
        }

        private void OnDestroy()
        {
            if (runtimeMaterial != null)
            {
                if (Application.isPlaying) Destroy(runtimeMaterial);
                else DestroyImmediate(runtimeMaterial);
                runtimeMaterial = null;
            }
        }

        private void OnRectTransformDimensionsChange()
        {
            SyncMaterialProperties();
        }

        private void Update()
        {
            if (rectTransform != null)
            {
                float dpr = GetCurrentDpr();
                if (rectTransform.rect.size != lastSyncedSize || !Mathf.Approximately(dpr, lastSyncedDpr))
                {
                    SyncMaterialProperties();
                }
            }

            if (!Application.isPlaying || !buttonInteraction) return;

            float targetScale = isPressed ? 0.96f : (isHovered ? 1.04f : 1.0f);
            float targetBoost = isPressed ? 0.75f : (isHovered ? 0.45f : 0.0f);

            currentScaleMult = Mathf.Lerp(currentScaleMult, targetScale, Time.unscaledDeltaTime * 14f);
            hoverBoost = Mathf.Lerp(hoverBoost, targetBoost, Time.unscaledDeltaTime * 12f);

            transform.localScale = baseLocalScale * currentScaleMult;
            if (runtimeMaterial != null)
            {
                runtimeMaterial.SetFloat(HoverBoostId, hoverBoost);
            }
        }

        public void ApplyPreset(GlassPreset targetPreset)
        {
            preset = targetPreset;
            if (targetPreset == GlassPreset.Custom)
            {
                EnsureSetup();
                SyncMaterialProperties();
                return;
            }

            PresetValues v = GetPresetValues(targetPreset);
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

            EnsureSetup();
            SyncMaterialProperties();
        }

        public void CopyOpticalSettingsFrom(LiquidGlassUI source)
        {
            if (source == null || source == this) return;
            preset = source.preset;
            blurAmount = source.blurAmount;
            refraction = source.refraction;
            chromAberration = source.chromAberration;
            edgeHighlight = source.edgeHighlight;
            specular = source.specular;
            fresnel = source.fresnel;
            distortion = source.distortion;
            cornerRadius = source.cornerRadius;
            zRadius = source.zRadius;
            opacity = source.opacity;
            saturation = source.saturation;
            brightness = source.brightness;
            shadowOpacity = source.shadowOpacity;
            shadowSpread = source.shadowSpread;
            bevelMode = source.bevelMode;
            autoPillRadius = source.autoPillRadius;
            shadowOffsetY = source.shadowOffsetY;
            tintStrength = source.tintStrength;
            tintColor = source.tintColor;

            EnsureSetup();
            SyncMaterialProperties();
        }

        private float GetCurrentDpr()
        {
            if (parentCanvas == null) parentCanvas = GetComponentInParent<Canvas>();
            if (parentCanvas != null && parentCanvas.scaleFactor > 0.01f)
            {
                return parentCanvas.scaleFactor;
            }
            return 1f;
        }

        private void EnsureSetup()
        {
            if (targetImage == null) targetImage = GetComponent<Image>();
            if (rectTransform == null) rectTransform = GetComponent<RectTransform>();
            if (parentCanvas == null) parentCanvas = GetComponentInParent<Canvas>();

            if (paddingMesh == null)
            {
                paddingMesh = GetComponent<LiquidGlassPaddingMesh>();
                if (paddingMesh == null) paddingMesh = gameObject.AddComponent<LiquidGlassPaddingMesh>();
            }
            paddingMesh.Padding = ComputeRequiredLocalPad();

            if (glassShader == null)
            {
                glassShader = Shader.Find("Endowment/LiquidGlassUI");
            }

            if (glassShader != null && (runtimeMaterial == null || runtimeMaterial.shader != glassShader))
            {
                if (runtimeMaterial != null)
                {
                    if (Application.isPlaying) Destroy(runtimeMaterial);
                    else DestroyImmediate(runtimeMaterial);
                }
                runtimeMaterial = new Material(glassShader)
                {
                    name = $"MAT_LiquidGlass_{gameObject.name}",
                    hideFlags = HideFlags.DontSave
                };
            }

            if (targetImage != null)
            {
                targetImage.sprite = null;
                targetImage.type = Image.Type.Simple;
                targetImage.color = Color.white;
                if (runtimeMaterial != null && targetImage.material != runtimeMaterial)
                {
                    targetImage.material = runtimeMaterial;
                }
            }
        }

        private float ComputeRequiredLocalPad()
        {
            return Mathf.Max(shadowPad, shadowSpread * 2.2f + Mathf.Abs(shadowOffsetY) + 4f);
        }

        public void SyncMaterialProperties()
        {
            if (rectTransform == null) rectTransform = GetComponent<RectTransform>();
            float localPad = ComputeRequiredLocalPad();
            if (paddingMesh != null) paddingMesh.Padding = localPad;
            if (runtimeMaterial == null) return;

            Vector2 size = rectTransform != null ? rectTransform.rect.size : new Vector2(200f, 72f);
            if (size.x < 4f) size.x = 200f;
            if (size.y < 4f) size.y = 72f;

            float dpr = GetCurrentDpr();
            lastSyncedSize = size;
            lastSyncedDpr = dpr;

            float effectiveRadius = autoPillRadius ? Mathf.Min(size.x, size.y) * 0.5f : cornerRadius;

            runtimeMaterial.SetVector(PanelSizePxId, new Vector4(size.x * dpr, size.y * dpr, 0f, 0f));
            runtimeMaterial.SetFloat(CornerRadiusId, effectiveRadius * dpr);
            runtimeMaterial.SetFloat(ZRadiusId, Mathf.Max(1f, zRadius) * dpr);
            runtimeMaterial.SetFloat(ShadowPadId, localPad * dpr);
            runtimeMaterial.SetFloat(BevelModeId, (float)bevelMode);
            runtimeMaterial.SetFloat(DprId, dpr);

            runtimeMaterial.SetFloat(BlurAmountId, blurAmount);
            runtimeMaterial.SetFloat(RefractionId, refraction);
            runtimeMaterial.SetFloat(ChromAberrationId, chromAberration);
            runtimeMaterial.SetFloat(DistortionId, distortion);

            runtimeMaterial.SetFloat(EdgeHighlightId, edgeHighlight);
            runtimeMaterial.SetFloat(SpecularId, specular);
            runtimeMaterial.SetFloat(FresnelId, fresnel);
            runtimeMaterial.SetFloat(GlassOpacityId, opacity);
            runtimeMaterial.SetFloat(SaturationId, saturation);
            runtimeMaterial.SetFloat(TintStrengthId, tintStrength);
            runtimeMaterial.SetColor(TintColorId, tintColor);
            runtimeMaterial.SetFloat(BrightnessId, brightness);
            runtimeMaterial.SetFloat(HoverBoostId, hoverBoost);

            runtimeMaterial.SetFloat(ShadowOpacityId, shadowOpacity);
            runtimeMaterial.SetFloat(ShadowSpreadId, shadowSpread * dpr);
            runtimeMaterial.SetFloat(ShadowOffsetYId, shadowOffsetY * dpr);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            isHovered = true;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            isHovered = false;
            isPressed = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            isPressed = true;
            if (floating && rectTransform != null && rectTransform.parent is RectTransform parentRt)
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRt, eventData.position, eventData.pressEventCamera, out Vector2 localPt);
                dragOffset = rectTransform.anchoredPosition - localPt;
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (floating && rectTransform != null && rectTransform.parent is RectTransform parentRt)
            {
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRt, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
                {
                    rectTransform.anchoredPosition = localPt + dragOffset;
                }
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            isPressed = false;
        }
    }
}
