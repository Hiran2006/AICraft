using System;
using System.Collections.Generic;
using UnityEngine;

public class VoxelDebrisSystem : MonoBehaviour
{
    private struct DebrisParticle
    {
        public Vector3 position;
        public Vector3 velocity;
        public Vector3 euler;
        public Vector3 spin;
        public float size;
        public float age;
        public float lifetime;
        public int slice;
        public float gravityScale;
        public bool collideWithWorld;
    }

    private const int MaxParticles = 128;
    private readonly DebrisParticle[] particles = new DebrisParticle[MaxParticles];
    private int activeCount;

    private Material blockMaterial;
    private Func<Vector3Int, bool> isSolid;
    private readonly Dictionary<int, Mesh> cubeMeshes = new Dictionary<int, Mesh>();
    private readonly System.Random rng = new System.Random(1337);

    public void Initialize(Material material, Func<Vector3Int, bool> solidCheck)
    {
        blockMaterial = material;
        isSolid = solidCheck;
    }

    public void SpawnBreakBurst(Vector3Int blockPos, byte blockID)
    {
        if (blockMaterial == null || blockID == VoxelBlocks.Air || blockID == VoxelBlocks.Water)
            return;

        int slice = VoxelBlocks.GetParticleTextureSlice(blockID);
        Vector3 center = (Vector3)blockPos + Vector3.one * 0.5f;

        for (int i = 0; i < 10; i++)
        {
            if (activeCount >= MaxParticles)
                break;

            Vector3 offset = new Vector3(
                (float)(rng.NextDouble() - 0.5) * 0.65f,
                (float)(rng.NextDouble() - 0.5) * 0.65f,
                (float)(rng.NextDouble() - 0.5) * 0.65f);

            Vector3 vel = new Vector3(
                offset.x * 4.5f + (float)(rng.NextDouble() - 0.5) * 1.8f,
                1.8f + (float)rng.NextDouble() * 3.0f,
                offset.z * 4.5f + (float)(rng.NextDouble() - 0.5) * 1.8f);

            particles[activeCount++] = new DebrisParticle
            {
                position = center + offset,
                velocity = vel,
                euler = new Vector3((float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f),
                spin = new Vector3((float)(rng.NextDouble() - 0.5) * 420f, (float)(rng.NextDouble() - 0.5) * 420f, (float)(rng.NextDouble() - 0.5) * 420f),
                size = 0.12f + (float)rng.NextDouble() * 0.10f,
                age = 0f,
                lifetime = 0.55f + (float)rng.NextDouble() * 0.35f,
                slice = slice,
                gravityScale = 1f,
                collideWithWorld = true
            };
        }
    }

    public void SpawnFurnaceParticles(Vector3 furnaceCenter)
    {
        if (blockMaterial == null || activeCount >= MaxParticles)
            return;

        bool spawnEmber = rng.NextDouble() < 0.42;
        int slice = VoxelBlocks.GetParticleTextureSlice(spawnEmber ? VoxelBlocks.Glowstone : VoxelBlocks.CoalOre);

        Vector3 offset = new Vector3(
            (float)(rng.NextDouble() - 0.5) * 0.42f,
            0.35f + (float)rng.NextDouble() * 0.25f,
            (float)(rng.NextDouble() - 0.5) * 0.42f);

        particles[activeCount++] = new DebrisParticle
        {
            position = furnaceCenter + offset,
            velocity = new Vector3(
                (float)(rng.NextDouble() - 0.5) * 0.25f,
                0.55f + (float)rng.NextDouble() * 0.55f,
                (float)(rng.NextDouble() - 0.5) * 0.25f),
            euler = new Vector3((float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f, 0f),
            spin = new Vector3(40f, 80f, 40f),
            size = spawnEmber ? (0.055f + (float)rng.NextDouble() * 0.03f) : (0.09f + (float)rng.NextDouble() * 0.05f),
            age = 0f,
            lifetime = spawnEmber ? 0.55f : 1.05f,
            slice = slice,
            gravityScale = -0.05f,
            collideWithWorld = false
        };
    }

    public void SpawnUnderwaterBubbles(Vector3 origin, int count = 2)
    {
        if (blockMaterial == null)
            return;

        int slice = VoxelBlocks.GetParticleTextureSlice(VoxelBlocks.Water);
        for (int i = 0; i < count; i++)
        {
            if (activeCount >= MaxParticles)
                break;

            Vector3 offset = new Vector3(
                (float)(rng.NextDouble() - 0.5) * 1.4f,
                (float)(rng.NextDouble() - 0.5) * 0.6f,
                (float)(rng.NextDouble() - 0.5) * 1.4f);

            particles[activeCount++] = new DebrisParticle
            {
                position = origin + offset,
                velocity = new Vector3(
                    (float)(rng.NextDouble() - 0.5) * 0.25f,
                    0.85f + (float)rng.NextDouble() * 0.65f,
                    (float)(rng.NextDouble() - 0.5) * 0.25f),
                euler = new Vector3((float)rng.NextDouble() * 180f, (float)rng.NextDouble() * 360f, 0f),
                spin = new Vector3(90f, 120f, 60f),
                size = 0.055f + (float)rng.NextDouble() * 0.04f,
                age = 0f,
                lifetime = 0.70f + (float)rng.NextDouble() * 0.45f,
                slice = slice,
                gravityScale = -0.10f,
                collideWithWorld = false
            };
        }
    }

    public void ClearAllParticles()
    {
        activeCount = 0;
    }

    void Update()
    {
        if (activeCount == 0 || blockMaterial == null) return;

        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        for (int i = activeCount - 1; i >= 0; i--)
        {
            DebrisParticle p = particles[i];
            p.age += dt;
            if (p.age >= p.lifetime)
            {
                particles[i] = particles[--activeCount];
                continue;
            }

            p.velocity.y -= 20f * p.gravityScale * dt;
            Vector3 nextPos = p.position + p.velocity * dt;

            if (p.collideWithWorld && isSolid != null && isSolid(Vector3Int.FloorToInt(nextPos)))
            {
                nextPos = p.position;
                p.velocity.y = Mathf.Abs(p.velocity.y) * 0.32f;
                p.velocity.x *= 0.6f;
                p.velocity.z *= 0.6f;
            }

            p.position = nextPos;
            p.euler += p.spin * dt;
            particles[i] = p;

            float t = p.age / p.lifetime;
            float scale = p.size * (t > 0.7f ? (1f - (t - 0.7f) / 0.3f) : 1f);
            if (scale > 0.01f)
            {
                Mesh mesh = GetOrCreateCubeMesh(p.slice);
                Matrix4x4 mat = Matrix4x4.TRS(p.position, Quaternion.Euler(p.euler), Vector3.one * scale);
                Graphics.DrawMesh(mesh, mat, blockMaterial, 0);
            }
        }
    }

    Mesh GetOrCreateCubeMesh(int slice)
    {
        if (cubeMeshes.TryGetValue(slice, out Mesh existing))
            return existing;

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
            uvs[b + 0] = new Vector2(0.15f, 0.15f);
            uvs[b + 1] = new Vector2(0.55f, 0.15f);
            uvs[b + 2] = new Vector2(0.55f, 0.55f);
            uvs[b + 3] = new Vector2(0.15f, 0.55f);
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

        cubeMeshes[slice] = mesh;
        return mesh;
    }

    void OnDestroy()
    {
        foreach (var m in cubeMeshes.Values)
            if (m != null) Destroy(m);
        cubeMeshes.Clear();
    }
}
