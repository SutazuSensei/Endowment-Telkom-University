using UnityEngine;
using System.Collections;

public class CameraZoomTransition : MonoBehaviour
{
    [Header("Target Camera")]
    [SerializeField] private Camera targetCamera;

    [Header("Zoom Out Target")]
    [SerializeField] private float targetSize = 129f;
    [SerializeField] private float targetY = 120f;

    [Header("Transition")]
    [SerializeField] private float duration = 1.5f;
    [SerializeField] private AnimationCurve curve =
        AnimationCurve.EaseInOut(0, 0, 1, 1);

    [Header("Full 3D Perspective Mode")]
    [SerializeField] public bool use3DPerspectiveMode = false;
    [SerializeField] public Vector3 zoomOutPos3D = new Vector3(-3.85f, 0.12f, -3.35f);
    [SerializeField] public Vector3 zoomOutRotEuler3D = new Vector3(14.5f, 48.5f, 0f);
    [SerializeField] public float zoomOutFov3D = 76f;

    // Posisi dan ukuran awal
    private float startSize;
    private float startY;
    private Vector3 startPos3D;
    private Quaternion startRot3D;
    private float startFov3D;

    private Coroutine transitionCoroutine;

    void Start()
    {
        if (targetCamera == null)
            targetCamera = GetComponent<Camera>();
        if (targetCamera == null)
            targetCamera = Camera.main;
        if (targetCamera == null) return;

        // Simpan posisi awal
        startSize = targetCamera.orthographicSize;
        startY = targetCamera.transform.position.y;
        startPos3D = targetCamera.transform.position;
        startRot3D = targetCamera.transform.rotation;
        startFov3D = targetCamera.fieldOfView;
    }

    // BUTTON 1
    // Zoom keluar + kamera naik
    public void TransitionOut()
    {
        if (targetCamera == null) targetCamera = GetComponent<Camera>() ?? Camera.main;
        if (targetCamera == null) return;

        if (use3DPerspectiveMode || !targetCamera.orthographic)
        {
            StartTransition3D(zoomOutPos3D, Quaternion.Euler(zoomOutRotEuler3D), zoomOutFov3D);
            return;
        }

        StartTransition(
            targetSize,
            targetY
        );
    }

    // BUTTON 2
    // Kembali ke kondisi awal
    public void TransitionBack()
    {
        if (targetCamera == null) targetCamera = GetComponent<Camera>() ?? Camera.main;
        if (targetCamera == null) return;

        if (use3DPerspectiveMode || !targetCamera.orthographic)
        {
            StartTransition3D(startPos3D, startRot3D, startFov3D);
            return;
        }

        StartTransition(
            startSize,
            startY
        );
    }

    private void StartTransition3D(Vector3 destPos, Quaternion destRot, float destFov)
    {
        if (transitionCoroutine != null)
            StopCoroutine(transitionCoroutine);

        transitionCoroutine = StartCoroutine(Transition3DRoutine(destPos, destRot, destFov));
    }

    private IEnumerator Transition3DRoutine(Vector3 destPos, Quaternion destRot, float destFov)
    {
        float elapsed = 0f;
        Vector3 initPos = targetCamera.transform.position;
        Quaternion initRot = targetCamera.transform.rotation;
        float initFov = targetCamera.fieldOfView;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float smoothT = curve.Evaluate(Mathf.Clamp01(elapsed / duration));
            targetCamera.transform.position = Vector3.Lerp(initPos, destPos, smoothT);
            targetCamera.transform.rotation = Quaternion.Slerp(initRot, destRot, smoothT);
            targetCamera.fieldOfView = Mathf.Lerp(initFov, destFov, smoothT);
            yield return null;
        }

        targetCamera.transform.position = destPos;
        targetCamera.transform.rotation = destRot;
        targetCamera.fieldOfView = destFov;
        transitionCoroutine = null;
    }

    private void StartTransition(float destinationSize, float destinationY)
    {
        if (transitionCoroutine != null)
            StopCoroutine(transitionCoroutine);

        transitionCoroutine = StartCoroutine(
            Transition(destinationSize, destinationY)
        );
    }

    private IEnumerator Transition(float destinationSize, float destinationY)
    {
        float elapsed = 0f;

        // Ambil kondisi kamera SAAT transisi dimulai
        float currentSize = targetCamera.orthographicSize;
        float currentY = targetCamera.transform.position.y;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;

            float t = Mathf.Clamp01(elapsed / duration);

            // Smooth transition
            float smoothT = curve.Evaluate(t);

            // Orthographic Size
            targetCamera.orthographicSize = Mathf.Lerp(
                currentSize,
                destinationSize,
                smoothT
            );

            // Posisi Y
            Vector3 position = targetCamera.transform.position;

            position.y = Mathf.Lerp(
                currentY,
                destinationY,
                smoothT
            );

            targetCamera.transform.position = position;

            yield return null;
        }

        // Pastikan tepat di posisi tujuan
        targetCamera.orthographicSize = destinationSize;

        Vector3 finalPosition = targetCamera.transform.position;
        finalPosition.y = destinationY;

        targetCamera.transform.position = finalPosition;

        transitionCoroutine = null;
    }
}