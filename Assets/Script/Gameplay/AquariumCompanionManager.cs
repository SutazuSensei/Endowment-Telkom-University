using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Spawns and animates all player-purchased Companions inside the Personal Aquarium ("Aquarium" scene).
/// Rules:
/// - Companions swim/drift freely across and beyond the tank boundary, never customizable and never eat food.
/// - After remaining completely outside the camera view for 5 seconds, they re-enter smoothly from outside the camera edge.
/// - BlueTangs & YellowTangs play their embedded C4D schooling animation directly per prefab.
/// - ParticleSystem schooling fish (PS_Bluetang_01, PS_Medaka_02) are calibrated & pre-simulated so the swarm is visible immediately.
/// </summary>
public class AquariumCompanionManager : MonoBehaviour
{
    private const string TARGET_SCENE_NAME = "Aquarium";
    internal const float TANK_FLOOR_MIN_Y = -0.95f;
    internal const float OFF_CAMERA_RETURN_SECONDS = 5.0f;

    [Header("Aquarium 3D Swim Volume (Visible Camera Frustum)")]
    [SerializeField] private Vector3 swimCenter = new Vector3(0f, 0.10f, 0.22f);
    [SerializeField] private Vector3 swimSize = new Vector3(3.85f, 1.45f, 1.45f);

    private Transform containerRoot;
    private Camera mainCam;
    private readonly List<GameObject> spawnedInstances = new List<GameObject>();
    private string lastSpawnSignature = null;

    // ───────────────────────────── Auto-Bootstrapper ─────────────────────────────

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrapOnLoad()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedStatic;
        SceneManager.sceneLoaded += OnSceneLoadedStatic;
        TryEnsureInScene(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoadedStatic(Scene scene, LoadSceneMode mode)
    {
        TryEnsureInScene(scene);
    }

    private static void TryEnsureInScene(Scene scene)
    {
        if (!scene.IsValid() || !string.Equals(scene.name, TARGET_SCENE_NAME, StringComparison.OrdinalIgnoreCase))
            return;

        if (FindFirstObjectByType<AquariumCompanionManager>() != null)
            return;

        GameObject go = new GameObject("AquariumCompanionManager");
        go.AddComponent<AquariumCompanionManager>();
    }

    // ───────────────────────────── Lifecycle ─────────────────────────────

    private void OnEnable()
    {
        PlayerDataRepository.OnInventoryUpdated += SyncOwnedCompanions;
    }

    private void OnDisable()
    {
        PlayerDataRepository.OnInventoryUpdated -= SyncOwnedCompanions;
    }

    private void Start()
    {
        mainCam = Camera.main;
        AdoptSceneSwimVolumeIfPresent();
        EnsureContainer();
        SyncOwnedCompanions();
    }

    private void AdoptSceneSwimVolumeIfPresent()
    {
        FishMovement playerFishMove = FindFirstObjectByType<FishMovement>();
        if (playerFishMove != null && playerFishMove.UseFull3DWorldMode)
        {
            Vector3 c = playerFishMove.SwimVolumeCenter3D;
            Vector3 s = playerFishMove.SwimVolumeSize3D;
            if (s.x > 1.0f && s.y > 0.5f)
            {
                swimCenter = new Vector3(c.x, Mathf.Max(0.08f, c.y + 0.04f), Mathf.Clamp(c.z + 0.08f, 0.05f, 0.55f));
                swimSize = new Vector3(
                    Mathf.Clamp(s.x * 0.90f, 2.6f, 4.2f),
                    Mathf.Clamp(s.y * 0.78f, 1.15f, 1.65f),
                    Mathf.Clamp(s.z * 0.82f, 1.05f, 1.65f));
            }
        }
    }

    private void EnsureContainer()
    {
        if (containerRoot != null) return;
        GameObject existing = GameObject.Find("AquariumCompanionsContainer");
        if (existing == null)
        {
            existing = new GameObject("AquariumCompanionsContainer");
        }
        containerRoot = existing.transform;
    }

    public void SyncOwnedCompanions()
    {
        EnsureContainer();

        List<string> ownedIds = PlayerDataRepository.GetOwnedCompanionIds();
        string signature = ownedIds != null ? string.Join("|", ownedIds) : "";
        if (signature == lastSpawnSignature) return;
        lastSpawnSignature = signature;

        ClearSpawnedCompanions();

        if (ownedIds == null || ownedIds.Count == 0) return;
        CompanionCatalogConfig catalog = CompanionCatalogConfig.Instance;
        if (catalog == null) return;

        for (int i = 0; i < ownedIds.Count; i++)
        {
            CompanionCatalogItem item = catalog.FindById(ownedIds[i]);
            if (item == null || item.prefab == null) continue;

            GameObject spawned = SpawnCompanionInstance(item, i);
            if (spawned != null)
            {
                spawnedInstances.Add(spawned);
            }
        }
    }

    private void ClearSpawnedCompanions()
    {
        for (int i = 0; i < spawnedInstances.Count; i++)
        {
            if (spawnedInstances[i] != null)
            {
                Destroy(spawnedInstances[i]);
            }
        }
        spawnedInstances.Clear();
    }

    // ───────────────────────────── Spawning Per Companion Type ─────────────────────────────

    private GameObject SpawnCompanionInstance(CompanionCatalogItem item, int spawnIndex)
    {
        switch (item.behaviorType)
        {
            case CompanionBehaviorType.RiggedSchool:
                return SpawnRiggedSchoolCompanion(item, spawnIndex);

            case CompanionBehaviorType.ParticleSchool:
                return SpawnParticleSchoolCompanion(item, spawnIndex);

            case CompanionBehaviorType.DrifterBobber:
                return SpawnDrifterCompanion(item, spawnIndex);

            default:
                return SpawnSingleSwimmerCompanion(item, spawnIndex);
        }
    }

    private GameObject SpawnSingleSwimmerCompanion(CompanionCatalogItem item, int spawnIndex)
    {
        bool upperZoneOnly = !string.IsNullOrEmpty(item.companionId) &&
                             item.companionId.IndexOf("great_white", StringComparison.OrdinalIgnoreCase) >= 0;

        Vector3 startPos = SamplePointInsideSwimVolume(0.75f, spawnIndex);
        if (upperZoneOnly)
        {
            startPos.y = swimCenter.y + UnityEngine.Random.Range(0.45f, 0.92f);
        }

        GameObject root = new GameObject($"Companion_{item.displayName}_{spawnIndex + 1}");
        root.transform.SetParent(containerRoot, false);
        root.transform.position = startPos;

        GameObject model = Instantiate(item.prefab, root.transform);
        model.name = item.prefab.name;
        SanitizeCompanionModel(model);

        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.Euler(0f, item.modelYawOffsetDeg, 0f) * item.prefab.transform.localRotation;
        model.transform.localScale = item.prefab.transform.localScale;

        NormalizeModelScaleAndPivot(root.transform, model.transform, Mathf.Max(0.18f, item.targetWorldSize));

        Animator anim = model.GetComponentInChildren<Animator>(true);
        if (anim != null)
        {
            anim.enabled = true;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        CompanionSingleSwimmer swimmer = root.AddComponent<CompanionSingleSwimmer>();
        swimmer.Initialize(swimCenter, swimSize, item.targetWorldSize, anim, model.transform, mainCam, upperZoneOnly, spawnIndex);
        return root;
    }

    private GameObject SpawnDrifterCompanion(CompanionCatalogItem item, int spawnIndex)
    {
        GameObject root = new GameObject($"Companion_{item.displayName}_{spawnIndex + 1}");
        root.transform.SetParent(containerRoot, false);
        root.transform.position = SamplePointInsideSwimVolume(0.68f, spawnIndex);

        GameObject model = Instantiate(item.prefab, root.transform);
        model.name = item.prefab.name;
        SanitizeCompanionModel(model);

        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.Euler(0f, item.modelYawOffsetDeg, 0f) * item.prefab.transform.localRotation;
        model.transform.localScale = item.prefab.transform.localScale;

        NormalizeModelScaleAndPivot(root.transform, model.transform, Mathf.Max(0.20f, item.targetWorldSize));

        Animator anim = model.GetComponentInChildren<Animator>(true);
        if (anim != null)
        {
            anim.enabled = true;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        bool isJellyfish = item.companionId != null &&
                           item.companionId.IndexOf("jelly", StringComparison.OrdinalIgnoreCase) >= 0;

        CompanionDrifterBobber drifter = root.AddComponent<CompanionDrifterBobber>();
        drifter.Initialize(swimCenter, swimSize, item.targetWorldSize, model.transform, isJellyfish, mainCam, spawnIndex);
        return root;
    }

    private GameObject SpawnRiggedSchoolCompanion(CompanionCatalogItem item, int spawnIndex)
    {
        GameObject root = new GameObject($"CompanionSchool_{item.displayName}");
        root.transform.SetParent(containerRoot, false);
        root.transform.position = swimCenter;

        GameObject animDriver = new GameObject("SchoolAnimRoot");
        animDriver.transform.SetParent(root.transform, false);
        animDriver.transform.localPosition = Vector3.zero;
        animDriver.transform.localRotation = Quaternion.identity;

        GameObject schoolModel = Instantiate(item.prefab, animDriver.transform);
        schoolModel.name = item.prefab.name; // Preserve prefab name so FBX animation paths bind
        SanitizeCompanionModel(schoolModel);

        schoolModel.transform.localPosition = Vector3.zero;
        schoolModel.transform.localRotation = item.prefab.transform.localRotation;
        schoolModel.transform.localScale = item.prefab.transform.localScale;

        float desiredSpan = Mathf.Clamp(item.targetWorldSize, 1.4f, 2.5f);
        if (TryComputeCombinedBounds(schoolModel, out Bounds initialBounds))
        {
            float maxDim = Mathf.Max(0.1f, Mathf.Max(initialBounds.size.x, Mathf.Max(initialBounds.size.y, initialBounds.size.z)));
            float factor = desiredSpan / maxDim;
            animDriver.transform.localScale = Vector3.one * factor;
        }

        CompanionRiggedSchoolController schoolCtrl = root.AddComponent<CompanionRiggedSchoolController>();
        schoolCtrl.Initialize(swimCenter, swimSize, animDriver, schoolModel, item.schoolingAnimationClip, desiredSpan * 0.45f, mainCam, spawnIndex);
        return root;
    }

    private GameObject SpawnParticleSchoolCompanion(CompanionCatalogItem item, int spawnIndex)
    {
        GameObject root = new GameObject($"CompanionParticleSchool_{item.displayName}");
        root.transform.SetParent(containerRoot, false);

        float xOffset = ((spawnIndex % 2) == 0) ? -0.32f : 0.32f;
        Vector3 startPos = new Vector3(
            swimCenter.x + xOffset,
            swimCenter.y + 0.08f,
            Mathf.Clamp(swimCenter.z, -0.10f, 0.35f));
        root.transform.position = startPos;
        root.transform.rotation = Quaternion.identity;

        GameObject psObj = Instantiate(item.prefab, root.transform);
        psObj.name = item.prefab.name;
        SanitizeCompanionModel(psObj);

        psObj.transform.localPosition = Vector3.zero;
        psObj.transform.localRotation = Quaternion.identity;
        psObj.transform.localScale = Vector3.one;

        float particleMeshScale = Mathf.Clamp(item.targetWorldSize, 0.16f, 0.60f);

        ParticleSystem[] systems = psObj.GetComponentsInChildren<ParticleSystem>(true);
        foreach (ParticleSystem ps in systems)
        {
            if (ps == null) continue;

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.playOnAwake = true;
            main.duration = 8f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7.5f, 10.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
            main.startSize = new ParticleSystem.MinMaxCurve(particleMeshScale * 0.85f, particleMeshScale * 1.12f);
            main.maxParticles = 28;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 3.6f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.55f, 0.68f, 0.62f);

            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.18f, 0.18f);
            velocity.y = new ParticleSystem.MinMaxCurve(-0.04f, 0.04f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f);

            var noise = ps.noise;
            noise.enabled = true;
            noise.separateAxes = true;
            noise.strengthX = 0.34f;
            noise.strengthY = 0.14f;
            noise.strengthZ = 0.18f;
            noise.frequency = 0.42f;
            noise.scrollSpeed = 0.25f;
            noise.damping = true;

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.enabled = true;
                psr.maxParticleSize = 1.0f;
                psr.minParticleSize = 0.01f;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }

            ps.Simulate(5.0f, withChildren: true, restart: true, fixedTimeStep: false);
            ps.Play(true);
        }

        CompanionParticleSchoolDrifter schoolDrifter = root.AddComponent<CompanionParticleSchoolDrifter>();
        schoolDrifter.Initialize(swimCenter, swimSize, 0.85f, mainCam, spawnIndex);
        return root;
    }

    // ───────────────────────────── Off-Camera Free-Roam Re-Entry Helper ─────────────────────────────

    internal static bool UpdateOffCameraReturn(
        ref Camera cam,
        Vector3 checkWorldPos,
        Vector3 swimCenter,
        float approxRadius,
        ref float offCamTimer,
        bool upperZoneOnly,
        out Vector3 reEntrySpawnPos,
        out Vector3 reEntryTargetPos)
    {
        reEntrySpawnPos = checkWorldPos;
        reEntryTargetPos = swimCenter;

        if (cam == null) cam = Camera.main;
        if (cam == null) return false;

        Vector3 vp = cam.WorldToViewportPoint(checkWorldPos);
        float marginVp = Mathf.Clamp(0.08f + approxRadius * 0.08f, 0.08f, 0.28f);

        bool isVisible = vp.z > 0.2f &&
                         vp.x >= -marginVp && vp.x <= 1f + marginVp &&
                         vp.y >= -marginVp && vp.y <= 1f + marginVp;

        if (isVisible)
        {
            offCamTimer = 0f;
            return false;
        }

        offCamTimer += Time.deltaTime;
        if (offCamTimer < OFF_CAMERA_RETURN_SECONDS)
        {
            return false;
        }

        offCamTimer = 0f;

        bool fromLeft = UnityEngine.Random.value < 0.5f;
        float spawnVpX = fromLeft ? -(0.14f + approxRadius * 0.10f) : (1.14f + approxRadius * 0.10f);
        float vpY = upperZoneOnly ? UnityEngine.Random.Range(0.68f, 0.86f) : UnityEngine.Random.Range(0.24f, 0.78f);
        float depthFromCam = Mathf.Clamp((swimCenter.z - cam.transform.position.z) + UnityEngine.Random.Range(-0.4f, 0.6f), 3.8f, 6.2f);

        reEntrySpawnPos = cam.ViewportToWorldPoint(new Vector3(spawnVpX, vpY, depthFromCam));
        reEntrySpawnPos.y = Mathf.Max(reEntrySpawnPos.y, TANK_FLOOR_MIN_Y + 0.15f);

        float targetVpX = fromLeft ? UnityEngine.Random.Range(0.55f, 0.82f) : UnityEngine.Random.Range(0.18f, 0.45f);
        float targetVpY = upperZoneOnly
            ? UnityEngine.Random.Range(0.66f, 0.86f)
            : Mathf.Clamp(vpY + UnityEngine.Random.Range(-0.08f, 0.08f), 0.18f, 0.88f);

        reEntryTargetPos = cam.ViewportToWorldPoint(new Vector3(targetVpX, targetVpY, depthFromCam));
        reEntryTargetPos.y = Mathf.Max(reEntryTargetPos.y, TANK_FLOOR_MIN_Y + 0.15f);
        return true;
    }

    // ───────────────────────────── Shared Utilities ─────────────────────────────

    private Vector3 SamplePointInsideSwimVolume(float fillRatio, int seedOffset)
    {
        Vector3 half = swimSize * (0.5f * Mathf.Clamp(fillRatio, 0.2f, 0.95f));
        float angle = (seedOffset * 2.39996f) + UnityEngine.Random.Range(-0.35f, 0.35f);
        return new Vector3(
            swimCenter.x + Mathf.Cos(angle) * half.x * UnityEngine.Random.Range(0.35f, 0.92f),
            swimCenter.y + UnityEngine.Random.Range(-half.y * 0.75f, half.y * 0.85f),
            swimCenter.z + Mathf.Sin(angle) * half.z * UnityEngine.Random.Range(0.25f, 0.85f));
    }

    private static void SanitizeCompanionModel(GameObject model)
    {
        if (model == null) return;

        SplineWalker[] walkers = model.GetComponentsInChildren<SplineWalker>(true);
        for (int i = 0; i < walkers.Length; i++)
        {
            if (walkers[i] != null)
            {
                walkers[i].enabled = false;
                Destroy(walkers[i]);
            }
        }

        Collider[] colliders = model.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null)
            {
                colliders[i].enabled = false;
            }
        }

        SkinnedMeshRenderer[] skinned = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < skinned.Length; i++)
        {
            if (skinned[i] != null)
            {
                skinned[i].updateWhenOffscreen = true;
            }
        }

        SetLayerRecursively(model.transform, 0);
    }

    private static void NormalizeModelScaleAndPivot(Transform moverRoot, Transform modelTransform, float desiredWorldSpan)
    {
        if (!TryComputeCombinedBounds(modelTransform.gameObject, out Bounds b))
            return;

        float maxDim = Mathf.Max(0.01f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
        float scaleFactor = desiredWorldSpan / maxDim;
        modelTransform.localScale *= scaleFactor;

        if (TryComputeCombinedBounds(modelTransform.gameObject, out Bounds scaledBounds))
        {
            Vector3 offset = scaledBounds.center - moverRoot.position;
            modelTransform.position -= offset;
        }
    }

    internal static bool TryComputeCombinedBounds(GameObject root, out Bounds combined)
    {
        combined = new Bounds(root.transform.position, Vector3.zero);
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(false);
        bool hasAny = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null || r is ParticleSystemRenderer || r is TrailRenderer) continue;
            if (!hasAny)
            {
                combined = r.bounds;
                hasAny = true;
            }
            else
            {
                combined.Encapsulate(r.bounds);
            }
        }
        return hasAny;
    }

    private static void SetLayerRecursively(Transform root, int layer)
    {
        if (root == null) return;
        root.gameObject.layer = layer;
        for (int i = 0; i < root.childCount; i++)
        {
            SetLayerRecursively(root.GetChild(i), layer);
        }
    }
}

/// <summary>
/// Free-roam 3D cruising controller for individual swimming Companions (sharks, reef fish, barracuda, mahi-mahi).
/// Swims freely beyond camera edges and swims back in from outside the screen after 5s off-camera.
/// </summary>
public class CompanionSingleSwimmer : MonoBehaviour
{
    private Vector3 volumeCenter;
    private Vector3 roamHalf;
    private Vector3 swimSize;
    private float approxRadius;
    private Animator animator;
    private Transform modelTransform;
    private Quaternion baseModelLocalRot;
    private bool useProceduralTailWave;
    private bool upperZoneOnly;
    private Camera mainCam;

    private Vector3 targetPoint;
    private Vector3 currentVelocity;
    private float cruiseSpeed;
    private float targetSpeed;
    private float phase;
    private float pauseTimer;
    private float offCamTimer;

    public void Initialize(
        Vector3 center,
        Vector3 size,
        float bodySize,
        Animator anim,
        Transform model,
        Camera cam,
        bool upperOnly,
        int seedIndex)
    {
        volumeCenter = center;
        swimSize = size;
        approxRadius = Mathf.Max(0.18f, bodySize * 0.5f);
        upperZoneOnly = upperOnly;
        mainCam = cam != null ? cam : Camera.main;

        // Extend horizontal roam beyond visible screen boundaries so companions swim off-camera freely
        roamHalf = new Vector3(
            Mathf.Max(3.6f, size.x * 0.95f),
            Mathf.Max(0.65f, size.y * 0.62f),
            Mathf.Max(0.85f, size.z * 0.72f));

        animator = anim;
        modelTransform = model;
        baseModelLocalRot = model != null ? model.localRotation : Quaternion.identity;
        useProceduralTailWave = (animator == null);

        phase = seedIndex * 1.73f + UnityEngine.Random.Range(0f, 10f);
        cruiseSpeed = Mathf.Lerp(0.45f, 0.85f, Mathf.InverseLerp(0.25f, 2.8f, bodySize)) * UnityEngine.Random.Range(0.90f, 1.12f);
        targetSpeed = cruiseSpeed;

        PickNextWaypoint(forceOppositeSide: true);
        Vector3 initDir = (targetPoint - transform.position);
        initDir.y *= 0.25f;
        if (initDir.sqrMagnitude > 0.001f)
        {
            transform.rotation = Quaternion.LookRotation(initDir.normalized, Vector3.up);
        }
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0.0001f) return;

        if (AquariumCompanionManager.UpdateOffCameraReturn(
            ref mainCam, transform.position, volumeCenter, approxRadius, ref offCamTimer, upperZoneOnly,
            out Vector3 reEntrySpawn, out Vector3 reEntryTarget))
        {
            transform.position = reEntrySpawn;
            targetPoint = reEntryTarget;
            Vector3 enterDir = (reEntryTarget - reEntrySpawn).normalized;
            currentVelocity = enterDir * cruiseSpeed;
            if (enterDir.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.LookRotation(enterDir, Vector3.up);
            }
            return;
        }

        if (pauseTimer > 0f)
        {
            pauseTimer -= dt;
            targetSpeed = cruiseSpeed * 0.30f;
        }
        else
        {
            targetSpeed = cruiseSpeed;
        }

        Vector3 toTarget = targetPoint - transform.position;
        float dist = toTarget.magnitude;
        if (dist < 0.28f)
        {
            if (UnityEngine.Random.value < 0.22f)
            {
                pauseTimer = UnityEngine.Random.Range(0.4f, 1.1f);
            }
            PickNextWaypoint(forceOppositeSide: false);
            toTarget = targetPoint - transform.position;
            dist = Mathf.Max(0.01f, toTarget.magnitude);
        }

        Vector3 desiredDir = toTarget / Mathf.Max(0.001f, dist);
        desiredDir.y = Mathf.Clamp(desiredDir.y, -0.32f, 0.32f);
        desiredDir.Normalize();

        Vector3 desiredVel = desiredDir * targetSpeed;
        currentVelocity = Vector3.Lerp(currentVelocity, desiredVel, dt * 2.4f);

        float bobY = Mathf.Sin(Time.time * 1.6f + phase) * 0.025f;
        Vector3 nextPos = transform.position + currentVelocity * dt + new Vector3(0f, bobY * dt, 0f);

        // Keep only a floor & depth safety range; X and upper Y roam freely outside camera boundaries
        float minSafeY = upperZoneOnly ? (volumeCenter.y + 0.24f) : AquariumCompanionManager.TANK_FLOOR_MIN_Y;
        nextPos.y = Mathf.Max(nextPos.y, minSafeY);
        nextPos.z = Mathf.Clamp(nextPos.z, volumeCenter.z - 1.2f, volumeCenter.z + 2.2f);
        transform.position = nextPos;

        if (currentVelocity.sqrMagnitude > 0.0004f)
        {
            Quaternion targetRot = Quaternion.LookRotation(currentVelocity.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * 3.4f);
        }

        float speedNorm = Mathf.Clamp(currentVelocity.magnitude / Mathf.Max(0.1f, cruiseSpeed), 0.35f, 1.3f);
        if (animator != null)
        {
            animator.speed = Mathf.Lerp(0.8f, 1.25f, speedNorm);
        }
        else if (useProceduralTailWave && modelTransform != null)
        {
            float yawWave = Mathf.Sin(Time.time * 5.4f + phase) * 4.8f * speedNorm;
            float rollWave = Mathf.Cos(Time.time * 2.7f + phase) * 2.2f;
            modelTransform.localRotation = baseModelLocalRot * Quaternion.Euler(0f, yawWave, rollWave);
        }
    }

    private void PickNextWaypoint(bool forceOppositeSide)
    {
        float signX = (transform.position.x >= volumeCenter.x) ? -1f : 1f;
        float x = (forceOppositeSide || UnityEngine.Random.value < 0.78f)
            ? volumeCenter.x + signX * UnityEngine.Random.Range(swimSize.x * 0.42f, roamHalf.x)
            : volumeCenter.x + UnityEngine.Random.Range(-roamHalf.x, roamHalf.x);

        float y = upperZoneOnly
            ? volumeCenter.y + UnityEngine.Random.Range(0.42f, 0.95f)
            : volumeCenter.y + UnityEngine.Random.Range(-roamHalf.y * 0.72f, roamHalf.y * 0.92f);
        y = Mathf.Max(y, AquariumCompanionManager.TANK_FLOOR_MIN_Y + 0.15f);

        float z = volumeCenter.z + UnityEngine.Random.Range(-roamHalf.z * 0.75f, roamHalf.z * 0.85f);
        targetPoint = new Vector3(x, y, z);
    }
}

/// <summary>
/// Free-roaming gentle floating/propulsion behavior for Jellyfish (bobbing) and Octopus (swimming backwards).
/// Swims freely past camera bounds and swims back in after 5s off-camera.
/// </summary>
public class CompanionDrifterBobber : MonoBehaviour
{
    private Vector3 volumeCenter;
    private Vector3 roamHalf;
    private float approxRadius;
    private Transform modelTransform;
    private Vector3 baseModelScale;
    private bool pulseBellScale;
    private Camera mainCam;

    private Vector3 driftTarget;
    private float phase;
    private float offCamTimer;

    public void Initialize(
        Vector3 center,
        Vector3 size,
        float bodySize,
        Transform model,
        bool isJellyfish,
        Camera cam,
        int seedIndex)
    {
        volumeCenter = center;
        approxRadius = Mathf.Max(0.20f, bodySize * 0.5f);
        roamHalf = new Vector3(
            Mathf.Max(3.2f, size.x * 0.88f),
            Mathf.Max(0.55f, size.y * 0.55f),
            Mathf.Max(0.75f, size.z * 0.65f));

        modelTransform = model;
        baseModelScale = model != null ? model.localScale : Vector3.one;
        pulseBellScale = isJellyfish;
        mainCam = cam != null ? cam : Camera.main;
        phase = seedIndex * 2.1f + UnityEngine.Random.Range(0f, 10f);
        PickDriftTarget();
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0.0001f) return;

        if (AquariumCompanionManager.UpdateOffCameraReturn(
            ref mainCam, transform.position, volumeCenter, approxRadius, ref offCamTimer, upperZoneOnly: false,
            out Vector3 reEntrySpawn, out Vector3 reEntryTarget))
        {
            transform.position = reEntrySpawn;
            driftTarget = reEntryTarget;
            if (!pulseBellScale)
            {
                Vector3 dir = (reEntryTarget - reEntrySpawn);
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.001f)
                {
                    transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                }
            }
            return;
        }

        Vector3 toTarget = driftTarget - transform.position;
        if (toTarget.magnitude < 0.24f)
        {
            PickDriftTarget();
            toTarget = driftTarget - transform.position;
        }

        float pulse = Mathf.Sin(Time.time * 2.1f + phase);
        float driftSpeed = pulseBellScale ? (0.16f + Mathf.Max(0f, pulse) * 0.16f) : 0.34f;

        Vector3 nextPos = Vector3.MoveTowards(transform.position, driftTarget, driftSpeed * dt);
        nextPos.y += Mathf.Sin(Time.time * 1.45f + phase) * 0.08f * dt;
        nextPos.y = Mathf.Max(nextPos.y, AquariumCompanionManager.TANK_FLOOR_MIN_Y);
        nextPos.z = Mathf.Clamp(nextPos.z, volumeCenter.z - 1.2f, volumeCenter.z + 2.2f);
        transform.position = nextPos;

        if (pulseBellScale)
        {
            transform.Rotate(0f, 14f * dt, 0f, Space.Self);
            float tiltX = Mathf.Sin(Time.time * 0.9f + phase) * 7f;
            float tiltZ = Mathf.Cos(Time.time * 0.8f + phase) * 7f;
            Vector3 e = transform.eulerAngles;
            transform.rotation = Quaternion.Euler(tiltX, e.y, tiltZ);

            if (modelTransform != null)
            {
                float xz = 1f - 0.055f * pulse;
                float y = 1f + 0.065f * pulse;
                modelTransform.localScale = new Vector3(baseModelScale.x * xz, baseModelScale.y * y, baseModelScale.z * xz);
            }
        }
        else
        {
            // Octopus: modelYawOffsetDeg = 180 on model child, so facing move dir makes it swim backwards
            Vector3 moveDir = new Vector3(toTarget.x, toTarget.y * 0.35f, toTarget.z);
            if (moveDir.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(moveDir.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * 2.2f);
            }
        }
    }

    private void PickDriftTarget()
    {
        float y = volumeCenter.y + UnityEngine.Random.Range(-roamHalf.y * 0.55f, roamHalf.y * 0.95f);
        driftTarget = new Vector3(
            volumeCenter.x + UnityEngine.Random.Range(-roamHalf.x, roamHalf.x),
            Mathf.Max(y, AquariumCompanionManager.TANK_FLOOR_MIN_Y + 0.15f),
            volumeCenter.z + UnityEngine.Random.Range(-roamHalf.z, roamHalf.z));
    }
}

/// <summary>
/// Plays the embedded C4D schooling animation clip on BlueTangs / YellowTangs with free-roaming centroid
/// and 5-second off-camera re-entry back into the Aquarium view.
/// </summary>
public class CompanionRiggedSchoolController : MonoBehaviour
{
    private Vector3 volumeCenter;
    private Vector3 cruiseHalf;
    private float approxRadius;
    private GameObject animDriverObj;
    private GameObject schoolModelObj;
    private Renderer[] cachedRenderers;
    private Camera mainCam;

    private PlayableGraph playableGraph;
    private bool hasPlayableGraph = false;

    private Vector3 cruisePos;
    private Vector3 cruiseTarget;
    private Vector3 cruiseVel;
    private float phase;
    private float offCamTimer;

    public void Initialize(
        Vector3 center,
        Vector3 size,
        GameObject animDriver,
        GameObject schoolModel,
        AnimationClip clip,
        float schoolRadius,
        Camera cam,
        int seedIndex)
    {
        volumeCenter = center;
        approxRadius = Mathf.Max(0.4f, schoolRadius);
        mainCam = cam != null ? cam : Camera.main;
        cruiseHalf = new Vector3(
            Mathf.Max(2.8f, size.x * 0.72f),
            Mathf.Max(0.45f, size.y * 0.45f),
            Mathf.Max(0.55f, size.z * 0.48f));

        animDriverObj = animDriver;
        schoolModelObj = schoolModel;
        cachedRenderers = schoolModelObj != null ? schoolModelObj.GetComponentsInChildren<Renderer>(false) : null;
        phase = seedIndex * 1.9f + UnityEngine.Random.Range(0f, 6f);

        cruisePos = new Vector3(center.x, center.y + 0.06f, Mathf.Clamp(center.z, -0.05f, 0.35f));
        PickNextCruiseTarget(true);

        if (clip != null && animDriverObj != null)
        {
            Animator anim = animDriverObj.GetComponent<Animator>();
            if (anim == null) anim = animDriverObj.AddComponent<Animator>();
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            playableGraph = PlayableGraph.Create($"SchoolingGraph_{schoolModel.name}");
            playableGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var playableOutput = AnimationPlayableOutput.Create(playableGraph, "Animation", anim);
            var clipPlayable = AnimationClipPlayable.Create(playableGraph, clip);
            playableOutput.SetSourcePlayable(clipPlayable);
            playableGraph.Play();
            hasPlayableGraph = true;
        }
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0.0001f || schoolModelObj == null) return;

        if (AquariumCompanionManager.UpdateOffCameraReturn(
            ref mainCam, cruisePos, volumeCenter, approxRadius, ref offCamTimer, upperZoneOnly: false,
            out Vector3 reEntrySpawn, out Vector3 reEntryTarget))
        {
            cruisePos = reEntrySpawn;
            cruiseTarget = reEntryTarget;
            cruiseVel = (reEntryTarget - reEntrySpawn).normalized * 0.35f;
        }
        else
        {
            Vector3 toTarget = cruiseTarget - cruisePos;
            if (toTarget.magnitude < 0.20f)
            {
                PickNextCruiseTarget(false);
                toTarget = cruiseTarget - cruisePos;
            }

            Vector3 desiredVel = toTarget.normalized * 0.34f;
            cruiseVel = Vector3.Lerp(cruiseVel, desiredVel, dt * 1.6f);
            cruisePos += cruiseVel * dt;
            cruisePos.y = Mathf.Max(cruisePos.y + Mathf.Sin(Time.time * 1.1f + phase) * 0.03f * dt, AquariumCompanionManager.TANK_FLOOR_MIN_Y + 0.1f);
            cruisePos.z = Mathf.Clamp(cruisePos.z, volumeCenter.z - 1.1f, volumeCenter.z + 2.0f);
        }

        if (TryGetCachedBounds(out Bounds liveBounds))
        {
            Vector3 shift = cruisePos - liveBounds.center;
            transform.position += shift;
        }
        else
        {
            transform.position = cruisePos;
        }
    }

    private bool TryGetCachedBounds(out Bounds combined)
    {
        combined = default;
        if (cachedRenderers == null || cachedRenderers.Length == 0) return false;
        bool hasAny = false;
        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            Renderer r = cachedRenderers[i];
            if (r == null || !r.enabled) continue;
            if (!hasAny) { combined = r.bounds; hasAny = true; }
            else combined.Encapsulate(r.bounds);
        }
        return hasAny;
    }

    private void PickNextCruiseTarget(bool initial)
    {
        float signX = (cruisePos.x >= volumeCenter.x) ? -1f : 1f;
        cruiseTarget = new Vector3(
            volumeCenter.x + (initial ? signX * cruiseHalf.x * 0.45f : signX * UnityEngine.Random.Range(cruiseHalf.x * 0.45f, cruiseHalf.x)),
            Mathf.Max(volumeCenter.y + UnityEngine.Random.Range(-cruiseHalf.y, cruiseHalf.y), AquariumCompanionManager.TANK_FLOOR_MIN_Y + 0.2f),
            volumeCenter.z + UnityEngine.Random.Range(-cruiseHalf.z, cruiseHalf.z));
    }

    private void OnDestroy()
    {
        if (hasPlayableGraph && playableGraph.IsValid())
        {
            playableGraph.Destroy();
        }
    }
}

/// <summary>
/// Free-roaming drifter for ParticleSystem fish swarms with 5-second off-camera re-entry.
/// </summary>
public class CompanionParticleSchoolDrifter : MonoBehaviour
{
    private Vector3 volumeCenter;
    private Vector3 driftHalf;
    private float approxRadius;
    private Camera mainCam;

    private Vector3 targetPos;
    private float phase;
    private float offCamTimer;

    public void Initialize(Vector3 center, Vector3 size, float schoolRadius, Camera cam, int seedIndex)
    {
        volumeCenter = new Vector3(center.x, center.y + 0.06f, Mathf.Clamp(center.z, -0.05f, 0.35f));
        approxRadius = Mathf.Max(0.35f, schoolRadius);
        mainCam = cam != null ? cam : Camera.main;
        driftHalf = new Vector3(
            Mathf.Max(2.6f, size.x * 0.68f),
            Mathf.Max(0.40f, size.y * 0.42f),
            Mathf.Max(0.45f, size.z * 0.45f));
        phase = seedIndex * 2.3f + UnityEngine.Random.Range(0f, 8f);
        PickTarget();
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0.0001f) return;

        if (AquariumCompanionManager.UpdateOffCameraReturn(
            ref mainCam, transform.position, volumeCenter, approxRadius, ref offCamTimer, upperZoneOnly: false,
            out Vector3 reEntrySpawn, out Vector3 reEntryTarget))
        {
            transform.position = reEntrySpawn;
            targetPos = reEntryTarget;
            return;
        }

        if (Vector3.Distance(transform.position, targetPos) < 0.18f)
        {
            PickTarget();
        }

        Vector3 next = Vector3.MoveTowards(transform.position, targetPos, 0.26f * dt);
        next.y = Mathf.Max(next.y + Mathf.Sin(Time.time * 1.2f + phase) * 0.03f * dt, AquariumCompanionManager.TANK_FLOOR_MIN_Y + 0.1f);
        next.z = Mathf.Clamp(next.z, volumeCenter.z - 1.1f, volumeCenter.z + 2.0f);
        transform.position = next;
    }

    private void PickTarget()
    {
        targetPos = new Vector3(
            volumeCenter.x + UnityEngine.Random.Range(-driftHalf.x, driftHalf.x),
            Mathf.Max(volumeCenter.y + UnityEngine.Random.Range(-driftHalf.y, driftHalf.y), AquariumCompanionManager.TANK_FLOOR_MIN_Y + 0.2f),
            volumeCenter.z + UnityEngine.Random.Range(-driftHalf.z, driftHalf.z));
    }
}
