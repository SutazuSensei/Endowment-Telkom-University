using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Endowment.Network;

public class SceneLoader : MonoBehaviour
{
    public string sceneName;
    private static bool storeAdditiveLoadInFlight = false;

    public void LoadScene(string targetScene)
    {
        bool isGuest = BackendApiClient.Instance == null || BackendApiClient.Instance.IsGuest;

        // Security Guard: Guest session is strictly restricted to BigAquarium, MainMenu, and Login
        if (isGuest && (string.Equals(targetScene, "Aquarium", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(targetScene, "Collection", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(targetScene, "Store", StringComparison.OrdinalIgnoreCase)))
        {
            Debug.LogWarning($"[SceneLoader] Guest mode restricted from '{targetScene}'. Redirecting to MainMenu.");
            SceneManager.LoadScene("MainMenu");
            return;
        }

        // Collection is now integrated inside Personal Aquarium (no separate Collection scene)
        if (string.Equals(targetScene, "Collection", StringComparison.OrdinalIgnoreCase))
        {
            Scene aquariumScene = SceneManager.GetSceneByName("Aquarium");
            if (aquariumScene.IsValid() && aquariumScene.isLoaded && AquariumCollectionController.Instance != null)
            {
                AquariumCollectionController.Instance.OpenCollection();
                return;
            }
            AquariumCollectionController.OpenOnNextAquariumLoad = true;
            SceneManager.LoadScene("Aquarium");
            return;
        }

        // Open Store directly as a Liquid Glass overlay on top of the live 3D Aquarium scene (no 2D background)
        if (string.Equals(targetScene, "Store", StringComparison.OrdinalIgnoreCase))
        {
            Scene aquariumScene = SceneManager.GetSceneByName("Aquarium");
            if (aquariumScene.IsValid() && aquariumScene.isLoaded)
            {
                Scene existingStore = SceneManager.GetSceneByName("Store");
                if (existingStore.IsValid() && existingStore.isLoaded)
                {
                    return;
                }
                if (storeAdditiveLoadInFlight)
                {
                    return;
                }

                storeAdditiveLoadInFlight = true;
                AsyncOperation op = SceneManager.LoadSceneAsync("Store", LoadSceneMode.Additive);
                if (op != null)
                {
                    op.completed += _ => storeAdditiveLoadInFlight = false;
                }
                else
                {
                    storeAdditiveLoadInFlight = false;
                }
                return;
            }
        }

        SceneManager.LoadScene(targetScene);
    }

    public void LogoutToLogin()
    {
        if (BackendApiClient.Instance != null)
        {
            BackendApiClient.Instance.ClearAuthSession();
        }

        PlayerDataRepository.ResetAllData();
        PlayerPrefs.DeleteKey("endowment_last_login_input");
        PlayerPrefs.Save();

        SceneManager.LoadScene("Login");
    }

    public void QuitGame()
    {
        Debug.Log("Quit Game triggered!");

        #if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
        #elif UNITY_WEBGL
        Application.Quit();
        #else
        Application.Quit();
        #endif
    }
}
