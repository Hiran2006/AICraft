using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEngine;

public static class VoxelSaveSystem
{
    public struct WorldMeta
    {
        public string worldName;
        public int seed;
        public bool creativeDefault;
    }

    public static List<WorldMeta> ListSavedWorlds()
    {
        var result = new List<WorldMeta>();
        string root = Path.Combine(Application.persistentDataPath, "Worlds");
        if (!Directory.Exists(root)) return result;

        string[] dirs = Directory.GetDirectories(root);
        for (int i = 0; i < dirs.Length; i++)
        {
            string name = Path.GetFileName(dirs[i]);
            int seed = 42;
            bool creative = false;
            LoadWorldMeta(name, out seed, out creative);
            result.Add(new WorldMeta { worldName = name, seed = seed, creativeDefault = creative });
        }
        return result;
    }

    public static void SaveWorldMeta(string worldName, int seed, bool creativeDefault = false)
    {
        string path = Path.Combine(GetWorldDir(worldName), "world.dat");
        using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write(seed);
            bw.Write(creativeDefault);
        }
    }

    public static bool LoadWorldMeta(string worldName, out int seed, out bool creativeDefault)
    {
        seed = 42;
        creativeDefault = false;
        string path = Path.Combine(Application.persistentDataPath, "Worlds", worldName, "world.dat");
        if (!File.Exists(path)) return false;

        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read))
        using (var br = new BinaryReader(fs))
        {
            seed = br.ReadInt32();
            if (fs.Position < fs.Length)
                creativeDefault = br.ReadBoolean();
        }
        return true;
    }
    private static string GetWorldDir(string worldName)
    {
        string dir = Path.Combine(Application.persistentDataPath, "Worlds", worldName);
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        return dir;
    }

    private static string GetChunkFilePath(string worldName, Vector3Int coord)
    {
        string chunkDir = Path.Combine(GetWorldDir(worldName), "chunks");
        if (!Directory.Exists(chunkDir)) Directory.CreateDirectory(chunkDir);
        return Path.Combine(chunkDir, $"c_{coord.x}_{coord.y}_{coord.z}.bin");
    }

    public static bool ChunkExistsOnDisk(string worldName, Vector3Int coord)
    {
        return File.Exists(GetChunkFilePath(worldName, coord));
    }

    public static void DeleteWorld(string worldName)
    {
        string dir = Path.Combine(Application.persistentDataPath, "Worlds", worldName);
        if (Directory.Exists(dir))
            Directory.Delete(dir, true);
    }

    // RLE-compresses the 16x16x16 interior voxels of a padded 18x18x18 chunk to disk
    public static void SaveChunk(string worldName, VoxelChunk chunk)
    {
        string path = GetChunkFilePath(worldName, chunk.Coord);
        using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (var bw = new BinaryWriter(fs))
        {
            byte currentVal = chunk.GetLocal(0, 0, 0);
            ushort runLength = 0;

            for (int y = 0; y < VoxelChunk.Size; y++)
            {
                for (int z = 0; z < VoxelChunk.Size; z++)
                {
                    for (int x = 0; x < VoxelChunk.Size; x++)
                    {
                        byte v = chunk.GetLocal(x, y, z);
                        if (v == currentVal && runLength < ushort.MaxValue)
                        {
                            runLength++;
                        }
                        else
                        {
                            bw.Write(runLength);
                            bw.Write(currentVal);
                            currentVal = v;
                            runLength = 1;
                        }
                    }
                }
            }

            if (runLength > 0)
            {
                bw.Write(runLength);
                bw.Write(currentVal);
            }
        }
    }

    // Decompresses RLE interior voxels directly into a chunk's padded NativeArray
    public static bool LoadChunkInterior(string worldName, VoxelChunk chunk)
    {
        string path = GetChunkFilePath(worldName, chunk.Coord);
        if (!File.Exists(path)) return false;

        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read))
        using (var br = new BinaryReader(fs))
        {
            int index = 0;
            const int totalInterior = VoxelChunk.Size * VoxelChunk.Size * VoxelChunk.Size;

            while (fs.Position < fs.Length && index < totalInterior)
            {
                ushort runLength = br.ReadUInt16();
                byte val = br.ReadByte();

                for (int i = 0; i < runLength && index < totalInterior; i++, index++)
                {
                    int x = index % VoxelChunk.Size;
                    int z = (index / VoxelChunk.Size) % VoxelChunk.Size;
                    int y = index / (VoxelChunk.Size * VoxelChunk.Size);
                    chunk.SetPadded(x + 1, y + 1, z + 1, val);
                }
            }
        }

        return true;
    }

    // Decompresses RLE interior voxels into a flat 4096-byte buffer for async job overlay
    public static bool LoadChunkInteriorRaw(string worldName, Vector3Int coord, NativeArray<byte> interiorBuffer)
    {
        string path = GetChunkFilePath(worldName, coord);
        if (!File.Exists(path)) return false;

        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read))
        using (var br = new BinaryReader(fs))
        {
            int index = 0;
            int totalInterior = interiorBuffer.Length;

            while (fs.Position < fs.Length && index < totalInterior)
            {
                ushort runLength = br.ReadUInt16();
                byte val = br.ReadByte();

                for (int i = 0; i < runLength && index < totalInterior; i++, index++)
                    interiorBuffer[index] = val;
            }
        }

        return true;
    }

    public static void SavePlayerState(string worldName, Transform playerTransform, int health = VoxelPlayerPhysics.MaxHealth, int hunger = VoxelPlayerPhysics.MaxHunger, int oxygen = VoxelPlayerPhysics.MaxOxygen)
    {
        string path = Path.Combine(GetWorldDir(worldName), "player.dat");
        using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (var bw = new BinaryWriter(fs))
        {
            Vector3 pos = playerTransform.position;
            bw.Write(pos.x);
            bw.Write(pos.y);
            bw.Write(pos.z);
            bw.Write(playerTransform.eulerAngles.y);
            bw.Write(health);
            bw.Write(hunger);
            bw.Write(oxygen);
        }
    }

    public static bool LoadPlayerState(string worldName, VoxelPlayerPhysics playerPhysics)
    {
        if (playerPhysics == null) return false;
        string path = Path.Combine(GetWorldDir(worldName), "player.dat");
        if (!File.Exists(path)) return false;

        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read))
        using (var br = new BinaryReader(fs))
        {
            float x = br.ReadSingle();
            float y = br.ReadSingle();
            float z = br.ReadSingle();
            float yaw = br.ReadSingle();

            playerPhysics.transform.position = new Vector3(x, y, z);
            playerPhysics.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            int hp = fs.Position < fs.Length ? br.ReadInt32() : VoxelPlayerPhysics.MaxHealth;
            int hunger = fs.Position < fs.Length ? br.ReadInt32() : VoxelPlayerPhysics.MaxHunger;
            int oxygen = fs.Position < fs.Length ? br.ReadInt32() : VoxelPlayerPhysics.MaxOxygen;
            playerPhysics.SetSurvivalStats(hp, hunger, oxygen);
        }
        return true;
    }

    public static void SaveInventoryState(string worldName, VoxelInventoryUI inventory, VoxelHotbarUI hotbar)
    {
        if (inventory == null) return;

        string path = Path.Combine(GetWorldDir(worldName), "inventory.dat");
        using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write(hotbar != null ? hotbar.SelectedIndex : 0);
            bw.Write(inventory.CreativeInfiniteMode);
            bw.Write(VoxelInventoryUI.TotalSlots);

            for (int i = 0; i < VoxelInventoryUI.TotalSlots; i++)
            {
                ItemStack stack = inventory.GetSlot(i);
                bw.Write(stack.blockID);
                bw.Write(stack.count);
            }
        }
    }

    public static bool LoadInventoryState(string worldName, VoxelInventoryUI inventory, VoxelHotbarUI hotbar)
    {
        if (inventory == null) return false;

        string path = Path.Combine(GetWorldDir(worldName), "inventory.dat");
        if (!File.Exists(path)) return false;

        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read))
        using (var br = new BinaryReader(fs))
        {
            int selectedIndex = br.ReadInt32();
            bool creativeMode = br.ReadBoolean();
            int slotCount = br.ReadInt32();

            inventory.SetCreativeInfiniteMode(creativeMode);
            int limit = Mathf.Min(slotCount, VoxelInventoryUI.TotalSlots);
            for (int i = 0; i < limit; i++)
            {
                byte id = br.ReadByte();
                int count = br.ReadInt32();
                inventory.SetSlot(i, new ItemStack { blockID = id, count = count });
            }

            if (hotbar != null)
                hotbar.SetSelectedIndex(selectedIndex);
        }
        return true;
    }

    public static void SaveContainers(string worldName, VoxelInventoryUI inventory)
    {
        if (inventory == null) return;
        string path = Path.Combine(GetWorldDir(worldName), "containers.dat");
        var chests = inventory.GetChestsMap();
        var furnaces = inventory.GetFurnacesMap();

        using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write(chests.Count);
            foreach (var kvp in chests)
            {
                bw.Write(kvp.Key.x);
                bw.Write(kvp.Key.y);
                bw.Write(kvp.Key.z);
                bw.Write(kvp.Value.Length);
                for (int i = 0; i < kvp.Value.Length; i++)
                {
                    bw.Write(kvp.Value[i].blockID);
                    bw.Write(kvp.Value[i].count);
                }
            }

            bw.Write(furnaces.Count);
            foreach (var kvp in furnaces)
            {
                bw.Write(kvp.Key.x);
                bw.Write(kvp.Key.y);
                bw.Write(kvp.Key.z);
                WriteStack(bw, kvp.Value.input);
                WriteStack(bw, kvp.Value.fuel);
                WriteStack(bw, kvp.Value.output);
                bw.Write(kvp.Value.burnRemaining);
                bw.Write(kvp.Value.maxBurnDuration);
                bw.Write(kvp.Value.cookProgress);
            }
        }
    }

    public static void LoadContainers(string worldName, VoxelInventoryUI inventory)
    {
        if (inventory == null) return;
        inventory.ClearContainers();
        string path = Path.Combine(GetWorldDir(worldName), "containers.dat");
        if (!File.Exists(path)) return;

        var chests = inventory.GetChestsMap();
        var furnaces = inventory.GetFurnacesMap();

        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read))
        using (var br = new BinaryReader(fs))
        {
            int chestCount = br.ReadInt32();
            for (int c = 0; c < chestCount; c++)
            {
                Vector3Int pos = new Vector3Int(br.ReadInt32(), br.ReadInt32(), br.ReadInt32());
                int len = br.ReadInt32();
                ItemStack[] arr = new ItemStack[VoxelInventoryUI.BackpackSize];
                for (int i = 0; i < len; i++)
                {
                    byte id = br.ReadByte();
                    int cnt = br.ReadInt32();
                    if (i < arr.Length)
                        arr[i] = new ItemStack { blockID = id, count = cnt };
                }
                chests[pos] = arr;
            }

            int furnaceCount = br.ReadInt32();
            for (int i = 0; i < furnaceCount; i++)
            {
                Vector3Int pos = new Vector3Int(br.ReadInt32(), br.ReadInt32(), br.ReadInt32());
                var f = new VoxelInventoryUI.FurnaceState
                {
                    input = ReadStack(br),
                    fuel = ReadStack(br),
                    output = ReadStack(br),
                    burnRemaining = br.ReadSingle(),
                    maxBurnDuration = br.ReadSingle(),
                    cookProgress = br.ReadSingle()
                };
                furnaces[pos] = f;
            }
        }
    }

    static void WriteStack(BinaryWriter bw, ItemStack s)
    {
        bw.Write(s.blockID);
        bw.Write(s.count);
    }

    static ItemStack ReadStack(BinaryReader br)
        => new ItemStack { blockID = br.ReadByte(), count = br.ReadInt32() };
}
