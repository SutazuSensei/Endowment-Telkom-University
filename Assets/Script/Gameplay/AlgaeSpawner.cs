using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class AlgaeSpawner : MonoBehaviour
{
    [Header("Prefab & Parent Settings")]
    [Tooltip("Daftar prefab alga yang akan di-spawn secara acak (gunakan kedua varian alga baru).")]
    public GameObject[] algaePrefabs;

    [Tooltip("Fallback tunggal jika array algaePrefabs kosong.")]
    public GameObject algaePrefab;
    public RectTransform spawnArea;

    [Header("Spawn Rate Settings")]
    public float minSpawnInterval = 10f;
    public float maxSpawnInterval = 15f;

    [Tooltip("Jumlah alga yang langsung muncul saat scene Aquarium mulai.")]
    [SerializeField] private int initialSpawnCount = 2;

    [Header("Positioning & Bounds")]
    [Tooltip("Jarak minimal dari tepi kiri/kanan spawnArea agar algae tidak menabrak UI sekitar.")]
    [SerializeField] private float horizontalPadding = 75f;

    [Tooltip("Jarak pangkal akar algae dari tepi bawah spawnArea (pivot prefab tepat di akar daun).")]
    [SerializeField] private float bottomOffset = 58f;

    [Tooltip("Variasi ketinggian acak halus di dasar pasir agar posisi algae terlihat natural.")]
    [SerializeField] private float verticalJitter = 22f;

    [Header("Max Constraint")]
    public int maxAlgaeOnScreen = 15;

    [Header("Full 3D Underwater World Mode")]
    [SerializeField] public bool useFull3DWorldMode = false;
    [SerializeField] public Vector3 seabedSpawnCenter3D = new Vector3(-0.55f, -1.55f, -0.20f);
    [SerializeField] public Vector2 seabedSpawnAreaXZ = new Vector2(3.6f, 2.6f);
    [SerializeField] public float clumpScale3D = 0.44f;

    private float currentSpawnInterval;
    private List<GameObject> activeAlgaeList = new List<GameObject>();
    private static readonly Dictionary<Texture, Material> cached3DAlgaeMats = new Dictionary<Texture, Material>();


    void Start()
    {
        if (string.Equals(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, "Aquarium", System.StringComparison.OrdinalIgnoreCase))
        {
            // Replaced by AquariumGlassAlgaeController (glass splatter + scraper clean mode)
            return;
        }
        SpawnInitialAlgae();
        StartCoroutine(SpawnRoutine());
    }

    private void SpawnInitialAlgae()
    {
        int count = Mathf.Clamp(initialSpawnCount, 0, maxAlgaeOnScreen);
        if (count <= 0) return;

        for (int i = 0; i < count; i++)
        {
            GameObject forced = (algaePrefabs != null && algaePrefabs.Length > 0)
                ? algaePrefabs[i % algaePrefabs.Length]
                : algaePrefab;
            SpawnAlgae(forced, i, count);
        }
    }

    IEnumerator SpawnRoutine()
    {
        while (true)
        {
            float randomInterval = Random.Range(minSpawnInterval, maxSpawnInterval);
            yield return new WaitForSeconds(randomInterval);

            CleanUpNullElements();

            // check algae count
            if (activeAlgaeList.Count < maxAlgaeOnScreen)
            {
                SpawnAlgae();
            }
        }
    }

    void SpawnAlgae(GameObject forcedPrefab = null, int slotIndex = -1, int totalSlots = 0)
    {
        if (useFull3DWorldMode)
        {
            SpawnAlgae3D(forcedPrefab, slotIndex, totalSlots);
            return;
        }

        GameObject chosenPrefab = forcedPrefab != null ? forcedPrefab : PickAlgaePrefab();
        if (chosenPrefab == null || spawnArea == null) return;

        // prefab algae dibawah parent spawnArea
        GameObject newAlgae = Instantiate(chosenPrefab, spawnArea);
        newAlgae.transform.SetAsLastSibling();

        // Hitung posisi acak di sumbu X, dan tempatkan menapak di dasar Aquarium (koordinat pivot spawnArea.rect)
        Rect rect = spawnArea.rect;
        float padX = Mathf.Min(horizontalPadding, rect.width * 0.4f);
        float minX = rect.xMin + padX;
        float maxX = rect.xMax - padX;
        float randomX;
        if (slotIndex >= 0 && totalSlots > 1)
        {
            float segment = (maxX - minX) / totalSlots;
            float segMin = minX + segment * slotIndex;
            float segMax = segMin + segment;
            randomX = Random.Range(segMin + segment * 0.15f, segMax - segment * 0.15f);
        }
        else
        {
            randomX = Random.Range(minX, maxX);
        }

        float fixedY = rect.yMin + bottomOffset + Random.Range(-verticalJitter, verticalJitter);

        RectTransform algaeRect = newAlgae.GetComponent<RectTransform>();
        if (algaeRect != null)
        {
            algaeRect.localScale = Vector3.one;
            algaeRect.localPosition = new Vector3(randomX, fixedY, 0f);
        }

        // referensi spawner ke script Algae
        Algae algaeScript = newAlgae.GetComponent<Algae>();
        if (algaeScript != null)
        {
            algaeScript.Setup(this);
        }

        activeAlgaeList.Add(newAlgae);
        Debug.Log("Algae Spawned");
    }

    private GameObject PickAlgaePrefab()
    {
        if (algaePrefabs != null && algaePrefabs.Length > 0)
        {
            List<GameObject> valid = null;
            for (int i = 0; i < algaePrefabs.Length; i++)
            {
                if (algaePrefabs[i] != null)
                {
                    if (valid == null) valid = new List<GameObject>();
                    valid.Add(algaePrefabs[i]);
                }
            }

            if (valid != null && valid.Count > 0)
            {
                return valid[Random.Range(0, valid.Count)];
            }
        }

        return algaePrefab;
    }

    public void OnAlgaeCleaned(GameObject algaeObj)
    {
        if (activeAlgaeList.Contains(algaeObj))
        {
            activeAlgaeList.Remove(algaeObj);
        }
    }

    private void CleanUpNullElements()
    {
        activeAlgaeList.RemoveAll(item => item == null);
    }

    private void SpawnAlgae3D(GameObject forcedPrefab, int slotIndex, int totalSlots)
    {
        GameObject chosenPrefab = forcedPrefab != null ? forcedPrefab : PickAlgaePrefab();
        Vector3 worldPos = FindVisibleSeabedPoint3D(slotIndex, totalSlots);

        GameObject clump = new GameObject($"Algae3D_Clump_{activeAlgaeList.Count}");
        clump.transform.position = worldPos;
        clump.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        clump.transform.localScale = Vector3.one * (clumpScale3D * Random.Range(0.85f, 1.18f));

        Material bladeMat = GetOrCreate3DAlgaeMaterial(chosenPrefab);
        float[] bladeYaws = { 0f, 58f, 122f };
        float[] bladeTilts = { 8f, -10f, 12f };
        for (int i = 0; i < bladeYaws.Length; i++)
        {
            GameObject blade = GameObject.CreatePrimitive(PrimitiveType.Quad);
            blade.name = $"Blade_{i}";
            Destroy(blade.GetComponent<Collider>());
            blade.transform.SetParent(clump.transform, false);
            blade.transform.localPosition = new Vector3(0f, 0.44f, 0f);
            blade.transform.localRotation = Quaternion.Euler(bladeTilts[i], bladeYaws[i], 0f);
            blade.transform.localScale = new Vector3(0.95f, 0.95f, 0.95f);

            MeshRenderer mr = blade.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = bladeMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = true;
            }
        }

        SphereCollider clickCol = clump.AddComponent<SphereCollider>();
        clickCol.center = new Vector3(0f, 0.42f, 0f);
        clickCol.radius = 0.62f;

        Algae algaeScript = clump.AddComponent<Algae>();
        algaeScript.Setup3D(this, spawnArea);

        activeAlgaeList.Add(clump);
        Debug.Log("[AlgaeSpawner] 3D Seabed Algae Spawned");
    }

    private Vector3 FindVisibleSeabedPoint3D(int slotIndex, int totalSlots)
    {
        Camera cam = Camera.main;
        Terrain terrain = Terrain.activeTerrain;
        float halfX = seabedSpawnAreaXZ.x * 0.5f;
        float halfZ = seabedSpawnAreaXZ.y * 0.5f;

        Vector3 bestPos = seabedSpawnCenter3D;
        for (int attempt = 0; attempt < 20; attempt++)
        {
            float rx;
            if (attempt == 0 && slotIndex >= 0 && totalSlots > 1)
            {
                float norm = (slotIndex + 0.5f) / totalSlots - 0.5f;
                rx = norm * seabedSpawnAreaXZ.x + Random.Range(-0.22f, 0.22f);
            }
            else
            {
                rx = Random.Range(-halfX, halfX);
            }
            float rz = Random.Range(-halfZ, halfZ);
            Vector3 candidate = new Vector3(seabedSpawnCenter3D.x + rx, seabedSpawnCenter3D.y, seabedSpawnCenter3D.z + rz);

            if (Physics.Raycast(new Vector3(candidate.x, 1.8f, candidate.z), Vector3.down, out RaycastHit hit, 5f))
            {
                candidate.y = hit.point.y - 0.02f;
            }
            else if (terrain != null)
            {
                candidate.y = terrain.SampleHeight(candidate) + terrain.transform.position.y - 0.02f;
            }

            bestPos = candidate;
            if (cam == null) break;

            Vector3 vp = cam.WorldToViewportPoint(candidate + Vector3.up * 0.10f);
            if (vp.z > 2.2f && vp.z < 7.5f && vp.x >= 0.14f && vp.x <= 0.84f && vp.y >= 0.05f && vp.y <= 0.25f)
            {
                return candidate;
            }
        }
        return bestPos;
    }

    private static Material GetOrCreate3DAlgaeMaterial(GameObject prefabRef)
    {
        Texture tex = null;
        if (prefabRef != null)
        {
            var img = prefabRef.GetComponent<UnityEngine.UI.Image>();
            if (img != null && img.sprite != null) tex = img.sprite.texture;
        }
        if (tex == null) tex = Texture2D.whiteTexture;

        if (cached3DAlgaeMats.TryGetValue(tex, out Material existing) && existing != null)
        {
            return existing;
        }

        Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        Material mat = new Material(shader);
        mat.name = $"MAT_Algae3D_{tex.name}";
        mat.mainTexture = tex;
        Color tint = new Color(0.75f, 0.98f, 0.72f, 1f);
        mat.color = tint;
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
        cached3DAlgaeMats[tex] = mat;
        return mat;
    }
}
