using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Procedural 3D all-white transform gizmo matching the custom Aquarium Coral design:
/// - Center Square/Cube (ScaleCenter): resize coral (up to 5x).
/// - Right Arrow (MoveX): left/right coordinate movement.
/// - Up Arrow (MoveY): up/down coordinate movement.
/// - Diagonal Arrow (MoveZ): forward/backward (maju-mundur) depth movement.
/// - Curved Double-Headed Arc (RotateArc): rotates coral and rotates the arc gizmo along with it.
/// </summary>
public class CoralTransformGizmo : MonoBehaviour
{
    public enum HandleType
    {
        None = 0,
        ScaleCenter = 1,
        MoveX = 2,
        MoveY = 3,
        MoveZ = 4,
        RotateArc = 5
    }

    // Visual diagonal direction for the Z (maju-mundur) arrow so it projects cleanly down-left like the diagram
    public static readonly Vector3 VisualDiagonalZDir = new Vector3(-0.62f, -0.62f, -0.48f).normalized;

    private const float ArrowShaftStart = 0.14f;
    private const float ArrowShaftEnd = 0.88f;
    private const float ArrowTipEnd = 1.12f;
    private const float ArrowShaftRadius = 0.024f;
    private const float ArrowHeadRadius = 0.095f;

    private const float ArcRadius = 1.28f;
    private const float ArcStartDeg = 14f;
    private const float ArcEndDeg = 76f;
    private const float ArcTubeRadius = 0.024f;
    private const int ArcSegments = 22;

    private Material gizmoMaterial;
    private Transform rotationArcPivot;

    private Transform centerBoxRoot;
    private Transform arrowXRoot;
    private Transform arrowYRoot;
    private Transform arrowZRoot;
    private Transform arcVisualRoot;

    private readonly Dictionary<HandleType, List<Renderer>> handleRenderers = new Dictionary<HandleType, List<Renderer>>();
    private float currentArcAngleDeg = 0f;
    private HandleType highlightedHandle = HandleType.None;
    private bool isDraggingAny = false;

    public float CurrentArcAngleDeg => currentArcAngleDeg;

    public static CoralTransformGizmo Create()
    {
        GameObject root = new GameObject("CoralTransformGizmo");
        CoralTransformGizmo gizmo = root.AddComponent<CoralTransformGizmo>();
        gizmo.BuildGeometry();
        return gizmo;
    }

    private void BuildGeometry()
    {
        gizmoMaterial = Resources.Load<Material>("CoralGizmoWhiteMat");
        if (gizmoMaterial == null)
        {
            Shader sh = Shader.Find("Custom/URP_GizmoAlwaysOnTop");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            gizmoMaterial = new Material(sh);
            gizmoMaterial.color = Color.white;
        }

        handleRenderers[HandleType.ScaleCenter] = new List<Renderer>();
        handleRenderers[HandleType.MoveX] = new List<Renderer>();
        handleRenderers[HandleType.MoveY] = new List<Renderer>();
        handleRenderers[HandleType.MoveZ] = new List<Renderer>();
        handleRenderers[HandleType.RotateArc] = new List<Renderer>();

        // 1. Center Square / Cube for Size
        centerBoxRoot = new GameObject("Handle_ScaleCenter").transform;
        centerBoxRoot.SetParent(transform, false);
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        DestroyImmediate(cube.GetComponent<Collider>());
        cube.name = "CenterCubeMesh";
        cube.transform.SetParent(centerBoxRoot, false);
        cube.transform.localScale = new Vector3(0.22f, 0.22f, 0.22f);
        RegisterRenderer(HandleType.ScaleCenter, cube.GetComponent<Renderer>());

        // 2. Right Arrow (+X)
        arrowXRoot = BuildArrow("Handle_MoveX", Vector3.right, HandleType.MoveX);

        // 3. Up Arrow (+Y)
        arrowYRoot = BuildArrow("Handle_MoveY", Vector3.up, HandleType.MoveY);

        // 4. Diagonal Forward/Back Arrow (Maju-Mundur Z)
        arrowZRoot = BuildArrow("Handle_MoveZ", VisualDiagonalZDir, HandleType.MoveZ);

        // 5. Rotating Double-Headed Curved Arrow (RotateArc)
        rotationArcPivot = new GameObject("RotationArcPivot").transform;
        rotationArcPivot.SetParent(transform, false);

        arcVisualRoot = BuildCurvedDoubleArrow("Handle_RotateArc", rotationArcPivot, HandleType.RotateArc);

        ApplyHandleVisualStates();
    }

    private Transform BuildArrow(string name, Vector3 dir, HandleType type)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(transform, false);

        Quaternion align = Quaternion.FromToRotation(Vector3.up, dir.normalized);

        // Shaft
        float shaftLen = ArrowShaftEnd - ArrowShaftStart;
        GameObject shaft = CreateMeshChild("Shaft", root.transform, BuildCylinderMesh(ArrowShaftRadius, shaftLen, 10));
        shaft.transform.localRotation = align;
        shaft.transform.localPosition = dir.normalized * (ArrowShaftStart + shaftLen * 0.5f);
        RegisterRenderer(type, shaft.GetComponent<Renderer>());

        // Cone Head
        float headLen = ArrowTipEnd - ArrowShaftEnd;
        GameObject head = CreateMeshChild("ArrowHead", root.transform, BuildConeMesh(ArrowHeadRadius, headLen, 12));
        head.transform.localRotation = align;
        head.transform.localPosition = dir.normalized * ArrowShaftEnd;
        RegisterRenderer(type, head.GetComponent<Renderer>());

        return root.transform;
    }

    private Transform BuildCurvedDoubleArrow(string name, Transform parent, HandleType type)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);

        // Curved tube mesh in XY plane from ArcStartDeg to ArcEndDeg
        GameObject arcTube = CreateMeshChild("ArcTube", root.transform,
            BuildArcTubeMesh(ArcRadius, ArcStartDeg, ArcEndDeg, ArcTubeRadius, ArcSegments, 8));
        RegisterRenderer(type, arcTube.GetComponent<Renderer>());

        // Arrowhead 1 at ArcEndDeg (top end, pointing counter-clockwise)
        float endRad = ArcEndDeg * Mathf.Deg2Rad;
        Vector3 endPos = new Vector3(Mathf.Cos(endRad) * ArcRadius, Mathf.Sin(endRad) * ArcRadius, 0f);
        Vector3 endTangentCCW = new Vector3(-Mathf.Sin(endRad), Mathf.Cos(endRad), 0f).normalized;

        GameObject headTop = CreateMeshChild("ArcHead_Top", root.transform, BuildConeMesh(ArrowHeadRadius * 1.05f, 0.22f, 12));
        headTop.transform.localPosition = endPos - endTangentCCW * 0.04f;
        headTop.transform.localRotation = Quaternion.FromToRotation(Vector3.up, endTangentCCW);
        RegisterRenderer(type, headTop.GetComponent<Renderer>());

        // Arrowhead 2 at ArcStartDeg (right end, pointing clockwise)
        float startRad = ArcStartDeg * Mathf.Deg2Rad;
        Vector3 startPos = new Vector3(Mathf.Cos(startRad) * ArcRadius, Mathf.Sin(startRad) * ArcRadius, 0f);
        Vector3 startTangentCW = new Vector3(Mathf.Sin(startRad), -Mathf.Cos(startRad), 0f).normalized;

        GameObject headRight = CreateMeshChild("ArcHead_Right", root.transform, BuildConeMesh(ArrowHeadRadius * 1.05f, 0.22f, 12));
        headRight.transform.localPosition = startPos - startTangentCW * 0.04f;
        headRight.transform.localRotation = Quaternion.FromToRotation(Vector3.up, startTangentCW);
        RegisterRenderer(type, headRight.GetComponent<Renderer>());

        return root.transform;
    }

    private GameObject CreateMeshChild(string name, Transform parent, Mesh mesh)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        MeshFilter mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = gizmoMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return go;
    }

    private void RegisterRenderer(HandleType type, Renderer r)
    {
        if (r == null) return;
        r.sharedMaterial = gizmoMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        handleRenderers[type].Add(r);
    }

    // ───────────────────────────── Pose, Scale & Visual State ─────────────────────────────

    public void UpdateGizmoPose(Camera cam, Vector3 worldPos, float rotationAngleDeg)
    {
        transform.position = worldPos;
        // Coordinate axes stay world-aligned; only rotationArcPivot rotates with rotationAngleDeg
        transform.rotation = Quaternion.identity;

        currentArcAngleDeg = rotationAngleDeg;
        if (rotationArcPivot != null)
        {
            rotationArcPivot.localRotation = Quaternion.Euler(0f, 0f, currentArcAngleDeg);
        }

        if (cam != null)
        {
            float dist = Vector3.Distance(cam.transform.position, worldPos);
            float fovFactor = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float uniformScale = Mathf.Max(0.20f, dist * fovFactor * 0.36f);
            transform.localScale = Vector3.one * uniformScale;
        }
    }

    public void SetHighlightState(HandleType activeOrHovered, bool isDragging)
    {
        if (highlightedHandle == activeOrHovered && isDraggingAny == isDragging)
            return;

        highlightedHandle = activeOrHovered;
        isDraggingAny = isDragging;
        ApplyHandleVisualStates();
    }

    private void ApplyHandleVisualStates()
    {
        MaterialPropertyBlock mpb = new MaterialPropertyBlock();

        foreach (var kvp in handleRenderers)
        {
            HandleType type = kvp.Key;
            bool isFocused = (type == highlightedHandle);

            // All handles remain strictly White, varying opacity slightly for clear hover/drag feedback
            float alpha = 0.90f;
            if (highlightedHandle != HandleType.None)
            {
                if (isFocused)
                    alpha = 1.0f;
                else if (isDraggingAny)
                    alpha = 0.42f;
                else
                    alpha = 0.78f;
            }

            Color whiteCol = new Color(1f, 1f, 1f, alpha);

            List<Renderer> list = kvp.Value;
            for (int i = 0; i < list.Count; i++)
            {
                Renderer r = list[i];
                if (r == null) continue;
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_BaseColor", whiteCol);
                mpb.SetColor("_Color", whiteCol);
                r.SetPropertyBlock(mpb);
            }
        }

        if (centerBoxRoot != null)
            centerBoxRoot.localScale = (highlightedHandle == HandleType.ScaleCenter) ? Vector3.one * 1.16f : Vector3.one;
        if (arrowXRoot != null)
            arrowXRoot.localScale = (highlightedHandle == HandleType.MoveX) ? Vector3.one * 1.08f : Vector3.one;
        if (arrowYRoot != null)
            arrowYRoot.localScale = (highlightedHandle == HandleType.MoveY) ? Vector3.one * 1.08f : Vector3.one;
        if (arrowZRoot != null)
            arrowZRoot.localScale = (highlightedHandle == HandleType.MoveZ) ? Vector3.one * 1.08f : Vector3.one;
        if (arcVisualRoot != null)
            arcVisualRoot.localScale = (highlightedHandle == HandleType.RotateArc) ? Vector3.one * 1.07f : Vector3.one;
    }

    // ───────────────────────────── Screen-Space Handle Picking ─────────────────────────────

    /// <summary>
    /// Picks which white gizmo handle is under screenPos in 2D projected screen coordinates.
    /// Works reliably even when parts of the Always-On-Top gizmo sit behind 3D rock geometry.
    /// </summary>
    public HandleType PickHandle(Camera cam, Vector2 screenPos)
    {
        if (cam == null || !gameObject.activeInHierarchy) return HandleType.None;

        Vector3 centerScreen3 = cam.WorldToScreenPoint(transform.position);
        if (centerScreen3.z <= 0.01f) return HandleType.None;
        Vector2 center2D = new Vector2(centerScreen3.x, centerScreen3.y);

        float uiScale = Mathf.Max(0.75f, Screen.height / 1080f);
        float boxThreshold = 26f * uiScale;
        float lineThreshold = 22f * uiScale;

        // 1. Center Square (ScaleCenter) has priority right at the origin
        if (Vector2.Distance(screenPos, center2D) <= boxThreshold)
        {
            return HandleType.ScaleCenter;
        }

        float bestDist = lineThreshold;
        HandleType bestHandle = HandleType.None;

        // 2. Coordinate Axes
        CheckSegmentPick(cam, screenPos, transform.TransformPoint(Vector3.right * ArrowShaftStart),
            transform.TransformPoint(Vector3.right * ArrowTipEnd), HandleType.MoveX, ref bestDist, ref bestHandle);

        CheckSegmentPick(cam, screenPos, transform.TransformPoint(Vector3.up * ArrowShaftStart),
            transform.TransformPoint(Vector3.up * ArrowTipEnd), HandleType.MoveY, ref bestDist, ref bestHandle);

        CheckSegmentPick(cam, screenPos, transform.TransformPoint(VisualDiagonalZDir * ArrowShaftStart),
            transform.TransformPoint(VisualDiagonalZDir * ArrowTipEnd), HandleType.MoveZ, ref bestDist, ref bestHandle);

        // 3. Rotating Curved Double-Headed Arrow (sampled along rotated arc)
        if (rotationArcPivot != null)
        {
            const int pickSteps = 14;
            float spanStart = ArcStartDeg - 8f;
            float spanEnd = ArcEndDeg + 8f;
            Vector3 prevWorld = Vector3.zero;

            for (int i = 0; i <= pickSteps; i++)
            {
                float t = (float)i / pickSteps;
                float angRad = Mathf.Lerp(spanStart, spanEnd, t) * Mathf.Deg2Rad;
                Vector3 localPt = new Vector3(Mathf.Cos(angRad) * ArcRadius, Mathf.Sin(angRad) * ArcRadius, 0f);
                Vector3 worldPt = rotationArcPivot.TransformPoint(localPt);

                if (i > 0)
                {
                    CheckSegmentPick(cam, screenPos, prevWorld, worldPt, HandleType.RotateArc, ref bestDist, ref bestHandle);
                }
                prevWorld = worldPt;
            }
        }

        return bestHandle;
    }

    private static void CheckSegmentPick(Camera cam, Vector2 mousePos, Vector3 worldA, Vector3 worldB,
        HandleType candidate, ref float bestDist, ref HandleType bestHandle)
    {
        Vector3 sa = cam.WorldToScreenPoint(worldA);
        Vector3 sb = cam.WorldToScreenPoint(worldB);
        if (sa.z <= 0.01f || sb.z <= 0.01f) return;

        float d = DistancePointToSegment2D(mousePos, new Vector2(sa.x, sa.y), new Vector2(sb.x, sb.y));
        if (d < bestDist)
        {
            bestDist = d;
            bestHandle = candidate;
        }
    }

    private static float DistancePointToSegment2D(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.sqrMagnitude;
        if (lenSq < 0.0001f) return Vector2.Distance(p, a);
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
        Vector2 proj = a + ab * t;
        return Vector2.Distance(p, proj);
    }

    // ───────────────────────────── Procedural Mesh Builders ─────────────────────────────

    private static Mesh BuildCylinderMesh(float radius, float height, int sides)
    {
        Mesh mesh = new Mesh { name = "GizmoCylinder" };
        float halfH = height * 0.5f;
        Vector3[] verts = new Vector3[sides * 2];
        int[] tris = new int[sides * 6];

        for (int i = 0; i < sides; i++)
        {
            float ang = (i / (float)sides) * Mathf.PI * 2f;
            float cx = Mathf.Cos(ang) * radius;
            float cz = Mathf.Sin(ang) * radius;
            verts[i] = new Vector3(cx, -halfH, cz);
            verts[sides + i] = new Vector3(cx, halfH, cz);

            int next = (i + 1) % sides;
            int t = i * 6;
            tris[t + 0] = i;
            tris[t + 1] = sides + i;
            tris[t + 2] = next;

            tris[t + 3] = next;
            tris[t + 4] = sides + i;
            tris[t + 5] = sides + next;
        }

        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildConeMesh(float radius, float height, int sides)
    {
        Mesh mesh = new Mesh { name = "GizmoCone" };
        Vector3[] verts = new Vector3[sides + 2];
        List<int> tris = new List<int>(sides * 6);

        int tipIdx = sides;
        int baseCenterIdx = sides + 1;
        verts[tipIdx] = new Vector3(0f, height, 0f);
        verts[baseCenterIdx] = Vector3.zero;

        for (int i = 0; i < sides; i++)
        {
            float ang = (i / (float)sides) * Mathf.PI * 2f;
            verts[i] = new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
        }

        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides;
            // Side
            tris.Add(i);
            tris.Add(tipIdx);
            tris.Add(next);
            // Base cap
            tris.Add(baseCenterIdx);
            tris.Add(i);
            tris.Add(next);
        }

        mesh.vertices = verts;
        mesh.triangles = tris.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildArcTubeMesh(float arcRadius, float startDeg, float endDeg, float tubeRadius, int arcSteps, int ringSides)
    {
        Mesh mesh = new Mesh { name = "GizmoArcTube" };
        int ringCount = arcSteps + 1;
        Vector3[] verts = new Vector3[ringCount * ringSides];
        List<int> tris = new List<int>(arcSteps * ringSides * 6);

        for (int s = 0; s < ringCount; s++)
        {
            float t = s / (float)arcSteps;
            float ang = Mathf.Lerp(startDeg, endDeg, t) * Mathf.Deg2Rad;

            Vector3 center = new Vector3(Mathf.Cos(ang) * arcRadius, Mathf.Sin(ang) * arcRadius, 0f);
            Vector3 radial = new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f);
            Vector3 binormal = Vector3.forward;

            for (int r = 0; r < ringSides; r++)
            {
                float phi = (r / (float)ringSides) * Mathf.PI * 2f;
                Vector3 offset = (radial * Mathf.Cos(phi) + binormal * Mathf.Sin(phi)) * tubeRadius;
                verts[s * ringSides + r] = center + offset;
            }
        }

        for (int s = 0; s < arcSteps; s++)
        {
            int ringA = s * ringSides;
            int ringB = (s + 1) * ringSides;
            for (int r = 0; r < ringSides; r++)
            {
                int nextR = (r + 1) % ringSides;
                tris.Add(ringA + r);
                tris.Add(ringB + r);
                tris.Add(ringA + nextR);

                tris.Add(ringA + nextR);
                tris.Add(ringB + r);
                tris.Add(ringB + nextR);
            }
        }

        mesh.vertices = verts;
        mesh.triangles = tris.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
