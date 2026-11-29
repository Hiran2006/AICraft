using System;
using UnityEngine;

public class VoxelPlayerPhysics : MonoBehaviour
{
    public Transform cameraTransform;
    public float mouseSensitivity = 2.2f;
    public float width = 0.6f;
    public float height = 1.8f;
    public float moveSpeed = 6.5f;
    public float sprintSpeed = 9.4f;
    public float jumpForce = 8.5f;
    public float gravity = -24f;
    public float baseFOV = 60f;
    public float sprintFOV = 68f;

    [Header("Survival & Health")]
    public const int MaxHealth = 20;
    public const int MaxHunger = 20;
    public const int MaxOxygen = 20;
    public int Health { get; private set; } = MaxHealth;
    public int Hunger { get; private set; } = MaxHunger;
    public int Oxygen { get; private set; } = MaxOxygen;
    public bool Invulnerable { get; set; }
    public float DamageFlashAlpha { get; private set; }
    public bool IsSprinting { get; private set; }
    public bool IsGrounded => isGrounded;
    public float HorizontalSpeed { get; private set; }

    [Header("Water & Buoyancy")]
    public float swimSpeed = 4.2f;
    public float waterGravity = -5.5f;
    public float swimUpAcceleration = 18f;
    public float maxSwimUpSpeed = 4.8f;
    public float maxSinkSpeed = -3.2f;
    public float waterDrag = 4.5f;

    public Func<Vector3Int, bool> IsBlockSolid;
    public Func<Vector3Int, bool> IsBlockWater;
    public Func<Vector3Int, byte> GetBlockID;
    public Action<byte> OnFootstep;
    public Action OnWaterSplash;
    public Action OnDamaged;
    public Action OnPlayerDied;

    public bool InputPaused { get; set; }
    public bool IsInWater { get; private set; }
    public bool IsEyeUnderwater { get; private set; }

    public void SetHealth(int hp) => Health = Mathf.Clamp(hp, 1, MaxHealth);

    public void SetSurvivalStats(int hp, int hunger, int oxygen)
    {
        Health = Mathf.Clamp(hp, 1, MaxHealth);
        Hunger = Mathf.Clamp(hunger, 0, MaxHunger);
        Oxygen = Mathf.Clamp(oxygen, 0, MaxOxygen);
    }

    public void RestoreHunger(int amount)
    {
        if (amount > 0)
            Hunger = Mathf.Min(MaxHunger, Hunger + amount);
    }

    public void ResetVelocity()
    {
        velocity = Vector3.zero;
        isGrounded = false;
        wasGrounded = false;
        fallPeakY = transform.position.y;
        stepDistanceAccum = 0f;
    }

    public void TakeDamage(int amount)
    {
        if (Invulnerable || amount <= 0) return;

        Health = Mathf.Max(0, Health - amount);
        DamageFlashAlpha = 0.45f;
        OnDamaged?.Invoke();

        if (Health <= 0)
        {
            Health = MaxHealth;
            Hunger = MaxHunger;
            Oxygen = MaxOxygen;
            OnPlayerDied?.Invoke();
        }
    }

    private Vector3 velocity;
    private bool isGrounded;
    private bool wasGrounded;
    private bool wasInWater;
    private float fallPeakY;
    private float cactusDamageTimer;
    private float oxygenDrainTimer;
    private float oxygenRefillTimer;
    private float drownDamageTimer;
    private float hungerDrainAccum;
    private float regenTimer;
    private float starveTimer;
    private float stepDistanceAccum;
    private float pitch;
    private Camera cachedCamera;

    void Start()
    {
        fallPeakY = transform.position.y;
        if (cameraTransform != null)
            cachedCamera = cameraTransform.GetComponent<Camera>();
    }

    void Update()
    {
        if (DamageFlashAlpha > 0f)
            DamageFlashAlpha = Mathf.Max(0f, DamageFlashAlpha - Time.deltaTime * 1.4f);
        if (cactusDamageTimer > 0f)
            cactusDamageTimer -= Time.deltaTime;

        if (InputPaused) return;

        // Mouse Look
        float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
        float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;

        pitch = Mathf.Clamp(pitch - mouseY, -89f, 89f);
        if (cameraTransform != null)
            cameraTransform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        transform.Rotate(Vector3.up * mouseX);

        if (IsBlockSolid == null) return;

        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        float halfW = width * 0.5f;

        IsInWater = IsBlockWater != null && OverlapsPredicate(transform.position, halfW, height * 0.85f, IsBlockWater);
        Vector3 eyePos = cameraTransform != null ? cameraTransform.position : transform.position + Vector3.up * 1.62f;
        IsEyeUnderwater = IsBlockWater != null && IsBlockWater(Vector3Int.FloorToInt(eyePos));

        if (IsInWater != wasInWater)
        {
            wasInWater = IsInWater;
            OnWaterSplash?.Invoke();
            stepDistanceAccum = 0f;
        }

        // Movement Input
        float h = Input.GetAxisRaw("Horizontal");
        float v = Input.GetAxisRaw("Vertical");
        Vector3 wishDir = (transform.right * h + transform.forward * v).normalized;

        if (IsInWater)
        {
            IsSprinting = false;
            fallPeakY = transform.position.y;
            velocity.x = wishDir.x * swimSpeed;
            velocity.z = wishDir.z * swimSpeed;

            if (Input.GetButton("Jump"))
            {
                velocity.y += swimUpAcceleration * dt;
                if (velocity.y > maxSwimUpSpeed)
                    velocity.y = maxSwimUpSpeed;
            }
            else
            {
                // Dampen fall velocity on water entry and gently sink
                velocity.y *= Mathf.Exp(-waterDrag * dt);
                velocity.y += waterGravity * dt;
                if (velocity.y < maxSinkSpeed)
                    velocity.y = maxSinkSpeed;
            }

            isGrounded = false;
        }
        else
        {
            IsSprinting = Input.GetKey(KeyCode.LeftShift) && wishDir.sqrMagnitude > 0.1f && v > 0f;
            float speed = IsSprinting ? sprintSpeed : moveSpeed;
            velocity.x = wishDir.x * speed;
            velocity.z = wishDir.z * speed;

            if (isGrounded && Input.GetButtonDown("Jump"))
            {
                velocity.y = jumpForce;
                isGrounded = false;
            }

            velocity.y += gravity * dt;
        }

        if (cachedCamera != null)
        {
            float targetFov = IsSprinting ? sprintFOV : baseFOV;
            cachedCamera.fieldOfView = Mathf.Lerp(cachedCamera.fieldOfView, targetFov, dt * 10f);
        }

        wasGrounded = isGrounded;
        Vector3 beforeMove = transform.position;
        bool hitHorizontal = MoveWithCollisions(velocity * dt);
        if (IsInWater && !IsEyeUnderwater && hitHorizontal && Input.GetButton("Jump"))
            velocity.y = Mathf.Max(velocity.y, 7.4f);

        // Fall tracking & landing damage
        if (!isGrounded && !IsInWater)
        {
            fallPeakY = wasGrounded ? transform.position.y : Mathf.Max(fallPeakY, transform.position.y);
        }
        else if (!wasGrounded && isGrounded && !IsInWater)
        {
            float drop = fallPeakY - transform.position.y;
            if (drop > 3.5f)
                TakeDamage(Mathf.RoundToInt((drop - 3.5f) * 2f));
            fallPeakY = transform.position.y;
        }

        // Cactus contact damage
        if (cactusDamageTimer <= 0f && GetBlockID != null &&
            OverlapsPredicate(transform.position, halfW + 0.05f, height, p => GetBlockID(p) == VoxelBlocks.Cactus))
        {
            TakeDamage(1);
            cactusDamageTimer = 0.65f;
        }

        Vector3 moved = transform.position - beforeMove;
        float horizMoved = Mathf.Sqrt(moved.x * moved.x + moved.z * moved.z);
        HorizontalSpeed = dt > 0.0001f ? (horizMoved / dt) : 0f;
        UpdateSurvivalMeters(dt, horizMoved);
        if (horizMoved > 0.0001f)
        {
            stepDistanceAccum += horizMoved;
            if (isGrounded && !IsInWater && stepDistanceAccum >= 1.85f)
            {
                stepDistanceAccum = 0f;
                if (GetBlockID != null)
                {
                    byte groundID = GetBlockID(Vector3Int.FloorToInt(transform.position - new Vector3(0f, 0.15f, 0f)));
                    OnFootstep?.Invoke(groundID);
                }
            }
            else if (IsInWater && stepDistanceAccum >= 2.6f)
            {
                stepDistanceAccum = 0f;
                OnWaterSplash?.Invoke();
            }
        }
    }

    bool MoveWithCollisions(Vector3 delta)
    {
        Vector3 pos = transform.position;
        float halfW = width * 0.5f;
        bool hitHorizontal = false;

        pos.y += delta.y;
        isGrounded = false;
        if (OverlapsSolid(pos, halfW, height))
        {
            if (delta.y < 0)
            {
                pos.y = Mathf.Floor(pos.y) + 1f;
                isGrounded = true;
            }
            else if (delta.y > 0)
            {
                pos.y = Mathf.Floor(pos.y + height) - height - 0.001f;
            }
            velocity.y = 0f;
        }

        pos.x += delta.x;
        if (OverlapsSolid(pos, halfW, height))
        {
            pos.x -= delta.x;
            velocity.x = 0f;
            hitHorizontal = true;
        }

        pos.z += delta.z;
        if (OverlapsSolid(pos, halfW, height))
        {
            pos.z -= delta.z;
            velocity.z = 0f;
            hitHorizontal = true;
        }

        transform.position = pos;
        return hitHorizontal;
    }

    void UpdateSurvivalMeters(float dt, float horizMoved)
    {
        if (Invulnerable)
        {
            Oxygen = MaxOxygen;
            Hunger = MaxHunger;
            return;
        }

        // Underwater oxygen drain & drowning
        if (IsEyeUnderwater)
        {
            oxygenRefillTimer = 0f;
            if (Oxygen > 0)
            {
                oxygenDrainTimer += dt;
                if (oxygenDrainTimer >= 0.5f)
                {
                    oxygenDrainTimer -= 0.5f;
                    Oxygen = Mathf.Max(0, Oxygen - 1);
                }
            }
            else
            {
                drownDamageTimer += dt;
                if (drownDamageTimer >= 1.0f)
                {
                    drownDamageTimer -= 1.0f;
                    TakeDamage(2);
                }
            }
        }
        else
        {
            oxygenDrainTimer = 0f;
            drownDamageTimer = 0f;
            if (Oxygen < MaxOxygen)
            {
                oxygenRefillTimer += dt;
                if (oxygenRefillTimer >= 0.12f)
                {
                    oxygenRefillTimer -= 0.12f;
                    Oxygen = Mathf.Min(MaxOxygen, Oxygen + 1);
                }
            }
        }

        // Hunger drain, natural regen, and starvation
        float drainRate = horizMoved > 0.001f ? (IsSprinting ? 2.5f : 1.0f) : 0.15f;
        hungerDrainAccum += dt * drainRate;
        if (hungerDrainAccum >= 18f)
        {
            hungerDrainAccum -= 18f;
            Hunger = Mathf.Max(0, Hunger - 1);
        }

        if (Hunger >= 16 && Health < MaxHealth)
        {
            regenTimer += dt;
            if (regenTimer >= 3.5f)
            {
                regenTimer -= 3.5f;
                Health = Mathf.Min(MaxHealth, Health + 1);
                Hunger = Mathf.Max(0, Hunger - 1);
            }
        }
        else
        {
            regenTimer = 0f;
        }

        if (Hunger == 0 && Health > 1)
        {
            starveTimer += dt;
            if (starveTimer >= 4.0f)
            {
                starveTimer -= 4.0f;
                TakeDamage(1);
            }
        }
        else
        {
            starveTimer = 0f;
        }
    }

    bool OverlapsSolid(Vector3 footPos, float halfW, float h)
        => OverlapsPredicate(footPos, halfW, h, IsBlockSolid);

    static bool OverlapsPredicate(Vector3 footPos, float halfW, float h, Func<Vector3Int, bool> predicate)
    {
        int minX = Mathf.FloorToInt(footPos.x - halfW);
        int maxX = Mathf.FloorToInt(footPos.x + halfW);
        int minY = Mathf.FloorToInt(footPos.y);
        int maxY = Mathf.FloorToInt(footPos.y + h - 0.001f);
        int minZ = Mathf.FloorToInt(footPos.z - halfW);
        int maxZ = Mathf.FloorToInt(footPos.z + halfW);

        for (int x = minX; x <= maxX; x++)
            for (int y = minY; y <= maxY; y++)
                for (int z = minZ; z <= maxZ; z++)
                    if (predicate(new Vector3Int(x, y, z)))
                        return true;

        return false;
    }
}