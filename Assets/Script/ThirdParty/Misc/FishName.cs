using UnityEngine;
using TMPro;

public class FishName : MonoBehaviour
{
    [Header("Name")]
    public TextMeshProUGUI nameText;

    public string fishName = "Nemo";

    [Header("Position")]
    public float extraHeight = 0.5f;

    [Header("Size")]
    public float fontSize = 48f;

    private Renderer[] fishRenderers;
    private Camera cam;

    private RectTransform canvasRect;
    private Canvas canvas;

    void Start()
    {
        cam = Camera.main;

        fishRenderers =
            GetComponentsInChildren<Renderer>();

        if (nameText == null)
            return;

        canvas =
            nameText.GetComponentInParent<Canvas>();

        canvasRect =
            canvas.GetComponent<RectTransform>();

        nameText.text = fishName;
        nameText.fontSize = fontSize;

        nameText.enableWordWrapping = false;
        nameText.enableAutoSizing = false;
    }

    void LateUpdate()
    {
        if (nameText == null || cam == null)
            return;

        Bounds bounds = GetFishBounds();

        Vector3 worldPosition = new Vector3(
            bounds.center.x,
            bounds.max.y + extraHeight,
            bounds.center.z
        );

        Vector3 screenPosition =
            cam.WorldToScreenPoint(worldPosition);

        // Cek apakah ikan berada di depan kamera
        Vector3 viewportPosition =
            cam.WorldToViewportPoint(worldPosition);

        if (canvas.renderMode ==
            RenderMode.ScreenSpaceOverlay)
        {
            RectTransformUtility
                .ScreenPointToLocalPointInRectangle(
                    canvasRect,
                    screenPosition,
                    null,
                    out Vector2 localPosition
                );

            nameText.rectTransform.localPosition =
                localPosition;
        }
        else
        {
            RectTransformUtility
                .ScreenPointToLocalPointInRectangle(
                    canvasRect,
                    screenPosition,
                    cam,
                    out Vector2 localPosition
                );

            nameText.rectTransform.localPosition =
                localPosition;
        }

        nameText.gameObject.SetActive(
            viewportPosition.z > 0
        );
    }

    Bounds GetFishBounds()
    {
        if (fishRenderers.Length == 0)
        {
            return new Bounds(
                transform.position,
                Vector3.one
            );
        }

        Bounds bounds =
            fishRenderers[0].bounds;

        for (int i = 1; i < fishRenderers.Length; i++)
        {
            bounds.Encapsulate(
                fishRenderers[i].bounds
            );
        }

        return bounds;
    }
}