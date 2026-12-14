using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Attached to every player-placed coral in the Aquarium scene.
/// Stores its persistent instance metadata and manages click colliders & highlight state.
/// </summary>
public class PlacedCoralInstance : MonoBehaviour
{
    public string instanceId;
    public string coralId;
    public string displayName;
    public int purchasePrice;

    private readonly List<Collider> managedColliders = new List<Collider>();
    private Renderer[] cachedRenderers;
    private Color[] originalBaseColors;

    public void Initialize(string instanceId, string coralId, string displayName, int purchasePrice)
    {
        this.instanceId = instanceId;
        this.coralId = coralId;
        this.displayName = displayName;
        this.purchasePrice = purchasePrice;

        EnsureClickColliders();
        CacheRenderers();
    }

    public void EnsureClickColliders()
    {
        managedColliders.Clear();
        Collider[] existing = GetComponentsInChildren<Collider>(true);
        if (existing != null && existing.Length > 0)
        {
            managedColliders.AddRange(existing);
            return;
        }

        MeshFilter[] meshFilters = GetComponentsInChildren<MeshFilter>(true);
        if (meshFilters != null && meshFilters.Length > 0)
        {
            foreach (var mf in meshFilters)
            {
                if (mf == null || mf.sharedMesh == null) continue;
                BoxCollider box = mf.gameObject.AddComponent<BoxCollider>();
                Bounds b = mf.sharedMesh.bounds;
                box.center = b.center;
                // Ensure thin meshes like Seaweed have a comfortable click thickness
                box.size = new Vector3(
                    Mathf.Max(b.size.x, 0.25f),
                    Mathf.Max(b.size.y, 0.25f),
                    Mathf.Max(b.size.z, 0.25f));
                managedColliders.Add(box);
            }
        }

        if (managedColliders.Count == 0)
        {
            BoxCollider fallback = gameObject.AddComponent<BoxCollider>();
            fallback.size = new Vector3(0.5f, 0.5f, 0.5f);
            managedColliders.Add(fallback);
        }
    }

    public void SetCollidersEnabled(bool enabledState)
    {
        for (int i = 0; i < managedColliders.Count; i++)
        {
            if (managedColliders[i] != null)
            {
                managedColliders[i].enabled = enabledState;
            }
        }
    }

    private void CacheRenderers()
    {
        cachedRenderers = GetComponentsInChildren<Renderer>(true);
        if (cachedRenderers == null) return;
        originalBaseColors = new Color[cachedRenderers.Length];
        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            Renderer r = cachedRenderers[i];
            if (r != null && r.sharedMaterial != null)
            {
                if (r.sharedMaterial.HasProperty("_BaseColor"))
                    originalBaseColors[i] = r.sharedMaterial.GetColor("_BaseColor");
                else if (r.sharedMaterial.HasProperty("_Color"))
                    originalBaseColors[i] = r.sharedMaterial.GetColor("_Color");
                else
                    originalBaseColors[i] = Color.white;
            }
            else
            {
                originalBaseColors[i] = Color.white;
            }
        }
    }

    public void SetSelectedHighlight(bool highlighted)
    {
        if (cachedRenderers == null) CacheRenderers();
        if (cachedRenderers == null) return;

        MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            Renderer r = cachedRenderers[i];
            if (r == null) continue;

            r.GetPropertyBlock(mpb);
            if (highlighted)
            {
                Color baseCol = (originalBaseColors != null && i < originalBaseColors.Length) ? originalBaseColors[i] : Color.white;
                Color boosted = Color.Lerp(baseCol, new Color(0.45f, 1f, 0.95f, 1f), 0.38f);
                mpb.SetColor("_BaseColor", boosted);
                mpb.SetColor("_Color", boosted);
            }
            else
            {
                mpb.Clear();
            }
            r.SetPropertyBlock(mpb);
        }
    }

    public int CalculateRefundAmount(float ratio = 0.8f)
    {
        return Mathf.Max(0, Mathf.RoundToInt(purchasePrice * ratio));
    }
}
