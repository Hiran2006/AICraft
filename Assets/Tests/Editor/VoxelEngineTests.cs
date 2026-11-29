using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

public class VoxelEngineTests
{
    private const int ChunkSize = VoxelChunk.Size;
    private const int PaddedSize = VoxelChunk.PaddedSize;
    private const int PaddedVolume = PaddedSize * PaddedSize * PaddedSize;

    private string tempTestWorldName;
    private GameObject tempRoot;

    [SetUp]
    public void SetUp()
    {
        tempTestWorldName = $"__UnitTestWorld_{Guid.NewGuid():N}";
        tempRoot = new GameObject("VoxelTestRoot");
    }

    [TearDown]
    public void TearDown()
    {
        if (!string.IsNullOrEmpty(tempTestWorldName))
            VoxelSaveSystem.DeleteWorld(tempTestWorldName);
        if (tempRoot != null)
            UnityEngine.Object.DestroyImmediate(tempRoot);
    }

    static int PaddedIndex(int x, int y, int z)
    {
        int px = x + 1;
        int py = y + 1;
        int pz = z + 1;
        return px + PaddedSize * (pz + PaddedSize * py);
    }

    static void FillSolid(NativeArray<byte> voxels, byte blockID)
    {
        for (int i = 0; i < voxels.Length; i++)
            voxels[i] = blockID;
    }

    [Test]
    public void GeneratePaddedTerrainJob_IsDeterministic_ForIdenticalSeedAndCoord()
    {
        var a = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        var b = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        try
        {
            new GeneratePaddedTerrainJob
            {
                paddedVoxels = a,
                chunkOriginWorld = new int3(16, 0, -16),
                paddedSize = PaddedSize,
                worldSeed = 42
            }.Schedule(PaddedVolume, 64).Complete();

            new GeneratePaddedTerrainJob
            {
                paddedVoxels = b,
                chunkOriginWorld = new int3(16, 0, -16),
                paddedSize = PaddedSize,
                worldSeed = 42
            }.Schedule(PaddedVolume, 64).Complete();

            for (int i = 0; i < PaddedVolume; i++)
                Assert.AreEqual(a[i], b[i], $"Voxel mismatch at padded index {i}");
        }
        finally
        {
            a.Dispose();
            b.Dispose();
        }
    }

    [Test]
    public void GeneratePaddedTerrainJob_HighSkyIsAir_AndGroundLevelHasSolidFoundation()
    {
        var sky = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        var ground = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        try
        {
            new GeneratePaddedTerrainJob
            {
                paddedVoxels = sky,
                chunkOriginWorld = new int3(0, 96, 0),
                paddedSize = PaddedSize,
                worldSeed = 777
            }.Schedule(PaddedVolume, 64).Complete();

            for (int i = 0; i < sky.Length; i++)
                Assert.AreEqual(VoxelBlocks.Air, sky[i], "High-altitude chunk should be pure air");

            new GeneratePaddedTerrainJob
            {
                paddedVoxels = ground,
                chunkOriginWorld = new int3(0, 0, 0),
                paddedSize = PaddedSize,
                worldSeed = 777
            }.Schedule(PaddedVolume, 64).Complete();

            int solidCount = 0;
            for (int x = 0; x < ChunkSize; x++)
                for (int z = 0; z < ChunkSize; z++)
                    if (VoxelBlocks.IsSolid(ground[PaddedIndex(x, 0, z)]))
                        solidCount++;

            Assert.AreEqual(ChunkSize * ChunkSize, solidCount, "y=0 foundation across chunk should be solid");
        }
        finally
        {
            sky.Dispose();
            ground.Dispose();
        }
    }

    [Test]
    public void PaddedGreedyMeshJob_CullsPureAirChunk_ToZeroTriangles()
    {
        var voxels = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        var light = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        var verts = new NativeList<VoxelVertex>(Allocator.TempJob);
        var opaqueTris = new NativeList<int>(Allocator.TempJob);
        var transTris = new NativeList<int>(Allocator.TempJob);
        try
        {
            new PaddedGreedyMeshJob
            {
                paddedVoxels = voxels,
                paddedLight = light,
                chunkSize = ChunkSize,
                paddedSize = PaddedSize,
                vertices = verts,
                opaqueTriangles = opaqueTris,
                transparentTriangles = transTris
            }.Schedule().Complete();

            Assert.AreEqual(0, verts.Length);
            Assert.AreEqual(0, opaqueTris.Length);
            Assert.AreEqual(0, transTris.Length);
        }
        finally
        {
            voxels.Dispose();
            light.Dispose();
            verts.Dispose();
            opaqueTris.Dispose();
            transTris.Dispose();
        }
    }

    [Test]
    public void PaddedGreedyMeshJob_CrossChunkPaddingCullsFlushBoundaryFace()
    {
        var voxels = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        var light = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        var verts = new NativeList<VoxelVertex>(Allocator.TempJob);
        var opaqueTris = new NativeList<int>(Allocator.TempJob);
        var transTris = new NativeList<int>(Allocator.TempJob);
        try
        {
            // Place a single Stone cube on the -X boundary (x = 0) and solid Stone neighbor in padding (x = -1).
            voxels[PaddedIndex(0, 5, 5)] = VoxelBlocks.Stone;
            voxels[PaddedIndex(-1, 5, 5)] = VoxelBlocks.Stone;

            new PaddedGreedyMeshJob
            {
                paddedVoxels = voxels,
                paddedLight = light,
                chunkSize = ChunkSize,
                paddedSize = PaddedSize,
                vertices = verts,
                opaqueTriangles = opaqueTris,
                transparentTriangles = transTris
            }.Schedule().Complete();

            // 5 exposed faces * 2 triangles * 3 indices = 30 indices (-X face is culled by padded neighbor).
            Assert.AreEqual(30, opaqueTris.Length);
            Assert.AreEqual(0, transTris.Length);
        }
        finally
        {
            voxels.Dispose();
            light.Dispose();
            verts.Dispose();
            opaqueTris.Dispose();
            transTris.Dispose();
        }
    }

    [Test]
    public void PaddedGreedyMeshJob_SingleBlockHasConsistentD3D11FrontFaceWinding()
    {
        var voxels = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        var light = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        var verts = new NativeList<VoxelVertex>(Allocator.TempJob);
        var opaqueTris = new NativeList<int>(Allocator.TempJob);
        var transTris = new NativeList<int>(Allocator.TempJob);
        try
        {
            voxels[PaddedIndex(5, 5, 5)] = VoxelBlocks.Stone;

            new PaddedGreedyMeshJob
            {
                paddedVoxels = voxels,
                paddedLight = light,
                chunkSize = ChunkSize,
                paddedSize = PaddedSize,
                vertices = verts,
                opaqueTriangles = opaqueTris,
                transparentTriangles = transTris
            }.Schedule().Complete();

            Assert.AreEqual(24, verts.Length);
            Assert.AreEqual(36, opaqueTris.Length);
            Assert.AreEqual(0, transTris.Length);

            for (int t = 0; t < opaqueTris.Length; t += 3)
            {
                VoxelVertex v0 = verts[opaqueTris[t + 0]];
                VoxelVertex v1 = verts[opaqueTris[t + 1]];
                VoxelVertex v2 = verts[opaqueTris[t + 2]];

                float3 geoCross = math.cross(v1.position - v0.position, v2.position - v0.position);
                Assert.Greater(math.dot(geoCross, v0.normal), 0.99f, $"Triangle {t / 3} has inverted D3D11 winding");
            }
        }
        finally
        {
            voxels.Dispose();
            light.Dispose();
            verts.Dispose();
            opaqueTris.Dispose();
            transTris.Dispose();
        }
    }

    [Test]
    public void PaddedGreedyMeshJob_SeparatesWaterIntoTransparentSubmesh()
    {
        var voxels = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        var light = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        var verts = new NativeList<VoxelVertex>(Allocator.TempJob);
        var opaqueTris = new NativeList<int>(Allocator.TempJob);
        var transTris = new NativeList<int>(Allocator.TempJob);
        try
        {
            voxels[PaddedIndex(4, 4, 4)] = VoxelBlocks.Water;

            new PaddedGreedyMeshJob
            {
                paddedVoxels = voxels,
                paddedLight = light,
                chunkSize = ChunkSize,
                paddedSize = PaddedSize,
                vertices = verts,
                opaqueTriangles = opaqueTris,
                transparentTriangles = transTris
            }.Schedule().Complete();

            Assert.AreEqual(0, opaqueTris.Length);
            Assert.AreEqual(36, transTris.Length);
        }
        finally
        {
            voxels.Dispose();
            light.Dispose();
            verts.Dispose();
            opaqueTris.Dispose();
            transTris.Dispose();
        }
    }

    [Test]
    public void PaddedGreedyMeshJob_Axis0WallFaceSwapsUVsToMatchHeightAndWidth()
    {
        var voxels = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        var light = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        var verts = new NativeList<VoxelVertex>(Allocator.TempJob);
        var opaqueTris = new NativeList<int>(Allocator.TempJob);
        var transTris = new NativeList<int>(Allocator.TempJob);
        try
        {
            // Slab: X=4, Y=4..6 (height 3 along Y), Z=4..5 (width 2 along Z).
            for (int y = 4; y <= 6; y++)
                for (int z = 4; z <= 5; z++)
                    voxels[PaddedIndex(4, y, z)] = VoxelBlocks.OakPlanks;

            new PaddedGreedyMeshJob
            {
                paddedVoxels = voxels,
                paddedLight = light,
                chunkSize = ChunkSize,
                paddedSize = PaddedSize,
                vertices = verts,
                opaqueTriangles = opaqueTris,
                transparentTriangles = transTris
            }.Schedule().Complete();

            bool foundSwappedPosXFace = false;
            for (int i = 0; i < verts.Length; i += 4)
            {
                if (verts[i].normal.x > 0.9f)
                {
                    float maxU = 0f, maxV = 0f;
                    for (int k = 0; k < 4; k++)
                    {
                        maxU = math.max(maxU, verts[i + k].uv.x);
                        maxV = math.max(maxV, verts[i + k].uv.y);
                    }
                    // Z width (2) -> uv.x, Y height (3) -> uv.y.
                    Assert.AreEqual(2f, maxU, 0.001f);
                    Assert.AreEqual(3f, maxV, 0.001f);
                    foundSwappedPosXFace = true;
                }
            }
            Assert.IsTrue(foundSwappedPosXFace, "Expected greedy merged +X face with swapped horizontal/vertical UVs");
        }
        finally
        {
            voxels.Dispose();
            light.Dispose();
            verts.Dispose();
            opaqueTris.Dispose();
            transTris.Dispose();
        }
    }

    [Test]
    public void PaddedGreedyMeshJob_ConcaveCornerReducesAmbientOcclusion()
    {
        var voxels = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        var light = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        var verts = new NativeList<VoxelVertex>(Allocator.TempJob);
        var opaqueTris = new NativeList<int>(Allocator.TempJob);
        var transTris = new NativeList<int>(Allocator.TempJob);
        try
        {
            // Floor at (4,3,4) and wall above-adjacent at (5,4,4).
            voxels[PaddedIndex(4, 3, 4)] = VoxelBlocks.Stone;
            voxels[PaddedIndex(5, 4, 4)] = VoxelBlocks.Stone;

            new PaddedGreedyMeshJob
            {
                paddedVoxels = voxels,
                paddedLight = light,
                chunkSize = ChunkSize,
                paddedSize = PaddedSize,
                vertices = verts,
                opaqueTriangles = opaqueTris,
                transparentTriangles = transTris
            }.Schedule().Complete();

            float minTopAO = 1f;
            float maxTopAO = 0f;
            for (int i = 0; i < verts.Length; i++)
            {
                if (verts[i].normal.y > 0.9f && math.abs(verts[i].position.y - 4f) < 0.01f)
                {
                    minTopAO = math.min(minTopAO, verts[i].lightData.z);
                    maxTopAO = math.max(maxTopAO, verts[i].lightData.z);
                }
            }

            Assert.Less(minTopAO, 1f, "Inner corner touching wall should be occluded");
            Assert.AreEqual(1f, maxTopAO, 0.001f, "Open outer corner should have full AO");
        }
        finally
        {
            voxels.Dispose();
            light.Dispose();
            verts.Dispose();
            opaqueTris.Dispose();
            transTris.Dispose();
        }
    }

    [Test]
    public void ComputeChunkLightJob_GlowstoneEmitsAndAttenuatesInEnclosedCave()
    {
        var voxels = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        var light = new NativeArray<byte>(PaddedVolume, Allocator.TempJob);
        try
        {
            // Fill enclosed deep cave shell with Stone and hollow out an interior room (3..12)^3.
            FillSolid(voxels, VoxelBlocks.Stone);
            for (int x = 3; x <= 12; x++)
                for (int y = 3; y <= 12; y++)
                    for (int z = 3; z <= 12; z++)
                        voxels[PaddedIndex(x, y, z)] = VoxelBlocks.Air;

            voxels[PaddedIndex(8, 8, 8)] = VoxelBlocks.Glowstone;

            new ComputeChunkLightJob
            {
                paddedVoxels = voxels,
                paddedLight = light,
                chunkOriginWorld = new int3(0, -16, 0),
                paddedSize = PaddedSize,
                worldSeed = 42,
                seedFromBorder = false,
                hasTopNeighborLight = false,
                clearBlockLightBeforeSeed = true
            }.Schedule().Complete();

            byte glowPacked = light[PaddedIndex(8, 8, 8)];
            byte adj1Packed = light[PaddedIndex(9, 8, 8)];
            byte adj2Packed = light[PaddedIndex(10, 8, 8)];

            Assert.AreEqual(0, (adj1Packed >> 4) & 0xF, "Sealed underground chamber should receive 0 sky light");
            Assert.AreEqual(15, glowPacked & 0xF);
            Assert.AreEqual(14, adj1Packed & 0xF);
            Assert.AreEqual(13, adj2Packed & 0xF);
        }
        finally
        {
            voxels.Dispose();
            light.Dispose();
        }
    }

    [Test]
    public void VoxelRaycast_HitsTargetBlockAndReturnsExactFaceNormal()
    {
        Vector3Int target = new Vector3Int(0, 0, 3);
        var hit = VoxelRaycast.Raycast(
            new Vector3(0.5f, 0.5f, 0.5f),
            Vector3.forward,
            6f,
            pos => pos == target);

        Assert.IsTrue(hit.hit);
        Assert.AreEqual(target, hit.blockPos);
        Assert.AreEqual(new Vector3Int(0, 0, -1), hit.faceNormal);

        var miss = VoxelRaycast.Raycast(
            new Vector3(0.5f, 0.5f, 0.5f),
            Vector3.back,
            6f,
            pos => pos == target);

        Assert.IsFalse(miss.hit);
    }

    [Test]
    public void VoxelSaveSystem_RleChunkRoundTrip_PreservesInteriorVoxels()
    {
        var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Hidden/Internal-Colored");
        Material mat = shader != null ? new Material(shader) : null;
        var mats = mat != null ? new[] { mat, mat } : new Material[2];

        var srcChunk = new VoxelChunk(new Vector3Int(2, 0, -1), mats, tempRoot.transform, 123);
        var dstChunk = new VoxelChunk(new Vector3Int(2, 0, -1), mats, tempRoot.transform, 123);
        try
        {
            for (int y = 0; y < ChunkSize; y++)
            {
                for (int z = 0; z < ChunkSize; z++)
                {
                    for (int x = 0; x < ChunkSize; x++)
                    {
                        byte val = (y == 0) ? VoxelBlocks.Stone
                            : ((x == 5 && y == 1 && z == 5) ? VoxelBlocks.Glowstone
                            : ((y < 4 && z > 8) ? VoxelBlocks.Water : VoxelBlocks.Air));
                        srcChunk.SetPadded(x + 1, y + 1, z + 1, val);
                    }
                }
            }

            VoxelSaveSystem.SaveChunk(tempTestWorldName, srcChunk);
            bool loaded = VoxelSaveSystem.LoadChunkInterior(tempTestWorldName, dstChunk);
            Assert.IsTrue(loaded);

            for (int y = 0; y < ChunkSize; y++)
                for (int z = 0; z < ChunkSize; z++)
                    for (int x = 0; x < ChunkSize; x++)
                        Assert.AreEqual(srcChunk.GetLocal(x, y, z), dstChunk.GetLocal(x, y, z), $"Voxel mismatch at ({x},{y},{z})");
        }
        finally
        {
            srcChunk.Dispose();
            dstChunk.Dispose();
            if (mat != null) UnityEngine.Object.DestroyImmediate(mat);
        }
    }
}
