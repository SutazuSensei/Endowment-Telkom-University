using System;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using Endowment.Network;

/// <summary>
/// Controls the Login scene UI flow.
/// Supports logging in via 16-digit NIK with the backend game-api (POST /api/v1/auth/nik),
/// as well as instant Guest login (offline/sandbox play).
/// </summary>
public class LoginUIController : MonoBehaviour
{
    private static readonly Regex NikRegex = new Regex(@"^\d{16}$", RegexOptions.Compiled);

    [Header("UI Elements")]
    [SerializeField] private TMP_InputField inputFieldIdentifier;
    [SerializeField] private Button buttonLogin;
    [SerializeField] private Button buttonGuest;
    [SerializeField] private TextMeshProUGUI textWarning;

    [Header("Scene Navigation")]
    [SerializeField] private string targetSceneName = "MainMenu";

    [Header("Strings")]
    [SerializeField] private string emptyInputWarning = "Please enter your 16-digit NIK.";
    [SerializeField] private string invalidNikWarning = "NIK must be 16 numeric digits.";
    [SerializeField] private string notFoundWarning = "NIK not found in Endowment database.";
    [SerializeField] private string networkErrorWarning = "Server unreachable. You can continue as Guest.";
    [SerializeField] private string loggingInText = "Logging in...";

    private TextMeshProUGUI loginButtonText;
    private string originalLoginButtonText = "Login";

    private void Awake()
    {
        AutoWireElements();
        NormalizeNikStrings();
    }

    private void Start()
    {
        if (textWarning != null)
        {
            textWarning.gameObject.SetActive(false);
        }

        if (buttonLogin != null)
        {
            loginButtonText = buttonLogin.GetComponentInChildren<TextMeshProUGUI>();
            if (loginButtonText != null)
            {
                originalLoginButtonText = loginButtonText.text;
            }
            buttonLogin.onClick.AddListener(OnLoginClicked);
        }

        if (buttonGuest != null)
        {
            buttonGuest.onClick.AddListener(OnGuestClicked);
        }

        if (inputFieldIdentifier != null)
        {
            if (inputFieldIdentifier.placeholder is TextMeshProUGUI placeholderTmp &&
                !string.IsNullOrEmpty(placeholderTmp.text) &&
                placeholderTmp.text.IndexOf("name", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                placeholderTmp.text = "Input your 16-digit NIK...";
            }

            // Pre-fill previously remembered NIK if it is a valid 16-digit NIK
            string rememberedNik = PlayerPrefs.GetString("endowment_last_login_input", "");
            if (!string.IsNullOrEmpty(rememberedNik) && NikRegex.IsMatch(rememberedNik))
            {
                inputFieldIdentifier.text = rememberedNik;
            }

            inputFieldIdentifier.onSubmit.AddListener(val => OnLoginClicked());
            inputFieldIdentifier.onValueChanged.AddListener(val =>
            {
                if (textWarning != null && textWarning.gameObject.activeSelf)
                {
                    textWarning.gameObject.SetActive(false);
                }
            });
        }
    }

    private void NormalizeNikStrings()
    {
        if (!string.IsNullOrEmpty(emptyInputWarning) && emptyInputWarning.IndexOf("name", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            emptyInputWarning = "Please enter your 16-digit NIK.";
        }

        if (!string.IsNullOrEmpty(notFoundWarning) && notFoundWarning.IndexOf("name", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            notFoundWarning = "NIK not found in Endowment database.";
        }
    }

    private void AutoWireElements()
    {
        if (inputFieldIdentifier == null)
            inputFieldIdentifier = GetComponentInChildren<TMP_InputField>(true);

        if (buttonLogin == null)
        {
            Transform btnObj = transform.Find("Panel_Login/Button_Login");
            if (btnObj == null) btnObj = transform.Find("Button_Login");
            if (btnObj != null) buttonLogin = btnObj.GetComponent<Button>();
        }

        if (buttonGuest == null)
        {
            Transform btnObj = transform.Find("Panel_Login/Button_LoginGuest");
            if (btnObj == null) btnObj = transform.Find("Button_LoginGuest");
            if (btnObj != null) buttonGuest = btnObj.GetComponent<Button>();
        }

        if (textWarning == null)
        {
            GameObject warnObj = GameObject.Find("Text_Warning");
            if (warnObj != null) textWarning = warnObj.GetComponent<TextMeshProUGUI>();
        }
    }

    public void OnLoginClicked()
    {
        string nik = inputFieldIdentifier != null ? inputFieldIdentifier.text.Trim() : "";

        if (string.IsNullOrEmpty(nik))
        {
            ShowWarning(emptyInputWarning);
            return;
        }

        if (!NikRegex.IsMatch(nik))
        {
            ShowWarning(invalidNikWarning);
            return;
        }

        SetLoadingState(true);

        BackendApiClient.Instance.Login(nik, (data, error) =>
        {
            if (data != null && data.donor != null)
            {
                // Save last NIK input for convenience
                PlayerPrefs.SetString("endowment_last_login_input", nik);
                PlayerPrefs.Save();

                PlayerDataRepository.ApplyLoginProfile(data.donor);

                // Apply inline aquarium payload if provided, then sync full aquarium & inventory from server
                if (data.aquarium != null)
                {
                    PlayerDataRepository.ApplyLoginAquariumData(data.aquarium);
                }

                Debug.Log($"[LoginUI] Logged in successfully as {data.donor.EffectiveName} ({data.donor.EffectiveId})");

                PlayerDataRepository.SyncFromBackend(() =>
                {
                    if (this != null)
                    {
                        SetLoadingState(false);
                        LoadNextScene();
                    }
                }, syncInventoryPoints: true);
            }
            else
            {
                SetLoadingState(false);

                if (error != null && error.code == "DONOR_NOT_FOUND")
                {
                    ShowWarning(notFoundWarning);
                }
                else if (error != null && (error.code == "NETWORK_UNREACHABLE" || error.code == "NETWORK_ERROR"))
                {
                    ShowWarning(networkErrorWarning);
                }
                else
                {
                    string msg = error != null && !string.IsNullOrEmpty(error.message) ? error.message : "Login failed.";
                    ShowWarning(msg);
                }
            }
        });
    }

    public void OnGuestClicked()
    {
        Debug.Log("[LoginUI] Entering as Guest");
        BackendApiClient.Instance.ClearAuthSession();
        LoadNextScene();
    }

    private void SetLoadingState(bool isLoading)
    {
        if (buttonLogin != null) buttonLogin.interactable = !isLoading;
        if (buttonGuest != null) buttonGuest.interactable = !isLoading;
        if (inputFieldIdentifier != null) inputFieldIdentifier.interactable = !isLoading;

        if (loginButtonText != null)
        {
            loginButtonText.text = isLoading ? loggingInText : originalLoginButtonText;
        }
    }

    private void ShowWarning(string message)
    {
        if (textWarning != null)
        {
            textWarning.text = message;
            textWarning.gameObject.SetActive(true);
        }
        else
        {
            Debug.LogWarning($"[LoginUI] Warning: {message}");
        }
    }

    private void LoadNextScene()
    {
        SceneManager.LoadScene(targetSceneName);
    }
}

