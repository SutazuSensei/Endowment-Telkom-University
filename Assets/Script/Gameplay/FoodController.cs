using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Controls the lifecycle, sinking motion, and 3D brown pellet visual of fish food.
/// Keeps a UI RectTransform so FeedController and FishMovement target it cleanly,
/// while rendering a simple brown 3D pellet on Layer 7 ("fish") synced to 3D Camera space.
/// </summary>
public class FoodController : MonoBehaviour
{
    [Header("Falling Settings")]
    [Tooltip("How fast the food falls downwards (pixels per second).")]
    [SerializeField] private float fallSpeed = 50f;

    [Tooltip("Padding from the top edge of the aquarium where food spawns (pixels).")]
    [SerializeField] private float spawnTopPadding = 40f;

    [Tooltip("Padding from the bottom edge of the aquarium where food stops falling (pixels).")]
    [SerializeField] private float bottomPadding = 40f;

    [Tooltip("Horizontal padding from aquarium walls so food doesn't spawn too close to edges (pixels).")]
    [SerializeField] private float horizontalPadding = 50f;

    [Header("3D Brown Pellet Visual")]
    [Tooltip("Simple brown 3D pellet prefab rendered by 3d camera on Layer 7 (fish).")]
    [SerializeField] private GameObject pellet3DPrefab;

    [Tooltip("World distance from 3d camera matching Fish3DView depth.")]
    [SerializeField] private float baseWorldDepthFromCamera = 103.3f;

    [Tooltip("Uniform world scale of the 3D food pellet.")]
    [SerializeField] private float pelletWorldScale = 9.5f;

    [Tooltip("Reference 2D camera ortho size matching Fish3DView calibration.")]
    [SerializeField] private float referenceCameraOrthoSize = 81.42f;

    [Tooltip("Gentle underwater tumbling speed (degrees/sec) while sinking.")]
    [SerializeField] private float tumbleSpeed = 55f;

    [Header("Sway & Legacy Fallback")]
    [SerializeField] private Sprite[] animationFrames;
    [SerializeField] private float frameRate = 24f;
    [SerializeField] private Image targetImage;

    [Tooltip("Subtle horizontal sway amplitude while sinking.")]
    [SerializeField] private float swayAmplitude = 18f;

    [Tooltip("Subtle horizontal sway frequency while sinking.")]
    [SerializeField] private float swayFrequency = 2.5f;

    [Header("Full 3D Underwater World Mode")]
    [SerializeField] public bool useFull3DWorldMode = false;
    [SerializeField] public float world3DScaleFactor = 0.0095f;
    [SerializeField] private float fallSpeed3D = 0.42f;

    private RectTransform foodRect;
    private GameObject pellet3DInstance;
    private Camera cam3D;
    private Camera cam2D;
    private float targetBottomY;
    private bool hasLanded = false;
    private float baseX;
    private float spawnTime;
    private float randomPhase;
    private float baseX3D;
    private float baseZ3D;
    private float currentY3D;
    private float targetBottomY3D;

    public Vector2 AnchoredPosition => foodRect != null ? foodRect.anchoredPosition : Vector2.zero;
    public Vector3 WorldPosition3D { get; private set; }
    public bool IsActive => gameObject != null && gameObject.activeInHierarchy;

    private void Awake()
    {
        foodRect = GetComponent<RectTransform>();
        if (targetImage == null)
        {
            targetImage = GetComponent<Image>();
        }

        // Disable legacy 2D worm sprite image so only the 3D brown pellet renders
        if (targetImage != null)
        {
            targetImage.enabled = false;
            targetImage.raycastTarget = false;
        }

        randomPhase = Random.Range(0f, 100f);
    }

    private void OnEnable()
    {
        if (pellet3DInstance != null)
        {
            pellet3DInstance.SetActive(true);
        }
    }

    private void OnDisable()
    {
        if (pellet3DInstance != null)
        {
            pellet3DInstance.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        if (pellet3DInstance != null)
        {
            Destroy(pellet3DInstance);
            pellet3DInstance = null;
        }
    }

    /// <summary>
    /// Spawns the food at the top of the given aquarium area with a random X coordinate.
    /// </summary>
    public void Spawn(RectTransform swimArea)
    {
        if (foodRect == null)
        {
            foodRect = GetComponent<RectTransform>();
        }

        Rect area = swimArea.rect;
        baseX = Random.Range(area.xMin + horizontalPadding, area.xMax - horizontalPadding);
        float startY = area.yMax - spawnTopPadding;
        targetBottomY = area.yMin + bottomPadding;

        foodRect.anchoredPosition = new Vector2(baseX, startY);
        hasLanded = false;
        spawnTime = Time.time;

        Ensure3DPelletInstance();
        Sync3DTransform();
    }

    public void Spawn3D(Vector3 volumeCenter3D, Vector3 volumeSize3D)
    {
        useFull3DWorldMode = true;
        if (foodRect == null) foodRect = GetComponent<RectTransform>();

        float halfX = volumeSize3D.x * 0.30f;
        float halfZ = volumeSize3D.z * 0.32f;
        baseX3D = volumeCenter3D.x + Random.Range(-halfX, halfX);
        baseZ3D = volumeCenter3D.z + Random.Range(-halfZ, halfZ);
        currentY3D = Mathf.Min(1.25f, volumeCenter3D.y + volumeSize3D.y * 0.48f);

        float seabedY = -1.28f;
        if (Physics.Raycast(new Vector3(baseX3D, 2.0f, baseZ3D), Vector3.down, out RaycastHit hit, 6f))
        {
            seabedY = hit.point.y;
        }
        else
        {
            Terrain t = Terrain.activeTerrain;
            if (t != null)
            {
                seabedY = t.SampleHeight(new Vector3(baseX3D, 0f, baseZ3D)) + t.transform.position.y;
            }
        }
        targetBottomY3D = seabedY + 0.08f;
        if (currentY3D < targetBottomY3D + 0.6f) currentY3D = targetBottomY3D + 1.3f;

        WorldPosition3D = new Vector3(baseX3D, currentY3D, baseZ3D);
        hasLanded = false;
        spawnTime = Time.time;

        Ensure3DPelletInstance();
        Sync3DTransform();
    }

    private void Update()
    {
        if (useFull3DWorldMode)
        {
            if (hasLanded) return;

            currentY3D -= fallSpeed3D * Time.deltaTime;
            float elapsed3D = Time.time - spawnTime;
            float x = baseX3D + Mathf.Sin(elapsed3D * swayFrequency) * 0.055f;
            float z = baseZ3D + Mathf.Cos(elapsed3D * swayFrequency * 0.8f) * 0.045f;

            if (currentY3D <= targetBottomY3D)
            {
                currentY3D = targetBottomY3D;
                hasLanded = true;
            }

            WorldPosition3D = new Vector3(x, currentY3D, z);
            return;
        }

        if (hasLanded || foodRect == null) return;

        Vector2 pos = foodRect.anchoredPosition;
        pos.y -= fallSpeed * Time.deltaTime;

        // Gentle horizontal sway while sinking down
        float elapsed = Time.time - spawnTime;
        pos.x = baseX + Mathf.Sin(elapsed * swayFrequency) * swayAmplitude;

        if (pos.y <= targetBottomY)
        {
            pos.y = targetBottomY;
            hasLanded = true;
        }

        foodRect.anchoredPosition = pos;
    }

    private void LateUpdate()
    {
        Sync3DTransform();
    }

    private void EnsureCameras()
    {
        if (cam3D == null)
        {
            GameObject c3dObj = GameObject.Find("3d camera");
            if (c3dObj != null) cam3D = c3dObj.GetComponent<Camera>();
            if (cam3D == null) cam3D = Camera.main;
        }

        if (cam2D == null)
        {
            GameObject c2dObj = GameObject.Find("2d camera");
            if (c2dObj != null) cam2D = c2dObj.GetComponent<Camera>();
        }
    }

    private void Ensure3DPelletInstance()
    {
        if (pellet3DInstance != null) return;

        GameObject sourcePrefab = pellet3DPrefab != null
            ? pellet3DPrefab
            : Resources.Load<GameObject>("Food/FoodPellet3D");

        int fishLayer = LayerMask.NameToLayer("fish");
        if (fishLayer < 0) fishLayer = 7;

        if (sourcePrefab != null)
        {
            pellet3DInstance = Instantiate(sourcePrefab);
            pellet3DInstance.name = "FoodPellet3D_Instance";
        }
        else
        {
            // Runtime fallback: simple warm-brown 3D pellet sphere (Sprites/Default or URP/Lit safe)
            pellet3DInstance = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            pellet3DInstance.name = "FoodPellet3D_Fallback";
            Collider col = pellet3DInstance.GetComponent<Collider>();
            if (col != null) Destroy(col);

            MeshRenderer mr = pellet3DInstance.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                Material fallbackMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Sprites/Default"));
                fallbackMat.color = new Color(0.42f, 0.23f, 0.10f, 1f);
                if (fallbackMat.HasProperty("_BaseColor"))
                {
                    fallbackMat.SetColor("_BaseColor", new Color(0.42f, 0.23f, 0.10f, 1f));
                }
                mr.sharedMaterial = fallbackMat;
            }
        }

        SetLayerRecursively(pellet3DInstance, fishLayer);
    }

    private void Sync3DTransform()
    {
        if (useFull3DWorldMode)
        {
            Ensure3DPelletInstance();
            if (pellet3DInstance == null) return;

            pellet3DInstance.transform.position = WorldPosition3D;
            float worldScale = Mathf.Max(0.03f, pelletWorldScale * world3DScaleFactor);
            pellet3DInstance.transform.localScale = new Vector3(worldScale, worldScale, worldScale);

            float elapsed3D = (Time.time - spawnTime) + randomPhase;
            if (!hasLanded)
            {
                pellet3DInstance.transform.rotation = Quaternion.Euler(
                    Mathf.Sin(elapsed3D * 2.1f) * 20f,
                    elapsed3D * tumbleSpeed,
                    Mathf.Cos(elapsed3D * 1.7f) * 16f);
            }
            else
            {
                pellet3DInstance.transform.rotation = Quaternion.Euler(12f, randomPhase * 15f, 4f);
            }
            return;
        }

        if (foodRect == null) return;
        EnsureCameras();
        if (cam3D == null) return;

        Ensure3DPelletInstance();
        if (pellet3DInstance == null) return;

        Canvas parentCanvas = GetComponentInParent<Canvas>();
        Camera uiCam = (parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            ? parentCanvas.worldCamera
            : null;

        Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(uiCam, foodRect.position);
        Vector3 worldPos = cam3D.ScreenToWorldPoint(new Vector3(screenPoint.x, screenPoint.y, baseWorldDepthFromCamera));
        pellet3DInstance.transform.position = worldPos;

        float zoomRatio = 1f;
        if (cam2D != null && cam2D.orthographic && cam2D.orthographicSize > 1f)
        {
            zoomRatio = referenceCameraOrthoSize / cam2D.orthographicSize;
        }
        float aspect = Screen.width / Mathf.Max(1f, (float)Screen.height);
        float portraitFactor = aspect < 0.98f ? Mathf.Lerp(0.62f, 0.94f, Mathf.InverseLerp(0.42f, 0.98f, aspect)) : 1f;
        float s = pelletWorldScale * zoomRatio * portraitFactor;
        pellet3DInstance.transform.localScale = new Vector3(s, s, s);

        float elapsed = (Time.time - spawnTime) + randomPhase;
        if (!hasLanded)
        {
            pellet3DInstance.transform.rotation = Quaternion.Euler(
                Mathf.Sin(elapsed * 2.1f) * 20f,
                elapsed * tumbleSpeed,
                Mathf.Cos(elapsed * 1.7f) * 16f);
        }
        else
        {
            pellet3DInstance.transform.rotation = Quaternion.Euler(12f, randomPhase * 15f, 4f);
        }
    }

    private static void SetLayerRecursively(GameObject obj, int layer)
    {
        if (obj == null) return;
        obj.layer = layer;
        foreach (Transform child in obj.transform)
        {
            SetLayerRecursively(child.gameObject, layer);
        }
    }

    /// <summary>
    /// Assigns legacy animation frames if ever re-enabled in Inspector.
    /// </summary>
    public void SetAnimationFrames(Sprite[] frames, float fps = 24f)
    {
        animationFrames = frames;
        frameRate = fps;
    }

    /// <summary>
    /// Called by FishMovement when the fish reaches the food and begins eating.
    /// </summary>
    public void OnEaten()
    {
        if (pellet3DInstance != null)
        {
            Destroy(pellet3DInstance);
            pellet3DInstance = null;
        }
        Destroy(gameObject);
    }
}
