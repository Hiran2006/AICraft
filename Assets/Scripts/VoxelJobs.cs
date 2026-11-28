using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

[StructLayout(LayoutKind.Sequential)]
public struct VoxelVertex
{
    public float3 position;
    public float3 normal;
    public float2 uv;
    public float texIndex;
}
[BurstCompile]
public struct GeneratePaddedTerrainJob : IJobParallelFor
{
    [WriteOnly] public NativeArray<byte> paddedVoxels;
    public int3 chunkOriginWorld;
    public int paddedSize;

    public void Execute(int index)
    {
        int x = index % paddedSize;
        int z = (index / paddedSize) % paddedSize;
        int y = index / (paddedSize * paddedSize);

        int wx = chunkOriginWorld.x + (x - 1);
        int wy = chunkOriginWorld.y + (y - 1);
        int wz = chunkOriginWorld.z + (z - 1);

        if (wy <= 0)
        {
            paddedVoxels[index] = 3; // Stone bedrock
            return;
        }

        int surfaceY = GetSurfaceHeight(wx, wz);

        // Above ground: check deterministic tree structures
        if (wy > surfaceY)
        {
            paddedVoxels[index] = SampleTreeVoxel(wx, wy, wz);
            return;
        }

        // Underground 3D caves
        float3 cavePos = new float3(wx * 0.045f, wy * 0.065f, wz * 0.045f);
        float cheese = noise.snoise(cavePos * 0.75f);
        float tunnelA = math.abs(noise.snoise(cavePos + new float3(31.4f, 17.2f, 53.8f)));
        float tunnelB = math.abs(noise.snoise(cavePos * 1.15f + new float3(91.7f, 42.1f, 11.3f)));
        bool isTunnel = (tunnelA + tunnelB) < 0.14f;

        float surfaceDepth = surfaceY - wy;
        float cheeseThreshold = (surfaceDepth < 4f) ? 0.68f : 0.48f;

        if (cheese > cheeseThreshold || (isTunnel && surfaceDepth > 2f))
        {
            paddedVoxels[index] = 0; // Cave air
            return;
        }

        // Solid ground layers + underground ore pockets
        if (wy == surfaceY)
        {
            paddedVoxels[index] = 1; // Grass
        }
        else if (wy >= surfaceY - 3)
        {
            paddedVoxels[index] = 2; // Dirt
        }
        else
        {
            float3 orePos = new float3(wx * 0.16f, wy * 0.16f, wz * 0.16f);
            float coalNoise = noise.snoise(orePos + new float3(12.3f, 45.6f, 78.9f));
            if (coalNoise > 0.66f)
            {
                paddedVoxels[index] = 6; // Coal Ore
                return;
            }

            if (wy < 22)
            {
                float ironNoise = noise.snoise(orePos * 1.2f + new float3(98.7f, 65.4f, 32.1f));
                if (ironNoise > 0.70f)
                {
                    paddedVoxels[index] = 7; // Iron Ore
                    return;
                }
            }

            paddedVoxels[index] = 3; // Stone
        }
    }

    static int GetSurfaceHeight(int wx, int wz)
    {
        float n1 = noise.snoise(new float2(wx * 0.02f, wz * 0.02f)) * 12f;
        float n2 = noise.snoise(new float2(wx * 0.07f, wz * 0.07f)) * 3f;
        return (int)math.floor(18f + n1 + n2);
    }

    static bool HasTreeRootAt(int tx, int tz)
    {
        // Deterministic spatial hash with spacing check
        uint h = math.hash(new int2(tx, tz));
        if ((h & 63u) != 0u) return false; // ~1.56% chance

        // Suppress neighbors within 2 blocks so trunks never merge
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                if (dx == 0 && dz == 0) continue;
                uint nh = math.hash(new int2(tx + dx, tz + dz));
                if ((nh & 63u) == 0u && nh < h) return false;
            }
        }
        return true;
    }

    static byte SampleTreeVoxel(int wx, int wy, int wz)
    {
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                int tx = wx + dx;
                int tz = wz + dz;
                if (!HasTreeRootAt(tx, tz)) continue;

                int rootY = GetSurfaceHeight(tx, tz);
                int trunkHeight = 4 + (int)(math.hash(new int2(tx * 3, tz * 7)) % 3u); // 4..6 blocks tall
                int canopyBase = rootY + trunkHeight - 2;
                int canopyTop = rootY + trunkHeight + 1;

                // Trunk column (overrides leaves at center)
                if (dx == 0 && dz == 0 && wy > rootY && wy <= rootY + trunkHeight)
                    return 4; // Oak Log

                // Leaf canopy
                if (wy >= canopyBase && wy <= canopyTop)
                {
                    int radius = (wy == canopyTop) ? 1 : 2;
                    int adx = math.abs(dx);
                    int adz = math.abs(dz);
                    if (adx <= radius && adz <= radius)
                    {
                        // Trim outer corners on top/bottom canopy layers for rounded silhouette
                        if ((wy == canopyBase || wy == canopyTop) && adx == radius && adz == radius)
                            continue;
                        return 5; // Oak Leaves
                    }
                }
            }
        }
        return 0;
    }
}
[BurstCompile]
public struct PaddedGreedyMeshJob : IJob
{
    [ReadOnly] public NativeArray<byte> paddedVoxels;
    public int chunkSize;
    public int paddedSize;

    public NativeList<VoxelVertex> vertices;
    public NativeList<int> triangles;

    public void Execute()
    {
        int size = chunkSize;
        NativeArray<int> mask = new NativeArray<int>(size * size, Allocator.Temp);

        for (int d = 0; d < 3; d++)
        {
            int u = (d + 1) % 3;
            int v = (d + 2) % 3;

            int3 x = int3.zero;
            int3 q = int3.zero;
            q[d] = 1;

            for (x[d] = -1; x[d] < size;)
            {
                int n = 0;
                for (x[v] = 0; x[v] < size; x[v]++)
                {
                    for (x[u] = 0; x[u] < size; x[u]++)
                    {
                        byte a = GetPaddedVoxel(x.x, x.y, x.z);
                        byte b = GetPaddedVoxel(x.x + q.x, x.y + q.y, x.z + q.z);

                        if ((a != 0) == (b != 0))
                            mask[n++] = 0;
                        else if (a != 0)
                            mask[n++] = EncodeFaceKey(a, d, true);
                        else
                            mask[n++] = -EncodeFaceKey(b, d, false);
                    }
                }

                x[d]++;
                n = 0;

                for (int j = 0; j < size; j++)
                {
                    for (int i = 0; i < size;)
                    {
                        int c = mask[n];
                        if (c != 0)
                        {
                            int w = 1;
                            while (i + w < size && mask[n + w] == c) w++;

                            int h = 1;
                            bool done = false;
                            while (j + h < size)
                            {
                                for (int k = 0; k < w; k++)
                                {
                                    if (mask[n + k + h * size] != c) { done = true; break; }
                                }
                                if (done) break;
                                h++;
                            }

                            x[u] = i;
                            x[v] = j;

                            int3 du = int3.zero; du[u] = w;
                            int3 dv = int3.zero; dv[v] = h;

                            int texIndex = math.abs(c) - 1;
                            AddQuad(x, du, dv, d, c > 0, texIndex);

                            for (int l = 0; l < h; l++)
                                for (int k = 0; k < w; k++)
                                    mask[n + k + l * size] = 0;

                            i += w;
                            n += w;
                        }
                        else
                        {
                            i++;
                            n++;
                        }
                    }
                }
            }
        }
        mask.Dispose();
    }

    byte GetPaddedVoxel(int x, int y, int z)
    {
        int px = x + 1;
        int py = y + 1;
        int pz = z + 1;
        return paddedVoxels[px + paddedSize * (pz + paddedSize * py)];
    }

    int EncodeFaceKey(byte blockID, int axis, bool positive)
    {
        switch (blockID)
        {
            case 1: // Grass
                if (axis == 1 && positive) return 1;  // Slice 0: Grass Top
                if (axis == 1 && !positive) return 3; // Slice 2: Dirt Bottom
                return 2;                             // Slice 1: Grass Side
            case 2: // Dirt
                return 3; // Slice 2: Dirt
            case 3: // Stone
                return 4; // Slice 3: Stone
            case 4: // Oak Log
                return (axis == 1) ? 6 : 5; // Slice 5: Log Top/Bottom | Slice 4: Log Side
            case 5: // Oak Leaves
                return 7; // Slice 6: Oak Leaves
            case 6: // Coal Ore
                return 8; // Slice 7: Coal Ore
            case 7: // Iron Ore
                return 9; // Slice 8: Iron Ore
            default:
                return 4; // Fallback: Stone
        }
    }

    void AddQuad(int3 origin, int3 du, int3 dv, int axis, bool frontFace, int texIndex)
    {
        int vStart = vertices.Length;
        float3 p0 = origin;
        float3 p1 = origin + du;
        float3 p2 = origin + du + dv;
        float3 p3 = origin + dv;

        float3 normal = math.normalize(math.cross(du, dv)) * (frontFace ? 1f : -1f);
        float w = math.length(du);
        float h = math.length(dv);

        float2 uv0, uv1, uv2, uv3;

        if (axis == 0)
        {
            // X-axis walls: du is vertical (Y), dv is horizontal (Z) -> swap UV axes so Y maps to V (up)
            uv0 = new float2(0, 0);
            uv1 = new float2(0, w);
            uv2 = new float2(h, w);
            uv3 = new float2(h, 0);
        }
        else
        {
            // Y-axis (top/bottom) and Z-axis walls: du is horizontal, dv is vertical (Y)
            uv0 = new float2(0, 0);
            uv1 = new float2(w, 0);
            uv2 = new float2(w, h);
            uv3 = new float2(0, h);
        }

        vertices.Add(new VoxelVertex { position = p0, normal = normal, uv = uv0, texIndex = texIndex });
        vertices.Add(new VoxelVertex { position = p1, normal = normal, uv = uv1, texIndex = texIndex });
        vertices.Add(new VoxelVertex { position = p2, normal = normal, uv = uv2, texIndex = texIndex });
        vertices.Add(new VoxelVertex { position = p3, normal = normal, uv = uv3, texIndex = texIndex });

        if (frontFace)
        {
            triangles.Add(vStart + 0); triangles.Add(vStart + 1); triangles.Add(vStart + 2);
            triangles.Add(vStart + 0); triangles.Add(vStart + 2); triangles.Add(vStart + 3);
        }
        else
        {
            triangles.Add(vStart + 0); triangles.Add(vStart + 2); triangles.Add(vStart + 1);
            triangles.Add(vStart + 0); triangles.Add(vStart + 3); triangles.Add(vStart + 2);
        }
    }
}