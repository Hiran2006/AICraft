using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class VoxelMobSystem : MonoBehaviour
{
    public enum MobType
    {
        Sheep,
        Zombie
    }

    private class MobEntity
    {
        public MobType type;
        public GameObject root;
        public Transform head;
        public Transform legFL, legFR, legBL, legBR;
        public MeshRenderer[] renderers;
        public Vector3 position;
        public Vector3 velocity;
        public float yaw;
        public float halfWidth;
        public float height;
        public int health;
        public float moveSpeed;
        public float wanderTimer;
        public Vector2 wanderDir;
        public float walkAnimTime;
        public float attackCooldown;
        public float hurtFlashTimer;
        public float panicTimer;
        public float soundCooldown;
        public bool isGrounded;
    }

    private const int MaxSheep = 8;
    private const int MaxZombies = 6;

    private readonly List<MobEntity> mobs = new List<MobEntity>();
    private readonly System.Random rng = new System.Random(777);

    private Func<Vector3Int, bool> isSolid;
    private Func<Vector3Int, bool> isWater;
    private Func<Vector3Int, byte> getBlock;
    private Func<Vector3Int, int> getBlockLight;
    private Transform playerTransform;
    private VoxelPlayerPhysics playerPhysics;
    private VoxelDayNightCycle dayNight;
    private VoxelInventoryUI inventoryUI;
    private VoxelAudio voxelAudio;
    private VoxelPickupSystem pickupSystem;

    private Material normalMat;
    private Material hurtMat;
    private readonly List<Mesh> sharedMeshes = new List<Mesh>();
    private Mesh sheepBodyMesh, sheepHeadMesh, sheepLegMesh;
    private Mesh zombieBodyMesh, zombieHeadMesh, zombieArmMesh, zombieLegMesh;
    private float spawnTimer = 2f;

    public int ActiveMobCount => mobs.Count;

    public void Initialize(
        Transform player,
        VoxelPlayerPhysics physics,
        VoxelDayNightCycle cycle,
        VoxelInventoryUI inventory,
        VoxelAudio audio,
        VoxelPickupSystem pickups,
        Func<Vector3Int, bool> solidFn,
        Func<Vector3Int, bool> waterFn,
        Func<Vector3Int, byte> blockFn,
        Func<Vector3Int, int> blockLightFn)
    {
        playerTransform = player;
        playerPhysics = physics;
        dayNight = cycle;
        inventoryUI = inventory;
        voxelAudio = audio;
        pickupSystem = pickups;
        isSolid = solidFn;
        isWater = waterFn;
        getBlock = blockFn;
        getBlockLight = blockLightFn;

        Shader s = Shader.Find("Sprites/Default");
        if (s != null)
        {
            normalMat = new Material(s);
            hurtMat = new Material(s);
            hurtMat.color = new Color(1f, 0.35f, 0.35f, 1f);
        }

        BuildSharedMeshes();
    }

    void BuildSharedMeshes()
    {
        sheepBodyMesh = CreateColoredBox(new Vector3(0.75f, 0.58f, 1.05f), new Color(0.95f, 0.95f, 0.94f));
        sheepHeadMesh = CreateColoredBox(new Vector3(0.45f, 0.44f, 0.50f), new Color(0.88f, 0.78f, 0.68f));
        sheepLegMesh = CreateColoredBox(new Vector3(0.20f, 0.44f, 0.20f), new Color(0.76f, 0.66f, 0.58f));

        zombieBodyMesh = CreateColoredBox(new Vector3(0.52f, 0.72f, 0.28f), new Color(0.16f, 0.54f, 0.58f));
        zombieHeadMesh = CreateColoredBox(new Vector3(0.46f, 0.46f, 0.46f), new Color(0.32f, 0.62f, 0.28f));
        zombieArmMesh = CreateColoredBox(new Vector3(0.22f, 0.22f, 0.64f), new Color(0.32f, 0.62f, 0.28f));
        zombieLegMesh = CreateColoredBox(new Vector3(0.22f, 0.68f, 0.24f), new Color(0.22f, 0.24f, 0.48f));
    }

    public bool TryAttackMob(Vector3 rayOrigin, Vector3 rayDir, float maxDist, int damage)
    {
        rayDir.Normalize();
        MobEntity bestMob = null;
        float bestT = maxDist;

        for (int i = 0; i < mobs.Count; i++)
        {
            MobEntity m = mobs[i];
            Vector3 min = new Vector3(m.position.x - m.halfWidth, m.position.y, m.position.z - m.halfWidth);
            Vector3 max = new Vector3(m.position.x + m.halfWidth, m.position.y + m.height, m.position.z + m.halfWidth);

            if (RayIntersectsAABB(rayOrigin, rayDir, min, max, out float t) && t >= 0f && t < bestT)
            {
                bestT = t;
                bestMob = m;
            }
        }

        if (bestMob == null)
            return false;

        bestMob.health -= damage;
        bestMob.hurtFlashTimer = 0.20f;
        bestMob.panicTimer = 3.0f;

        Vector3 push = new Vector3(rayDir.x, 0f, rayDir.z).normalized;
        bestMob.velocity.x = push.x * 5.2f;
        bestMob.velocity.z = push.z * 5.2f;
        bestMob.velocity.y = 4.2f;
        bestMob.isGrounded = false;

        if (voxelAudio != null)
        {
            voxelAudio.PlayMiningHit(bestMob.type == MobType.Sheep ? VoxelBlocks.OakLeaves : VoxelBlocks.Stone);
            if (bestMob.type == MobType.Sheep)
                voxelAudio.PlaySheepBaa(0.32f);
            else
                voxelAudio.PlayZombieGroan(0.34f);
        }

        if (bestMob.health <= 0)
            KillMob(bestMob);

        return true;
    }

    void KillMob(MobEntity mob)
    {
        Vector3 dropCenter = mob.position + Vector3.up * (mob.height * 0.5f);
        if (pickupSystem != null)
        {
            if (mob.type == MobType.Sheep)
            {
                pickupSystem.SpawnDrop(dropCenter, VoxelBlocks.Apple, 1);
                pickupSystem.SpawnDrop(dropCenter, VoxelBlocks.Snow, 1);
            }
            else
            {
                pickupSystem.SpawnDrop(dropCenter, rng.NextDouble() < 0.35 ? VoxelBlocks.IronIngot : VoxelBlocks.CoalOre, 1);
            }
        }
        else if (inventoryUI != null)
        {
            if (mob.type == MobType.Sheep)
            {
                inventoryUI.AddItem(VoxelBlocks.Apple, 1);
                inventoryUI.AddItem(VoxelBlocks.Snow, 1);
            }
            else
            {
                inventoryUI.AddItem(rng.NextDouble() < 0.35 ? VoxelBlocks.IronIngot : VoxelBlocks.CoalOre, 1);
            }
        }

        mobs.Remove(mob);
        if (mob.root != null) Destroy(mob.root);
    }

    public void ClearAllMobs()
    {
        for (int i = 0; i < mobs.Count; i++)
            if (mobs[i].root != null) Destroy(mobs[i].root);
        mobs.Clear();
    }

    void Update()
    {
        if (playerTransform == null || isSolid == null) return;
        if (playerPhysics != null && playerPhysics.InputPaused) return;

        float dt = Mathf.Min(Time.deltaTime, 0.05f);

        spawnTimer -= dt;
        if (spawnTimer <= 0f)
        {
            spawnTimer = 2.5f;
            TrySpawnNearbyMobs();
        }

        for (int i = mobs.Count - 1; i >= 0; i--)
        {
            MobEntity m = mobs[i];
            if ((m.position - playerTransform.position).sqrMagnitude > 48f * 48f)
            {
                if (m.root != null) Destroy(m.root);
                mobs.RemoveAt(i);
                continue;
            }

            UpdateMob(m, dt);
        }
    }

    void TrySpawnNearbyMobs()
    {
        int sheepCount = 0;
        int zombieCount = 0;
        for (int i = 0; i < mobs.Count; i++)
        {
            if (mobs[i].type == MobType.Sheep) sheepCount++;
            else zombieCount++;
        }

        bool isNight = dayNight != null && (dayNight.timeOfDay < 0.24f || dayNight.timeOfDay > 0.76f);

        if (sheepCount < MaxSheep && !isNight)
            TrySpawnOne(MobType.Sheep);
        if (zombieCount < MaxZombies)
            TrySpawnOne(MobType.Zombie, requireDark: !isNight);
    }

    void TrySpawnOne(MobType type, bool requireDark = false)
    {
        float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
        float dist = 16f + (float)rng.NextDouble() * 14f;
        int wx = Mathf.FloorToInt(playerTransform.position.x + Mathf.Cos(angle) * dist);
        int wz = Mathf.FloorToInt(playerTransform.position.z + Mathf.Sin(angle) * dist);

        int startY = requireDark ? Mathf.Clamp(Mathf.FloorToInt(playerTransform.position.y) + 4, 4, 48) : 48;
        for (int wy = startY; wy >= 2; wy--)
        {
            Vector3Int foot = new Vector3Int(wx, wy, wz);
            Vector3Int below = new Vector3Int(wx, wy - 1, wz);
            Vector3Int head = new Vector3Int(wx, wy + 1, wz);

            if (!isSolid(below) || isSolid(foot) || isSolid(head)) continue;
            if (isWater != null && (isWater(foot) || isWater(below))) continue;

            if (type == MobType.Sheep)
            {
                byte ground = getBlock != null ? getBlock(below) : (byte)0;
                if (ground != VoxelBlocks.Grass && ground != VoxelBlocks.Snow) continue;
            }
            else if (requireDark && getBlockLight != null)
            {
                // Daytime zombies only spawn in dark caves away from sky & glowstone
                if (wy > 22 || getBlockLight(foot) > 5) continue;
            }

            SpawnMob(type, new Vector3(wx + 0.5f, wy, wz + 0.5f));
            break;
        }
    }

    void SpawnMob(MobType type, Vector3 pos)
    {
        MobEntity m = new MobEntity
        {
            type = type,
            position = pos,
            yaw = (float)rng.NextDouble() * 360f,
            halfWidth = type == MobType.Sheep ? 0.42f : 0.32f,
            height = type == MobType.Sheep ? 1.05f : 1.85f,
            health = type == MobType.Sheep ? 8 : 16,
            moveSpeed = type == MobType.Sheep ? 1.8f : 3.2f,
            wanderTimer = 1f + (float)rng.NextDouble() * 2f,
            soundCooldown = 2f + (float)rng.NextDouble() * 5.5f
        };

        m.root = new GameObject($"Mob_{type}");
        m.root.transform.parent = transform;
        m.root.transform.position = pos;

        var rends = new List<MeshRenderer>();
        if (type == MobType.Sheep)
        {
            rends.Add(AddPart(m.root.transform, "Body", sheepBodyMesh, new Vector3(0f, 0.68f, 0f)));
            var h = AddPart(m.root.transform, "Head", sheepHeadMesh, new Vector3(0f, 0.92f, 0.55f));
            m.head = h.transform;
            rends.Add(h);
            m.legFL = AddPart(m.root.transform, "LegFL", sheepLegMesh, new Vector3(-0.22f, 0.22f, 0.34f)).transform;
            m.legFR = AddPart(m.root.transform, "LegFR", sheepLegMesh, new Vector3(0.22f, 0.22f, 0.34f)).transform;
            m.legBL = AddPart(m.root.transform, "LegBL", sheepLegMesh, new Vector3(-0.22f, 0.22f, -0.34f)).transform;
            m.legBR = AddPart(m.root.transform, "LegBR", sheepLegMesh, new Vector3(0.22f, 0.22f, -0.34f)).transform;
            rends.AddRange(new[] {
                m.legFL.GetComponent<MeshRenderer>(), m.legFR.GetComponent<MeshRenderer>(),
                m.legBL.GetComponent<MeshRenderer>(), m.legBR.GetComponent<MeshRenderer>()
            });
        }
        else
        {
            rends.Add(AddPart(m.root.transform, "Torso", zombieBodyMesh, new Vector3(0f, 1.04f, 0f)));
            var h = AddPart(m.root.transform, "Head", zombieHeadMesh, new Vector3(0f, 1.63f, 0f));
            m.head = h.transform;
            rends.Add(h);
            rends.Add(AddPart(m.root.transform, "ArmL", zombieArmMesh, new Vector3(-0.37f, 1.24f, 0.24f)));
            rends.Add(AddPart(m.root.transform, "ArmR", zombieArmMesh, new Vector3(0.37f, 1.24f, 0.24f)));
            m.legFL = AddPart(m.root.transform, "LegL", zombieLegMesh, new Vector3(-0.14f, 0.34f, 0f)).transform;
            m.legFR = AddPart(m.root.transform, "LegR", zombieLegMesh, new Vector3(0.14f, 0.34f, 0f)).transform;
            rends.Add(m.legFL.GetComponent<MeshRenderer>());
            rends.Add(m.legFR.GetComponent<MeshRenderer>());
        }

        m.renderers = rends.ToArray();
        mobs.Add(m);
    }

    MeshRenderer AddPart(Transform parent, string partName, Mesh mesh, Vector3 localPos)
    {
        GameObject go = new GameObject(partName);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = normalMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return mr;
    }

    void UpdateMob(MobEntity m, float dt)
    {
        if (m.attackCooldown > 0f) m.attackCooldown -= dt;
        if (m.panicTimer > 0f) m.panicTimer -= dt;
        if (m.hurtFlashTimer > 0f)
        {
            m.hurtFlashTimer -= dt;
            Material mat = m.hurtFlashTimer > 0f ? hurtMat : normalMat;
            for (int i = 0; i < m.renderers.Length; i++)
                m.renderers[i].sharedMaterial = mat;
        }

        Vector3 toPlayer = playerTransform.position - m.position;
        float distSq = toPlayer.sqrMagnitude;
        m.soundCooldown -= dt;
        if (m.soundCooldown <= 0f)
        {
            if (m.type == MobType.Sheep)
                m.soundCooldown = 6.5f + (float)rng.NextDouble() * 6.5f;
            else
                m.soundCooldown = 4.5f + (float)rng.NextDouble() * 5.5f;

            if (voxelAudio != null && distSq < 20f * 20f)
            {
                float dist = Mathf.Sqrt(distSq);
                float vol = Mathf.Clamp01(1f - dist / 20f) * 0.34f;
                if (vol > 0.04f)
                {
                    if (m.type == MobType.Sheep) voxelAudio.PlaySheepBaa(vol);
                    else voxelAudio.PlayZombieGroan(vol);
                }
            }
        }
        Vector2 wishDir = Vector2.zero;
        float speed = m.moveSpeed;

        if (m.type == MobType.Zombie && distSq < 22f * 22f)
        {
            Vector2 dir = new Vector2(toPlayer.x, toPlayer.z);
            if (dir.sqrMagnitude > 0.2f)
                wishDir = dir.normalized;

            if (distSq < 1.55f * 1.55f && m.attackCooldown <= 0f && playerPhysics != null && !playerPhysics.Invulnerable)
            {
                playerPhysics.TakeDamage(3);
                m.attackCooldown = 1.15f;
            }
        }
        else
        {
            m.wanderTimer -= dt;
            if (m.wanderTimer <= 0f)
            {
                m.wanderTimer = 1.8f + (float)rng.NextDouble() * 3.0f;
                if (rng.NextDouble() < 0.65)
                {
                    float a = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                    m.wanderDir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                }
                else
                {
                    m.wanderDir = Vector2.zero;
                }
            }

            if (m.panicTimer > 0f) speed *= 1.8f;
            wishDir = m.wanderDir;
        }

        if (wishDir.sqrMagnitude > 0.01f)
            m.yaw = Mathf.LerpAngle(m.yaw, Mathf.Atan2(wishDir.x, wishDir.y) * Mathf.Rad2Deg, dt * 8f);

        bool inWater = isWater != null && isWater(Vector3Int.FloorToInt(m.position + Vector3.up * 0.3f));
        m.velocity.x = Mathf.Lerp(m.velocity.x, wishDir.x * speed * (inWater ? 0.6f : 1f), dt * 8f);
        m.velocity.z = Mathf.Lerp(m.velocity.z, wishDir.y * speed * (inWater ? 0.6f : 1f), dt * 8f);

        if (inWater)
            m.velocity.y = Mathf.Lerp(m.velocity.y, 1.8f, dt * 5f);
        else
            m.velocity.y += -22f * dt;

        bool hitWall = MoveMobWithCollisions(m, m.velocity * dt);
        if (hitWall && (m.isGrounded || inWater) && wishDir.sqrMagnitude > 0.05f)
        {
            m.velocity.y = 6.8f;
            m.isGrounded = false;
        }

        m.root.transform.position = m.position;
        m.root.transform.rotation = Quaternion.Euler(0f, m.yaw, 0f);

        // Simple leg swing animation
        float horizSpeed = new Vector2(m.velocity.x, m.velocity.z).magnitude;
        if (horizSpeed > 0.15f)
            m.walkAnimTime += dt * horizSpeed * 3.5f;
        float swing = horizSpeed > 0.15f ? Mathf.Sin(m.walkAnimTime) * 32f : 0f;
        if (m.legFL != null) m.legFL.localRotation = Quaternion.Euler(swing, 0f, 0f);
        if (m.legFR != null) m.legFR.localRotation = Quaternion.Euler(-swing, 0f, 0f);
        if (m.legBL != null) m.legBL.localRotation = Quaternion.Euler(-swing, 0f, 0f);
        if (m.legBR != null) m.legBR.localRotation = Quaternion.Euler(swing, 0f, 0f);
    }

    bool MoveMobWithCollisions(MobEntity m, Vector3 delta)
    {
        Vector3 pos = m.position;
        bool hitHorizontal = false;

        pos.y += delta.y;
        m.isGrounded = false;
        if (OverlapsSolid(pos, m.halfWidth, m.height))
        {
            if (delta.y < 0)
            {
                pos.y = Mathf.Floor(pos.y) + 1f;
                m.isGrounded = true;
            }
            else if (delta.y > 0)
            {
                pos.y = Mathf.Floor(pos.y + m.height) - m.height - 0.001f;
            }
            m.velocity.y = 0f;
        }

        pos.x += delta.x;
        if (OverlapsSolid(pos, m.halfWidth, m.height))
        {
            pos.x -= delta.x;
            m.velocity.x = 0f;
            hitHorizontal = true;
        }

        pos.z += delta.z;
        if (OverlapsSolid(pos, m.halfWidth, m.height))
        {
            pos.z -= delta.z;
            m.velocity.z = 0f;
            hitHorizontal = true;
        }

        m.position = pos;
        return hitHorizontal;
    }

    bool OverlapsSolid(Vector3 footPos, float halfW, float h)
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
                    if (isSolid(new Vector3Int(x, y, z)))
                        return true;

        return false;
    }

    static bool RayIntersectsAABB(Vector3 origin, Vector3 dir, Vector3 min, Vector3 max, out float tMin)
    {
        tMin = 0f;
        float tMax = float.MaxValue;

        for (int i = 0; i < 3; i++)
        {
            float d = dir[i];
            if (Mathf.Abs(d) < 1e-6f)
            {
                if (origin[i] < min[i] || origin[i] > max[i]) return false;
            }
            else
            {
                float inv = 1f / d;
                float t1 = (min[i] - origin[i]) * inv;
                float t2 = (max[i] - origin[i]) * inv;
                if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
                tMin = Mathf.Max(tMin, t1);
                tMax = Mathf.Min(tMax, t2);
                if (tMin > tMax) return false;
            }
        }
        return true;
    }

    Mesh CreateColoredBox(Vector3 size, Color baseColor)
    {
        Mesh mesh = new Mesh();
        float hx = size.x * 0.5f, hy = size.y * 0.5f, hz = size.z * 0.5f;
        Vector3[] verts =
        {
            new Vector3(-hx,-hy, hz), new Vector3( hx,-hy, hz), new Vector3( hx, hy, hz), new Vector3(-hx, hy, hz),
            new Vector3( hx,-hy,-hz), new Vector3(-hx,-hy,-hz), new Vector3(-hx, hy,-hz), new Vector3( hx, hy,-hz),
            new Vector3( hx,-hy, hz), new Vector3( hx,-hy,-hz), new Vector3( hx, hy,-hz), new Vector3( hx, hy, hz),
            new Vector3(-hx,-hy,-hz), new Vector3(-hx,-hy, hz), new Vector3(-hx, hy, hz), new Vector3(-hx, hy,-hz),
            new Vector3(-hx, hy, hz), new Vector3( hx, hy, hz), new Vector3( hx, hy,-hz), new Vector3(-hx, hy,-hz),
            new Vector3(-hx,-hy,-hz), new Vector3( hx,-hy,-hz), new Vector3( hx,-hy, hz), new Vector3(-hx,-hy, hz)
        };
        float[] shade = { 0.94f, 0.84f, 0.88f, 0.88f, 1.0f, 0.72f };
        var cols = new Color[24];
        for (int f = 0; f < 6; f++)
            for (int k = 0; k < 4; k++)
                cols[f * 4 + k] = new Color(baseColor.r * shade[f], baseColor.g * shade[f], baseColor.b * shade[f], 1f);

        int[] tris = new int[36];
        for (int f = 0; f < 6; f++)
        {
            int v = f * 4, t = f * 6;
            tris[t + 0] = v + 0; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
            tris[t + 3] = v + 0; tris[t + 4] = v + 3; tris[t + 5] = v + 2;
        }

        mesh.vertices = verts;
        mesh.colors = cols;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        sharedMeshes.Add(mesh);
        return mesh;
    }

    void OnDestroy()
    {
        ClearAllMobs();
        for (int i = 0; i < sharedMeshes.Count; i++)
            if (sharedMeshes[i] != null) Destroy(sharedMeshes[i]);
        sharedMeshes.Clear();
        if (normalMat != null) Destroy(normalMat);
        if (hurtMat != null) Destroy(hurtMat);
    }
}
