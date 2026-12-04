using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using Endowment.Network;

/// <summary>
/// Controls the Main Menu view and adjusts button accessibility based on whether
/// the active session is a Guest or a registered Endowment Donor.
/// - Guest: "My Aquarium" (BT_myAqua) and "Collection" (BtnCollection) are locked/disabled.
///          Only "Big Aquarium" (BT_bigAqua) is accessible.
/// - Donor: All menu buttons are fully unlocked.
/// Also handles the Logout / Switch Account flow back to the Login scene.
/// </summary>
public class MainMenuController : MonoBehaviour
{
    [Header("Menu Buttons")]
    [SerializeField] private Button buttonMyAquarium;
    [SerializeField] private Button buttonCollection;
    [SerializeField] private Button buttonBigAquarium;
    [SerializeField] private Button buttonExit;
    [SerializeField] private Button buttonLogout;

    [Header("Account Info")]
    [SerializeField] private TextMeshProUGUI accountStatusText;

    [Header("Visual Feedback")]
    [Tooltip("CanvasGroup alpha applied to locked buttons")]
    [SerializeField] private float lockedAlpha = 0.4f;

    private void Awake()
    {
        AutoWireButtons();
    }

    private void Start()
    {
        if (buttonLogout != null)
        {
            buttonLogout.onClick.RemoveListener(OnLogoutClicked);
            buttonLogout.onClick.AddListener(OnLogoutClicked);
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        if (buttonExit != null)
        {
            buttonExit.gameObject.SetActive(false);
        }
#endif

        ApplyAccessPermissions();
    }

    private void OnDestroy()
    {
        if (buttonLogout != null)
        {
            buttonLogout.onClick.RemoveListener(OnLogoutClicked);
        }
    }

    private void OnEnable()
    {
        ApplyAccessPermissions();
    }

    private void AutoWireButtons()
    {
        if (buttonMyAquarium == null)
        {
            GameObject go = GameObject.Find("Canvas/BtnMenu/BT_myAqua");
            if (go != null) buttonMyAquarium = go.GetComponent<Button>();
        }

        if (buttonCollection == null)
        {
            GameObject go = GameObject.Find("Canvas/BtnMenu/BtnCollection");
            if (go != null) buttonCollection = go.GetComponent<Button>();
        }

        if (buttonBigAquarium == null)
        {
            GameObject go = GameObject.Find("Canvas/BtnMenu/BT_bigAqua (1)");
            if (go != null) buttonBigAquarium = go.GetComponent<Button>();
        }

        if (buttonExit == null)
        {
            GameObject go = GameObject.Find("Canvas/BtnMenu/BtnExit");
            if (go != null) buttonExit = go.GetComponent<Button>();
        }

        if (buttonLogout == null)
        {
            GameObject go = GameObject.Find("Canvas/BtnLogout");
            if (go != null) buttonLogout = go.GetComponent<Button>();
        }

        if (accountStatusText == null)
        {
            GameObject go = GameObject.Find("Canvas/AccountBadge/Text_Account");
            if (go != null) accountStatusText = go.GetComponent<TextMeshProUGUI>();
        }
    }

    public void ApplyAccessPermissions()
    {
        bool isGuest = BackendApiClient.Instance == null || BackendApiClient.Instance.IsGuest;

        if (buttonMyAquarium != null)
        {
            buttonMyAquarium.interactable = !isGuest;
            SetButtonVisualState(buttonMyAquarium, !isGuest);
        }

        if (buttonCollection != null)
        {
            buttonCollection.interactable = !isGuest;
            SetButtonVisualState(buttonCollection, !isGuest);
        }

        if (buttonBigAquarium != null)
        {
            buttonBigAquarium.interactable = true;
        }

        if (accountStatusText != null)
        {
            if (isGuest)
            {
                accountStatusText.text = "Mode: Guest";
            }
            else
            {
                string displayName = BackendApiClient.Instance != null ? BackendApiClient.Instance.DonorDisplayName : "";
                accountStatusText.text = string.IsNullOrEmpty(displayName) ? "Mode: Donor" : displayName;
            }
        }

        if (buttonLogout != null)
        {
            TextMeshProUGUI logoutLabel = buttonLogout.GetComponentInChildren<TextMeshProUGUI>(true);
            if (logoutLabel != null)
            {
                logoutLabel.text = isGuest ? "Login / Ganti" : "Logout";
            }
        }

        Debug.Log($"[MainMenuController] Access permissions applied. IsGuest: {isGuest} (MyAqua: {!isGuest}, Collection: {!isGuest}, BigAqua: True)");
    }

    public void OnLogoutClicked()
    {
        SceneLoader loader = FindFirstObjectByType<SceneLoader>();
        if (loader != null)
        {
            loader.LogoutToLogin();
            return;
        }

        if (BackendApiClient.Instance != null)
        {
            BackendApiClient.Instance.ClearAuthSession();
        }

        PlayerDataRepository.ResetAllData();
        PlayerPrefs.DeleteKey("endowment_last_login_input");
        PlayerPrefs.Save();
        SceneManager.LoadScene("Login");
    }

    private void SetButtonVisualState(Button button, bool isUnlocked)
    {
        if (button == null) return;

        CanvasGroup cg = button.GetComponent<CanvasGroup>();
        if (cg == null)
        {
            cg = button.gameObject.AddComponent<CanvasGroup>();
        }

        cg.alpha = isUnlocked ? 1f : lockedAlpha;
        cg.blocksRaycasts = isUnlocked;
        cg.interactable = isUnlocked;
    }
}

