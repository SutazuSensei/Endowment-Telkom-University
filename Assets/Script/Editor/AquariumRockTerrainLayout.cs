using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

public static class AquariumRockTerrainLayout
{
    private const string CoralRocksFolder = "Assets/Prefab/Environment/Corals/";

    [MenuItem("Tools/Aquarium/Apply CoralRock & SandBed Layout")]
    public static void ApplyLayout()
    {
        ApplySandBedUndulation();
        ApplyRocksLayout();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[AquariumRockTerrainLayout] Layout applied to active scene.");
    }

    private static void ApplySandBedUndulation()
    {
        GameObject sandBed = GameObject.Find("AquariumSandBed");
        if (sandBed == null)
        {
            Debug.LogWarning("[AquariumRockTerrainLayout] AquariumSandBed not found in active scene.");
            return;
        }

        MeshFilter mf = sandBed.GetComponent<MeshFilter>();
        if (mf == null)
        {
            Debug.LogWarning("[AquariumRockTerrainLayout] AquariumSandBed has no MeshFilter.");
            return;
        }

        // Create a subdivided grid mesh in local space (keeping existing bounds & UVs)
        Bounds b = mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, new Vector3(10f, 0f, 10f));
        float width = Mathf.Max(b.size.x, 10f);
        float depth = Mathf.Max(b.size.z, 10f);

        int resX = 64;
        int resZ = 64;

        Mesh mesh = new Mesh();
        mesh.name = "AquariumSandBed_Undulating";

        Vector3[] verts = new Vector3[(resX + 1) * (resZ + 1)];
        Vector2[] uvs = new Vector2[verts.Length];
        int[] tris = new int[resX * resZ * 6];

        for (int z = 0; z <= resZ; z++)
        {
            float vz = (float)z / resZ; // 0 (front) to 1 (back)
            float posZ = (vz - 0.5f) * depth + b.center.z;

            for (int x = 0; x <= resX; x++)
            {
                float vx = (float)x / resX; // 0 (left) to 1 (right)
                float posX = (vx - 0.5f) * width + b.center.x;

                // Bowl/ridge profile: higher at back and sides, lower valley in center-front
                float edgeX = Mathf.Pow(Mathf.Abs(vx - 0.5f) * 2f, 2f);
                float backSlope = Mathf.Pow(vz, 1.6f);
                float noise = Mathf.PerlinNoise(vx * 3.5f + 1.2f, vz * 3.5f + 2.7f) * 0.45f
                            + Mathf.PerlinNoise(vx * 8.0f, vz * 8.0f) * 0.15f;

                float height = (backSlope * 1.4f + edgeX * 0.9f) * 0.8f + noise - 0.25f;

                int idx = z * (resX + 1) + x;
                verts[idx] = new Vector3(posX, b.center.y + height, posZ);
                uvs[idx] = new Vector2(vx, vz);
            }
        }

        int t = 0;
        for (int z = 0; z < resZ; z++)
        {
            for (int x = 0; x < resX; x++)
            {
                int i0 = z * (resX + 1) + x;
                int i1 = i0 + 1;
                int i2 = i0 + (resX + 1);
                int i3 = i2 + 1;

                tris[t++] = i0;
                tris[t++] = i2;
                tris[t++] = i1;

                tris[t++] = i1;
                tris[t++] = i2;
                tris[t++] = i3;
            }
        }

        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        Undo.RecordObject(mf, "Update AquariumSandBed Mesh");
        mf.sharedMesh = mesh;
    }

    private static void ApplyRocksLayout()
    {
        GameObject rocksGroup = GameObject.Find("RocksGroup");
        if (rocksGroup == null)
        {
            rocksGroup = new GameObject("RocksGroup");
            Undo.RegisterCreatedObjectUndo(rocksGroup, "Create RocksGroup");
        }

        // Adjust existing 6 rocks to match reference image ridges
        SetRockTransform("Rock_LeftMain",   new Vector3(-4.2f, 0.3f,  0.5f), new Vector3(0f, 25f, 0f),  new Vector3(1.6f, 1.1f, 1.4f));
        SetRockTransform("Rock_LeftCenter", new Vector3(-2.6f, 0.2f,  2.4f), new Vector3(0f, -15f, 0f), new Vector3(1.2f, 1.0f, 1.1f));
        SetRockTransform("Rock_LeftFore",   new Vector3(-3.8f, 0.0f, -2.5f), new Vector3(0f, 40f, 0f),  new Vector3(1.1f, 0.6f, 1.0f));
        SetRockTransform("Rock_LeftDeep",   new Vector3(-1.4f, 0.9f,  5.2f), new Vector3(0f, 10f, 0f),  new Vector3(1.8f, 1.8f, 1.5f));
        SetRockTransform("Rock_RightOuter", new Vector3( 4.4f, 0.4f,  0.2f), new Vector3(0f, -35f, 0f), new Vector3(1.5f, 1.2f, 1.3f));
        SetRockTransform("Rock_RightBack",  new Vector3( 2.8f, 0.8f,  4.8f), new Vector3(0f, 20f, 0f),  new Vector3(1.7f, 1.4f, 1.4f));

        // Add extra foreground & midground stepping rocks (like the reference image)
        SpawnRockIfMissing(rocksGroup.transform, "CoralRock_ForeLeft",   "CoralRock3.prefab", new Vector3(-1.8f, -0.15f, -3.4f), new Vector3(0f, 15f, 0f),  new Vector3(1.2f, 0.5f, 1.0f));
        SpawnRockIfMissing(rocksGroup.transform, "CoralRock_ForeRight",  "CoralRock2.prefab", new Vector3( 2.6f, -0.10f, -3.2f), new Vector3(0f, -25f, 0f), new Vector3(1.3f, 0.55f, 1.1f));
        SpawnRockIfMissing(rocksGroup.transform, "CoralRock_MidStep1",   "CoralRock4.prefab", new Vector3(-0.3f, -0.05f, -0.8f), new Vector3(0f, 50f, 0f),  new Vector3(0.65f, 0.35f, 0.6f));
        SpawnRockIfMissing(rocksGroup.transform, "CoralRock_MidStep2",   "CoralRock1.prefab", new Vector3( 1.1f,  0.0f,  -0.3f), new Vector3(0f, -40f, 0f), new Vector3(0.85f, 0.4f, 0.75f));
        SpawnRockIfMissing(rocksGroup.transform, "CoralRock_BackCenter", "CoralRock1.prefab", new Vector3( 0.6f,  0.75f,  4.6f), new Vector3(0f, 5f, 0f),   new Vector3(1.4f, 1.1f, 1.2f));
    }

    private static void SetRockTransform(string name, Vector3 pos, Vector3 euler, Vector3 scale)
    {
        GameObject go = GameObject.Find(name);
        if (go == null) return;
        Undo.RecordObject(go.transform, "Adjust Rock Transform");
        go.transform.localPosition = pos;
        go.transform.localEulerAngles = euler;
        go.transform.localScale = scale;
    }

    private static void SpawnRockIfMissing(Transform parent, string name, string prefabName, Vector3 pos, Vector3 euler, Vector3 scale)
    {
        if (GameObject.Find(name) != null) return;
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CoralRocksFolder + prefabName);
        if (prefab == null) return;

        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        instance.name = name;
        instance.transform.localPosition = pos;
        instance.transform.localEulerAngles = euler;
        instance.transform.localScale = scale;
        Undo.RegisterCreatedObjectUndo(instance, "Spawn CoralRock");
    }
}
