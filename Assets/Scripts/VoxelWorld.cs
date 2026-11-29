using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

public class VoxelChunk
{
    public const int Size = 16;
    public const int PaddedSize = 18;

    public Vector3Int Coord;
    public GameObject GameObject;
    public Mesh Mesh;
    public NativeArray<byte> PaddedVoxels;
    public NativeArray<byte> PaddedLight;

    public bool IsModified { get; set; }
    public bool IsTerrainReady { get; private set; }
    public bool HasPendingJob { get; private set; }
    public bool HasRenderedGeometry { get; private set; }
    public JobHandle PendingHandle { get; private set; }

    private readonly MeshRenderer meshRenderer;
    private readonly int worldSeed;
    private NativeList<VoxelVertex> pendingVerts;
    private NativeList<int> pendingOpaqueTris;
    private NativeList<int> pendingTransparentTris;
    private NativeArray<byte> pendingSavedInterior;

    public VoxelChunk(Vector3Int coord, Material[] materials, Transform parent, int seed = 0)
    {
        Coord = coord;
        worldSeed = seed;
        GameObject = new GameObject($"Chunk_{coord.x}_{coord.y}_{coord.z}");
        GameObject.transform.parent = parent;
        GameObject.transform.position = (Vector3)(coord * Size);

        var filter = GameObject.AddComponent<MeshFilter>();
        meshRenderer = GameObject.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterials = materials;
        meshRenderer.enabled = false;

        Mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
        filter.sharedMesh = Mesh;

        int paddedLen = PaddedSize * PaddedSize * PaddedSize;
        PaddedVoxels = new NativeArray<byte>(paddedLen, Allocator.Persistent);
        PaddedLight = new NativeArray<byte>(paddedLen, Allocator.Persistent);
    }

    public byte GetLocal(int x, int y, int z)
    {
        int px = x + 1, py = y + 1, pz = z + 1;
        return PaddedVoxels[px + PaddedSize * (pz + PaddedSize * py)];
    }

    public byte GetPaddedLight(int px, int py, int pz)
    {
        return PaddedLight[px + PaddedSize * (pz + PaddedSize * py)];
    }

    public void SetPaddedLight(int px, int py, int pz, byte val)
    {
        PaddedLight[px + PaddedSize * (pz + PaddedSize * py)] = val;
    }

    public void SetPadded(int px, int py, int pz, byte val)
    {
        PaddedVoxels[px + PaddedSize * (pz + PaddedSize * py)] = val;
    }

    public void BuildImmediate(string worldName)
    {
        CompleteAndDisposePendingBuffers();

        var genJob = CreateTerrainJob();
        genJob.Schedule(PaddedVoxels.Length, 64).Complete();

        if (VoxelSaveSystem.LoadChunkInterior(worldName, this))
            IsModified = true;

        CreateLightJob(false, false, false).Schedule().Complete();
        IsTerrainReady = true;

        RebuildMeshImmediate();
    }

    public void ScheduleBuildAsync(NativeArray<byte> savedInterior = default)
    {
        CompleteAndDisposePendingBuffers();

        pendingVerts = new NativeList<VoxelVertex>(2048, Allocator.Persistent);
        pendingOpaqueTris = new NativeList<int>(3072, Allocator.Persistent);
        pendingTransparentTris = new NativeList<int>(512, Allocator.Persistent);
        pendingSavedInterior = savedInterior;

        var genJob = CreateTerrainJob();
        JobHandle dep = genJob.Schedule(PaddedVoxels.Length, 64);

        if (pendingSavedInterior.IsCreated)
        {
            var overlayJob = new OverlaySavedInteriorJob
            {
                savedInterior = pendingSavedInterior,
                paddedVoxels = PaddedVoxels,
                chunkSize = Size,
                paddedSize = PaddedSize
            };
            dep = overlayJob.Schedule(dep);
        }

        var lightJob = CreateLightJob(false, false, false);
        JobHandle lightHandle = lightJob.Schedule(dep);

        var meshJob = new PaddedGreedyMeshJob
        {
            paddedVoxels = PaddedVoxels,
            paddedLight = PaddedLight,
            chunkSize = Size,
            paddedSize = PaddedSize,
            vertices = pendingVerts,
            opaqueTriangles = pendingOpaqueTris,
            transparentTriangles = pendingTransparentTris
        };

        PendingHandle = meshJob.Schedule(lightHandle);
        HasPendingJob = true;
    }

    public void RecomputeLightImmediate(bool seedFromBorder, bool hasTopNeighborLight, bool clearBlockLight)
    {
        CompleteAndDisposePendingBuffers();
        CreateLightJob(seedFromBorder, hasTopNeighborLight, clearBlockLight).Schedule().Complete();
    }

    public bool TryFinishAsyncBuild()
    {
        if (!HasPendingJob || !PendingHandle.IsCompleted)
            return false;

        PendingHandle.Complete();
        IsTerrainReady = true;
        HasPendingJob = false;

        UploadToUnityMesh(pendingVerts.AsArray(), pendingOpaqueTris.AsArray(), pendingTransparentTris.AsArray());
        DisposePendingLists();
        return true;
    }

    public void CompleteAndDisposePendingBuffers()
    {
        if (!HasPendingJob) return;

        PendingHandle.Complete();
        IsTerrainReady = true;
        HasPendingJob = false;
        DisposePendingLists();
    }

    public void RebuildMeshImmediate()
    {
        CompleteAndDisposePendingBuffers();

        var verts = new NativeList<VoxelVertex>(2048, Allocator.TempJob);
        var opaqueTris = new NativeList<int>(3072, Allocator.TempJob);
        var transparentTris = new NativeList<int>(512, Allocator.TempJob);

        var meshJob = new PaddedGreedyMeshJob
        {
            paddedVoxels = PaddedVoxels,
            paddedLight = PaddedLight,
            chunkSize = Size,
            paddedSize = PaddedSize,
            vertices = verts,
            opaqueTriangles = opaqueTris,
            transparentTriangles = transparentTris
        };

        meshJob.Schedule().Complete();
        UploadToUnityMesh(verts.AsArray(), opaqueTris.AsArray(), transparentTris.AsArray());

        verts.Dispose();
        opaqueTris.Dispose();
        transparentTris.Dispose();
    }

    GeneratePaddedTerrainJob CreateTerrainJob() => new GeneratePaddedTerrainJob
    {
        paddedVoxels = PaddedVoxels,
        chunkOriginWorld = new int3(Coord.x * Size, Coord.y * Size, Coord.z * Size),
        paddedSize = PaddedSize,
        worldSeed = worldSeed
    };

    ComputeChunkLightJob CreateLightJob(bool seedFromBorder, bool hasTopNeighborLight, bool clearBlockLight) => new ComputeChunkLightJob
    {
        paddedVoxels = PaddedVoxels,
        paddedLight = PaddedLight,
        chunkOriginWorld = new int3(Coord.x * Size, Coord.y * Size, Coord.z * Size),
        paddedSize = PaddedSize,
        worldSeed = worldSeed,
        seedFromBorder = seedFromBorder,
        hasTopNeighborLight = hasTopNeighborLight,
        clearBlockLightBeforeSeed = clearBlockLight
    };

    void DisposePendingLists()
    {
        if (pendingVerts.IsCreated) pendingVerts.Dispose();
        if (pendingOpaqueTris.IsCreated) pendingOpaqueTris.Dispose();
        if (pendingTransparentTris.IsCreated) pendingTransparentTris.Dispose();
        if (pendingSavedInterior.IsCreated) pendingSavedInterior.Dispose();
    }

    private void UploadToUnityMesh(NativeArray<VoxelVertex> verts, NativeArray<int> opaqueTris, NativeArray<int> transparentTris)
    {
        int opaqueCount = opaqueTris.Length;
        int transparentCount = transparentTris.Length;
        int totalIndices = opaqueCount + transparentCount;

        var meshDataArray = Mesh.AllocateWritableMeshData(1);
        var meshData = meshDataArray[0];

        var layout = new[]
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 1),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 3)
        };

        meshData.SetVertexBufferParams(verts.Length, layout);
        meshData.SetIndexBufferParams(totalIndices, IndexFormat.UInt32);

        if (verts.Length > 0)
            meshData.GetVertexData<VoxelVertex>().CopyFrom(verts);

        var indexData = meshData.GetIndexData<int>();
        if (opaqueCount > 0)
            NativeArray<int>.Copy(opaqueTris, 0, indexData, 0, opaqueCount);
        if (transparentCount > 0)
            NativeArray<int>.Copy(transparentTris, 0, indexData, opaqueCount, transparentCount);

        meshData.subMeshCount = 2;
        meshData.SetSubMesh(0, new SubMeshDescriptor(0, opaqueCount));
        meshData.SetSubMesh(1, new SubMeshDescriptor(opaqueCount, transparentCount));

        Mesh.ApplyAndDisposeWritableMeshData(meshDataArray, Mesh);
        HasRenderedGeometry = totalIndices > 0;
        meshRenderer.enabled = HasRenderedGeometry;
        if (HasRenderedGeometry)
            Mesh.RecalculateBounds();
    }

    public void Dispose()
    {
        CompleteAndDisposePendingBuffers();
        if (PaddedVoxels.IsCreated) PaddedVoxels.Dispose();
        if (PaddedLight.IsCreated) PaddedLight.Dispose();
        if (Mesh != null) Object.Destroy(Mesh);
        if (GameObject != null) Object.Destroy(GameObject);
    }
}

public class VoxelWorld : MonoBehaviour
{
    public Material chunkMaterial;
    public Material transparentMaterial;
    public int renderRadiusChunks = 5;
    public int verticalChunks = 3;
    public int maxChunksGeneratedPerFrame = 4;
    public int maxMeshUploadsPerFrame = 3;
    public Camera playerCamera;
    public VoxelPlayerPhysics playerPhysics;
    public VoxelHotbarUI hotbarUI;
    public VoxelInventoryUI inventoryUI;
    public VoxelDayNightCycle dayNightCycle;
    public VoxelDebrisSystem debrisSystem;
    public VoxelAudio voxelAudio;
    public VoxelPauseMenuUI pauseMenuUI;
    public VoxelViewmodelHand viewmodelHand;
    public VoxelPickupSystem pickupSystem;
    public VoxelMobSystem mobSystem;
    public string worldName = "DefaultWorld";
    public int worldSeed = 42;

    public System.Action<byte> OnBlockMiningHit;
    public System.Action<Vector3Int, byte> OnBlockBroken;
    public System.Action<Vector3Int, byte> OnBlockPlaced;
    private readonly Dictionary<Vector3Int, VoxelChunk> chunks = new Dictionary<Vector3Int, VoxelChunk>();
    private readonly Queue<Vector3Int> loadQueue = new Queue<Vector3Int>();
    private readonly HashSet<Vector3Int> queuedSet = new HashSet<Vector3Int>();
    private readonly List<Vector3Int> unloadBuffer = new List<Vector3Int>();
    private readonly List<Vector2Int> columnsBuffer = new List<Vector2Int>();
    private readonly List<VoxelChunk> pendingChunks = new List<VoxelChunk>();
    private readonly Queue<Vector3Int> simQueue = new Queue<Vector3Int>();
    private readonly HashSet<Vector3Int> simSet = new HashSet<Vector3Int>();
    private readonly Dictionary<Vector3Int, byte> waterSpreadDepth = new Dictionary<Vector3Int, byte>();
    private readonly HashSet<Vector3Int> dirtySimChunks = new HashSet<Vector3Int>();
    private readonly List<Vector3Int> burningFurnacesBuffer = new List<Vector3Int>();
    private float simTickTimer;
    private float furnaceFxTimer;
    private float furnaceAudioTimer;
    private float bubbleFxTimer;

    private Texture2DArray runtimeTexArray;
    private Material runtimeTransparentMaterial;
    private Material[] chunkMaterials;
    private Texture2D underwaterTintTex;
    private Texture2D damageFlashTex;
    private Texture2D heartFullTex;
    private Texture2D heartHalfTex;
    private Texture2D heartEmptyTex;
    private Texture2D hungerFullTex;
    private Texture2D hungerHalfTex;
    private Texture2D oxygenFullTex;
    private Texture2D debugBgTex;
    private GUIStyle debugTextStyle;
    private bool showDebugHUD;
    private float fpsTimer;
    private int fpsFrames;
    private int currentFps;
    private Vector3Int lastPlayerChunk = new Vector3Int(int.MaxValue, int.MaxValue, int.MaxValue);

    // Selection wireframe & progressive mining state
    private VoxelRaycast.HitInfo currentTarget;
    private Material lineMaterial;
    private Vector3Int miningBlockPos;
    private float miningProgress;
    private float breakCooldown;
    private float mineHitTimer;

    void Start()
    {
        runtimeTexArray = VoxelTextureBuilder.BuildDefaultTextureArray();
        chunkMaterial.SetTexture("_BlockTextures", runtimeTexArray);

        if (transparentMaterial == null)
        {
            Shader transShader = Shader.Find("Custom/VoxelGreedyTransparent");
            if (transShader != null)
            {
                runtimeTransparentMaterial = new Material(transShader);
                transparentMaterial = runtimeTransparentMaterial;
            }
            else
            {
                Debug.LogError("Shader 'Custom/VoxelGreedyTransparent' not found; falling back to opaque material for submesh 1.");
                transparentMaterial = chunkMaterial;
            }
        }
        transparentMaterial.SetTexture("_BlockTextures", runtimeTexArray);
        chunkMaterials = new[] { chunkMaterial, transparentMaterial };

        underwaterTintTex = new Texture2D(1, 1);
        underwaterTintTex.SetPixel(0, 0, new Color(0.08f, 0.34f, 0.68f, 0.34f));
        underwaterTintTex.Apply();

        damageFlashTex = MakeSolidTex(new Color(0.85f, 0.10f, 0.10f, 1f));
        heartFullTex = MakeSolidTex(new Color(0.86f, 0.16f, 0.18f, 0.96f));
        heartHalfTex = MakeSolidTex(new Color(0.92f, 0.45f, 0.25f, 0.96f));
        heartEmptyTex = MakeSolidTex(new Color(0.16f, 0.16f, 0.18f, 0.85f));
        hungerFullTex = MakeSolidTex(new Color(0.88f, 0.56f, 0.18f, 0.96f));
        hungerHalfTex = MakeSolidTex(new Color(0.66f, 0.40f, 0.14f, 0.96f));
        oxygenFullTex = MakeSolidTex(new Color(0.28f, 0.78f, 0.98f, 0.95f));
        debugBgTex = MakeSolidTex(new Color(0.05f, 0.06f, 0.09f, 0.72f));

        if (inventoryUI == null)
            inventoryUI = gameObject.AddComponent<VoxelInventoryUI>();
        inventoryUI.Initialize(runtimeTexArray);

        if (VoxelGameSession.ConsumeSelection(out string selWorld, out int selSeed, out bool selCreative))
        {
            worldName = selWorld;
            worldSeed = selSeed;
            if (selCreative)
                inventoryUI.SetCreativeInfiniteMode(true);
        }

        if (VoxelSaveSystem.LoadWorldMeta(worldName, out int savedSeed, out bool creativeDefault))
        {
            worldSeed = savedSeed;
            if (creativeDefault)
                inventoryUI.SetCreativeInfiniteMode(true);
        }
        else
        {
            VoxelSaveSystem.SaveWorldMeta(worldName, worldSeed, inventoryUI.CreativeInfiniteMode);
        }

        if (hotbarUI == null)
            hotbarUI = gameObject.AddComponent<VoxelHotbarUI>();
        hotbarUI.Initialize(runtimeTexArray, inventoryUI);

        if (dayNightCycle == null)
            dayNightCycle = gameObject.AddComponent<VoxelDayNightCycle>();

        if (debrisSystem == null)
            debrisSystem = gameObject.AddComponent<VoxelDebrisSystem>();
        debrisSystem.Initialize(chunkMaterial, IsWorldBlockSolid);

        if (voxelAudio == null)
            voxelAudio = gameObject.AddComponent<VoxelAudio>();
        voxelAudio.Initialize();
        OnBlockMiningHit += voxelAudio.PlayMiningHit;
        OnBlockBroken += (_, id) => voxelAudio.PlayBlockBreak(id);
        OnBlockPlaced += (_, id) => voxelAudio.PlayBlockPlace(id);
        inventoryUI.OnChestOpened += voxelAudio.PlayChestOpen;
        inventoryUI.OnChestClosed += voxelAudio.PlayChestClose;

        lineMaterial = new Material(Shader.Find("Hidden/Internal-Colored"));
        playerPhysics.IsBlockSolid = IsWorldBlockSolid;
        playerPhysics.IsBlockWater = IsWorldBlockWater;
        playerPhysics.GetBlockID = GetWorldBlock;
        playerPhysics.OnFootstep += voxelAudio.PlayFootstep;
        playerPhysics.OnWaterSplash += () => voxelAudio.PlayWaterSplash();
        playerPhysics.OnDamaged += voxelAudio.PlayDamageHurt;
        playerPhysics.OnPlayerDied += RespawnPlayer;

        if (pauseMenuUI == null)
            pauseMenuUI = gameObject.AddComponent<VoxelPauseMenuUI>();
        pauseMenuUI.Initialize(this, playerPhysics, inventoryUI, dayNightCycle);

        if (viewmodelHand == null && playerCamera != null)
            viewmodelHand = gameObject.AddComponent<VoxelViewmodelHand>();
        if (viewmodelHand != null && playerCamera != null)
            viewmodelHand.Initialize(playerCamera.transform, playerPhysics, hotbarUI, inventoryUI, chunkMaterial, transparentMaterial);

        if (pickupSystem == null)
            pickupSystem = gameObject.AddComponent<VoxelPickupSystem>();
        pickupSystem.Initialize(
            playerPhysics != null ? playerPhysics.transform : null,
            inventoryUI,
            voxelAudio,
            IsWorldBlockSolid,
            IsWorldBlockWater,
            chunkMaterial,
            transparentMaterial);

        if (mobSystem == null)
            mobSystem = gameObject.AddComponent<VoxelMobSystem>();
        mobSystem.Initialize(
            playerPhysics != null ? playerPhysics.transform : null,
            playerPhysics,
            dayNightCycle,
            inventoryUI,
            voxelAudio,
            pickupSystem,
            IsWorldBlockSolid,
            IsWorldBlockWater,
            GetWorldBlock,
            GetBlockLightAt);

        VoxelSaveSystem.LoadPlayerState(worldName, playerPhysics);
        VoxelSaveSystem.LoadInventoryState(worldName, inventoryUI, hotbarUI);
        VoxelSaveSystem.LoadContainers(worldName, inventoryUI);

        // Build immediate spawn area synchronously around loaded/default player position
        Vector3Int startChunk = WorldToChunkCoord(Vector3Int.FloorToInt(playerPhysics.transform.position));
        BuildChunkColumnImmediate(startChunk.x, startChunk.z);
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
                BuildChunkColumnImmediate(startChunk.x + dx, startChunk.z + dz);

        Cursor.lockState = CursorLockMode.Locked;
    }

    void Update()
    {
        fpsFrames++;
        fpsTimer += Time.unscaledDeltaTime;
        if (fpsTimer >= 0.5f)
        {
            currentFps = Mathf.RoundToInt(fpsFrames / fpsTimer);
            fpsFrames = 0;
            fpsTimer = 0f;
        }

        if (Input.GetKeyDown(KeyCode.F3))
            showDebugHUD = !showDebugHUD;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (inventoryUI != null && inventoryUI.IsOpen)
                inventoryUI.SetOpen(false);
            else if (pauseMenuUI != null)
                pauseMenuUI.SetPaused(!pauseMenuUI.IsPaused);
        }

        bool paused = pauseMenuUI != null && pauseMenuUI.IsPaused;
        if (inventoryUI != null)
            inventoryUI.BlockedByPause = paused;

        bool uiOpen = paused || (inventoryUI != null && inventoryUI.IsOpen);
        if (viewmodelHand != null)
            viewmodelHand.Hidden = uiOpen;
        if (playerPhysics != null)
        {
            playerPhysics.InputPaused = uiOpen;
            playerPhysics.Invulnerable = inventoryUI != null && inventoryUI.CreativeInfiniteMode;
        }
        if (dayNightCycle != null)
        {
            dayNightCycle.HideHUD = uiOpen;
            dayNightCycle.FogViewDistanceChunks = renderRadiusChunks;
            dayNightCycle.IsEyeUnderwater = playerPhysics != null && playerPhysics.IsEyeUnderwater;
            if (playerPhysics != null)
            {
                Vector3Int p = Vector3Int.FloorToInt(playerPhysics.transform.position);
                int biome = GeneratePaddedTerrainJob.GetBiome(p.x, p.z, worldSeed);
                dayNightCycle.CurrentBiomeLabel = biome == GeneratePaddedTerrainJob.BiomeDesert ? "Desert"
                    : biome == GeneratePaddedTerrainJob.BiomeSnow ? "Snowy Peaks"
                    : biome == GeneratePaddedTerrainJob.BiomeForest ? "Forest"
                    : "Plains";
            }
        }

        UpdateStreamingQueue();
        ProcessChunkQueue();
        ProcessPendingUploads();

        if (!paused)
            UpdateAmbientEffects(Time.deltaTime);

        if (!uiOpen)
        {
            HandleBlockInput();
            ProcessVoxelSimulation();
        }
        else
        {
            currentTarget.hit = false;
            miningProgress = 0f;
        }
    }

    void UpdateAmbientEffects(float dt)
    {
        if (playerPhysics == null) return;
        Vector3 playerPos = playerPhysics.transform.position;

        if (inventoryUI != null)
        {
            furnaceFxTimer -= dt;
            furnaceAudioTimer -= dt;
            if (furnaceFxTimer <= 0f || furnaceAudioTimer <= 0f)
                inventoryUI.GetBurningFurnacePositions(burningFurnacesBuffer);

            if (furnaceFxTimer <= 0f)
            {
                furnaceFxTimer = 0.20f;
                if (debrisSystem != null)
                {
                    for (int i = 0; i < burningFurnacesBuffer.Count; i++)
                    {
                        Vector3 center = (Vector3)burningFurnacesBuffer[i] + Vector3.one * 0.5f;
                        if ((center - playerPos).sqrMagnitude <= 22f * 22f)
                            debrisSystem.SpawnFurnaceParticles(center);
                    }
                }
            }

            if (furnaceAudioTimer <= 0f)
            {
                furnaceAudioTimer = 0.90f;
                if (voxelAudio != null && burningFurnacesBuffer.Count > 0)
                {
                    float bestSq = float.MaxValue;
                    for (int i = 0; i < burningFurnacesBuffer.Count; i++)
                    {
                        float dSq = ((Vector3)burningFurnacesBuffer[i] + Vector3.one * 0.5f - playerPos).sqrMagnitude;
                        if (dSq < bestSq) bestSq = dSq;
                    }
                    if (bestSq <= 16f * 16f)
                    {
                        float vol = Mathf.Clamp01(1f - Mathf.Sqrt(bestSq) / 16f) * 0.28f;
                        if (vol > 0.03f) voxelAudio.PlayFurnaceCrackle(vol);
                    }
                }
            }
        }

        if (debrisSystem != null && playerPhysics.IsEyeUnderwater && playerCamera != null)
        {
            bubbleFxTimer -= dt;
            if (bubbleFxTimer <= 0f)
            {
                bubbleFxTimer = 0.24f;
                Vector3 bubbleOrigin = playerCamera.transform.position + playerCamera.transform.forward * 1.4f + Vector3.down * 0.3f;
                debrisSystem.SpawnUnderwaterBubbles(bubbleOrigin, 2);
            }
        }
    }

    public void RefreshStreamingAroundPlayer()
    {
        lastPlayerChunk = new Vector3Int(int.MaxValue, int.MaxValue, int.MaxValue);
        UpdateStreamingQueue();
    }

    public void SaveWorldNow()
    {
        VoxelSaveSystem.SaveWorldMeta(worldName, worldSeed, inventoryUI != null && inventoryUI.CreativeInfiniteMode);
        if (playerPhysics != null)
            VoxelSaveSystem.SavePlayerState(worldName, playerPhysics.transform, playerPhysics.Health, playerPhysics.Hunger, playerPhysics.Oxygen);
        VoxelSaveSystem.SaveInventoryState(worldName, inventoryUI, hotbarUI);
        VoxelSaveSystem.SaveContainers(worldName, inventoryUI);

        foreach (var chunk in chunks.Values)
        {
            if (chunk.IsModified)
            {
                chunk.CompleteAndDisposePendingBuffers();
                VoxelSaveSystem.SaveChunk(worldName, chunk);
            }
        }
    }

    public void ResetWorldNow()
    {
        loadQueue.Clear();
        queuedSet.Clear();
        pendingChunks.Clear();
        simQueue.Clear();
        simSet.Clear();
        waterSpreadDepth.Clear();
        dirtySimChunks.Clear();

        foreach (var chunk in chunks.Values)
            chunk.Dispose();
        chunks.Clear();

        VoxelSaveSystem.DeleteWorld(worldName);
        VoxelSaveSystem.SaveWorldMeta(worldName, worldSeed, false);

        if (playerPhysics != null)
        {
            playerPhysics.transform.position = new Vector3(0f, 35f, 0f);
            playerPhysics.transform.rotation = Quaternion.identity;
            playerPhysics.SetSurvivalStats(VoxelPlayerPhysics.MaxHealth, VoxelPlayerPhysics.MaxHunger, VoxelPlayerPhysics.MaxOxygen);
            playerPhysics.ResetVelocity();
        }

        if (inventoryUI != null)
        {
            inventoryUI.SetOpen(false);
            inventoryUI.SetCreativeInfiniteMode(false);
            inventoryUI.ClearContainers();
            inventoryUI.ResetToStarterInventory();
        }
        if (hotbarUI != null)
            hotbarUI.SetSelectedIndex(0);
        if (mobSystem != null)
            mobSystem.ClearAllMobs();
        if (pickupSystem != null)
            pickupSystem.ClearAllPickups();
        if (debrisSystem != null)
            debrisSystem.ClearAllParticles();

        lastPlayerChunk = new Vector3Int(int.MaxValue, int.MaxValue, int.MaxValue);
        Vector3Int startChunk = WorldToChunkCoord(Vector3Int.FloorToInt(playerPhysics != null ? playerPhysics.transform.position : Vector3.zero));
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
                BuildChunkColumnImmediate(startChunk.x + dx, startChunk.z + dz);
    }

    void UpdateStreamingQueue()
    {
        Vector3Int playerChunk = WorldToChunkCoord(Vector3Int.FloorToInt(playerPhysics.transform.position));
        if (playerChunk == lastPlayerChunk) return;
        lastPlayerChunk = playerChunk;

        // 1. Queue missing chunks inside renderRadiusChunks (closest columns first)
        columnsBuffer.Clear();
        for (int dx = -renderRadiusChunks; dx <= renderRadiusChunks; dx++)
        {
            for (int dz = -renderRadiusChunks; dz <= renderRadiusChunks; dz++)
            {
                if (dx * dx + dz * dz <= renderRadiusChunks * renderRadiusChunks)
                    columnsBuffer.Add(new Vector2Int(playerChunk.x + dx, playerChunk.z + dz));
            }
        }

        columnsBuffer.Sort((a, b) =>
        {
            int da = (a.x - playerChunk.x) * (a.x - playerChunk.x) + (a.y - playerChunk.z) * (a.y - playerChunk.z);
            int db = (b.x - playerChunk.x) * (b.x - playerChunk.x) + (b.y - playerChunk.z) * (b.y - playerChunk.z);
            return da.CompareTo(db);
        });

        foreach (var col in columnsBuffer)
        {
            for (int cy = 0; cy < verticalChunks; cy++)
            {
                Vector3Int coord = new Vector3Int(col.x, cy, col.y);
                if (!chunks.ContainsKey(coord) && queuedSet.Add(coord))
                    loadQueue.Enqueue(coord);
            }
        }

        // 2. Unload chunks outside renderRadiusChunks + 2 buffer
        int unloadDistSq = (renderRadiusChunks + 2) * (renderRadiusChunks + 2);
        unloadBuffer.Clear();
        foreach (var kvp in chunks)
        {
            int dx = kvp.Key.x - playerChunk.x;
            int dz = kvp.Key.z - playerChunk.z;
            if (dx * dx + dz * dz > unloadDistSq)
                unloadBuffer.Add(kvp.Key);
        }

        foreach (var coord in unloadBuffer)
        {
            VoxelChunk chunk = chunks[coord];
            pendingChunks.Remove(chunk);
            chunk.CompleteAndDisposePendingBuffers();
            if (chunk.IsModified)
                VoxelSaveSystem.SaveChunk(worldName, chunk);
            chunk.Dispose();
            chunks.Remove(coord);
        }
    }

    void ProcessChunkQueue()
    {
        int count = 0;
        int maxDistSq = (renderRadiusChunks + 2) * (renderRadiusChunks + 2);
        while (loadQueue.Count > 0 && count < maxChunksGeneratedPerFrame)
        {
            Vector3Int coord = loadQueue.Dequeue();
            queuedSet.Remove(coord);

            if (chunks.ContainsKey(coord)) continue;
            int dx = coord.x - lastPlayerChunk.x;
            int dz = coord.z - lastPlayerChunk.z;
            if (dx * dx + dz * dz > maxDistSq) continue;

            ScheduleChunkAsync(coord);
            count++;
        }

        if (count > 0)
            JobHandle.ScheduleBatchedJobs();
    }

    void ProcessPendingUploads()
    {
        int uploaded = 0;
        for (int i = pendingChunks.Count - 1; i >= 0; i--)
        {
            VoxelChunk chunk = pendingChunks[i];
            if (!chunk.HasPendingJob)
            {
                pendingChunks.RemoveAt(i);
                continue;
            }

            if (uploaded >= maxMeshUploadsPerFrame)
                break;

            if (chunk.TryFinishAsyncBuild())
            {
                pendingChunks.RemoveAt(i);
                StitchBordersWithLoadedNeighbors(chunk);
                uploaded++;
            }
        }
    }

    void BuildChunkColumnImmediate(int cx, int cz)
    {
        for (int cy = 0; cy < verticalChunks; cy++)
        {
            Vector3Int coord = new Vector3Int(cx, cy, cz);
            if (!chunks.ContainsKey(coord))
                CreateAndBuildChunkImmediate(coord);
        }
    }

    void CreateAndBuildChunkImmediate(Vector3Int coord)
    {
        var chunk = new VoxelChunk(coord, chunkMaterials, transform, worldSeed);
        chunks[coord] = chunk;
        chunk.BuildImmediate(worldName);
        StitchBordersWithLoadedNeighbors(chunk);
    }

    void ScheduleChunkAsync(Vector3Int coord)
    {
        var chunk = new VoxelChunk(coord, chunkMaterials, transform, worldSeed);
        chunks[coord] = chunk;

        NativeArray<byte> savedInterior = default;
        if (VoxelSaveSystem.ChunkExistsOnDisk(worldName, coord))
        {
            const int interiorCount = VoxelChunk.Size * VoxelChunk.Size * VoxelChunk.Size;
            savedInterior = new NativeArray<byte>(interiorCount, Allocator.Persistent);
            if (VoxelSaveSystem.LoadChunkInteriorRaw(worldName, coord, savedInterior))
            {
                chunk.IsModified = true;
            }
            else
            {
                savedInterior.Dispose();
                savedInterior = default;
            }
        }

        chunk.ScheduleBuildAsync(savedInterior);
        pendingChunks.Add(chunk);
    }

    void StitchBordersWithLoadedNeighbors(VoxelChunk chunk)
    {
        bool selfModified = chunk.IsModified;
        bool anySelfBorderUpdated = false;

        for (int i = 0; i < CardinalOffsets.Length; i++)
        {
            Vector3Int offset = CardinalOffsets[i];
            if (!chunks.TryGetValue(chunk.Coord + offset, out VoxelChunk neighbor) || !neighbor.IsTerrainReady)
                continue;

            if (!selfModified && !neighbor.IsModified)
                continue;

            neighbor.CompleteAndDisposePendingBuffers();
            pendingChunks.Remove(neighbor);

            int axis = offset.x != 0 ? 0 : (offset.y != 0 ? 1 : 2);
            bool positive = (offset.x + offset.y + offset.z) > 0;
            int cBorder = positive ? 17 : 0;
            int cInner = positive ? 16 : 1;
            int nBorder = positive ? 0 : 17;
            int nInner = positive ? 1 : 16;

            for (int a = 1; a <= 16; a++)
            {
                for (int b = 1; b <= 16; b++)
                {
                    byte nVox = GetPaddedVoxelByAxis(neighbor, axis, nInner, a, b);
                    SetPaddedVoxelByAxis(chunk, axis, cBorder, a, b, nVox);

                    if (selfModified)
                    {
                        byte cVox = GetPaddedVoxelByAxis(chunk, axis, cInner, a, b);
                        SetPaddedVoxelByAxis(neighbor, axis, nBorder, a, b, cVox);
                    }
                }
            }

            if (neighbor.IsModified)
                anySelfBorderUpdated = true;

            if (selfModified)
            {
                bool hasTopNb = SyncLightBordersFromNeighbors(neighbor, false);
                neighbor.RecomputeLightImmediate(true, hasTopNb, false);
                neighbor.RebuildMeshImmediate();
            }
        }

        if (anySelfBorderUpdated || selfModified)
        {
            bool hasTopSelf = SyncLightBordersFromNeighbors(chunk, false);
            chunk.RecomputeLightImmediate(true, hasTopSelf, false);
            chunk.RebuildMeshImmediate();
        }
    }

    static byte GetPaddedVoxelByAxis(VoxelChunk c, int axis, int slice, int a, int b)
        => axis == 0 ? c.GetLocal(slice - 1, a - 1, b - 1)
         : axis == 1 ? c.GetLocal(a - 1, slice - 1, b - 1)
                     : c.GetLocal(a - 1, b - 1, slice - 1);

    static void SetPaddedVoxelByAxis(VoxelChunk c, int axis, int slice, int a, int b, byte val)
    {
        if (axis == 0) c.SetPadded(slice, a, b, val);
        else if (axis == 1) c.SetPadded(a, slice, b, val);
        else c.SetPadded(a, b, slice, val);
    }

    void HandleBlockInput()
    {
        if (breakCooldown > 0f)
            breakCooldown -= Time.deltaTime;

        if (Input.GetMouseButtonDown(0) && mobSystem != null && playerCamera != null)
        {
            int dmg = VoxelBlocks.GetAttackDamage(hotbarUI != null ? hotbarUI.SelectedBlockID : (byte)0);
            if (mobSystem.TryAttackMob(playerCamera.transform.position, playerCamera.transform.forward, 4.5f, dmg))
            {
                if (viewmodelHand != null) viewmodelHand.TriggerSwing(0.20f);
                miningProgress = 0f;
                breakCooldown = 0.22f;
                return;
            }
        }

        currentTarget = VoxelRaycast.Raycast(playerCamera.transform.position, playerCamera.transform.forward, 6f, IsWorldBlockSolid);

        if (currentTarget.hit)
        {
            if (Input.GetMouseButton(0) && breakCooldown <= 0f)
            {
                if (currentTarget.blockPos != miningBlockPos)
                {
                    miningBlockPos = currentTarget.blockPos;
                    miningProgress = 0f;
                    mineHitTimer = 0f;
                }

                byte targetID = GetWorldBlock(currentTarget.blockPos);
                if (targetID != VoxelBlocks.Air && targetID != VoxelBlocks.Water)
                {
                    bool creative = inventoryUI != null && inventoryUI.CreativeInfiniteMode;
                    float duration = creative ? 0.08f : VoxelBlocks.GetBreakDuration(targetID);
                    float speedMult = creative ? 1f : VoxelBlocks.GetMiningSpeedMultiplier(hotbarUI.SelectedBlockID, targetID);
                    miningProgress += (Time.deltaTime * speedMult) / Mathf.Max(0.05f, duration);

                    mineHitTimer -= Time.deltaTime;
                    if (mineHitTimer <= 0f)
                    {
                        OnBlockMiningHit?.Invoke(targetID);
                        if (viewmodelHand != null) viewmodelHand.TriggerSwing(0.20f);
                        mineHitTimer = 0.22f;
                    }

                    if (miningProgress >= 1f)
                    {
                        SetWorldBlock(currentTarget.blockPos, VoxelBlocks.Air);
                        Vector3 dropCenter = (Vector3)currentTarget.blockPos + Vector3.one * 0.5f;
                        if (inventoryUI != null)
                        {
                            inventoryUI.OnContainerBroken(currentTarget.blockPos, pickupSystem != null ? pickupSystem.SpawnDrop : null);
                        }
                        if (pickupSystem != null)
                        {
                            pickupSystem.SpawnDrop(dropCenter, targetID, 1);
                            if (targetID == VoxelBlocks.OakLeaves && UnityEngine.Random.value < 0.15f)
                                pickupSystem.SpawnDrop(dropCenter, VoxelBlocks.Apple, 1);
                        }
                        else if (inventoryUI != null)
                        {
                            inventoryUI.AddItem(targetID, 1);
                            if (targetID == VoxelBlocks.OakLeaves && UnityEngine.Random.value < 0.15f)
                                inventoryUI.AddItem(VoxelBlocks.Apple, 1);
                        }
                        if (debrisSystem != null)
                            debrisSystem.SpawnBreakBurst(currentTarget.blockPos, targetID);
                        OnBlockBroken?.Invoke(currentTarget.blockPos, targetID);

                        miningProgress = 0f;
                        breakCooldown = 0.12f;
                    }
                }
            }
            else if (!Input.GetMouseButton(0))
            {
                miningProgress = 0f;
            }

            if (Input.GetMouseButtonDown(1))
            {
                byte targetedID = GetWorldBlock(currentTarget.blockPos);
                if (!Input.GetKey(KeyCode.LeftShift) && inventoryUI != null)
                {
                    if (targetedID == VoxelBlocks.CraftingTable) { inventoryUI.OpenCraftingTable(); return; }
                    if (targetedID == VoxelBlocks.Furnace) { inventoryUI.OpenFurnace(currentTarget.blockPos); return; }
                    if (targetedID == VoxelBlocks.Chest) { inventoryUI.OpenChest(currentTarget.blockPos); return; }
                }

                if (VoxelBlocks.IsPlaceableBlock(hotbarUI.SelectedBlockID))
                {
                    Vector3Int placePos = currentTarget.blockPos + currentTarget.faceNormal;
                byte blockToPlace = hotbarUI.SelectedBlockID;
                bool isPlacingWater = blockToPlace == VoxelBlocks.Water;
                if ((isPlacingWater || Vector3.Distance(placePos + Vector3.one * 0.5f, playerPhysics.transform.position + Vector3.up * 0.9f) > 1.1f)
                    && hotbarUI.TryConsumeSelected())
                {
                    SetWorldBlock(placePos, blockToPlace);
                    if (viewmodelHand != null) viewmodelHand.TriggerSwing(0.20f);
                    OnBlockPlaced?.Invoke(placePos, blockToPlace);
                }
            }
            }
        }
        else
        {
            miningProgress = 0f;
        }

        if (Input.GetMouseButtonDown(1) && VoxelBlocks.IsEdible(hotbarUI.SelectedBlockID)
            && playerPhysics != null && playerPhysics.Hunger < VoxelPlayerPhysics.MaxHunger
            && hotbarUI.TryConsumeSelected())
        {
            playerPhysics.RestoreHunger(6);
            if (viewmodelHand != null) viewmodelHand.TriggerSwing(0.22f);
            if (voxelAudio != null) voxelAudio.PlayFootstep(VoxelBlocks.Grass);
        }
    }

    // Draws a crisp black selection outline + progressive mining cracks on the targeted voxel
    void OnRenderObject()
    {
        if (!currentTarget.hit || lineMaterial == null) return;

        lineMaterial.SetPass(0);
        GL.PushMatrix();
        GL.Begin(GL.LINES);
        GL.Color(new Color(0f, 0f, 0f, 0.65f));

        Vector3 min = (Vector3)currentTarget.blockPos - Vector3.one * 0.004f;
        Vector3 max = min + Vector3.one * 1.008f;

        // Bottom square
        DrawEdge(new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z));
        DrawEdge(new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z));
        DrawEdge(new Vector3(max.x, min.y, max.z), new Vector3(min.x, min.y, max.z));
        DrawEdge(new Vector3(min.x, min.y, max.z), new Vector3(min.x, min.y, min.z));

        // Top square
        DrawEdge(new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z));
        DrawEdge(new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z));
        DrawEdge(new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z));
        DrawEdge(new Vector3(min.x, max.y, max.z), new Vector3(min.x, max.y, min.z));

        // Vertical pillars
        DrawEdge(new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z));
        DrawEdge(new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z));
        DrawEdge(new Vector3(max.x, min.y, max.z), new Vector3(max.x, max.y, max.z));
        DrawEdge(new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z));

        if (miningProgress > 0.02f)
            DrawBlockCracks(currentTarget.blockPos, currentTarget.faceNormal, miningProgress);

        GL.End();
        GL.PopMatrix();
    }

    static void DrawBlockCracks(Vector3Int blockPos, Vector3Int normal, float progress)
    {
        Vector3 n = (normal == Vector3Int.zero) ? Vector3.up : (Vector3)normal;
        Vector3 t1 = Mathf.Abs(n.y) < 0.9f ? Vector3.Cross(n, Vector3.up).normalized : Vector3.right;
        Vector3 t2 = Vector3.Cross(n, t1).normalized;
        Vector3 faceCenter = (Vector3)blockPos + Vector3.one * 0.5f + n * 0.506f;

        int stage = Mathf.Clamp(Mathf.CeilToInt(progress * 5f), 1, 5);
        GL.Color(new Color(0.06f, 0.06f, 0.06f, 0.88f));

        // Branching crack rays radiating outward across stages 1..5
        Vector2[] dirs =
        {
            new Vector2( 0.42f,  0.34f),
            new Vector2(-0.38f,  0.40f),
            new Vector2( 0.36f, -0.41f),
            new Vector2(-0.44f, -0.32f),
            new Vector2( 0.08f,  0.46f),
            new Vector2(-0.46f,  0.06f),
            new Vector2( 0.45f, -0.08f),
            new Vector2(-0.10f, -0.45f)
        };

        float reach = 0.16f + stage * 0.17f;
        int rays = Mathf.Min(dirs.Length, 2 + stage + (stage >= 4 ? 1 : 0));
        for (int i = 0; i < rays; i++)
        {
            Vector2 d = dirs[i] * reach;
            Vector2 mid = d * 0.55f + new Vector2(-d.y, d.x) * 0.18f;
            Vector3 pMid = faceCenter + t1 * mid.x + t2 * mid.y;
            Vector3 pEnd = faceCenter + t1 * d.x + t2 * d.y;
            DrawEdge(faceCenter, pMid);
            DrawEdge(pMid, pEnd);
        }
    }

    static void DrawEdge(Vector3 a, Vector3 b)
    {
        GL.Vertex(a);
        GL.Vertex(b);
    }

    void OnGUI()
    {
        if (playerPhysics != null && playerPhysics.IsEyeUnderwater && underwaterTintTex != null)
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), underwaterTintTex);

        if (playerPhysics != null && playerPhysics.DamageFlashAlpha > 0.01f && damageFlashTex != null)
        {
            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, playerPhysics.DamageFlashAlpha);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), damageFlashTex);
            GUI.color = prev;
        }

        if ((inventoryUI != null && inventoryUI.IsOpen) || (pauseMenuUI != null && pauseMenuUI.IsPaused)) return;

        if (showDebugHUD)
            DrawDebugHUD();

        // 10-Heart Survival Health bar above hotbar
        if (playerPhysics != null && (inventoryUI == null || !inventoryUI.CreativeInfiniteMode))
            DrawHealthBar();

        // Center-screen crosshair
        float cx = Screen.width * 0.5f;
        float cy = Screen.height * 0.5f;
        GUI.Box(new Rect(cx - 8f, cy - 1f, 16f, 2f), GUIContent.none);
        GUI.Box(new Rect(cx - 1f, cy - 8f, 2f, 16f), GUIContent.none);

        if (miningProgress > 0.02f)
        {
            float barW = 46f;
            GUI.Box(new Rect(cx - barW * 0.5f, cy + 16f, barW, 6f), GUIContent.none);
            GUI.DrawTexture(new Rect(cx - barW * 0.5f + 1f, cy + 17f, (barW - 2f) * Mathf.Clamp01(miningProgress), 4f), Texture2D.whiteTexture);
        }
    }

    public byte GetWorldBlock(Vector3Int worldPos)
    {
        Vector3Int chunkCoord = WorldToChunkCoord(worldPos);
        if (!chunks.TryGetValue(chunkCoord, out VoxelChunk chunk) || !chunk.IsTerrainReady)
            return VoxelBlocks.Air;

        Vector3Int local = WorldToLocalCoord(worldPos, chunkCoord);
        return chunk.GetLocal(local.x, local.y, local.z);
    }

    public bool IsWorldBlockSolid(Vector3Int worldPos) => VoxelBlocks.IsSolid(GetWorldBlock(worldPos));

    public bool IsWorldBlockWater(Vector3Int worldPos) => VoxelBlocks.IsWater(GetWorldBlock(worldPos));

    public int GetBlockLightAt(Vector3Int worldPos)
    {
        Vector3Int chunkCoord = WorldToChunkCoord(worldPos);
        if (!chunks.TryGetValue(chunkCoord, out VoxelChunk chunk) || !chunk.IsTerrainReady)
            return 0;

        Vector3Int local = WorldToLocalCoord(worldPos, chunkCoord);
        return chunk.GetPaddedLight(local.x + 1, local.y + 1, local.z + 1) & 0xF;
    }

    public void SetWorldBlock(Vector3Int worldPos, byte blockID)
    {
        Vector3Int chunkCoord = WorldToChunkCoord(worldPos);
        if (!chunks.TryGetValue(chunkCoord, out VoxelChunk chunk))
            return;

        chunk.CompleteAndDisposePendingBuffers();
        pendingChunks.Remove(chunk);

        Vector3Int local = WorldToLocalCoord(worldPos, chunkCoord);
        byte previousID = chunk.GetLocal(local.x, local.y, local.z);
        chunk.SetPadded(local.x + 1, local.y + 1, local.z + 1, blockID);
        chunk.IsModified = true;

        SyncNeighborBordersOnly(chunkCoord, local.x, local.y, local.z, blockID);

        bool glowRemoved = previousID == VoxelBlocks.Glowstone && blockID != VoxelBlocks.Glowstone;
        bool glowChanged = previousID == VoxelBlocks.Glowstone || blockID == VoxelBlocks.Glowstone;

        if (glowRemoved)
        {
            RelightChunkAndNeighbors(chunkCoord, true);
        }
        else if (glowChanged)
        {
            RelightChunkAndNeighbors(chunkCoord, false);
        }
        else
        {
            bool hasTop = SyncLightBordersFromNeighbors(chunk, false);
            chunk.RecomputeLightImmediate(true, hasTop, false);
            chunk.RebuildMeshImmediate();
            SyncBoundaryNeighborsLightAndMesh(chunkCoord, local.x, local.y, local.z);
        }

        if (blockID == VoxelBlocks.Water)
            waterSpreadDepth[worldPos] = 0;
        else
            waterSpreadDepth.Remove(worldPos);

        EnqueueSimAndNeighbors(worldPos);
    }

    void EnqueueSimCell(Vector3Int pos)
    {
        if (pos.y <= 0 || pos.y >= verticalChunks * VoxelChunk.Size) return;
        Vector3Int chunkCoord = WorldToChunkCoord(pos);
        if (!chunks.TryGetValue(chunkCoord, out VoxelChunk chunk) || !chunk.IsTerrainReady)
            return;

        if (simSet.Add(pos))
            simQueue.Enqueue(pos);
    }

    void EnqueueSimAndNeighbors(Vector3Int pos)
    {
        EnqueueSimCell(pos);
        for (int i = 0; i < CardinalOffsets.Length; i++)
            EnqueueSimCell(pos + CardinalOffsets[i]);
    }

    void ProcessVoxelSimulation()
    {
        if (simQueue.Count == 0) return;

        simTickTimer += Time.deltaTime;
        if (simTickTimer < 0.09f) return;
        simTickTimer = 0f;

        dirtySimChunks.Clear();
        int budget = Mathf.Min(48, simQueue.Count);

        for (int step = 0; step < budget; step++)
        {
            Vector3Int pos = simQueue.Dequeue();
            simSet.Remove(pos);

            byte id = GetWorldBlock(pos);
            if (id == VoxelBlocks.Sand)
            {
                Vector3Int below = pos + Vector3Int.down;
                if (below.y >= 1 && IsChunkReadyAt(below))
                {
                    byte belowID = GetWorldBlock(below);
                    if (belowID == VoxelBlocks.Air || belowID == VoxelBlocks.Water)
                    {
                        SetBlockDeferred(pos, belowID);
                        SetBlockDeferred(below, VoxelBlocks.Sand);
                        EnqueueSimCell(below);
                        EnqueueSimCell(pos + Vector3Int.up);
                        EnqueueSimAndNeighbors(pos);
                    }
                }
            }
            else if (id == VoxelBlocks.Water)
            {
                byte depth = waterSpreadDepth.TryGetValue(pos, out byte d) ? d : (byte)0;
                Vector3Int below = pos + Vector3Int.down;

                if (below.y >= 1 && IsChunkReadyAt(below) && GetWorldBlock(below) == VoxelBlocks.Air)
                {
                    SetBlockDeferred(below, VoxelBlocks.Water);
                    waterSpreadDepth[below] = 0;
                    EnqueueSimCell(below);
                }
                else if (depth < 3)
                {
                    byte nextDepth = (byte)(depth + 1);
                    TrySpreadWaterHorizontal(pos + Vector3Int.left, nextDepth);
                    TrySpreadWaterHorizontal(pos + Vector3Int.right, nextDepth);
                    TrySpreadWaterHorizontal(pos + Vector3Int.forward, nextDepth);
                    TrySpreadWaterHorizontal(pos + Vector3Int.back, nextDepth);
                }
            }
        }

        foreach (var coord in dirtySimChunks)
            RelightAndRebuildChunk(coord);
        dirtySimChunks.Clear();
    }

    void TrySpreadWaterHorizontal(Vector3Int targetPos, byte nextDepth)
    {
        if (!IsChunkReadyAt(targetPos)) return;
        if (GetWorldBlock(targetPos) != VoxelBlocks.Air) return;

        SetBlockDeferred(targetPos, VoxelBlocks.Water);
        waterSpreadDepth[targetPos] = nextDepth;
        EnqueueSimCell(targetPos);
    }

    bool IsChunkReadyAt(Vector3Int worldPos)
    {
        Vector3Int coord = WorldToChunkCoord(worldPos);
        return chunks.TryGetValue(coord, out VoxelChunk chunk) && chunk.IsTerrainReady;
    }

    void SetBlockDeferred(Vector3Int worldPos, byte blockID)
    {
        Vector3Int chunkCoord = WorldToChunkCoord(worldPos);
        if (!chunks.TryGetValue(chunkCoord, out VoxelChunk chunk)) return;

        chunk.CompleteAndDisposePendingBuffers();
        pendingChunks.Remove(chunk);

        Vector3Int local = WorldToLocalCoord(worldPos, chunkCoord);
        chunk.SetPadded(local.x + 1, local.y + 1, local.z + 1, blockID);
        chunk.IsModified = true;
        dirtySimChunks.Add(chunkCoord);

        if (local.x == 0) MarkSimBorderDirty(chunkCoord + Vector3Int.left, 17, local.y + 1, local.z + 1, blockID);
        if (local.x == 15) MarkSimBorderDirty(chunkCoord + Vector3Int.right, 0, local.y + 1, local.z + 1, blockID);
        if (local.y == 0) MarkSimBorderDirty(chunkCoord + Vector3Int.down, local.x + 1, 17, local.z + 1, blockID);
        if (local.y == 15) MarkSimBorderDirty(chunkCoord + Vector3Int.up, local.x + 1, 0, local.z + 1, blockID);
        if (local.z == 0) MarkSimBorderDirty(chunkCoord + Vector3Int.back, local.x + 1, local.y + 1, 17, blockID);
        if (local.z == 15) MarkSimBorderDirty(chunkCoord + Vector3Int.forward, local.x + 1, local.y + 1, 0, blockID);
    }

    void MarkSimBorderDirty(Vector3Int neighborCoord, int px, int py, int pz, byte blockID)
    {
        if (!chunks.TryGetValue(neighborCoord, out VoxelChunk neighbor)) return;
        neighbor.CompleteAndDisposePendingBuffers();
        pendingChunks.Remove(neighbor);
        neighbor.SetPadded(px, py, pz, blockID);
        dirtySimChunks.Add(neighborCoord);
    }

    void SyncNeighborBordersOnly(Vector3Int c, int lx, int ly, int lz, byte blockID)
    {
        if (lx == 0) SetNeighborPaddedVoxel(c + Vector3Int.left, 17, ly + 1, lz + 1, blockID);
        if (lx == 15) SetNeighborPaddedVoxel(c + Vector3Int.right, 0, ly + 1, lz + 1, blockID);
        if (ly == 0) SetNeighborPaddedVoxel(c + Vector3Int.down, lx + 1, 17, lz + 1, blockID);
        if (ly == 15) SetNeighborPaddedVoxel(c + Vector3Int.up, lx + 1, 0, lz + 1, blockID);
        if (lz == 0) SetNeighborPaddedVoxel(c + Vector3Int.back, lx + 1, ly + 1, 17, blockID);
        if (lz == 15) SetNeighborPaddedVoxel(c + Vector3Int.forward, lx + 1, ly + 1, 0, blockID);
    }

    void SetNeighborPaddedVoxel(Vector3Int neighborCoord, int px, int py, int pz, byte blockID)
    {
        if (chunks.TryGetValue(neighborCoord, out VoxelChunk neighbor))
        {
            neighbor.CompleteAndDisposePendingBuffers();
            pendingChunks.Remove(neighbor);
            neighbor.SetPadded(px, py, pz, blockID);
        }
    }

    void SyncBoundaryNeighborsLightAndMesh(Vector3Int c, int lx, int ly, int lz)
    {
        if (lx == 0) RelightAndRebuildChunk(c + Vector3Int.left);
        if (lx == 15) RelightAndRebuildChunk(c + Vector3Int.right);
        if (ly == 0) RelightAndRebuildChunk(c + Vector3Int.down);
        if (ly == 15) RelightAndRebuildChunk(c + Vector3Int.up);
        if (lz == 0) RelightAndRebuildChunk(c + Vector3Int.back);
        if (lz == 15) RelightAndRebuildChunk(c + Vector3Int.forward);
    }

    void RelightAndRebuildChunk(Vector3Int coord)
    {
        if (!chunks.TryGetValue(coord, out VoxelChunk chunk)) return;
        bool hasTop = SyncLightBordersFromNeighbors(chunk, false);
        chunk.RecomputeLightImmediate(true, hasTop, false);
        chunk.RebuildMeshImmediate();
    }

    static readonly Vector3Int[] CardinalOffsets =
    {
        Vector3Int.left, Vector3Int.right,
        Vector3Int.down, Vector3Int.up,
        Vector3Int.back, Vector3Int.forward
    };

    void RelightChunkAndNeighbors(Vector3Int centerCoord, bool clearBlockLightFirst)
    {
        if (!chunks.TryGetValue(centerCoord, out VoxelChunk center)) return;

        if (clearBlockLightFirst)
        {
            bool topCenter = SyncLightBordersFromNeighbors(center, true);
            center.RecomputeLightImmediate(true, topCenter, true);
            for (int i = 0; i < CardinalOffsets.Length; i++)
            {
                if (chunks.TryGetValue(centerCoord + CardinalOffsets[i], out VoxelChunk nb))
                {
                    nb.CompleteAndDisposePendingBuffers();
                    pendingChunks.Remove(nb);
                    bool topNb = SyncLightBordersFromNeighbors(nb, true);
                    nb.RecomputeLightImmediate(true, topNb, true);
                }
            }
        }
        else
        {
            bool topCenter = SyncLightBordersFromNeighbors(center, false);
            center.RecomputeLightImmediate(true, topCenter, false);
        }

        center.RebuildMeshImmediate();
        for (int i = 0; i < CardinalOffsets.Length; i++)
        {
            if (chunks.TryGetValue(centerCoord + CardinalOffsets[i], out VoxelChunk nb))
            {
                bool topNb = SyncLightBordersFromNeighbors(nb, false);
                nb.RecomputeLightImmediate(true, topNb, false);
                nb.RebuildMeshImmediate();
            }
        }
    }

    bool SyncLightBordersFromNeighbors(VoxelChunk chunk, bool clearBlockLight)
    {
        Vector3Int c = chunk.Coord;
        CopyFaceLight(c + Vector3Int.left, chunk, 16, 0, 0, clearBlockLight);
        CopyFaceLight(c + Vector3Int.right, chunk, 1, 17, 0, clearBlockLight);
        CopyFaceLight(c + Vector3Int.down, chunk, 16, 0, 1, clearBlockLight);
        bool hasTop = CopyFaceLight(c + Vector3Int.up, chunk, 1, 17, 1, clearBlockLight);
        CopyFaceLight(c + Vector3Int.back, chunk, 16, 0, 2, clearBlockLight);
        CopyFaceLight(c + Vector3Int.forward, chunk, 1, 17, 2, clearBlockLight);
        return hasTop;
    }

    bool CopyFaceLight(Vector3Int neighborCoord, VoxelChunk dst, int srcSlice, int dstSlice, int axis, bool clearBlockLight)
    {
        if (!chunks.TryGetValue(neighborCoord, out VoxelChunk src) || !src.IsTerrainReady)
            return false;

        src.CompleteAndDisposePendingBuffers();
        pendingChunks.Remove(src);

        for (int a = 1; a <= 16; a++)
        {
            for (int b = 1; b <= 16; b++)
            {
                byte val = axis == 0 ? src.GetPaddedLight(srcSlice, a, b)
                         : axis == 1 ? src.GetPaddedLight(a, srcSlice, b)
                                     : src.GetPaddedLight(a, b, srcSlice);
                if (clearBlockLight) val &= 0xF0;

                if (axis == 0) dst.SetPaddedLight(dstSlice, a, b, val);
                else if (axis == 1) dst.SetPaddedLight(a, dstSlice, b, val);
                else dst.SetPaddedLight(a, b, dstSlice, val);
            }
        }
        return true;
    }

    void RespawnPlayer()
    {
        if (playerPhysics == null) return;
        playerPhysics.transform.position = new Vector3(0f, 35f, 0f);
        playerPhysics.ResetVelocity();
        RefreshStreamingAroundPlayer();
    }

    void DrawDebugHUD()
    {
        if (debugBgTex == null) return;
        if (debugTextStyle == null)
        {
            debugTextStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.UpperLeft
            };
            debugTextStyle.normal.textColor = Color.white;
        }

        Vector3 pos = playerPhysics != null ? playerPhysics.transform.position : Vector3.zero;
        Vector3Int blockPos = Vector3Int.FloorToInt(pos);
        Vector3Int chunkCoord = WorldToChunkCoord(blockPos);

        int skyLight = 0, blockLight = 0;
        if (playerCamera != null)
        {
            Vector3Int eyeBlock = Vector3Int.FloorToInt(playerCamera.transform.position);
            Vector3Int eyeChunk = WorldToChunkCoord(eyeBlock);
            if (chunks.TryGetValue(eyeChunk, out VoxelChunk ec) && ec.IsTerrainReady)
            {
                Vector3Int el = WorldToLocalCoord(eyeBlock, eyeChunk);
                byte packed = ec.GetPaddedLight(el.x + 1, el.y + 1, el.z + 1);
                skyLight = (packed >> 4) & 0xF;
                blockLight = packed & 0xF;
            }
        }

        int visibleCount = 0;
        foreach (var ch in chunks.Values)
            if (ch.HasRenderedGeometry) visibleCount++;

        string biome = dayNightCycle != null ? dayNightCycle.CurrentBiomeLabel : "Unknown";
        float ms = currentFps > 0 ? (1000f / currentFps) : 0f;

        string info =
            $"AICraft Engine (F3)  |  {currentFps} FPS ({ms:F1} ms)\n" +
            $"World: {worldName}  |  Seed: {worldSeed}\n" +
            $"XYZ: {pos.x:F2}, {pos.y:F2}, {pos.z:F2}  |  Chunk: ({chunkCoord.x}, {chunkCoord.y}, {chunkCoord.z})\n" +
            $"Biome: {biome}  |  Light (Sky/Block): {skyLight}/{blockLight}\n" +
            $"Chunks: {chunks.Count} ({visibleCount} visible)  |  Async: {pendingChunks.Count}  |  Sim: {simQueue.Count}  |  Mobs: {(mobSystem != null ? mobSystem.ActiveMobCount : 0)}";

        Rect rect = new Rect(12f, 12f, 460f, 94f);
        GUI.DrawTexture(rect, debugBgTex);
        GUI.Label(new Rect(rect.x + 8f, rect.y + 6f, rect.width - 16f, rect.height - 12f), info, debugTextStyle);
    }

    void DrawHealthBar()
    {
        const int segCount = 10;
        const float segSize = 14f;
        const float segGap = 4f;
        float hotbarW = hotbarUI != null ? (hotbarUI.slotCount * hotbarUI.slotSize + (hotbarUI.slotCount - 1) * hotbarUI.slotSpacing + 12f) : 512f;
        float hotbarTop = Screen.height - (hotbarUI != null ? hotbarUI.slotSize + 12f + hotbarUI.bottomMargin : 82f);
        float leftX = (Screen.width - hotbarW) * 0.5f + 4f;
        float rightX = (Screen.width + hotbarW) * 0.5f - (segCount * segSize + (segCount - 1) * segGap) - 4f;
        float startY = hotbarTop - 44f;

        int hp = playerPhysics.Health;
        int hunger = playerPhysics.Hunger;
        int oxygen = playerPhysics.Oxygen;

        for (int i = 0; i < segCount; i++)
        {
            int thresh = (i + 1) * 2;
            Texture2D hpTex = hp >= thresh ? heartFullTex : (hp == thresh - 1 ? heartHalfTex : heartEmptyTex);
            GUI.DrawTexture(new Rect(leftX + i * (segSize + segGap), startY, segSize, segSize), hpTex);

            Texture2D hungerTex = hunger >= thresh ? hungerFullTex : (hunger == thresh - 1 ? hungerHalfTex : heartEmptyTex);
            GUI.DrawTexture(new Rect(rightX + (segCount - 1 - i) * (segSize + segGap), startY, segSize, segSize), hungerTex);

            if (oxygen < VoxelPlayerPhysics.MaxOxygen || playerPhysics.IsEyeUnderwater)
            {
                Texture2D oxTex = oxygen >= thresh ? oxygenFullTex : heartEmptyTex;
                GUI.DrawTexture(new Rect(rightX + (segCount - 1 - i) * (segSize + segGap), startY - 18f, segSize, segSize * 0.85f), oxTex);
            }
        }
    }

    static Texture2D MakeSolidTex(Color col)
    {
        Texture2D tex = new Texture2D(1, 1);
        tex.SetPixel(0, 0, col);
        tex.Apply();
        return tex;
    }

    static Vector3Int WorldToChunkCoord(Vector3Int w) => new Vector3Int(
        Mathf.FloorToInt(w.x / 16f),
        Mathf.FloorToInt(w.y / 16f),
        Mathf.FloorToInt(w.z / 16f));

    static Vector3Int WorldToLocalCoord(Vector3Int w, Vector3Int c) => new Vector3Int(
        w.x - c.x * 16,
        w.y - c.y * 16,
        w.z - c.z * 16);

    void OnDestroy()
    {
        if (playerPhysics != null)
            VoxelSaveSystem.SavePlayerState(worldName, playerPhysics.transform, playerPhysics.Health, playerPhysics.Hunger, playerPhysics.Oxygen);
        VoxelSaveSystem.SaveInventoryState(worldName, inventoryUI, hotbarUI);
        VoxelSaveSystem.SaveContainers(worldName, inventoryUI);

        pendingChunks.Clear();
        foreach (var chunk in chunks.Values)
        {
            chunk.CompleteAndDisposePendingBuffers();
            if (chunk.IsModified)
                VoxelSaveSystem.SaveChunk(worldName, chunk);
            chunk.Dispose();
        }
        chunks.Clear();
        if (runtimeTexArray != null)
            Destroy(runtimeTexArray);
        if (runtimeTransparentMaterial != null)
            Destroy(runtimeTransparentMaterial);
        if (underwaterTintTex != null)
            Destroy(underwaterTintTex);
        if (damageFlashTex != null)
            Destroy(damageFlashTex);
        if (heartFullTex != null)
            Destroy(heartFullTex);
        if (heartHalfTex != null)
            Destroy(heartHalfTex);
        if (heartEmptyTex != null)
            Destroy(heartEmptyTex);
        if (hungerFullTex != null)
            Destroy(hungerFullTex);
        if (hungerHalfTex != null)
            Destroy(hungerHalfTex);
        if (oxygenFullTex != null)
            Destroy(oxygenFullTex);
        if (debugBgTex != null)
            Destroy(debugBgTex);
        if (lineMaterial != null)
            Destroy(lineMaterial);
    }
}