using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Manages spinning, bobbing 3D item drop entities with swept voxel AABB collision
/// and magnetic collection into the player's inventory (zero PhysX colliders/rigidbodies).
/// </summary>
public class VoxelPickupSystem : MonoBehaviour
{
    private struct PickupEntity
    {
        public byte itemID;
        public int count;
        public Vector3 position;
        public Vector3 velocity;
        public float yaw;
        public float bobPhase;
        public float pickupDelay;
        public float age;
        public bool isGrounded;
    }

    private const int MaxPickups = 96;
    private const float PickupRadius = 0.16f;
    private const float Gravity = -18f;
    private const float MagnetRange = 2.2f;
    private const float CollectRange = 0.85f;
    private const float MagnetSpeed = 9.5f;
    private const float MaxLifetime = 120f;

    private readonly List<PickupEntity> pickups = new List<PickupEntity>(MaxPickups);
    private readonly Dictionary<byte, Mesh> blockMeshes = new Dictionary<byte, Mesh>();
    private Mesh itemQuadMesh;

    private Transform playerTransform;
    private VoxelInventoryUI inventoryUI;
    private VoxelAudio voxelAudio;
    private Func<Vector3Int, bool> isSolid;
    private Func<Vector3Int, bool> isWater;

    private Material opaqueBlockMat;
    private Material transparentBlockMat;
    private Material itemSpriteMat;
    private MaterialPropertyBlock spriteProps;

    private readonly System.Random rng = new System.Random(4242);

    public int ActivePickupCount => pickups.Count;

    public void Initialize(
        Transform player,
        VoxelInventoryUI inventory,
        VoxelAudio audio,
        Func<Vector3Int, bool> solidCheck,
        Func<Vector3Int, bool> waterCheck,
        Material opaqueMat,
        Material transparentMat)
    {
        playerTransform = player;
        inventoryUI = inventory;
        voxelAudio = audio;
        isSolid = solidCheck;
        isWater = waterCheck;
        opaqueBlockMat = opaqueMat;
        transparentBlockMat = transparentMat;

        Shader spriteShader = Shader.Find("Sprites/Default");
        if (spriteShader != null)
            itemSpriteMat = new Material(spriteShader);
        spriteProps = new MaterialPropertyBlock();
    }

    public void SpawnDrop(Vector3 worldPos, byte itemID, int count = 1)
    {
        if (itemID == VoxelBlocks.Air || count <= 0)
            return;

        // Merge with an existing nearby stack of the same non-tool item if close enough.
        if (!VoxelBlocks.IsTool(itemID))
        {
            for (int i = 0; i < pickups.Count; i++)
            {
                PickupEntity existing = pickups[i];
                if (existing.itemID == itemID && existing.count < VoxelInventoryUI.MaxStack &&
                    (existing.position - worldPos).sqrMagnitude < 0.75f * 0.75f)
                {
                    int add = Mathf.Min(count, VoxelInventoryUI.MaxStack - existing.count);
                    existing.count += add;
                    pickups[i] = existing;
                    count -= add;
                    if (count <= 0) return;
                }
            }
        }

        if (pickups.Count >= MaxPickups)
            pickups.RemoveAt(0);

        Vector3 vel = new Vector3(
            (float)(rng.NextDouble() * 2.0 - 1.0) * 1.6f,
            2.6f + (float)rng.NextDouble() * 1.4f,
            (float)(rng.NextDouble() * 2.0 - 1.0) * 1.6f);

        pickups.Add(new PickupEntity
        {
            itemID = itemID,
            count = count,
            position = worldPos,
            velocity = vel,
            yaw = (float)rng.NextDouble() * 360f,
            bobPhase = (float)(rng.NextDouble() * Mathf.PI * 2.0),
            pickupDelay = 0.35f,
            age = 0f,
            isGrounded = false
        });
    }

    public void ClearAllPickups()
    {
        pickups.Clear();
    }

    void Update()
    {
        if (pickups.Count == 0 || isSolid == null)
            return;

        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        Vector3 playerTarget = playerTransform != null
            ? playerTransform.position + Vector3.up * 0.85f
            : Vector3.zero;
        bool hasPlayer = playerTransform != null && inventoryUI != null;

        for (int i = pickups.Count - 1; i >= 0; i--)
        {
            PickupEntity p = pickups[i];
            p.age += dt;
            if (p.age >= MaxLifetime)
            {
                pickups.RemoveAt(i);
                continue;
            }

            if (p.pickupDelay > 0f)
                p.pickupDelay = Mathf.Max(0f, p.pickupDelay - dt);

            p.yaw = (p.yaw + 95f * dt) % 360f;

            bool pulled = false;
            if (hasPlayer && p.pickupDelay <= 0f)
            {
                Vector3 toPlayer = playerTarget - p.position;
                float dist = toPlayer.magnitude;

                if (dist <= CollectRange)
                {
                    int rem = inventoryUI.AddItemReturnRemainder(p.itemID, p.count);
                    if (rem < p.count)
                    {
                        if (voxelAudio != null)
                            voxelAudio.PlayPickupPop();

                        if (rem <= 0)
                        {
                            pickups.RemoveAt(i);
                            continue;
                        }
                        p.count = rem;
                    }
                }
                else if (dist <= MagnetRange && dist > 0.001f)
                {
                    pulled = true;
                    Vector3 pullDir = toPlayer / dist;
                    float pullStrength = MagnetSpeed * Mathf.Lerp(1.35f, 0.65f, dist / MagnetRange);
                    p.velocity = Vector3.Lerp(p.velocity, pullDir * pullStrength, Mathf.Clamp01(dt * 12f));
                    p.isGrounded = false;
                }
            }

            if (!pulled)
            {
                bool inWater = isWater != null && isWater(Vector3Int.FloorToInt(p.position));
                if (inWater)
                {
                    p.velocity.y = Mathf.MoveTowards(p.velocity.y, 1.1f, 8f * dt);
                    p.velocity.x *= Mathf.Max(0f, 1f - 4f * dt);
                    p.velocity.z *= Mathf.Max(0f, 1f - 4f * dt);
                }
                else
                {
                    p.velocity.y = Mathf.Max(-24f, p.velocity.y + Gravity * dt);
                    float drag = p.isGrounded ? 8f : 1.8f;
                    p.velocity.x *= Mathf.Max(0f, 1f - drag * dt);
                    p.velocity.z *= Mathf.Max(0f, 1f - drag * dt);
                }
            }

            MoveWithVoxelCollisions(ref p, dt);
            pickups[i] = p;
            DrawPickup(p);
        }
    }

    void MoveWithVoxelCollisions(ref PickupEntity p, float dt)
    {
        p.isGrounded = false;

        // X axis
        Vector3 next = p.position + new Vector3(p.velocity.x * dt, 0f, 0f);
        if (!CollidesWithWorld(next))
            p.position.x = next.x;
        else
            p.velocity.x = -p.velocity.x * 0.25f;

        // Z axis
        next = p.position + new Vector3(0f, 0f, p.velocity.z * dt);
        if (!CollidesWithWorld(next))
            p.position.z = next.z;
        else
            p.velocity.z = -p.velocity.z * 0.25f;

        // Y axis
        next = p.position + new Vector3(0f, p.velocity.y * dt, 0f);
        if (!CollidesWithWorld(next))
        {
            p.position.y = next.y;
        }
        else
        {
            if (p.velocity.y < 0f)
            {
                p.isGrounded = true;
                int floorBlockY = Mathf.FloorToInt(next.y - PickupRadius);
                p.position.y = floorBlockY + 1f + PickupRadius + 0.001f;
                p.velocity.y = Mathf.Abs(p.velocity.y) > 2.2f ? -p.velocity.y * 0.22f : 0f;
            }
            else
            {
                p.velocity.y = 0f;
            }
        }
    }

    bool CollidesWithWorld(Vector3 center)
    {
        int minX = Mathf.FloorToInt(center.x - PickupRadius);
        int maxX = Mathf.FloorToInt(center.x + PickupRadius);
        int minY = Mathf.FloorToInt(center.y - PickupRadius);
        int maxY = Mathf.FloorToInt(center.y + PickupRadius);
        int minZ = Mathf.FloorToInt(center.z - PickupRadius);
        int maxZ = Mathf.FloorToInt(center.z + PickupRadius);

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    if (isSolid(new Vector3Int(x, y, z)))
                        return true;
                }
            }
        }
        return false;
    }

    void DrawPickup(in PickupEntity p)
    {
        float bobY = Mathf.Sin((p.age * 3.2f) + p.bobPhase) * 0.065f + 0.08f;
        Vector3 drawPos = p.position + Vector3.up * bobY;
        Quaternion rot = Quaternion.Euler(0f, p.yaw, 0f);

        if (VoxelBlocks.IsPlaceableBlock(p.itemID))
        {
            Material mat = VoxelBlocks.IsTransparent(p.itemID) && transparentBlockMat != null
                ? transparentBlockMat
                : opaqueBlockMat;
            if (mat == null) return;

            Mesh mesh = GetOrCreateBlockMesh(p.itemID);
            Graphics.DrawMesh(mesh, Matrix4x4.TRS(drawPos, rot, Vector3.one * 0.26f), mat, 0);
            return;
        }

        if (itemSpriteMat == null || inventoryUI == null)
            return;

        Texture2D icon = inventoryUI.GetBlockIcon(p.itemID);
        spriteProps.SetTexture("_MainTex", icon != null ? icon : Texture2D.whiteTexture);
        Graphics.DrawMesh(
            GetOrCreateItemQuadMesh(),
            Matrix4x4.TRS(drawPos, rot, Vector3.one * 0.34f),
            itemSpriteMat,
            0,
            null,
            0,
            spriteProps);
    }

    Mesh GetOrCreateBlockMesh(byte id)
    {
        if (blockMeshes.TryGetValue(id, out Mesh existing))
            return existing;

        int slice = VoxelBlocks.GetParticleTextureSlice(id);
        Mesh mesh = new Mesh();

        Vector3[] verts =
        {
            // +Z
            new Vector3(-0.5f,-0.5f, 0.5f), new Vector3( 0.5f,-0.5f, 0.5f), new Vector3( 0.5f, 0.5f, 0.5f), new Vector3(-0.5f, 0.5f, 0.5f),
            // -Z
            new Vector3( 0.5f,-0.5f,-0.5f), new Vector3(-0.5f,-0.5f,-0.5f), new Vector3(-0.5f, 0.5f,-0.5f), new Vector3( 0.5f, 0.5f,-0.5f),
            // +X
            new Vector3( 0.5f,-0.5f, 0.5f), new Vector3( 0.5f,-0.5f,-0.5f), new Vector3( 0.5f, 0.5f,-0.5f), new Vector3( 0.5f, 0.5f, 0.5f),
            // -X
            new Vector3(-0.5f,-0.5f,-0.5f), new Vector3(-0.5f,-0.5f, 0.5f), new Vector3(-0.5f, 0.5f, 0.5f), new Vector3(-0.5f, 0.5f,-0.5f),
            // +Y
            new Vector3(-0.5f, 0.5f, 0.5f), new Vector3( 0.5f, 0.5f, 0.5f), new Vector3( 0.5f, 0.5f,-0.5f), new Vector3(-0.5f, 0.5f,-0.5f),
            // -Y
            new Vector3(-0.5f,-0.5f,-0.5f), new Vector3( 0.5f,-0.5f,-0.5f), new Vector3( 0.5f,-0.5f, 0.5f), new Vector3(-0.5f,-0.5f, 0.5f)
        };

        Vector3[] norms =
        {
            Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward,
            Vector3.back,    Vector3.back,    Vector3.back,    Vector3.back,
            Vector3.right,   Vector3.right,   Vector3.right,   Vector3.right,
            Vector3.left,    Vector3.left,    Vector3.left,    Vector3.left,
            Vector3.up,      Vector3.up,      Vector3.up,      Vector3.up,
            Vector3.down,    Vector3.down,    Vector3.down,    Vector3.down
        };

        var uvs = new Vector2[24];
        var uv1 = new List<Vector2>(24);
        var uv2 = new List<Vector3>(24);
        for (int f = 0; f < 6; f++)
        {
            int b = f * 4;
            uvs[b + 0] = new Vector2(0f, 0f);
            uvs[b + 1] = new Vector2(1f, 0f);
            uvs[b + 2] = new Vector2(1f, 1f);
            uvs[b + 3] = new Vector2(0f, 1f);
        }
        for (int i = 0; i < 24; i++)
        {
            uv1.Add(new Vector2(slice, 0f));
            uv2.Add(new Vector3(1f, 0f, 1f));
        }

        int[] tris = new int[36];
        for (int f = 0; f < 6; f++)
        {
            int v = f * 4;
            int t = f * 6;
            tris[t + 0] = v + 0; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
            tris[t + 3] = v + 0; tris[t + 4] = v + 3; tris[t + 5] = v + 2;
        }

        mesh.vertices = verts;
        mesh.normals = norms;
        mesh.uv = uvs;
        mesh.SetUVs(1, uv1);
        mesh.SetUVs(2, uv2);
        mesh.triangles = tris;
        mesh.RecalculateBounds();

        blockMeshes[id] = mesh;
        return mesh;
    }

    Mesh GetOrCreateItemQuadMesh()
    {
        if (itemQuadMesh != null)
            return itemQuadMesh;

        Mesh m = new Mesh();
        m.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f),
            new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
        };
        m.uv = new[]
        {
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f),
            new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f)
        };
        m.colors = new[]
        {
            Color.white, Color.white, Color.white, Color.white,
            new Color(0.88f, 0.88f, 0.88f, 1f), new Color(0.88f, 0.88f, 0.88f, 1f),
            new Color(0.88f, 0.88f, 0.88f, 1f), new Color(0.88f, 0.88f, 0.88f, 1f)
        };
        m.triangles = new[] { 0, 2, 1, 0, 3, 2, 4, 6, 5, 4, 7, 6 };
        m.RecalculateBounds();
        itemQuadMesh = m;
        return m;
    }

    void OnDestroy()
    {
        foreach (var m in blockMeshes.Values)
            if (m != null) Destroy(m);
        blockMeshes.Clear();
        if (itemQuadMesh != null) Destroy(itemQuadMesh);
        if (itemSpriteMat != null) Destroy(itemSpriteMat);
    }
}
