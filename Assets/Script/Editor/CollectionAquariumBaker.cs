using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Optional Editor tool allowing the user to bake the All-Frosted Dome Liquid Glass
/// CollectionOverlay_Panel directly into Assets/Scene/Aquarium.unity for manual UI tweaking.
/// </summary>
public static class CollectionAquariumBaker
{
    private const string AquariumScenePath = "Assets/Scene/Aquarium.unity";

    [MenuItem("Tools/UI/Bake Collection Panel Into Aquarium Scene")]
    public static void BakeCollectionPanel()
    {
        Scene active = SceneManager.GetActiveScene();
        if (!active.IsValid() || active.path != AquariumScenePath)
        {
            active = EditorSceneManager.OpenScene(AquariumScenePath, OpenSceneMode.Single);
        }

        Canvas canvas = Object.FindFirstObjectByType<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("[CollectionAquariumBaker] No Canvas found in Aquarium.unity.");
            return;
        }

        GameObject panel = AquariumCollectionController.BuildCollectionPanelHierarchy(canvas.transform);
        if (panel != null)
        {
            panel.SetActive(false);
            EditorUtility.SetDirty(canvas.gameObject);
            EditorSceneManager.MarkSceneDirty(active);
            EditorSceneManager.SaveScene(active);
            Selection.activeGameObject = panel;
            Debug.Log("[CollectionAquariumBaker] Baked CollectionOverlay_Panel (All Frosted + Dome) into Aquarium.unity.");
        }
    }
}
