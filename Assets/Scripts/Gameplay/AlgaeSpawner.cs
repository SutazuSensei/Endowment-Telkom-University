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

    private float currentSpawnInterval;
    private List<GameObject> activeAlgaeList = new List<GameObject>();


    void Start()
    {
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
}
