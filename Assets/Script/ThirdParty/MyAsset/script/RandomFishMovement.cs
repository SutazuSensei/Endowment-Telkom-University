using UnityEngine;

public class RandomFishMovement : MonoBehaviour
{
    [Header("Fish Movement")]
    public float minSpeed = 1f;
    public float maxSpeed = 2.5f;

    [Header("Turning")]
    public float minDirectionTime = 1.5f;
    public float maxDirectionTime = 4f;
    public float turnSpeed = 2f;

    [Header("Random Movement")]
    public float verticalMovement = 0.4f;
    public float verticalFrequency = 1.5f;

    [Header("Pause")]
    public float minPause = 0.3f;
    public float maxPause = 1.5f;
    [Range(0f, 1f)]
    public float pauseChance = 0.25f;

    [Header("Boundary")]
    public BoxCollider movementArea;

    [Header("Fish Animation")]
    public Animator animator;

    private Vector3 direction;
    private Vector3 targetDirection;

    private float currentSpeed;
    private float directionTimer;
    private float pauseTimer;

    private float verticalOffset;

    private Renderer fishRenderer;

    void Start()
    {
        if (animator == null)
            animator = GetComponent<Animator>();

        if (animator != null)
            animator.enabled = true;

        fishRenderer = GetComponentInChildren<Renderer>();

        currentSpeed = Random.Range(
            minSpeed,
            maxSpeed
        );

        verticalOffset = Random.Range(0f, 100f);

        ChangeDirection();
    }

    void Update()
    {
        if (pauseTimer > 0f)
        {
            pauseTimer -= Time.deltaTime;
            return;
        }

        directionTimer -= Time.deltaTime;

        if (directionTimer <= 0f)
        {
            ChangeDirection();

            if (Random.value < pauseChance)
            {
                pauseTimer = Random.Range(
                    minPause,
                    maxPause
                );
            }
        }

        UpdateDirection();
        MoveFish();
        KeepInsideCube();
    }

    // =========================
    // RANDOM DIRECTION
    // =========================

    void ChangeDirection()
    {
        targetDirection =
            Random.insideUnitSphere.normalized;

        currentSpeed = Random.Range(
            minSpeed,
            maxSpeed
        );

        directionTimer = Random.Range(
            minDirectionTime,
            maxDirectionTime
        );
    }

    // =========================
    // DIRECTION
    // =========================

    void UpdateDirection()
    {
        direction = Vector3.Slerp(
            direction,
            targetDirection,
            turnSpeed * Time.deltaTime
        );

        direction.Normalize();

        // Naik turun kecil
        float wave = Mathf.Sin(
            Time.time * verticalFrequency +
            verticalOffset
        );

        direction += Vector3.up *
                     wave *
                     verticalMovement *
                     Time.deltaTime;

        direction.Normalize();
    }

    // =========================
    // MOVE
    // =========================

    void MoveFish()
    {
        transform.position +=
            direction *
            currentSpeed *
            Time.deltaTime;

        // Rotasi mengikuti arah gerak
        if (direction.sqrMagnitude > 0.001f)
        {
            Quaternion targetRotation =
                Quaternion.LookRotation(
                    direction,
                    Vector3.up
                );

            transform.rotation =
                Quaternion.Slerp(
                    transform.rotation,
                    targetRotation,
                    turnSpeed *
                    Time.deltaTime
                );
        }
    }

    // =========================
    // KEEP INSIDE CUBE
    // =========================

    void KeepInsideCube()
    {
        if (movementArea == null)
            return;

        Bounds areaBounds =
            movementArea.bounds;

        Bounds fishBounds =
            fishRenderer != null
                ? fishRenderer.bounds
                : new Bounds(
                    transform.position,
                    Vector3.zero
                );

        Vector3 position =
            transform.position;

        // Kiri
        if (fishBounds.min.x < areaBounds.min.x)
        {
            position.x +=
                areaBounds.min.x -
                fishBounds.min.x;

            targetDirection.x =
                Mathf.Abs(targetDirection.x);
        }

        // Kanan
        if (fishBounds.max.x > areaBounds.max.x)
        {
            position.x -=
                fishBounds.max.x -
                areaBounds.max.x;

            targetDirection.x =
                -Mathf.Abs(targetDirection.x);
        }

        // Bawah
        if (fishBounds.min.y < areaBounds.min.y)
        {
            position.y +=
                areaBounds.min.y -
                fishBounds.min.y;

            targetDirection.y =
                Mathf.Abs(targetDirection.y);
        }

        // Atas
        if (fishBounds.max.y > areaBounds.max.y)
        {
            position.y -=
                fishBounds.max.y -
                areaBounds.max.y;

            targetDirection.y =
                -Mathf.Abs(targetDirection.y);
        }

        // Belakang
        if (fishBounds.min.z < areaBounds.min.z)
        {
            position.z +=
                areaBounds.min.z -
                fishBounds.min.z;

            targetDirection.z =
                Mathf.Abs(targetDirection.z);
        }

        // Depan
        if (fishBounds.max.z > areaBounds.max.z)
        {
            position.z -=
                fishBounds.max.z -
                areaBounds.max.z;

            targetDirection.z =
                -Mathf.Abs(targetDirection.z);
        }

        transform.position = position;

        direction = Vector3.Slerp(
            direction,
            targetDirection.normalized,
            turnSpeed * Time.deltaTime
        );
    }
}