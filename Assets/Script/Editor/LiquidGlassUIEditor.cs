using Endowment.UI;
using UnityEditor;
using UnityEngine;

namespace Endowment.EditorTools
{
    internal static class LiquidGlassPlaygroundDrawer
    {
        public static void DrawPresetButtons(
            LiquidGlassUI.GlassPreset activePreset,
            System.Action<LiquidGlassUI.GlassPreset> onSelectPreset)
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Presets (ybouane/liquidglass)", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                DrawPresetButton("Regular Glass", LiquidGlassUI.GlassPreset.RegularGlass, activePreset, onSelectPreset);
                DrawPresetButton("Frosted Glass", LiquidGlassUI.GlassPreset.FrostedGlass, activePreset, onSelectPreset);
                DrawPresetButton("Dark Glass", LiquidGlassUI.GlassPreset.DarkGlass, activePreset, onSelectPreset);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                DrawPresetButton("Playground (0.25)", LiquidGlassUI.GlassPreset.PlaygroundDefault, activePreset, onSelectPreset);
                DrawPresetButton("Dome", LiquidGlassUI.GlassPreset.DomeMagnifier, activePreset, onSelectPreset);
            }
        }

        private static void DrawPresetButton(
            string label,
            LiquidGlassUI.GlassPreset targetPreset,
            LiquidGlassUI.GlassPreset activePreset,
            System.Action<LiquidGlassUI.GlassPreset> onSelectPreset)
        {
            Color prevBg = GUI.backgroundColor;
            if (activePreset == targetPreset)
            {
                GUI.backgroundColor = new Color(0.35f, 0.72f, 1.0f, 1.0f);
            }
            if (GUILayout.Button(label, GUILayout.Height(24f)))
            {
                onSelectPreset?.Invoke(targetPreset);
            }
            GUI.backgroundColor = prevBg;
        }

        public static bool DrawPlaygroundSliders(SerializedObject so, SerializedProperty presetProp)
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Interactive Playground", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                DrawSteppedFloatSlider(so.FindProperty("blurAmount"), "Blur Amount", 0f, 1f, 0.01f);
                DrawSteppedFloatSlider(so.FindProperty("refraction"), "Refraction", 0f, 2f, 0.01f);
                DrawSteppedFloatSlider(so.FindProperty("chromAberration"), "Chrom. Aberration", 0f, 0.3f, 0.005f);
                DrawSteppedFloatSlider(so.FindProperty("edgeHighlight"), "Edge Highlight", 0f, 1f, 0.01f);
                DrawSteppedFloatSlider(so.FindProperty("specular"), "Specular", 0f, 1f, 0.01f);
                DrawSteppedFloatSlider(so.FindProperty("fresnel"), "Fresnel", 0f, 2f, 0.01f);
                DrawSteppedFloatSlider(so.FindProperty("distortion"), "Distortion", 0f, 1f, 0.01f);
                DrawIntBackedFloatSlider(so.FindProperty("cornerRadius"), "Corner Radius", 0, 100);
                DrawIntBackedFloatSlider(so.FindProperty("zRadius"), "Z-Radius", 1, 100);
                DrawSteppedFloatSlider(so.FindProperty("opacity"), "Opacity", 0f, 1f, 0.01f);
                DrawSteppedFloatSlider(so.FindProperty("saturation"), "Saturation", -1f, 1f, 0.01f);
                DrawSteppedFloatSlider(so.FindProperty("brightness"), "Brightness", -0.5f, 0.5f, 0.01f);
                DrawSteppedFloatSlider(so.FindProperty("shadowOpacity"), "Shadow Opacity", 0f, 1f, 0.01f);
                DrawIntBackedFloatSlider(so.FindProperty("shadowSpread"), "Shadow Spread", 0, 40);
                DrawBevelModeSlider(so.FindProperty("bevelMode"));
            }

            bool changed = EditorGUI.EndChangeCheck();
            if (changed && presetProp != null)
            {
                presetProp.enumValueIndex = (int)LiquidGlassUI.GlassPreset.Custom;
            }
            return changed;
        }

        private static void DrawSteppedFloatSlider(SerializedProperty prop, string label, float min, float max, float step)
        {
            if (prop == null) return;
            EditorGUI.showMixedValue = prop.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            float next = EditorGUILayout.Slider(label, prop.floatValue, min, max);
            if (EditorGUI.EndChangeCheck())
            {
                if (step > 0f) next = Mathf.Round(next / step) * step;
                prop.floatValue = Mathf.Clamp(next, min, max);
            }
            EditorGUI.showMixedValue = false;
        }

        private static void DrawIntBackedFloatSlider(SerializedProperty prop, string label, int min, int max)
        {
            if (prop == null) return;
            EditorGUI.showMixedValue = prop.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            int next = EditorGUILayout.IntSlider(label, Mathf.RoundToInt(prop.floatValue), min, max);
            if (EditorGUI.EndChangeCheck())
            {
                prop.floatValue = Mathf.Clamp(next, min, max);
            }
            EditorGUI.showMixedValue = false;
        }

        private static void DrawBevelModeSlider(SerializedProperty prop)
        {
            if (prop == null) return;
            EditorGUI.showMixedValue = prop.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            int mode = prop.enumValueIndex;
            string modeSuffix = mode == 0 ? "0  (Pill)" : "1  (Dome)";
            int next = EditorGUILayout.IntSlider($"Bevel Mode [{modeSuffix}]", mode, 0, 1);
            if (EditorGUI.EndChangeCheck())
            {
                prop.enumValueIndex = Mathf.Clamp(next, 0, 1);
            }
            EditorGUI.showMixedValue = false;
        }
    }

    [CustomEditor(typeof(LiquidGlassUI))]
    [CanEditMultipleObjects]
    public class LiquidGlassUIEditor : Editor
    {
        private bool showAdvanced = false;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            LiquidGlassUI primary = (LiquidGlassUI)target;
            SerializedProperty presetProp = serializedObject.FindProperty("preset");
            LiquidGlassUI.GlassPreset currentPreset = presetProp.hasMultipleDifferentValues
                ? LiquidGlassUI.GlassPreset.Custom
                : (LiquidGlassUI.GlassPreset)presetProp.enumValueIndex;

            EditorGUILayout.LabelField("Liquid Glass UI", EditorStyles.largeLabel);
            LiquidGlassPlaygroundDrawer.DrawPresetButtons(currentPreset, chosen =>
            {
                Undo.RecordObjects(targets, $"Apply {chosen}");
                foreach (Object obj in targets)
                {
                    if (obj is LiquidGlassUI ui)
                    {
                        ui.ApplyPreset(chosen);
                        EditorUtility.SetDirty(ui);
                    }
                }
                RefreshViews();
            });

            bool sliderChanged = LiquidGlassPlaygroundDrawer.DrawPlaygroundSliders(serializedObject, presetProp);

            EditorGUILayout.Space(4);
            showAdvanced = EditorGUILayout.Foldout(showAdvanced, "Interaction, Tint & Layout Options", true);
            if (showAdvanced)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("glassShader"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("autoPillRadius"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("buttonInteraction"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("floating"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("tintStrength"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("tintColor"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("shadowOffsetY"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("shadowPad"));
                }
            }

            if (serializedObject.ApplyModifiedProperties() || sliderChanged)
            {
                foreach (Object obj in targets)
                {
                    if (obj is LiquidGlassUI ui)
                    {
                        ui.SyncMaterialProperties();
                        EditorUtility.SetDirty(ui);
                    }
                }
                RefreshViews();
            }

            EditorGUILayout.Space(6);
            if (GUILayout.Button("Apply Current Settings to All LiquidGlassUI in Scene", GUILayout.Height(26f)))
            {
                LiquidGlassUI[] all = Object.FindObjectsByType<LiquidGlassUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                Undo.RecordObjects(all, "Sync All LiquidGlassUI");
                foreach (LiquidGlassUI ui in all)
                {
                    if (ui == null || ui == primary) continue;
                    ui.CopyOpticalSettingsFrom(primary);
                    EditorUtility.SetDirty(ui);
                }
                RefreshViews();
            }
        }

        private static void RefreshViews()
        {
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }
    }

    [CustomEditor(typeof(LiquidGlassPlayground))]
    public class LiquidGlassPlaygroundEditor : Editor
    {
        private bool showTintAndShadow = false;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            LiquidGlassPlayground pg = (LiquidGlassPlayground)target;
            SerializedProperty presetProp = serializedObject.FindProperty("activePreset");

            EditorGUILayout.LabelField("Master Liquid Glass Playground", EditorStyles.largeLabel);
            EditorGUILayout.HelpBox(
                "Pick Regular Glass, Frosted Glass, or Dark Glass, or drag the Playground sliders below, then click Apply to Scene (or enable Live Sync).",
                MessageType.Info);

            EditorGUILayout.PropertyField(serializedObject.FindProperty("liveSyncAllInScene"), new GUIContent("Live Sync All Scene UI"));

            LiquidGlassPlaygroundDrawer.DrawPresetButtons(pg.activePreset, chosen =>
            {
                Undo.RecordObject(pg, $"Load Playground {chosen}");
                pg.LoadPreset(chosen);
                EditorUtility.SetDirty(pg);

                LiquidGlassUI[] all = Object.FindObjectsByType<LiquidGlassUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                Undo.RecordObjects(all, $"Apply {chosen} to Scene UI");
                pg.ApplyToAllInScene();
                foreach (var w in all) EditorUtility.SetDirty(w);
                RefreshViews();
            });

            bool changed = LiquidGlassPlaygroundDrawer.DrawPlaygroundSliders(serializedObject, presetProp);

            EditorGUILayout.Space(4);
            showTintAndShadow = EditorGUILayout.Foldout(showTintAndShadow, "Tint & Shadow Offset", true);
            if (showTintAndShadow)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("tintStrength"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("tintColor"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("shadowOffsetY"));
                }
            }

            if (serializedObject.ApplyModifiedProperties() && pg.liveSyncAllInScene)
            {
                pg.ApplyToAllInScene();
                RefreshViews();
            }
            else if (changed && pg.liveSyncAllInScene)
            {
                pg.ApplyToAllInScene();
                RefreshViews();
            }

            EditorGUILayout.Space(6);
            if (GUILayout.Button("Apply Playground Settings to All UI in Scene", GUILayout.Height(28f)))
            {
                LiquidGlassUI[] all = Object.FindObjectsByType<LiquidGlassUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                Undo.RecordObjects(all, "Apply Master Playground to Scene UI");
                pg.ApplyToAllInScene();
                foreach (var w in all) EditorUtility.SetDirty(w);
                RefreshViews();
            }
        }

        private static void RefreshViews()
        {
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }
    }
}
