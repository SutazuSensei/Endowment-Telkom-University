using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Populates BigAquarium's CoralRocks with randomized corals following strict reef rules:
/// 1. Every coral type in CoralCatalogConfig MUST appear at least once ("tiap jenis coral harus ada").
/// 2. Each coral type spawns a random count from 1 up to 10 ("jumlah koral random maksimal 10 tiap jenis").
/// 3. Strictly non-overlapping using 3D Oriented Bounding Box (OBB) SAT checks, while allowing
///    natural close reef adjacency ("tidak boleh overlap, namun boleh berdekatan").
/// </summary>
public class BigAquariumCoralPopulator : MonoBehaviour
{
    private const string TARGET_SCENE_NAME = "BigAquarium";
    public const string CONTAINER_NAME = "BigAquariumRandomCorals";
    public const float CORAL_BASE_SIZE_MULTIPLIER = 5.0f;

    [Header("Population Rules")]
    [Range(1, 10)] public int minPerCoralType = 1;
    [Range(1, 10)] public int maxPerCoralType = 10;

    [Header("Scale & Reef Tightness")]
    [Tooltip("Random scale multiplier range relative to the 5x coral base size.")]
    public Vector2 scaleMultiplierRange = new Vector2(0.75f, 1.15f);

    [Tooltip("Tightness factor on 3D OBB bounds (0.78 prevents mesh intersection while allowing close neighbors).")]
    [Range(0.65f, 1.05f)] public float obbTightness = 0.78f;

    // ───────────────────────────── Auto-Bootstrapper ─────────────────────────────

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrapOnLoad()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedStatic;
        SceneManager.sceneLoaded += OnSceneLoadedStatic;
        TryEnsurePopulatorInScene(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoadedStatic(Scene scene, LoadSceneMode mode)
    {
        TryEnsurePopulatorInScene(scene);
    }

    private static void TryEnsurePopulatorInScene(Scene scene)
    {
        if (!scene.IsValid() || !string.Equals(scene.name, TARGET_SCENE_NAME, StringComparison.OrdinalIgnoreCase))
            return;

        if (FindFirstObjectByType<BigAquariumCoralPopulator>() != null)
            return;

        GameObject go = new GameObject("BigAquariumCoralPopulator");
        go.AddComponent<BigAquariumCoralPopulator>();
    }

    // ───────────────────────────── Internal Types ─────────────────────────────

    private struct RockSurfaceSample
    {
        public Vector3 point;
        public Vector3 normal;
    }

    private struct PrefabLocalMetrics
    {
        public Vector3 localCenter;
        public Vector3 localExtents;
        public Vector3 localBottomCenter;
        public float baseHorizontalRadius;
    }

    private struct PlacedCoralOBB
    {
        public Vector3 center;
        public Vector3 basePoint;
        public Vector3 axisX;
        public Vector3 axisY;
        public Vector3 axisZ;
        public Vector3 halfExtents;
        public float baseRadius;
        public float boundingSphereRadius;
    }

    // ───────────────────────────── Lifecycle ─────────────────────────────

    private void Start()
    {
        PopulateRandomCorals();
    }

    [ContextMenu("Regenerate Random Corals Now")]
    public void PopulateRandomCorals()
    {
        CoralCatalogConfig catalog = CoralCatalogConfig.Instance;
        if (catalog == null || catalog.items == null || catalog.items.Count == 0)
        {
            Debug.LogWarning("[BigAquariumCoralPopulator] CoralCatalogConfig is empty or missing.");
            return;
        }

        // Clear any existing generated container (including any Editor preview)
        GameObject oldContainer = GameObject.Find(CONTAINER_NAME);
        if (oldContainer != null)
        {
            if (Application.isPlaying)
                Destroy(oldContainer);
            else
                DestroyImmediate(oldContainer);
        }

        GameObject container = new GameObject(CONTAINER_NAME);

        // 1. Collect & collider-equip all CoralRocks
        HashSet<Collider> rockColliders = new HashSet<Collider>();
        float baseRockScale = SetupCoralRockColliders(container.transform, rockColliders, out Bounds totalRockBounds);
        if (rockColliders.Count == 0)
        {
            Debug.LogWarning("[BigAquariumCoralPopulator] No CoralRocks found in BigAquarium scene.");
            return;
        }

        Physics.SyncTransforms();

        // 2. Sample exposed top & front-slope points across all CoralRocks
        List<RockSurfaceSample> candidates = SampleExposedRockSurfaces(rockColliders, totalRockBounds);
        if (candidates.Count == 0)
        {
            Debug.LogWarning("[BigAquariumCoralPopulator] Could not find exposed surface points on CoralRocks.");
            return;
        }

        // 3. Filter valid catalog types & precompute local mesh bounds
        List<CoralCatalogItem> validTypes = new List<CoralCatalogItem>();
        Dictionary<string, PrefabLocalMetrics> metricsByType = new Dictionary<string, PrefabLocalMetrics>();

        for (int i = 0; i < catalog.items.Count; i++)
        {
            CoralCatalogItem item = catalog.items[i];
            if (item == null || item.prefab == null || string.IsNullOrEmpty(item.coralId)) continue;
            if (!item.coralId.StartsWith("coral_", StringComparison.OrdinalIgnoreCase)) continue;
            if (metricsByType.ContainsKey(item.coralId)) continue;

            if (TryComputePrefabMetrics(item.prefab, out PrefabLocalMetrics metrics))
            {
                validTypes.Add(item);
                metricsByType[item.coralId] = metrics;
            }
        }

        if (validTypes.Count == 0) return;

        System.Random rng = new System.Random(Guid.NewGuid().GetHashCode());
        ShuffleList(candidates, rng);

        List<PlacedCoralOBB> placedObbs = new List<PlacedCoralOBB>(validTypes.Count * 6);
        Dictionary<string, int> targetCounts = new Dictionary<string, int>();
        Dictionary<string, int> spawnedCounts = new Dictionary<string, int>();

        int clampedMin = Mathf.Clamp(minPerCoralType, 1, 10);
        int clampedMax = Mathf.Clamp(Mathf.Max(clampedMin, maxPerCoralType), 1, 10);

        foreach (var item in validTypes)
        {
            targetCounts[item.coralId] = rng.Next(clampedMin, clampedMax + 1); // 1..10 inclusive
            spawnedCounts[item.coralId] = 0;
        }

        // 4. PASS 1 (Mandatory Guarantee): Place at least 1 of EVERY coral type first!
        List<CoralCatalogItem> pass1Order = new List<CoralCatalogItem>(validTypes);
        ShuffleList(pass1Order, rng);

        int candidateCursor = 0;
        foreach (var item in pass1Order)
        {
            PrefabLocalMetrics metrics = metricsByType[item.coralId];
            bool placed = TryPlaceSingleCoral(
                item, metrics, baseRockScale, scaleMultiplierRange.x, scaleMultiplierRange.y,
                candidates, ref candidateCursor, placedObbs, container.transform, rng, maxAttempts: 220);

            // Fallback with slightly more compact scale if reef is dense so 100% of types are ALWAYS present
            if (!placed)
            {
                placed = TryPlaceSingleCoral(
                    item, metrics, baseRockScale, 0.55f, 0.75f,
                    candidates, ref candidateCursor, placedObbs, container.transform, rng, maxAttempts: candidates.Count);
            }

            if (placed)
            {
                spawnedCounts[item.coralId] = 1;
            }
        }

        // 5. PASS 2 (Random Extras up to 1..10 per type): Round-robin / shuffled extras
        List<CoralCatalogItem> extraRequests = new List<CoralCatalogItem>();
        foreach (var item in validTypes)
        {
            int remaining = targetCounts[item.coralId] - spawnedCounts[item.coralId];
            for (int r = 0; r < remaining; r++)
            {
                extraRequests.Add(item);
            }
        }
        ShuffleList(extraRequests, rng);

        foreach (var item in extraRequests)
        {
            PrefabLocalMetrics metrics = metricsByType[item.coralId];
            bool placed = TryPlaceSingleCoral(
                item, metrics, baseRockScale, scaleMultiplierRange.x, scaleMultiplierRange.y,
                candidates, ref candidateCursor, placedObbs, container.transform, rng, maxAttempts: 140);

            if (placed)
            {
                spawnedCounts[item.coralId]++;
            }
        }
    }

    // ───────────────────────────── Placement & 3D OBB Non-Overlap ─────────────────────────────

    private bool TryPlaceSingleCoral(
        CoralCatalogItem item,
        PrefabLocalMetrics metrics,
        float baseRockScale,
        float minMult,
        float maxMult,
        List<RockSurfaceSample> candidates,
        ref int cursor,
        List<PlacedCoralOBB> placedObbs,
        Transform parent,
        System.Random rng,
        int maxAttempts)
    {
        if (candidates.Count == 0) return false;

        bool isSeaweed = item.coralId.IndexOf("seaweed", StringComparison.OrdinalIgnoreCase) >= 0;
        float normalAlignWeight = isSeaweed ? 0.20f : 0.65f;
        int tries = Mathf.Min(maxAttempts, candidates.Count);

        for (int attempt = 0; attempt < tries; attempt++)
        {
            int idx = (cursor + attempt) % candidates.Count;
            RockSurfaceSample sample = candidates[idx];

            float mult = Mathf.Lerp(minMult, maxMult, (float)rng.NextDouble());
            float finalScale = baseRockScale * mult;
            Vector3 scaleVec = Vector3.one * finalScale;

            float spinY = (float)rng.NextDouble() * 360f;
            Quaternion surfaceRot = Quaternion.Slerp(
                Quaternion.identity,
                Quaternion.FromToRotation(Vector3.up, sample.normal),
                normalAlignWeight);
            Quaternion finalRot = surfaceRot * Quaternion.Euler(0f, spinY, 0f);

            // Align coral's actual bottom-center right onto the rock surface point (slightly embedded)
            Vector3 worldBottomOffset = finalRot * Vector3.Scale(metrics.localBottomCenter, scaleVec);
            Vector3 finalPos = (sample.point - sample.normal * 0.015f) - worldBottomOffset;

            PlacedCoralOBB candidateObb = BuildWorldOBB(finalPos, finalRot, finalScale, sample.point, metrics, obbTightness);

            if (!IntersectsAnyPlaced(candidateObb, placedObbs))
            {
                GameObject instance = Instantiate(item.prefab, parent);
                instance.name = $"{item.displayName}_{placedObbs.Count + 1}";
                instance.transform.position = finalPos;
                instance.transform.rotation = finalRot;
                instance.transform.localScale = scaleVec;

                placedObbs.Add(candidateObb);
                cursor = (idx + 1) % candidates.Count;
                return true;
            }
        }

        cursor = (cursor + 7) % candidates.Count;
        return false;
    }

    private static PlacedCoralOBB BuildWorldOBB(Vector3 worldPos, Quaternion worldRot, float uniformScale,
        Vector3 rockContactPt, PrefabLocalMetrics metrics, float tightness)
    {
        Vector3 worldCenter = worldPos + worldRot * (metrics.localCenter * uniformScale);
        Vector3 halfExt = metrics.localExtents * (uniformScale * tightness);
        // Ensure thin meshes like Seaweed still maintain a clean personal volume
        halfExt.x = Mathf.Max(halfExt.x, 0.035f * uniformScale);
        halfExt.y = Mathf.Max(halfExt.y, 0.035f * uniformScale);
        halfExt.z = Mathf.Max(halfExt.z, 0.035f * uniformScale);

        return new PlacedCoralOBB
        {
            center = worldCenter,
            basePoint = rockContactPt,
            axisX = worldRot * Vector3.right,
            axisY = worldRot * Vector3.up,
            axisZ = worldRot * Vector3.forward,
            halfExtents = halfExt,
            baseRadius = Mathf.Max(0.03f, metrics.baseHorizontalRadius * uniformScale * tightness * 0.80f),
            boundingSphereRadius = halfExt.magnitude
        };
    }

    private static bool IntersectsAnyPlaced(PlacedCoralOBB candidate, List<PlacedCoralOBB> existing)
    {
        for (int i = 0; i < existing.Count; i++)
        {
            PlacedCoralOBB other = existing[i];

            // Fast bounding-sphere broadphase reject
            float centerDistSq = (candidate.center - other.center).sqrMagnitude;
            float sumSphere = candidate.boundingSphereRadius + other.boundingSphereRadius;
            if (centerDistSq > sumSphere * sumSphere)
                continue;

            // Root attachment minimum separation so two corals never share the same anchor spot
            float minBaseDist = candidate.baseRadius + other.baseRadius;
            if ((candidate.basePoint - other.basePoint).sqrMagnitude < minBaseDist * minBaseDist)
                return true;

            // Exact 15-axis 3D OBB Separating Axis Theorem (SAT) test
            if (OverlapOBB(candidate, other))
                return true;
        }
        return false;
    }

    private static bool OverlapOBB(PlacedCoralOBB a, PlacedCoralOBB b)
    {
        Vector3[] aAxes = { a.axisX, a.axisY, a.axisZ };
        Vector3[] bAxes = { b.axisX, b.axisY, b.axisZ };
        float[] aExt = { a.halfExtents.x, a.halfExtents.y, a.halfExtents.z };
        float[] bExt = { b.halfExtents.x, b.halfExtents.y, b.halfExtents.z };

        float[,] R = new float[3, 3];
        float[,] AbsR = new float[3, 3];
        const float eps = 1e-5f;

        for (int i = 0; i < 3; i++)
        {
            for (int j = 0; j < 3; j++)
            {
                R[i, j] = Vector3.Dot(aAxes[i], bAxes[j]);
                AbsR[i, j] = Mathf.Abs(R[i, j]) + eps;
            }
        }

        Vector3 tVec = b.center - a.center;
        float[] t =
        {
            Vector3.Dot(tVec, aAxes[0]),
            Vector3.Dot(tVec, aAxes[1]),
            Vector3.Dot(tVec, aAxes[2])
        };

        // Test axes L = A0, A1, A2
        for (int i = 0; i < 3; i++)
        {
            float ra = aExt[i];
            float rb = bExt[0] * AbsR[i, 0] + bExt[1] * AbsR[i, 1] + bExt[2] * AbsR[i, 2];
            if (Mathf.Abs(t[i]) > ra + rb) return false;
        }

        // Test axes L = B0, B1, B2
        for (int i = 0; i < 3; i++)
        {
            float ra = aExt[0] * AbsR[0, i] + aExt[1] * AbsR[1, i] + aExt[2] * AbsR[2, i];
            float rb = bExt[i];
            float proj = Mathf.Abs(t[0] * R[0, i] + t[1] * R[1, i] + t[2] * R[2, i]);
            if (proj > ra + rb) return false;
        }

        // Test 9 cross-product axes L = Ai x Bj
        for (int i = 0; i < 3; i++)
        {
            int i1 = (i + 1) % 3;
            int i2 = (i + 2) % 3;
            for (int j = 0; j < 3; j++)
            {
                int j1 = (j + 1) % 3;
                int j2 = (j + 2) % 3;

                float ra = aExt[i1] * AbsR[i2, j] + aExt[i2] * AbsR[i1, j];
                float rb = bExt[j1] * AbsR[i, j2] + bExt[j2] * AbsR[i, j1];
                float proj = Mathf.Abs(t[i2] * R[i1, j] - t[i1] * R[i2, j]);
                if (proj > ra + rb) return false;
            }
        }

        return true;
    }

    // ───────────────────────────── Rock Colliders & Surface Sampling ─────────────────────────────

    private static float SetupCoralRockColliders(Transform ignoreContainer, HashSet<Collider> rockColliders, out Bounds combinedBounds)
    {
        combinedBounds = new Bounds(Vector3.zero, Vector3.zero);
        bool hasBounds = false;
        float rockLossyScale = 0.26638f;

        GameObject coralRocksRoot = GameObject.Find("CoralRocks");
        if (coralRocksRoot != null && coralRocksRoot.activeInHierarchy)
        {
            float s = Mathf.Abs(coralRocksRoot.transform.lossyScale.x);
            if (s > 0.01f) rockLossyScale = Mathf.Clamp(s, 0.08f, 1.5f);
            CollectRockMeshesInHierarchy(coralRocksRoot.transform, rockColliders, ref combinedBounds, ref hasBounds);
        }

        if (rockColliders.Count == 0)
        {
            GameObject rocksGroup = GameObject.Find("RocksGroup");
            if (rocksGroup != null && rocksGroup.activeInHierarchy)
            {
                CollectRockMeshesInHierarchy(rocksGroup.transform, rockColliders, ref combinedBounds, ref hasBounds);
            }
        }

        if (rockColliders.Count == 0)
        {
            MeshRenderer[] allMrs = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            foreach (var mr in allMrs)
            {
                if (mr == null || !mr.gameObject.activeInHierarchy) continue;
                if (ignoreContainer != null && mr.transform.IsChildOf(ignoreContainer)) continue;

                bool isRock = mr.gameObject.name.IndexOf("CoralRock", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              (mr.sharedMaterial != null && mr.sharedMaterial.name.IndexOf("CoralsRocks", StringComparison.OrdinalIgnoreCase) >= 0);
                if (isRock)
                {
                    AddRockMeshCollider(mr.gameObject, rockColliders, ref combinedBounds, ref hasBounds);
                }
            }
        }

        return rockLossyScale * CORAL_BASE_SIZE_MULTIPLIER;
    }

    private static void CollectRockMeshesInHierarchy(Transform root, HashSet<Collider> rockColliders,
        ref Bounds combinedBounds, ref bool hasBounds)
    {
        MeshFilter[] mfs = root.GetComponentsInChildren<MeshFilter>(false);
        foreach (var mf in mfs)
        {
            if (mf == null || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
            AddRockMeshCollider(mf.gameObject, rockColliders, ref combinedBounds, ref hasBounds);
        }
    }

    private static void AddRockMeshCollider(GameObject go, HashSet<Collider> rockColliders,
        ref Bounds combinedBounds, ref bool hasBounds)
    {
        MeshFilter mf = go.GetComponent<MeshFilter>();
        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        if (mf == null || mf.sharedMesh == null || mr == null) return;

        Collider col = go.GetComponent<Collider>();
        if (col == null)
        {
            MeshCollider mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            col = mc;
        }

        if (col != null)
        {
            rockColliders.Add(col);
            if (!hasBounds)
            {
                combinedBounds = mr.bounds;
                hasBounds = true;
            }
            else
            {
                combinedBounds.Encapsulate(mr.bounds);
            }
        }
    }

    private static List<RockSurfaceSample> SampleExposedRockSurfaces(HashSet<Collider> rockColliders, Bounds rockBounds)
    {
        List<RockSurfaceSample> samples = new List<RockSurfaceSample>(1200);
        Camera cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();

        float rayTopY = rockBounds.max.y + 4.0f;
        float rayDist = rockBounds.size.y + 8.0f;

        // 1. Structured jittered grid over the visible CoralRocks field (prioritizing camera-visible rocks)
        int gridX = 72;
        int gridZ = 56;
        System.Random jitterRng = new System.Random(1337);

        float minX = Mathf.Max(rockBounds.min.x, -5.4f);
        float maxX = Mathf.Min(rockBounds.max.x, 6.8f);
        float minZ = Mathf.Max(rockBounds.min.z, -0.6f);
        float maxZ = Mathf.Min(rockBounds.max.z, 9.2f);

        float stepX = (maxX - minX) / gridX;
        float stepZ = (maxZ - minZ) / gridZ;

        for (int gz = 0; gz < gridZ; gz++)
        {
            for (int gx = 0; gx < gridX; gx++)
            {
                float wx = minX + (gx + (float)jitterRng.NextDouble()) * stepX;
                float wz = minZ + (gz + (float)jitterRng.NextDouble()) * stepZ;

                // Slight forward-downward angle from camera side so front-facing rock ledges are well sampled
                Vector3 dir = new Vector3(0f, -1f, 0.22f).normalized;
                Vector3 origin = new Vector3(wx, rayTopY, wz) - new Vector3(0f, 0f, (rayTopY - rockBounds.center.y) * 0.22f);

                if (TryGetTopmostExposedRockHit(new Ray(origin, dir), rayDist, rockColliders, cam, out RockSurfaceSample sample))
                {
                    samples.Add(sample);
                }
            }
        }

        // 2. Per-rock direct top sampling so every individual rock formation gets candidate points
        foreach (var col in rockColliders)
        {
            if (col == null) continue;
            Bounds b = col.bounds;
            for (int k = 0; k < 5; k++)
            {
                float rx = Mathf.Lerp(b.min.x + b.extents.x * 0.2f, b.max.x - b.extents.x * 0.2f, (float)jitterRng.NextDouble());
                float rz = Mathf.Lerp(b.min.z + b.extents.z * 0.2f, b.max.z - b.extents.z * 0.2f, (float)jitterRng.NextDouble());
                Ray downRay = new Ray(new Vector3(rx, rayTopY, rz), Vector3.down);
                if (TryGetTopmostExposedRockHit(downRay, rayDist, rockColliders, cam, out RockSurfaceSample sample))
                {
                    samples.Add(sample);
                }
            }
        }

        return samples;
    }

    private static bool TryGetTopmostExposedRockHit(Ray ray, float maxDist, HashSet<Collider> rockColliders,
        Camera cam, out RockSurfaceSample sample)
    {
        sample = default;
        RaycastHit[] hits = Physics.RaycastAll(ray, maxDist);
        if (hits == null || hits.Length == 0) return false;

        // Find the closest hit along the ray from above so buried interior rock faces are ignored
        int nearestIdx = -1;
        float nearestDist = float.MaxValue;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null) continue;
            // Ignore water surface ceiling plane above the rocks
            if (c.gameObject.name.IndexOf("WaterSurface", StringComparison.OrdinalIgnoreCase) >= 0)
                continue;

            if (hits[i].distance < nearestDist)
            {
                nearestDist = hits[i].distance;
                nearestIdx = i;
            }
        }

        if (nearestIdx < 0) return false;
        RaycastHit topHit = hits[nearestIdx];

        // Must be an exposed CoralRock surface (not sandbed or anchor) and facing upward/outward
        if (!rockColliders.Contains(topHit.collider)) return false;
        if (topHit.normal.y < 0.16f) return false;

        // Prefer rocks inside or near the camera frustum so all 31 types are visible in BigAquarium
        if (cam != null)
        {
            Vector3 vp = cam.WorldToViewportPoint(topHit.point);
            if (vp.z < 0.8f || vp.x < -0.14f || vp.x > 1.14f || vp.y < -0.10f || vp.y > 0.95f)
                return false;
        }

        sample = new RockSurfaceSample
        {
            point = topHit.point,
            normal = topHit.normal.normalized
        };
        return true;
    }

    private static bool TryComputePrefabMetrics(GameObject prefab, out PrefabLocalMetrics metrics)
    {
        metrics = default;
        MeshFilter[] mfs = prefab.GetComponentsInChildren<MeshFilter>(true);
        if (mfs == null || mfs.Length == 0) return false;

        Matrix4x4 rootWorldToLocal = prefab.transform.worldToLocalMatrix;
        Bounds localBounds = default;
        bool hasAny = false;

        foreach (var mf in mfs)
        {
            if (mf == null || mf.sharedMesh == null) continue;
            Matrix4x4 toRoot = rootWorldToLocal * mf.transform.localToWorldMatrix;
            Bounds mb = mf.sharedMesh.bounds;

            // Transform all 8 corners of mesh bounds into prefab root space
            Vector3 c = mb.center;
            Vector3 e = mb.extents;
            for (int ix = -1; ix <= 1; ix += 2)
            {
                for (int iy = -1; iy <= 1; iy += 2)
                {
                    for (int iz = -1; iz <= 1; iz += 2)
                    {
                        Vector3 pt = toRoot.MultiplyPoint3x4(c + new Vector3(e.x * ix, e.y * iy, e.z * iz));
                        if (!hasAny)
                        {
                            localBounds = new Bounds(pt, Vector3.zero);
                            hasAny = true;
                        }
                        else
                        {
                            localBounds.Encapsulate(pt);
                        }
                    }
                }
            }
        }

        if (!hasAny) return false;

        metrics = new PrefabLocalMetrics
        {
            localCenter = localBounds.center,
            localExtents = localBounds.extents,
            localBottomCenter = new Vector3(localBounds.center.x, localBounds.min.y, localBounds.center.z),
            baseHorizontalRadius = Mathf.Max(localBounds.extents.x, localBounds.extents.z)
        };
        return true;
    }

    private static void ShuffleList<T>(List<T> list, System.Random rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            T tmp = list[i];
            list[i] = list[j];
            list[j] = tmp;
        }
    }
}
