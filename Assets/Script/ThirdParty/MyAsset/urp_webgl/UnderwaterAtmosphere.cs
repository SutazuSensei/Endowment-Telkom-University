using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[ExecuteAlways]
public class UnderwaterAtmosphere : MonoBehaviour
{
    [Header("Underwater Fog & Background")]
    public Color underwaterFogColor = new Color(0.045f, 0.28f, 0.42f, 1f);
    public float fogDensity = 0.042f;

    [Header("Underwater Ambient Trilight")]
    public Color skyAquaColor = new Color(0.24f, 0.68f, 0.78f, 1f);
    public Color equatorBlueColor = new Color(0.09f, 0.38f, 0.52f, 1f);
    public Color seabedDarkColor = new Color(0.05f, 0.16f, 0.24f, 1f);

    [Header("Animated Caustics Cookie")]
    public Light sunLight;
    public Light secondaryCausticsLight;
    public Vector2 causticsScrollSpeed = new Vector2(0.45f, 0.32f);

    private UniversalAdditionalLightData lightData;
    private UniversalAdditionalLightData secondaryLightData;

    void OnEnable()
    {
        ApplyAtmosphere();
    }

    void Start()
    {
        ApplyAtmosphere();
    }

    public void ApplyAtmosphere()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = underwaterFogColor;
        RenderSettings.fogDensity = fogDensity;

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = skyAquaColor;
        RenderSettings.ambientEquatorColor = equatorBlueColor;
        RenderSettings.ambientGroundColor = seabedDarkColor;

        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            mainCam.clearFlags = CameraClearFlags.SolidColor;
            mainCam.backgroundColor = underwaterFogColor;
        }

        if (sunLight != null)
        {
            lightData = sunLight.GetComponent<UniversalAdditionalLightData>();
        }
        if (secondaryCausticsLight != null)
        {
            secondaryLightData = secondaryCausticsLight.GetComponent<UniversalAdditionalLightData>();
        }
    }

    void Update()
    {
        if (!Application.isPlaying)
            return;

        if (sunLight != null)
        {
            if (lightData == null)
                lightData = sunLight.GetComponent<UniversalAdditionalLightData>();
            if (lightData != null)
                lightData.lightCookieOffset += causticsScrollSpeed * Time.deltaTime;
        }

        if (secondaryCausticsLight != null)
        {
            if (secondaryLightData == null)
                secondaryLightData = secondaryCausticsLight.GetComponent<UniversalAdditionalLightData>();
            if (secondaryLightData != null)
                secondaryLightData.lightCookieOffset -= causticsScrollSpeed * 0.65f * Time.deltaTime;
        }
    }
}
