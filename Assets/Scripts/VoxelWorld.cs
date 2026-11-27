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

    public VoxelChunk(Vector3Int coord, Material material, Transform parent)
    {
        Coord = coord;
        GameObject = new GameObject($"Chunk_{coord.x}_{coord.y}_{coord.z}");
        GameObject.transform.parent = parent;
        GameObject.transform.position = (Vector3)(coord * Size);

        var filter = GameObject.AddComponent<MeshFilter>();
        var renderer = GameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;

        Mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
        filter.sharedMesh = Mesh;

        PaddedVoxels = new NativeArray<byte>(PaddedSize * PaddedSize * PaddedSize, Allocator.Persistent);
    }

    public byte GetLocal(int x, int y, int z)
    {
        int px = x + 1, py = y + 1, pz = z + 1;
        return PaddedVoxels[px + PaddedSize * (pz + PaddedSize * py)];
    }

    public void SetPadded(int px, int py, int pz, byte val)
    {
        PaddedVoxels[px + PaddedSize * (pz + PaddedSize * py)] = val;
    }

    public void RebuildMeshImmediate()
    {
        var verts = new NativeList<VoxelVertex>(2048, Allocator.TempJob);
        var tris = new NativeList<int>(3072, Allocator.TempJob);

        var meshJob = new PaddedGreedyMeshJob
        {
            paddedVoxels = PaddedVoxels,
            chunkSize = Size,
            paddedSize = PaddedSize,
            vertices = verts,
            triangles = tris
        };

        meshJob.Schedule().Complete();
        UploadToUnityMesh(verts.AsArray(), tris.AsArray());

        verts.Dispose();
        tris.Dispose();
    }

    private void UploadToUnityMesh(NativeArray<VoxelVertex> verts, NativeArray<int> tris)
    {
        var meshDataArray = Mesh.AllocateWritableMeshData(1);
        var meshData = meshDataArray[0];

        var layout = new[]
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 1)
        };

        meshData.SetVertexBufferParams(verts.Length, layout);
        meshData.SetIndexBufferParams(tris.Length, IndexFormat.UInt32);

        meshData.GetVertexData<VoxelVertex>().CopyFrom(verts);
        meshData.GetIndexData<int>().CopyFrom(tris);

        meshData.subMeshCount = 1;
        meshData.SetSubMesh(0, new SubMeshDescriptor(0, tris.Length));

        Mesh.ApplyAndDisposeWritableMeshData(meshDataArray, Mesh);
        Mesh.RecalculateBounds();
    }

    public void Dispose()
    {
        if (PaddedVoxels.IsCreated) PaddedVoxels.Dispose();
        if (Mesh != null) Object.Destroy(Mesh);
        if (GameObject != null) Object.Destroy(GameObject);
    }
}

public class VoxelWorld : MonoBehaviour
{
    public Material chunkMaterial;
    public int renderRadiusChunks = 5;
    public int verticalChunks = 3;
    public int maxChunksGeneratedPerFrame = 3;
    public Camera playerCamera;
    public VoxelPlayerPhysics playerPhysics;

    private readonly Dictionary<Vector3Int, VoxelChunk> chunks = new Dictionary<Vector3Int, VoxelChunk>();
    private readonly Queue<Vector3Int> loadQueue = new Queue<Vector3Int>();
    private readonly HashSet<Vector3Int> queuedSet = new HashSet<Vector3Int>();
    private readonly List<Vector3Int> unloadBuffer = new List<Vector3Int>();

    private Texture2DArray runtimeTexArray;
    private Vector3Int lastPlayerChunk = new Vector3Int(int.MaxValue, int.MaxValue, int.MaxValue);
    private byte selectedBlockID = 3;

    // Selection wireframe state
    private VoxelRaycast.HitInfo currentTarget;
    private Material lineMaterial;

    void Start()
    {
        runtimeTexArray = VoxelTextureBuilder.BuildDefaultTextureArray();
        chunkMaterial.SetTexture("_BlockTextures", runtimeTexArray);

        lineMaterial = new Material(Shader.Find("Hidden/Internal-Colored"));
        playerPhysics.IsBlockSolid = IsWorldBlockSolid;

        // Build immediate spawn area synchronously so the player doesn't fall before chunks exist
        Vector3Int startChunk = WorldToChunkCoord(Vector3Int.FloorToInt(playerPhysics.transform.position));
        BuildChunkColumnImmediate(startChunk.x, startChunk.z);
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
                BuildChunkColumnImmediate(startChunk.x + dx, startChunk.z + dz);

        Cursor.lockState = CursorLockMode.Locked;
    }

    void Update()
    {
        UpdateStreamingQueue();
        ProcessChunkQueue();
        HandleBlockInput();
    }

    void UpdateStreamingQueue()
    {
        Vector3Int playerChunk = WorldToChunkCoord(Vector3Int.FloorToInt(playerPhysics.transform.position));
        if (playerChunk == lastPlayerChunk) return;
        lastPlayerChunk = playerChunk;

        // 1. Queue missing chunks inside renderRadiusChunks (closest columns first)
        List<Vector2Int> columns = new List<Vector2Int>();
        for (int dx = -renderRadiusChunks; dx <= renderRadiusChunks; dx++)
        {
            for (int dz = -renderRadiusChunks; dz <= renderRadiusChunks; dz++)
            {
                if (dx * dx + dz * dz <= renderRadiusChunks * renderRadiusChunks)
                    columns.Add(new Vector2Int(playerChunk.x + dx, playerChunk.z + dz));
            }
        }

        columns.Sort((a, b) =>
        {
            int da = (a.x - playerChunk.x) * (a.x - playerChunk.x) + (a.y - playerChunk.z) * (a.y - playerChunk.z);
            int db = (b.x - playerChunk.x) * (b.x - playerChunk.x) + (b.y - playerChunk.z) * (b.y - playerChunk.z);
            return da.CompareTo(db);
        });

        foreach (var col in columns)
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
            chunks[coord].Dispose();
            chunks.Remove(coord);
        }
    }

    void ProcessChunkQueue()
    {
        int count = 0;
        while (loadQueue.Count > 0 && count < maxChunksGeneratedPerFrame)
        {
            Vector3Int coord = loadQueue.Dequeue();
            queuedSet.Remove(coord);

            if (chunks.ContainsKey(coord)) continue;
            CreateAndBuildChunk(coord);
            count++;
        }
    }

    void BuildChunkColumnImmediate(int cx, int cz)
    {
        for (int cy = 0; cy < verticalChunks; cy++)
        {
            Vector3Int coord = new Vector3Int(cx, cy, cz);
            if (!chunks.ContainsKey(coord))
                CreateAndBuildChunk(coord);
        }
    }

    void CreateAndBuildChunk(Vector3Int coord)
    {
        var chunk = new VoxelChunk(coord, chunkMaterial, transform);
        chunks[coord] = chunk;

        var genJob = new GeneratePaddedTerrainJob
        {
            paddedVoxels = chunk.PaddedVoxels,
            chunkOriginWorld = new int3(coord.x * 16, coord.y * 16, coord.z * 16),
            paddedSize = VoxelChunk.PaddedSize
        };
        genJob.Schedule(chunk.PaddedVoxels.Length, 64).Complete();
        chunk.RebuildMeshImmediate();
    }

    void HandleBlockInput()
    {
        if (Input.GetKeyDown(KeyCode.Alpha1)) selectedBlockID = 1; // Grass
        if (Input.GetKeyDown(KeyCode.Alpha2)) selectedBlockID = 2; // Dirt
        if (Input.GetKeyDown(KeyCode.Alpha3)) selectedBlockID = 3; // Stone

        currentTarget = VoxelRaycast.Raycast(playerCamera.transform.position, playerCamera.transform.forward, 6f, IsWorldBlockSolid);

        if (currentTarget.hit)
        {
            if (Input.GetMouseButtonDown(0))
                SetWorldBlock(currentTarget.blockPos, 0);

            if (Input.GetMouseButtonDown(1))
            {
                Vector3Int placePos = currentTarget.blockPos + currentTarget.faceNormal;
                if (Vector3.Distance(placePos + Vector3.one * 0.5f, playerPhysics.transform.position + Vector3.up * 0.9f) > 1.1f)
                    SetWorldBlock(placePos, selectedBlockID);
            }
        }
    }

    // Draws a crisp black selection outline around the targeted voxel + center crosshair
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

        GL.End();
        GL.PopMatrix();
    }

    static void DrawEdge(Vector3 a, Vector3 b)
    {
        GL.Vertex(a);
        GL.Vertex(b);
    }

    void OnGUI()
    {
        // Center-screen crosshair
        float cx = Screen.width * 0.5f;
        float cy = Screen.height * 0.5f;
        GUI.Box(new Rect(cx - 8f, cy - 1f, 16f, 2f), GUIContent.none);
        GUI.Box(new Rect(cx - 1f, cy - 8f, 2f, 16f), GUIContent.none);
    }

    public bool IsWorldBlockSolid(Vector3Int worldPos)
    {
        Vector3Int chunkCoord = WorldToChunkCoord(worldPos);
        if (!chunks.TryGetValue(chunkCoord, out VoxelChunk chunk))
            return false;

        Vector3Int local = WorldToLocalCoord(worldPos, chunkCoord);
        return chunk.GetLocal(local.x, local.y, local.z) != 0;
    }

    public void SetWorldBlock(Vector3Int worldPos, byte blockID)
    {
        Vector3Int chunkCoord = WorldToChunkCoord(worldPos);
        if (!chunks.TryGetValue(chunkCoord, out VoxelChunk chunk))
            return;

        Vector3Int local = WorldToLocalCoord(worldPos, chunkCoord);
        chunk.SetPadded(local.x + 1, local.y + 1, local.z + 1, blockID);
        chunk.RebuildMeshImmediate();

        SyncNeighborIfBoundary(chunkCoord, local.x, local.y, local.z, blockID);
    }

    void SyncNeighborIfBoundary(Vector3Int c, int lx, int ly, int lz, byte blockID)
    {
        if (lx == 0) UpdateNeighborBorder(c + Vector3Int.left, 17, ly + 1, lz + 1, blockID);
        if (lx == 15) UpdateNeighborBorder(c + Vector3Int.right, 0, ly + 1, lz + 1, blockID);
        if (ly == 0) UpdateNeighborBorder(c + Vector3Int.down, lx + 1, 17, lz + 1, blockID);
        if (ly == 15) UpdateNeighborBorder(c + Vector3Int.up, lx + 1, 0, lz + 1, blockID);
        if (lz == 0) UpdateNeighborBorder(c + Vector3Int.back, lx + 1, ly + 1, 17, blockID);
        if (lz == 15) UpdateNeighborBorder(c + Vector3Int.forward, lx + 1, ly + 1, 0, blockID);
    }

    void UpdateNeighborBorder(Vector3Int neighborCoord, int px, int py, int pz, byte blockID)
    {
        if (chunks.TryGetValue(neighborCoord, out VoxelChunk neighbor))
        {
            neighbor.SetPadded(px, py, pz, blockID);
            neighbor.RebuildMeshImmediate();
        }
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
        foreach (var chunk in chunks.Values)
            chunk.Dispose();
        if (runtimeTexArray != null)
            Destroy(runtimeTexArray);
        if (lineMaterial != null)
            Destroy(lineMaterial);
    }
}