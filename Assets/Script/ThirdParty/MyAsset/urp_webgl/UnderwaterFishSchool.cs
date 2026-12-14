using UnityEngine;

public class UnderwaterFishSchool : MonoBehaviour
{
    [Header("School Settings")]
    public float radiusX = 2.6f;
    public float radiusZ = 2.2f;
    public float verticalRange = 0.75f;
    public float swimSpeed = 0.55f;
    public float clockwise = 1f;

    [Header("2.5D Broadside Tank Mode")]
    public bool use25DBroadsideMode = false;
    [Range(0f, 30f)] public float maxDepthYawAngle = 15f;

    private Transform[] fishes;
    private float[] phaseOffsets;
    private float[] radiusMultipliers;
    private float[] heightOffsets;
    private float[] speedMultipliers;

    void Start()
    {
        int count = transform.childCount;
        fishes = new Transform[count];
        phaseOffsets = new float[count];
        radiusMultipliers = new float[count];
        heightOffsets = new float[count];
        speedMultipliers = new float[count];

        for (int i = 0; i < count; i++)
        {
            fishes[i] = transform.GetChild(i);
            // Deterministic per-fish variation so WebGL runs identically smoothly
            float seed = (i + 1) * 1.6180339f;
            phaseOffsets[i] = (i / Mathf.Max(1f, (float)count)) * Mathf.PI * 2f + Mathf.Sin(seed) * 0.4f;
            radiusMultipliers[i] = 0.65f + (Mathf.Sin(seed * 2.3f) * 0.5f + 0.5f) * 0.55f;
            heightOffsets[i] = (Mathf.Cos(seed * 3.1f)) * verticalRange;
            speedMultipliers[i] = 0.88f + (Mathf.Sin(seed * 4.7f) * 0.5f + 0.5f) * 0.24f;
        }
    }

    void Update()
    {
        if (fishes == null || fishes.Length == 0)
            return;

        float t = Time.time * swimSpeed;

        for (int i = 0; i < fishes.Length; i++)
        {
            Transform f = fishes[i];
            if (f == null)
                continue;

            float angle = (t * speedMultipliers[i] * clockwise) + phaseOffsets[i];
            float rx = radiusX * radiusMultipliers[i];
            float rz = radiusZ * radiusMultipliers[i];

            float effRz = use25DBroadsideMode ? (rz * 0.32f) : rz;
            Vector3 localPos = new Vector3(
                Mathf.Cos(angle) * rx,
                heightOffsets[i] + Mathf.Sin(angle * 2.2f + phaseOffsets[i]) * 0.18f,
                Mathf.Sin(angle) * effRz
            );

            // Analytical tangent for smooth forward facing direction
            Vector3 tangent = new Vector3(
                -Mathf.Sin(angle) * rx * clockwise,
                Mathf.Cos(angle * 2.2f + phaseOffsets[i]) * 0.18f * 2.2f * clockwise,
                Mathf.Cos(angle) * effRz * clockwise
            );

            f.localPosition = localPos;
            if (tangent.sqrMagnitude > 0.0001f)
            {
                if (use25DBroadsideMode)
                {
                    Vector3 tn = tangent.normalized;
                    float facingSign = tn.x >= 0f ? 1f : -1f;
                    float depthYaw = Mathf.Clamp(tn.z, -1f, 1f) * maxDepthYawAngle;
                    float yaw = facingSign > 0f ? (90f - depthYaw) : (270f + depthYaw);
                    float pitch = -Mathf.Clamp(tn.y, -0.5f, 0.5f) * 14f;
                    f.localRotation = Quaternion.Euler(pitch, yaw, 0f);
                }
                else
                {
                    f.localRotation = Quaternion.LookRotation(tangent.normalized, Vector3.up);
                }
            }
        }
    }
}
