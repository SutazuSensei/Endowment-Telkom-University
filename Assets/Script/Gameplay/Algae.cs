using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

public class Algae : MonoBehaviour, IPointerDownHandler
{
    [Header("Reward Settings")]
    public int minReward = 100;
    public int maxReward = 200;

    [Header("Collect VFX & Shader Feedback")]
    [SerializeField] private int burstParticleCount = 12;
    [SerializeField] private float collectDuration = 0.30f;

    private static readonly int FlashAmountID = Shader.PropertyToID("_FlashAmount");
    private static readonly int FlashColorID = Shader.PropertyToID("_FlashColor");
    private static readonly int DissolveProgressID = Shader.PropertyToID("_DissolveProgress");

    private static Sprite cachedGlowSprite;
    private static Sprite cachedStarSprite;
    private static Sprite cachedRingSprite;

    private int rewardAmount;
    private AlgaeSpawner spawner;
    private bool isCleaned = false;
    private Image algaeImage;
    private Material runtimeMaterial;
    private bool is3DWorldAlgae = false;
    private RectTransform uiVfxArea;
    private float swayPhase;
    private Quaternion base3DRotation;

    public void Setup(AlgaeSpawner spawnerRef)
    {
        spawner = spawnerRef;
        is3DWorldAlgae = false;
    }

    public void Setup3D(AlgaeSpawner spawnerRef, RectTransform uiArea)
    {
        spawner = spawnerRef;
        uiVfxArea = uiArea;
        is3DWorldAlgae = true;
        swayPhase = Random.Range(0f, 100f);
        base3DRotation = transform.localRotation;
    }

    private void Awake()
    {
        algaeImage = GetComponent<Image>();
    }

    private void Start()
    {
        rewardAmount = Random.Range(minReward, maxReward + 1);
    }

    private void Update()
    {
        if (!is3DWorldAlgae || isCleaned) return;

        float sx = Mathf.Sin(Time.time * 1.35f + swayPhase) * 5.5f;
        float sz = Mathf.Cos(Time.time * 1.10f + swayPhase) * 4.5f;
        transform.localRotation = base3DRotation * Quaternion.Euler(sx, 0f, sz);
    }

    private void OnDestroy()
    {
        if (runtimeMaterial != null)
        {
            Destroy(runtimeMaterial);
            runtimeMaterial = null;
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left)
        {
            CleanUp();
        }
    }

    private void CleanUp()
    {
        if (isCleaned) return;
        isCleaned = true;

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayClearAlgae();
        }

        GiveReward();

        if (spawner != null)
        {
            spawner.OnAlgaeCleaned(this.gameObject);
        }

        if (algaeImage != null)
        {
            algaeImage.raycastTarget = false;
        }

        if (is3DWorldAlgae)
        {
            foreach (Collider c in GetComponentsInChildren<Collider>(true))
            {
                c.enabled = false;
            }
            SpawnCollectVFX3D();
            if (gameObject.activeInHierarchy)
            {
                StartCoroutine(PlayCollect3DRoutine());
            }
            else
            {
                Destroy(gameObject);
            }
            return;
        }

        SpawnCollectVFX();

        if (gameObject.activeInHierarchy)
        {
            StartCoroutine(PlayCollectShaderRoutine());
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private IEnumerator PlayCollect3DRoutine()
    {
        Vector3 startScale = transform.localScale;
        float punchTime = 0.09f;
        float t = 0f;
        while (t < punchTime)
        {
            t += Time.deltaTime;
            float ease = Mathf.Sin(Mathf.Clamp01(t / punchTime) * Mathf.PI * 0.5f);
            transform.localScale = Vector3.Lerp(startScale, startScale * 1.28f, ease);
            yield return null;
        }

        float shrinkTime = 0.20f;
        t = 0f;
        while (t < shrinkTime)
        {
            t += Time.deltaTime;
            float smooth = Mathf.Clamp01(t / shrinkTime);
            transform.localScale = Vector3.Lerp(startScale * 1.28f, Vector3.zero, smooth * smooth);
            yield return null;
        }

        Destroy(gameObject);
    }

    private void SpawnCollectVFX3D()
    {
        Transform vfxParent = uiVfxArea != null ? uiVfxArea : (spawner != null && spawner.spawnArea != null ? spawner.spawnArea : null);
        if (vfxParent == null)
        {
            Canvas c = FindFirstObjectByType<Canvas>();
            if (c != null) vfxParent = c.transform;
        }
        if (vfxParent == null) return;

        RectTransform parentRect = vfxParent as RectTransform;
        Camera mainCam = Camera.main;
        Vector2 localPos = Vector2.zero;
        if (mainCam != null && parentRect != null)
        {
            Vector3 screenPt = mainCam.WorldToScreenPoint(transform.position + Vector3.up * 0.24f);
            Canvas parentCanvas = parentRect.GetComponentInParent<Canvas>();
            Camera uiCam = (parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay) ? parentCanvas.worldCamera : null;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, screenPt, uiCam, out localPos);
        }

        GameObject hostObj = new GameObject("AlgaeCollectVFX", typeof(RectTransform));
        hostObj.transform.SetParent(vfxParent, false);
        RectTransform hostRect = hostObj.GetComponent<RectTransform>();
        hostRect.anchorMin = new Vector2(0.5f, 0.5f);
        hostRect.anchorMax = new Vector2(0.5f, 0.5f);
        hostRect.pivot = new Vector2(0.5f, 0.5f);
        hostRect.anchoredPosition = localPos;
        hostRect.sizeDelta = new Vector2(10f, 10f);
        hostObj.transform.SetAsLastSibling();

        AlgaeCollectVFXRunner runner = hostObj.AddComponent<AlgaeCollectVFXRunner>();
        runner.Play(
            rewardAmount,
            burstParticleCount,
            GetOrCreateGlowSprite(),
            GetOrCreateStarSprite(),
            GetOrCreateRingSprite());
    }

    private void GiveReward()
    {
        if (PointsHandler.Instance != null)
        {
            PointsHandler.Instance.AddPoints(rewardAmount);
        }

        Debug.Log($"something something reward +{rewardAmount} koin!");
    }

    private IEnumerator PlayCollectShaderRoutine()
    {
        if (algaeImage != null && algaeImage.material != null)
        {
            runtimeMaterial = new Material(algaeImage.material);
            algaeImage.material = runtimeMaterial;
            if (runtimeMaterial.HasProperty(FlashColorID))
            {
                runtimeMaterial.SetColor(FlashColorID, new Color(0.55f, 1.0f, 0.78f, 1f));
            }
        }

        Vector3 startScale = transform.localScale;
        float punchTime = 0.08f;
        float t = 0f;

        while (t < punchTime)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / punchTime);
            float ease = Mathf.Sin(p * Mathf.PI * 0.5f);
            transform.localScale = new Vector3(
                startScale.x * Mathf.Lerp(1f, 1.18f, ease),
                startScale.y * Mathf.Lerp(1f, 1.24f, ease),
                1f);

            if (runtimeMaterial != null && runtimeMaterial.HasProperty(FlashAmountID))
            {
                runtimeMaterial.SetFloat(FlashAmountID, ease);
            }
            yield return null;
        }

        float dissolveTime = Mathf.Max(0.14f, collectDuration - punchTime);
        t = 0f;
        while (t < dissolveTime)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / dissolveTime);
            float smooth = p * p * (3f - 2f * p);

            transform.localScale = new Vector3(
                startScale.x * Mathf.Lerp(1.18f, 0.82f, smooth),
                startScale.y * Mathf.Lerp(1.24f, 1.32f, smooth),
                1f);

            if (runtimeMaterial != null)
            {
                if (runtimeMaterial.HasProperty(DissolveProgressID))
                    runtimeMaterial.SetFloat(DissolveProgressID, smooth);
                if (runtimeMaterial.HasProperty(FlashAmountID))
                    runtimeMaterial.SetFloat(FlashAmountID, Mathf.Lerp(1f, 0.35f, smooth));
            }
            else if (algaeImage != null)
            {
                Color c = algaeImage.color;
                c.a = 1f - smooth;
                algaeImage.color = c;
            }
            yield return null;
        }

        Destroy(gameObject);
    }

    private void SpawnCollectVFX()
    {
        Transform vfxParent = transform.parent != null ? transform.parent : transform;
        RectTransform rt = GetComponent<RectTransform>();
        Vector2 originAnchored = Vector2.zero;

        if (rt != null)
        {
            Vector2 visualCenterOffset = new Vector2(0f, rt.rect.height * (0.52f - rt.pivot.y));
            originAnchored = rt.anchoredPosition + visualCenterOffset;
        }

        GameObject hostObj = new GameObject("AlgaeCollectVFX", typeof(RectTransform));
        hostObj.transform.SetParent(vfxParent, false);
        RectTransform hostRect = hostObj.GetComponent<RectTransform>();
        hostRect.anchorMin = rt != null ? rt.anchorMin : new Vector2(0.5f, 0.5f);
        hostRect.anchorMax = rt != null ? rt.anchorMax : new Vector2(0.5f, 0.5f);
        hostRect.pivot = new Vector2(0.5f, 0.5f);
        hostRect.anchoredPosition = originAnchored;
        hostRect.sizeDelta = new Vector2(10f, 10f);
        hostObj.transform.SetAsLastSibling();

        AlgaeCollectVFXRunner runner = hostObj.AddComponent<AlgaeCollectVFXRunner>();
        runner.Play(
            rewardAmount,
            burstParticleCount,
            GetOrCreateGlowSprite(),
            GetOrCreateStarSprite(),
            GetOrCreateRingSprite());
    }

    private static Sprite GetOrCreateGlowSprite()
    {
        if (cachedGlowSprite != null) return cachedGlowSprite;
        const int s = 32;
        Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c)) / c;
                float a = Mathf.Clamp01(1f - d);
                a = a * a;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        cachedGlowSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
        return cachedGlowSprite;
    }

    private static Sprite GetOrCreateStarSprite()
    {
        if (cachedStarSprite != null) return cachedStarSprite;
        const int s = 32;
        Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float dx = Mathf.Abs(x - c) / c;
                float dy = Mathf.Abs(y - c) / c;
                float cross = Mathf.Clamp01(1f - Mathf.Min(dx * 3.8f + dy * 0.9f, dy * 3.8f + dx * 0.9f));
                float core = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) * 1.4f);
                float a = Mathf.Clamp01(Mathf.Max(cross, core));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        cachedStarSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
        return cachedStarSprite;
    }

    private static Sprite GetOrCreateRingSprite()
    {
        if (cachedRingSprite != null) return cachedRingSprite;
        const int s = 64;
        Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float r = Vector2.Distance(new Vector2(x, y), new Vector2(c, c)) / c;
                float band = Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.10f, 2f));
                if (r > 0.98f) band = 0f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(band)));
            }
        }
        tex.Apply();
        cachedRingSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
        return cachedRingSprite;
    }
}

public class AlgaeCollectVFXRunner : MonoBehaviour
{
    private struct BurstParticle
    {
        public RectTransform rect;
        public Image img;
        public Vector2 velocity;
        public float lifetime;
        public float maxLife;
        public float startScale;
        public Color baseColor;
        public float spinSpeed;
    }

    private readonly List<BurstParticle> particles = new List<BurstParticle>();
    private RectTransform ringRect;
    private Image ringImg;
    private RectTransform popupRect;
    private TextMeshProUGUI popupText;

    public void Play(int rewardAmount, int count, Sprite glowSprite, Sprite starSprite, Sprite ringSprite)
    {
        // 1. Expanding aqua ripple ring
        GameObject ringObj = new GameObject("RingPulse", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        ringObj.transform.SetParent(transform, false);
        ringRect = ringObj.GetComponent<RectTransform>();
        ringRect.sizeDelta = new Vector2(180f, 180f);
        ringRect.localScale = Vector3.one * 0.25f;
        ringImg = ringObj.GetComponent<Image>();
        ringImg.sprite = ringSprite;
        ringImg.color = new Color(0.45f, 1f, 0.80f, 0.90f);
        ringImg.raycastTarget = false;

        // 2. Burst bubbles & mint/gold star sparkles
        for (int i = 0; i < count; i++)
        {
            bool isStar = (i % 2 == 0);
            GameObject pObj = new GameObject(isStar ? "Sparkle" : "Bubble", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            pObj.transform.SetParent(transform, false);
            RectTransform pRect = pObj.GetComponent<RectTransform>();
            float sz = isStar ? Random.Range(24f, 38f) : Random.Range(14f, 26f);
            pRect.sizeDelta = new Vector2(sz, sz);
            pRect.anchoredPosition = new Vector2(Random.Range(-32f, 32f), Random.Range(-38f, 28f));

            Image pImg = pObj.GetComponent<Image>();
            pImg.sprite = isStar ? starSprite : glowSprite;
            pImg.raycastTarget = false;

            Color col = (i % 3 == 0)
                ? new Color(1.0f, 0.90f, 0.35f, 0.95f)
                : (isStar ? new Color(0.45f, 1.0f, 0.82f, 0.95f) : new Color(0.55f, 0.92f, 1.0f, 0.88f));
            pImg.color = col;

            float angle = (Mathf.PI * 2f * i / Mathf.Max(1, count)) + Random.Range(-0.28f, 0.28f);
            float speed = Random.Range(120f, 240f);
            particles.Add(new BurstParticle
            {
                rect = pRect,
                img = pImg,
                velocity = new Vector2(Mathf.Cos(angle) * speed, Mathf.Abs(Mathf.Sin(angle)) * speed + Random.Range(60f, 120f)),
                lifetime = 0f,
                maxLife = Random.Range(0.45f, 0.72f),
                startScale = Random.Range(0.85f, 1.25f),
                baseColor = col,
                spinSpeed = isStar ? Random.Range(-180f, 180f) : 0f
            });
        }

        // 3. Floating +{rewardAmount} coin popup
        GameObject popObj = new GameObject("RewardPopup", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        popObj.transform.SetParent(transform, false);
        popupRect = popObj.GetComponent<RectTransform>();
        popupRect.sizeDelta = new Vector2(220f, 64f);
        popupRect.anchoredPosition = new Vector2(0f, 18f);

        popupText = popObj.GetComponent<TextMeshProUGUI>();
        if (PointsHandler.Instance != null && PointsHandler.Instance.pointText != null && PointsHandler.Instance.pointText.font != null)
        {
            popupText.font = PointsHandler.Instance.pointText.font;
        }
        popupText.text = $"+{rewardAmount}";
        popupText.fontSize = 36f;
        popupText.fontStyle = FontStyles.Bold;
        popupText.alignment = TextAlignmentOptions.Center;
        popupText.color = new Color(1f, 0.89f, 0.30f, 1f);
        popupText.outlineWidth = 0.22f;
        popupText.outlineColor = new Color32(18, 48, 42, 240);
        popupText.raycastTarget = false;

        StartCoroutine(AnimateRoutine());
    }

    private IEnumerator AnimateRoutine()
    {
        float totalDur = 0.78f;
        float elapsed = 0f;

        while (elapsed < totalDur)
        {
            float dt = Time.deltaTime;
            elapsed += dt;

            if (ringRect != null && ringImg != null)
            {
                float rp = Mathf.Clamp01(elapsed / 0.38f);
                float rEase = 1f - Mathf.Pow(1f - rp, 2.5f);
                ringRect.localScale = Vector3.one * Mathf.Lerp(0.25f, 1.45f, rEase);
                Color rc = ringImg.color;
                rc.a = Mathf.Lerp(0.88f, 0f, rp);
                ringImg.color = rc;
            }

            for (int i = 0; i < particles.Count; i++)
            {
                BurstParticle p = particles[i];
                if (p.rect == null) continue;
                p.lifetime += dt;
                float norm = Mathf.Clamp01(p.lifetime / p.maxLife);
                p.velocity = Vector2.Lerp(p.velocity, new Vector2(0f, 130f), dt * 3.5f);
                p.rect.anchoredPosition += p.velocity * dt;
                p.rect.Rotate(0f, 0f, p.spinSpeed * dt);
                float sc = p.startScale * (1f - norm * 0.65f);
                p.rect.localScale = new Vector3(sc, sc, 1f);

                Color c = p.baseColor;
                c.a = p.baseColor.a * (1f - norm * norm);
                p.img.color = c;
                particles[i] = p;
            }

            if (popupRect != null && popupText != null)
            {
                float pp = Mathf.Clamp01(elapsed / 0.74f);
                float floatY = Mathf.Lerp(18f, 96f, 1f - Mathf.Pow(1f - pp, 2f));
                popupRect.anchoredPosition = new Vector2(0f, floatY);
                float scalePop = elapsed < 0.12f
                    ? Mathf.Lerp(0.65f, 1.18f, elapsed / 0.12f)
                    : Mathf.Lerp(1.18f, 0.96f, Mathf.Clamp01((elapsed - 0.12f) / 0.25f));
                popupRect.localScale = new Vector3(scalePop, scalePop, 1f);

                Color tc = popupText.color;
                tc.a = pp < 0.55f ? 1f : Mathf.Clamp01(1f - (pp - 0.55f) / 0.45f);
                popupText.color = tc;
            }

            yield return null;
        }

        Destroy(gameObject);
    }
}
