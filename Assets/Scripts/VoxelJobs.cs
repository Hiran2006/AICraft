using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

public static class VoxelBlocks
{
    public const byte Air = 0;
    public const byte Grass = 1;
    public const byte Dirt = 2;
    public const byte Stone = 3;
    public const byte OakLog = 4;
    public const byte OakLeaves = 5;
    public const byte CoalOre = 6;
    public const byte IronOre = 7;
    public const byte Water = 8;
    public const byte Glass = 9;
    public const byte OakPlanks = 10;
    public const byte StoneBricks = 11;
    public const byte Glowstone = 12;
    public const byte Sand = 13;
    public const byte Sandstone = 14;
    public const byte Snow = 15;
    public const byte Cactus = 16;
    public const byte CraftingTable = 17;
    public const byte Furnace = 18;
    public const byte Chest = 19;

    // Non-placeable crafting items & tools
    public const byte IronIngot = 20;
    public const byte WoodPickaxe = 21;
    public const byte StonePickaxe = 22;
    public const byte IronPickaxe = 23;
    public const byte WoodAxe = 24;
    public const byte StoneAxe = 25;
    public const byte IronAxe = 26;
    public const byte WoodShovel = 27;
    public const byte StoneShovel = 28;
    public const byte IronShovel = 29;
    public const byte Apple = 30;
    public const byte WoodSword = 31;
    public const byte StoneSword = 32;
    public const byte IronSword = 33;

    public static bool IsPlaceableBlock(byte id) => id > 0 && id < 20;
    public static bool IsTool(byte id) => (id >= WoodPickaxe && id <= IronShovel) || (id >= WoodSword && id <= IronSword);
    public static bool IsEdible(byte id) => id == Apple;

    public static int GetAttackDamage(byte heldID)
    {
        switch (heldID)
        {
            case WoodSword: return 5;
            case StoneSword: return 7;
            case IronSword: return 9;
            case WoodPickaxe:
            case StonePickaxe:
            case IronPickaxe:
            case WoodAxe:
            case StoneAxe:
            case IronAxe:
            case WoodShovel:
            case StoneShovel:
            case IronShovel:
                return 3;
            default:
                return 2;
        }
    }
    public static bool IsTransparent(byte id) => id == Water || id == Glass;
    public static bool IsOpaque(byte id) => id != Air && !IsTransparent(id);
    public static bool IsSolid(byte id) => id != Air && id != Water;
    public static bool IsWater(byte id) => id == Water;
    public static byte GetEmission(byte id) => (id == Glowstone) ? (byte)15 : (byte)0;

    public static float GetMiningSpeedMultiplier(byte heldID, byte targetBlockID)
    {
        if (!IsTool(heldID)) return 1f;

        bool isAxeTarget = targetBlockID == OakLog || targetBlockID == OakPlanks || targetBlockID == Cactus || targetBlockID == OakLeaves
                        || targetBlockID == CraftingTable || targetBlockID == Chest;
        bool isPickTarget = targetBlockID == Stone || targetBlockID == StoneBricks || targetBlockID == Sandstone
                         || targetBlockID == CoalOre || targetBlockID == IronOre || targetBlockID == Glowstone
                         || targetBlockID == Glass || targetBlockID == Furnace;
        bool isShovelTarget = targetBlockID == Dirt || targetBlockID == Grass || targetBlockID == Sand || targetBlockID == Snow;

        if ((heldID == WoodPickaxe && isPickTarget) || (heldID == WoodAxe && isAxeTarget) || (heldID == WoodShovel && isShovelTarget))
            return 2.2f;
        if ((heldID == StonePickaxe && isPickTarget) || (heldID == StoneAxe && isAxeTarget) || (heldID == StoneShovel && isShovelTarget))
            return 3.6f;
        if ((heldID == IronPickaxe && isPickTarget) || (heldID == IronAxe && isAxeTarget) || (heldID == IronShovel && isShovelTarget))
            return 5.5f;

        return 1f;
    }

    public static float GetBreakDuration(byte id)
    {
        switch (id)
        {
            case OakLeaves:
            case Glass:
            case Snow:
            case Sand:
                return 0.25f;
            case Dirt:
            case Grass:
            case Cactus:
                return 0.45f;
            case OakLog:
            case OakPlanks:
            case CraftingTable:
            case Chest:
                return 0.85f;
            case Stone:
            case StoneBricks:
            case Sandstone:
            case CoalOre:
            case Glowstone:
            case Furnace:
                return 1.20f;
            case IronOre:
                return 1.60f;
            default:
                return 0.50f;
        }
    }

    public static int GetParticleTextureSlice(byte id)
    {
        switch (id)
        {
            case Grass: return 1;
            case Dirt: return 2;
            case Stone: return 3;
            case OakLog: return 4;
            case OakLeaves: return 6;
            case CoalOre: return 7;
            case IronOre: return 8;
            case Water: return 9;
            case Glass: return 10;
            case OakPlanks: return 11;
            case StoneBricks: return 12;
            case Glowstone: return 13;
            case Sand: return 14;
            case Sandstone: return 15;
            case Snow: return 16;
            case Cactus: return 17;
            case CraftingTable: return 20;
            case Furnace: return 21;
            case Chest: return 23;
            default: return 3;
        }
    }
}

[StructLayout(LayoutKind.Sequential)]
public struct VoxelVertex
{
    public float3 position;
    public float3 normal;
    public float2 uv;
    public float texIndex;
    public float3 lightData; // x = skyLight (0..1), y = blockLight (0..1), z = vertexAO (0.42..1)
}
[BurstCompile]
public struct GeneratePaddedTerrainJob : IJobParallelFor
{
    public const int SeaLevel = 14;

    [WriteOnly] public NativeArray<byte> paddedVoxels;
    public int3 chunkOriginWorld;
    public int paddedSize;
    public int worldSeed;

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
            paddedVoxels[index] = VoxelBlocks.Stone; // Stone bedrock
            return;
        }

        int surfaceY = GetSurfaceHeight(wx, wz, worldSeed);
        int biome = GetBiome(wx, wz, worldSeed);

        // Above ground: check deterministic trees/cacti, otherwise fill sea-level basins with water
        if (wy > surfaceY)
        {
            byte structVoxel = SampleSurfaceStructureVoxel(wx, wy, wz, worldSeed);
            if (structVoxel != VoxelBlocks.Air)
            {
                paddedVoxels[index] = structVoxel;
                return;
            }

            paddedVoxels[index] = (wy <= SeaLevel) ? VoxelBlocks.Water : VoxelBlocks.Air;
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
            paddedVoxels[index] = VoxelBlocks.Air; // Cave air
            return;
        }

        // Biome-aware surface and sub-surface stratigraphy
        if (wy == surfaceY)
        {
            if (biome == BiomeDesert)
                paddedVoxels[index] = VoxelBlocks.Sand;
            else if (biome == BiomeSnow && surfaceY >= SeaLevel)
                paddedVoxels[index] = VoxelBlocks.Snow;
            else if (surfaceY <= SeaLevel + 1)
                paddedVoxels[index] = (surfaceY >= SeaLevel - 1) ? VoxelBlocks.Sand : VoxelBlocks.Dirt;
            else
                paddedVoxels[index] = VoxelBlocks.Grass;
        }
        else if (wy >= surfaceY - 3)
        {
            paddedVoxels[index] = (biome == BiomeDesert) ? VoxelBlocks.Sandstone : VoxelBlocks.Dirt;
        }
        else
        {
            float3 orePos = new float3(wx * 0.16f, wy * 0.16f, wz * 0.16f);
            float coalNoise = noise.snoise(orePos + new float3(12.3f, 45.6f, 78.9f));
            if (coalNoise > 0.66f)
            {
                paddedVoxels[index] = VoxelBlocks.CoalOre;
                return;
            }

            if (wy < 22)
            {
                float ironNoise = noise.snoise(orePos * 1.2f + new float3(98.7f, 65.4f, 32.1f));
                if (ironNoise > 0.70f)
                {
                    paddedVoxels[index] = VoxelBlocks.IronOre;
                    return;
                }
            }

            paddedVoxels[index] = VoxelBlocks.Stone;
        }
    }

    public const int BiomePlains = 0;
    public const int BiomeForest = 1;
    public const int BiomeDesert = 2;
    public const int BiomeSnow = 3;

    public static float2 GetSeedOffset(int seed)
    {
        uint h = math.hash(new int2(seed, seed ^ 0x517cc1b7));
        return new float2((h & 0xFFFFu) * 0.13f, ((h >> 16) & 0xFFFFu) * 0.17f);
    }

    public static int GetBiome(int wx, int wz, int seed = 0)
    {
        float2 off = GetSeedOffset(seed);
        float temp = noise.snoise(new float2(wx * 0.0065f + 123.4f + off.x, wz * 0.0065f + 567.8f + off.y));
        float moist = noise.snoise(new float2(wx * 0.0075f - 432.1f + off.y, wz * 0.0075f + 219.3f - off.x));

        if (temp > 0.28f) return BiomeDesert;
        if (temp < -0.25f) return BiomeSnow;
        if (moist > 0.14f) return BiomeForest;
        return BiomePlains;
    }

    public static int GetSurfaceHeight(int wx, int wz, int seed = 0)
    {
        float2 off = GetSeedOffset(seed);
        float n1 = noise.snoise(new float2(wx * 0.02f + off.x, wz * 0.02f + off.y)) * 12f;
        float n2 = noise.snoise(new float2(wx * 0.07f - off.y, wz * 0.07f + off.x)) * 3f;
        float temp = noise.snoise(new float2(wx * 0.0065f + 123.4f + off.x, wz * 0.0065f + 567.8f + off.y));

        // Smoothly elevate cold snowy peaks while softening desert dunes
        float snowBoost = math.saturate((-temp - 0.20f) * 3.0f) * 8f;
        float desertFlatten = math.saturate((temp - 0.22f) * 3.0f) * 0.45f;
        float heightScale = 1f - desertFlatten;

        return (int)math.floor(18f + (n1 + n2) * heightScale + snowBoost);
    }

    static bool HasTreeRootAt(int tx, int tz, int biome, int seed)
    {
        if (biome == BiomeDesert) return false;

        uint h = math.hash(new int3(tx, tz, seed));
        uint mask = (biome == BiomeForest) ? 15u : ((biome == BiomeSnow) ? 127u : 63u);
        if ((h & mask) != 0u) return false;

        // Suppress neighbors within 2 blocks so trunks never merge
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                if (dx == 0 && dz == 0) continue;
                int nbBiome = GetBiome(tx + dx, tz + dz, seed);
                if (nbBiome == BiomeDesert) continue;
                uint nbMask = (nbBiome == BiomeForest) ? 15u : ((nbBiome == BiomeSnow) ? 127u : 63u);
                uint nh = math.hash(new int3(tx + dx, tz + dz, seed));
                if ((nh & nbMask) == 0u && nh < h) return false;
            }
        }
        return true;
    }

    static bool HasCactusAt(int wx, int wz, int seed)
    {
        if (GetBiome(wx, wz, seed) != BiomeDesert) return false;
        uint h = math.hash(new int3(wx * 13 + 7, wz * 17 + 11, seed));
        return (h & 63u) == 0u;
    }

    static byte SampleSurfaceStructureVoxel(int wx, int wy, int wz, int seed)
    {
        // Desert cacti (single column 2..3 blocks tall)
        if (HasCactusAt(wx, wz, seed))
        {
            int rootY = GetSurfaceHeight(wx, wz, seed);
            if (rootY > SeaLevel)
            {
                int cactusH = 2 + (int)(math.hash(new int3(wx, wz, seed)) % 2u);
                if (wy > rootY && wy <= rootY + cactusH)
                    return VoxelBlocks.Cactus;
            }
        }

        // Oak trees
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                int tx = wx + dx;
                int tz = wz + dz;
                int biome = GetBiome(tx, tz, seed);
                if (!HasTreeRootAt(tx, tz, biome, seed)) continue;

                int rootY = GetSurfaceHeight(tx, tz, seed);
                if (rootY <= SeaLevel || (biome == BiomeSnow && rootY > 28)) continue;

                int trunkHeight = 4 + (int)(math.hash(new int2(tx * 3, tz * 7)) % 3u); // 4..6 blocks tall
                int canopyBase = rootY + trunkHeight - 2;
                int canopyTop = rootY + trunkHeight + 1;

                // Trunk column (overrides leaves at center)
                if (dx == 0 && dz == 0 && wy > rootY && wy <= rootY + trunkHeight)
                    return VoxelBlocks.OakLog;

                // Leaf canopy
                if (wy >= canopyBase && wy <= canopyTop)
                {
                    int radius = (wy == canopyTop) ? 1 : 2;
                    int adx = math.abs(dx);
                    int adz = math.abs(dz);
                    if (adx <= radius && adz <= radius)
                    {
                        if ((wy == canopyBase || wy == canopyTop) && adx == radius && adz == radius)
                            continue;
                        return VoxelBlocks.OakLeaves;
                    }
                }
            }
        }
        return VoxelBlocks.Air;
    }
}
[BurstCompile]
public struct OverlaySavedInteriorJob : IJob
{
    [ReadOnly] public NativeArray<byte> savedInterior;
    public NativeArray<byte> paddedVoxels;
    public int chunkSize;
    public int paddedSize;

    public void Execute()
    {
        int index = 0;
        for (int y = 0; y < chunkSize; y++)
        {
            for (int z = 0; z < chunkSize; z++)
            {
                for (int x = 0; x < chunkSize; x++)
                {
                    int paddedIdx = (x + 1) + paddedSize * ((z + 1) + paddedSize * (y + 1));
                    paddedVoxels[paddedIdx] = savedInterior[index++];
                }
            }
        }
    }
}

[BurstCompile]
public struct ComputeChunkLightJob : IJob
{
    [ReadOnly] public NativeArray<byte> paddedVoxels;
    public NativeArray<byte> paddedLight; // High nibble: sky (0..15), Low nibble: block (0..15)
    public int3 chunkOriginWorld;
    public int paddedSize;
    public int worldSeed;
    public bool seedFromBorder;
    public bool hasTopNeighborLight;
    public bool clearBlockLightBeforeSeed;

    public void Execute()
    {
        int n = paddedSize;
        int n2 = n * n;
        int total = n * n2;

        NativeList<int> skyQueue = new NativeList<int>(1024, Allocator.Temp);
        NativeList<int> blockQueue = new NativeList<int>(512, Allocator.Temp);

        if (!seedFromBorder)
        {
            for (int i = 0; i < total; i++)
                paddedLight[i] = 0;
        }
        else
        {
            for (int py = 0; py < n; py++)
            {
                for (int pz = 0; pz < n; pz++)
                {
                    for (int px = 0; px < n; px++)
                    {
                        int idx = px + n * (pz + n * py);
                        bool isBorder = px == 0 || px == n - 1 || py == 0 || py == n - 1 || pz == 0 || pz == n - 1;
                        if (!isBorder)
                        {
                            paddedLight[idx] = 0;
                        }
                        else
                        {
                            byte val = clearBlockLightBeforeSeed ? (byte)(paddedLight[idx] & 0xF0) : paddedLight[idx];
                            paddedLight[idx] = val;
                            if (((val >> 4) & 0xF) > 1) skyQueue.Add(idx);
                            if ((val & 0xF) > 1) blockQueue.Add(idx);
                        }
                    }
                }
            }
        }

        // 1. Top-down sky column propagation across padded grid
        int topY = n - 1;
        int topWorldY = chunkOriginWorld.y + (n - 2);
        for (int pz = 0; pz < n; pz++)
        {
            int wz = chunkOriginWorld.z + (pz - 1);
            for (int px = 0; px < n; px++)
            {
                int wx = chunkOriginWorld.x + (px - 1);
                int topIdx = px + n * (pz + n * topY);
                int sky = hasTopNeighborLight
                    ? ((paddedLight[topIdx] >> 4) & 0xF)
                    : (topWorldY > GeneratePaddedTerrainJob.GetSurfaceHeight(wx, wz, worldSeed) ? 15 : 0);

                for (int py = topY; py >= 0; py--)
                {
                    int idx = px + n * (pz + n * py);
                    byte vox = paddedVoxels[idx];
                    if (VoxelBlocks.IsOpaque(vox))
                    {
                        sky = 0;
                    }
                    else if (VoxelBlocks.IsWater(vox))
                    {
                        sky = math.max(0, sky - 2);
                    }

                    byte cur = paddedLight[idx];
                    int curSky = (cur >> 4) & 0xF;
                    if (sky > curSky)
                    {
                        paddedLight[idx] = (byte)((sky << 4) | (cur & 0xF));
                    }
                    else
                    {
                        sky = curSky;
                    }
                }
            }
        }

        // Seed horizontal sky flood-fill + emissive Glowstone block lights
        for (int i = 0; i < total; i++)
        {
            byte val = paddedLight[i];
            if (((val >> 4) & 0xF) > 1)
                skyQueue.Add(i);

            byte emit = VoxelBlocks.GetEmission(paddedVoxels[i]);
            if (emit > 0)
            {
                byte curBlock = (byte)(val & 0xF);
                if (emit > curBlock)
                    paddedLight[i] = (byte)((val & 0xF0) | emit);
                blockQueue.Add(i);
            }
        }

        // 2. BFS Sky Light
        PropagateChannel(skyQueue, true, n, n2);

        // 3. BFS Block Light
        PropagateChannel(blockQueue, false, n, n2);

        skyQueue.Dispose();
        blockQueue.Dispose();
    }

    void PropagateChannel(NativeList<int> queue, bool isSky, int n, int n2)
    {
        int head = 0;
        while (head < queue.Length)
        {
            int idx = queue[head++];
            int px = idx % n;
            int pz = (idx / n) % n;
            int py = idx / n2;

            byte packed = paddedLight[idx];
            int level = isSky ? ((packed >> 4) & 0xF) : (packed & 0xF);
            if (level <= 1) continue;

            if (px > 0) TrySpread(idx - 1, level, isSky, queue);
            if (px < n - 1) TrySpread(idx + 1, level, isSky, queue);
            if (pz > 0) TrySpread(idx - n, level, isSky, queue);
            if (pz < n - 1) TrySpread(idx + n, level, isSky, queue);
            if (py > 0) TrySpread(idx - n2, level, isSky, queue);
            if (py < n - 1) TrySpread(idx + n2, level, isSky, queue);
        }
    }

    void TrySpread(int nIdx, int srcLevel, bool isSky, NativeList<int> queue)
    {
        byte vox = paddedVoxels[nIdx];
        if (VoxelBlocks.IsOpaque(vox)) return;

        int atten = VoxelBlocks.IsWater(vox) ? 2 : 1;
        int nextLevel = srcLevel - atten;
        if (nextLevel <= 0) return;

        byte cur = paddedLight[nIdx];
        int curLevel = isSky ? ((cur >> 4) & 0xF) : (cur & 0xF);
        if (nextLevel <= curLevel) return;

        paddedLight[nIdx] = isSky
            ? (byte)((nextLevel << 4) | (cur & 0xF))
            : (byte)((cur & 0xF0) | nextLevel);

        if (nextLevel > 1)
            queue.Add(nIdx);
    }
}

[BurstCompile]
public struct PaddedGreedyMeshJob : IJob
{
    [ReadOnly] public NativeArray<byte> paddedVoxels;
    [ReadOnly] public NativeArray<byte> paddedLight;
    public int chunkSize;
    public int paddedSize;

    public NativeList<VoxelVertex> vertices;
    public NativeList<int> opaqueTriangles;
    public NativeList<int> transparentTriangles;

    public void Execute()
    {
        NativeArray<int> mask = new NativeArray<int>(chunkSize * chunkSize, Allocator.Temp);
        RunGreedyPass(false, opaqueTriangles, mask);
        RunGreedyPass(true, transparentTriangles, mask);
        mask.Dispose();
    }

    void RunGreedyPass(bool transparentPass, NativeList<int> targetTriangles, NativeArray<int> mask)
    {
        int size = chunkSize;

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
                        int3 posB = x + q;
                        mask[n++] = EvaluateMaskCell(x, posB, d, u, v, transparentPass);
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

                            AddQuad(x, du, dv, d, c > 0, math.abs(c), targetTriangles);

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
    }

    int EvaluateMaskCell(int3 posA, int3 posB, int axis, int uAxis, int vAxis, bool transparentPass)
    {
        byte a = GetPaddedVoxel(posA.x, posA.y, posA.z);
        byte b = GetPaddedVoxel(posB.x, posB.y, posB.z);

        bool frontFace;
        byte blockID;
        int3 airPos;

        if (!transparentPass)
        {
            bool aOpaque = VoxelBlocks.IsOpaque(a);
            bool bOpaque = VoxelBlocks.IsOpaque(b);
            if (aOpaque == bOpaque) return 0;

            frontFace = aOpaque;
            blockID = frontFace ? a : b;
            airPos = frontFace ? posB : posA;
        }
        else
        {
            bool aTrans = VoxelBlocks.IsTransparent(a);
            bool bTrans = VoxelBlocks.IsTransparent(b);
            if (aTrans && b == VoxelBlocks.Air)
            {
                frontFace = true;
                blockID = a;
                airPos = posB;
            }
            else if (bTrans && a == VoxelBlocks.Air)
            {
                frontFace = false;
                blockID = b;
                airPos = posA;
            }
            else if (aTrans && bTrans && a != b)
            {
                if (a == VoxelBlocks.Glass)
                {
                    frontFace = true;
                    blockID = a;
                    airPos = posB;
                }
                else if (b == VoxelBlocks.Glass)
                {
                    frontFace = false;
                    blockID = b;
                    airPos = posA;
                }
                else
                {
                    return 0;
                }
            }
            else
            {
                return 0;
            }
        }

        int texKey = EncodeFaceKey(blockID, axis, frontFace);

        int ao0 = 3, ao1 = 3, ao2 = 3, ao3 = 3;
        if (!transparentPass)
        {
            int3 uDir = int3.zero; uDir[uAxis] = 1;
            int3 vDir = int3.zero; vDir[vAxis] = 1;

            ao0 = ComputeCornerAO(airPos, -uDir, -vDir);
            ao1 = ComputeCornerAO(airPos, uDir, -vDir);
            ao2 = ComputeCornerAO(airPos, uDir, vDir);
            ao3 = ComputeCornerAO(airPos, -uDir, vDir);
        }

        byte lightByte = GetPaddedLight(airPos.x, airPos.y, airPos.z);
        int sky = (lightByte >> 4) & 0xF;
        int blk = lightByte & 0xF;
        int emit = VoxelBlocks.GetEmission(blockID);
        if (emit > blk) blk = emit;

        int aoPacked = ao0 | (ao1 << 2) | (ao2 << 4) | (ao3 << 6);
        int lightPacked = blk | (sky << 4);
        int packedKey = texKey | (aoPacked << 8) | (lightPacked << 16);

        return frontFace ? packedKey : -packedKey;
    }

    int ComputeCornerAO(int3 airPos, int3 sideU, int3 sideV)
    {
        bool s1 = VoxelBlocks.IsOpaque(GetPaddedVoxel(airPos.x + sideU.x, airPos.y + sideU.y, airPos.z + sideU.z));
        bool s2 = VoxelBlocks.IsOpaque(GetPaddedVoxel(airPos.x + sideV.x, airPos.y + sideV.y, airPos.z + sideV.z));
        if (s1 && s2) return 0;

        bool corner = VoxelBlocks.IsOpaque(GetPaddedVoxel(
            airPos.x + sideU.x + sideV.x,
            airPos.y + sideU.y + sideV.y,
            airPos.z + sideU.z + sideV.z));
        return 3 - ((s1 ? 1 : 0) + (s2 ? 1 : 0) + (corner ? 1 : 0));
    }

    byte GetPaddedVoxel(int x, int y, int z)
    {
        int px = x + 1;
        int py = y + 1;
        int pz = z + 1;
        return paddedVoxels[px + paddedSize * (pz + paddedSize * py)];
    }

    byte GetPaddedLight(int x, int y, int z)
    {
        int px = x + 1;
        int py = y + 1;
        int pz = z + 1;
        return paddedLight[px + paddedSize * (pz + paddedSize * py)];
    }

    static int EncodeFaceKey(byte blockID, int axis, bool positive)
    {
        switch (blockID)
        {
            case VoxelBlocks.Grass:
                if (axis == 1 && positive) return 1;  // Slice 0: Grass Top
                if (axis == 1 && !positive) return 3; // Slice 2: Dirt Bottom
                return 2;                             // Slice 1: Grass Side
            case VoxelBlocks.Dirt:
                return 3; // Slice 2: Dirt
            case VoxelBlocks.Stone:
                return 4; // Slice 3: Stone
            case VoxelBlocks.OakLog:
                return (axis == 1) ? 6 : 5; // Slice 5: Log Top/Bottom | Slice 4: Log Side
            case VoxelBlocks.OakLeaves:
                return 7; // Slice 6: Oak Leaves
            case VoxelBlocks.CoalOre:
                return 8; // Slice 7: Coal Ore
            case VoxelBlocks.IronOre:
                return 9; // Slice 8: Iron Ore
            case VoxelBlocks.Water:
                return 10; // Slice 9: Water
            case VoxelBlocks.Glass:
                return 11; // Slice 10: Glass
            case VoxelBlocks.OakPlanks:
                return 12; // Slice 11: Oak Planks
            case VoxelBlocks.StoneBricks:
                return 13; // Slice 12: Stone Bricks
            case VoxelBlocks.Glowstone:
                return 14; // Slice 13: Glowstone
            case VoxelBlocks.Sand:
                return 15; // Slice 14: Sand
            case VoxelBlocks.Sandstone:
                return 16; // Slice 15: Sandstone
            case VoxelBlocks.Snow:
                return 17; // Slice 16: Snow
            case VoxelBlocks.Cactus:
                return (axis == 1) ? 19 : 18; // Slice 18: Cactus Top/Bottom | Slice 17: Cactus Side
            case VoxelBlocks.CraftingTable:
                return (axis == 1 && positive) ? 20 : 21; // Slice 19: Table Top | Slice 20: Table Side
            case VoxelBlocks.Furnace:
                return (axis == 2 && positive) ? 22 : 23; // Slice 21: Furnace Front | Slice 22: Furnace Stone
            case VoxelBlocks.Chest:
                return (axis == 2 && positive) ? 24 : 25; // Slice 23: Chest Front | Slice 24: Chest Wood
            default:
                return 4; // Fallback: Stone
        }
    }

    static float AoToShade(int ao)
    {
        switch (ao)
        {
            case 0: return 0.42f;
            case 1: return 0.62f;
            case 2: return 0.81f;
            default: return 1.00f;
        }
    }

    void AddQuad(int3 origin, int3 du, int3 dv, int axis, bool frontFace, int packedKey, NativeList<int> targetTriangles)
    {
        int texIndex = (packedKey & 0xFF) - 1;
        int ao0 = (packedKey >> 8) & 0x3;
        int ao1 = (packedKey >> 10) & 0x3;
        int ao2 = (packedKey >> 12) & 0x3;
        int ao3 = (packedKey >> 14) & 0x3;
        float blockL = ((packedKey >> 16) & 0xF) / 15f;
        float skyL = ((packedKey >> 20) & 0xF) / 15f;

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

        vertices.Add(new VoxelVertex { position = p0, normal = normal, uv = uv0, texIndex = texIndex, lightData = new float3(skyL, blockL, AoToShade(ao0)) });
        vertices.Add(new VoxelVertex { position = p1, normal = normal, uv = uv1, texIndex = texIndex, lightData = new float3(skyL, blockL, AoToShade(ao1)) });
        vertices.Add(new VoxelVertex { position = p2, normal = normal, uv = uv2, texIndex = texIndex, lightData = new float3(skyL, blockL, AoToShade(ao2)) });
        vertices.Add(new VoxelVertex { position = p3, normal = normal, uv = uv3, texIndex = texIndex, lightData = new float3(skyL, blockL, AoToShade(ao3)) });

        bool flipDiag = (ao0 + ao2) < (ao1 + ao3);
        if (frontFace)
        {
            if (!flipDiag)
            {
                targetTriangles.Add(vStart + 0); targetTriangles.Add(vStart + 1); targetTriangles.Add(vStart + 2);
                targetTriangles.Add(vStart + 0); targetTriangles.Add(vStart + 2); targetTriangles.Add(vStart + 3);
            }
            else
            {
                targetTriangles.Add(vStart + 1); targetTriangles.Add(vStart + 2); targetTriangles.Add(vStart + 3);
                targetTriangles.Add(vStart + 1); targetTriangles.Add(vStart + 3); targetTriangles.Add(vStart + 0);
            }
        }
        else
        {
            if (!flipDiag)
            {
                targetTriangles.Add(vStart + 0); targetTriangles.Add(vStart + 2); targetTriangles.Add(vStart + 1);
                targetTriangles.Add(vStart + 0); targetTriangles.Add(vStart + 3); targetTriangles.Add(vStart + 2);
            }
            else
            {
                targetTriangles.Add(vStart + 1); targetTriangles.Add(vStart + 3); targetTriangles.Add(vStart + 2);
                targetTriangles.Add(vStart + 1); targetTriangles.Add(vStart + 0); targetTriangles.Add(vStart + 3);
            }
        }
    }
}