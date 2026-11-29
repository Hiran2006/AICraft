using System;
using System.Collections.Generic;
using UnityEngine;

public struct ItemStack
{
    public byte blockID;
    public int count;

    public bool IsEmpty => blockID == 0 || count <= 0;

    public void Clear()
    {
        blockID = 0;
        count = 0;
    }
}

public class VoxelInventoryUI : MonoBehaviour
{
    public const int HotbarSize = 9;
    public const int BackpackSize = 27;
    public const int TotalSlots = HotbarSize + BackpackSize;
    public const int MaxStack = 64;

    private struct BlockMeta
    {
        public string name;
        public Texture2D icon;
    }

    private struct RecipeIngredient
    {
        public byte blockID;
        public int count;
    }

    private struct CraftingRecipe
    {
        public byte outputID;
        public int outputCount;
        public string label;
        public RecipeIngredient[] ingredients;
    }

    public enum ContainerMode
    {
        None,
        CraftingTable,
        Furnace,
        Chest
    }

    public class FurnaceState
    {
        public ItemStack input;
        public ItemStack fuel;
        public ItemStack output;
        public float burnRemaining;
        public float maxBurnDuration;
        public float cookProgress;
    }

    public bool IsOpen { get; private set; }
    public event Action OnChestOpened;
    public event Action OnChestClosed;
    public bool BlockedByPause { get; set; }
    public bool CreativeInfiniteMode { get; private set; }
    public ContainerMode ActiveContainer { get; private set; }

    private readonly ItemStack[] slots = new ItemStack[TotalSlots];
    private readonly ItemStack[] craftGrid = new ItemStack[9]; // 0..3 used in 2x2, 0..8 used in 3x3 Crafting Table
    private ItemStack cursorStack;

    private readonly Dictionary<Vector3Int, ItemStack[]> chests = new Dictionary<Vector3Int, ItemStack[]>();
    private readonly Dictionary<Vector3Int, FurnaceState> furnaces = new Dictionary<Vector3Int, FurnaceState>();
    private Vector3Int activeContainerPos;

    private readonly Dictionary<byte, BlockMeta> catalog = new Dictionary<byte, BlockMeta>();
    private CraftingRecipe[] recipes;
    private Vector2 recipeScroll;

    private Texture2D backdropTex;
    private Texture2D panelTex;
    private Texture2D slotTex;
    private Texture2D slotHoverTex;
    private Texture2D craftOutTex;
    private Texture2D buttonTex;
    private Texture2D buttonDisabledTex;

    private GUIStyle headerStyle;
    private GUIStyle labelStyle;
    private GUIStyle countStyle;
    private GUIStyle tooltipStyle;

    public void Initialize(Texture2DArray blockTextures)
    {
        RegisterBlock(VoxelBlocks.Grass, "Grass", blockTextures, 1);
        RegisterBlock(VoxelBlocks.Dirt, "Dirt", blockTextures, 2);
        RegisterBlock(VoxelBlocks.Stone, "Stone", blockTextures, 3);
        RegisterBlock(VoxelBlocks.OakLog, "Oak Log", blockTextures, 4);
        RegisterBlock(VoxelBlocks.OakLeaves, "Oak Leaves", blockTextures, 6);
        RegisterBlock(VoxelBlocks.CoalOre, "Coal Ore", blockTextures, 7);
        RegisterBlock(VoxelBlocks.IronOre, "Iron Ore", blockTextures, 8);
        RegisterBlock(VoxelBlocks.Water, "Water", blockTextures, 9);
        RegisterBlock(VoxelBlocks.Glass, "Glass", blockTextures, 10);
        RegisterBlock(VoxelBlocks.OakPlanks, "Oak Planks", blockTextures, 11);
        RegisterBlock(VoxelBlocks.StoneBricks, "Stone Bricks", blockTextures, 12);
        RegisterBlock(VoxelBlocks.Glowstone, "Glowstone", blockTextures, 13);
        RegisterBlock(VoxelBlocks.Sand, "Sand", blockTextures, 14);
        RegisterBlock(VoxelBlocks.Sandstone, "Sandstone", blockTextures, 15);
        RegisterBlock(VoxelBlocks.Snow, "Snow", blockTextures, 16);
        RegisterBlock(VoxelBlocks.Cactus, "Cactus", blockTextures, 17);
        RegisterBlock(VoxelBlocks.CraftingTable, "Crafting Table", blockTextures, 20);
        RegisterBlock(VoxelBlocks.Furnace, "Furnace", blockTextures, 21);
        RegisterBlock(VoxelBlocks.Chest, "Chest", blockTextures, 23);

        RegisterCustomItem(VoxelBlocks.IronIngot, "Iron Ingot");
        RegisterCustomItem(VoxelBlocks.WoodPickaxe, "Wood Pickaxe");
        RegisterCustomItem(VoxelBlocks.StonePickaxe, "Stone Pickaxe");
        RegisterCustomItem(VoxelBlocks.IronPickaxe, "Iron Pickaxe");
        RegisterCustomItem(VoxelBlocks.WoodAxe, "Wood Axe");
        RegisterCustomItem(VoxelBlocks.StoneAxe, "Stone Axe");
        RegisterCustomItem(VoxelBlocks.IronAxe, "Iron Axe");
        RegisterCustomItem(VoxelBlocks.WoodShovel, "Wood Shovel");
        RegisterCustomItem(VoxelBlocks.StoneShovel, "Stone Shovel");
        RegisterCustomItem(VoxelBlocks.IronShovel, "Iron Shovel");
        RegisterCustomItem(VoxelBlocks.Apple, "Apple");
        RegisterCustomItem(VoxelBlocks.WoodSword, "Wood Sword");
        RegisterCustomItem(VoxelBlocks.StoneSword, "Stone Sword");
        RegisterCustomItem(VoxelBlocks.IronSword, "Iron Sword");

        recipes = new[]
        {
            new CraftingRecipe
            {
                outputID = VoxelBlocks.OakPlanks,
                outputCount = 4,
                label = "1 Log -> 4 Planks",
                ingredients = new[] { new RecipeIngredient { blockID = VoxelBlocks.OakLog, count = 1 } }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.IronIngot,
                outputCount = 2,
                label = "1 Iron Ore + 1 Coal -> 2 Ingots",
                ingredients = new[]
                {
                    new RecipeIngredient { blockID = VoxelBlocks.IronOre, count = 1 },
                    new RecipeIngredient { blockID = VoxelBlocks.CoalOre, count = 1 }
                }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.WoodPickaxe,
                outputCount = 1,
                label = "2 Planks + 1 Log -> Wood Pick",
                ingredients = new[]
                {
                    new RecipeIngredient { blockID = VoxelBlocks.OakPlanks, count = 2 },
                    new RecipeIngredient { blockID = VoxelBlocks.OakLog, count = 1 }
                }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.StonePickaxe,
                outputCount = 1,
                label = "2 Stone + 1 Log -> Stone Pick",
                ingredients = new[]
                {
                    new RecipeIngredient { blockID = VoxelBlocks.Stone, count = 2 },
                    new RecipeIngredient { blockID = VoxelBlocks.OakLog, count = 1 }
                }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.IronPickaxe,
                outputCount = 1,
                label = "2 Ingots + 1 Log -> Iron Pick",
                ingredients = new[]
                {
                    new RecipeIngredient { blockID = VoxelBlocks.IronIngot, count = 2 },
                    new RecipeIngredient { blockID = VoxelBlocks.OakLog, count = 1 }
                }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.WoodAxe,
                outputCount = 1,
                label = "1 Plank + 1 Log -> Wood Axe",
                ingredients = new[]
                {
                    new RecipeIngredient { blockID = VoxelBlocks.OakPlanks, count = 1 },
                    new RecipeIngredient { blockID = VoxelBlocks.OakLog, count = 1 }
                }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.StoneAxe,
                outputCount = 1,
                label = "1 Stone + 1 Log -> Stone Axe",
                ingredients = new[]
                {
                    new RecipeIngredient { blockID = VoxelBlocks.Stone, count = 1 },
                    new RecipeIngredient { blockID = VoxelBlocks.OakLog, count = 1 }
                }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.IronAxe,
                outputCount = 1,
                label = "1 Ingot + 1 Log -> Iron Axe",
                ingredients = new[]
                {
                    new RecipeIngredient { blockID = VoxelBlocks.IronIngot, count = 1 },
                    new RecipeIngredient { blockID = VoxelBlocks.OakLog, count = 1 }
                }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.WoodShovel,
                outputCount = 1,
                label = "1 Plank + 2 Log -> Wood Shovel",
                ingredients = new[]
                {
                    new RecipeIngredient { blockID = VoxelBlocks.OakPlanks, count = 1 },
                    new RecipeIngredient { blockID = VoxelBlocks.OakLog, count = 2 }
                }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.StoneShovel,
                outputCount = 1,
                label = "1 Stone + 2 Log -> Stone Shovel",
                ingredients = new[]
                {
                    new RecipeIngredient { blockID = VoxelBlocks.Stone, count = 1 },
                    new RecipeIngredient { blockID = VoxelBlocks.OakLog, count = 2 }
                }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.IronShovel,
                outputCount = 1,
                label = "1 Ingot + 2 Log -> Iron Shovel",
                ingredients = new[]
                {
                    new RecipeIngredient { blockID = VoxelBlocks.IronIngot, count = 1 },
                    new RecipeIngredient { blockID = VoxelBlocks.OakLog, count = 2 }
                }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.StoneBricks,
                outputCount = 4,
                label = "4 Stone -> 4 Bricks",
                ingredients = new[] { new RecipeIngredient { blockID = VoxelBlocks.Stone, count = 4 } }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.Sandstone,
                outputCount = 4,
                label = "4 Sand -> 4 Sandstone",
                ingredients = new[] { new RecipeIngredient { blockID = VoxelBlocks.Sand, count = 4 } }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.Glass,
                outputCount = 2,
                label = "2 Sand + 1 Coal -> 2 Glass",
                ingredients = new[]
                {
                    new RecipeIngredient { blockID = VoxelBlocks.Sand, count = 2 },
                    new RecipeIngredient { blockID = VoxelBlocks.CoalOre, count = 1 }
                }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.Glowstone,
                outputCount = 2,
                label = "1 Glass + 1 Coal -> 2 Glowstone",
                ingredients = new[]
                {
                    new RecipeIngredient { blockID = VoxelBlocks.Glass, count = 1 },
                    new RecipeIngredient { blockID = VoxelBlocks.CoalOre, count = 1 }
                }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.WoodSword,
                outputCount = 1,
                label = "2 Planks -> Wood Sword",
                ingredients = new[] { new RecipeIngredient { blockID = VoxelBlocks.OakPlanks, count = 2 } }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.StoneSword,
                outputCount = 1,
                label = "2 Stone -> Stone Sword",
                ingredients = new[] { new RecipeIngredient { blockID = VoxelBlocks.Stone, count = 2 } }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.IronSword,
                outputCount = 1,
                label = "2 Ingots -> Iron Sword",
                ingredients = new[] { new RecipeIngredient { blockID = VoxelBlocks.IronIngot, count = 2 } }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.CraftingTable,
                outputCount = 1,
                label = "4 Planks -> Crafting Table",
                ingredients = new[] { new RecipeIngredient { blockID = VoxelBlocks.OakPlanks, count = 4 } }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.Furnace,
                outputCount = 1,
                label = "3 Stone + 1 Coal -> Furnace",
                ingredients = new[]
                {
                    new RecipeIngredient { blockID = VoxelBlocks.Stone, count = 3 },
                    new RecipeIngredient { blockID = VoxelBlocks.CoalOre, count = 1 }
                }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.Chest,
                outputCount = 1,
                label = "2 Planks + 2 Log -> Chest",
                ingredients = new[]
                {
                    new RecipeIngredient { blockID = VoxelBlocks.OakPlanks, count = 2 },
                    new RecipeIngredient { blockID = VoxelBlocks.OakLog, count = 2 }
                }
            },
            new CraftingRecipe
            {
                outputID = VoxelBlocks.Grass,
                outputCount = 1,
                label = "1 Dirt + 1 Leaves -> 1 Grass",
                ingredients = new[]
                {
                    new RecipeIngredient { blockID = VoxelBlocks.Dirt, count = 1 },
                    new RecipeIngredient { blockID = VoxelBlocks.OakLeaves, count = 1 }
                }
            }
        };

        ResetToStarterInventory();

        backdropTex = MakeSolidTex(new Color(0f, 0f, 0f, 0.55f));
        panelTex = MakeSolidTex(new Color(0.14f, 0.14f, 0.16f, 0.96f));
        slotTex = MakeSolidTex(new Color(0.24f, 0.24f, 0.27f, 0.95f));
        slotHoverTex = MakeSolidTex(new Color(0.36f, 0.36f, 0.42f, 0.98f));
        craftOutTex = MakeSolidTex(new Color(0.20f, 0.28f, 0.22f, 0.98f));
        buttonTex = MakeSolidTex(new Color(0.25f, 0.44f, 0.30f, 0.95f));
        buttonDisabledTex = MakeSolidTex(new Color(0.20f, 0.20f, 0.22f, 0.65f));
    }

    public void ResetToStarterInventory()
    {
        for (int i = 0; i < slots.Length; i++)
            slots[i].Clear();
        for (int i = 0; i < craftGrid.Length; i++)
            craftGrid[i].Clear();
        cursorStack.Clear();

        slots[0] = new ItemStack { blockID = VoxelBlocks.Grass, count = 16 };
        slots[1] = new ItemStack { blockID = VoxelBlocks.Dirt, count = 16 };
        slots[2] = new ItemStack { blockID = VoxelBlocks.Stone, count = 16 };
        slots[3] = new ItemStack { blockID = VoxelBlocks.OakLog, count = 8 };
        slots[4] = new ItemStack { blockID = VoxelBlocks.OakLeaves, count = 8 };
        slots[5] = new ItemStack { blockID = VoxelBlocks.CoalOre, count = 4 };
        slots[6] = new ItemStack { blockID = VoxelBlocks.IronOre, count = 4 };
        slots[7] = new ItemStack { blockID = VoxelBlocks.Glass, count = 8 };
        slots[8] = new ItemStack { blockID = VoxelBlocks.Water, count = 4 };
        slots[9] = new ItemStack { blockID = VoxelBlocks.OakPlanks, count = 16 };
        slots[10] = new ItemStack { blockID = VoxelBlocks.StoneBricks, count = 16 };
        slots[11] = new ItemStack { blockID = VoxelBlocks.Glowstone, count = 8 };
        slots[12] = new ItemStack { blockID = VoxelBlocks.Sand, count = 16 };
        slots[13] = new ItemStack { blockID = VoxelBlocks.Sandstone, count = 8 };
        slots[14] = new ItemStack { blockID = VoxelBlocks.Snow, count = 16 };
        slots[15] = new ItemStack { blockID = VoxelBlocks.Cactus, count = 4 };
        slots[16] = new ItemStack { blockID = VoxelBlocks.WoodPickaxe, count = 1 };
        slots[17] = new ItemStack { blockID = VoxelBlocks.Apple, count = 4 };
        slots[18] = new ItemStack { blockID = VoxelBlocks.CraftingTable, count = 1 };
        slots[19] = new ItemStack { blockID = VoxelBlocks.Furnace, count = 1 };
        slots[20] = new ItemStack { blockID = VoxelBlocks.Chest, count = 1 };
        slots[21] = new ItemStack { blockID = VoxelBlocks.WoodSword, count = 1 };
    }

    public void OpenCraftingTable()
    {
        ActiveContainer = ContainerMode.CraftingTable;
        SetOpen(true);
    }

    public void OpenChest(Vector3Int pos)
    {
        if (!chests.ContainsKey(pos))
            chests[pos] = new ItemStack[BackpackSize];
        activeContainerPos = pos;
        ActiveContainer = ContainerMode.Chest;
        SetOpen(true);
        OnChestOpened?.Invoke();
    }

    public void OpenFurnace(Vector3Int pos)
    {
        if (!furnaces.ContainsKey(pos))
            furnaces[pos] = new FurnaceState();
        activeContainerPos = pos;
        ActiveContainer = ContainerMode.Furnace;
        SetOpen(true);
    }

    public void OnContainerBroken(Vector3Int pos, Action<Vector3, byte, int> dropCallback = null)
    {
        Vector3 dropPos = (Vector3)pos + Vector3.one * 0.5f;
        if (chests.TryGetValue(pos, out ItemStack[] chestSlots))
        {
            for (int i = 0; i < chestSlots.Length; i++)
            {
                if (!chestSlots[i].IsEmpty)
                {
                    if (dropCallback != null) dropCallback(dropPos, chestSlots[i].blockID, chestSlots[i].count);
                    else AddItem(chestSlots[i].blockID, chestSlots[i].count);
                }
            }
            chests.Remove(pos);
        }

        if (furnaces.TryGetValue(pos, out FurnaceState f))
        {
            if (!f.input.IsEmpty)
            {
                if (dropCallback != null) dropCallback(dropPos, f.input.blockID, f.input.count);
                else AddItem(f.input.blockID, f.input.count);
            }
            if (!f.fuel.IsEmpty)
            {
                if (dropCallback != null) dropCallback(dropPos, f.fuel.blockID, f.fuel.count);
                else AddItem(f.fuel.blockID, f.fuel.count);
            }
            if (!f.output.IsEmpty)
            {
                if (dropCallback != null) dropCallback(dropPos, f.output.blockID, f.output.count);
                else AddItem(f.output.blockID, f.output.count);
            }
            furnaces.Remove(pos);
        }

        if (IsOpen && activeContainerPos == pos)
            SetOpen(false);
    }

    public void ClearContainers()
    {
        chests.Clear();
        furnaces.Clear();
        ActiveContainer = ContainerMode.None;
    }

    public Dictionary<Vector3Int, ItemStack[]> GetChestsMap() => chests;
    public Dictionary<Vector3Int, FurnaceState> GetFurnacesMap() => furnaces;

    public void GetBurningFurnacePositions(List<Vector3Int> results)
    {
        results.Clear();
        foreach (var kvp in furnaces)
        {
            if (kvp.Value.burnRemaining > 0f)
                results.Add(kvp.Key);
        }
    }

    void Update()
    {
        TickFurnaces(Time.deltaTime);
        if (recipes == null || BlockedByPause) return;

        if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Tab))
        {
            if (IsOpen) SetOpen(false);
            else
            {
                ActiveContainer = ContainerMode.None;
                SetOpen(true);
            }
        }
    }

    void TickFurnaces(float dt)
    {
        const float cookTime = 3.2f;
        foreach (var f in furnaces.Values)
        {
            if (f.burnRemaining > 0f)
                f.burnRemaining = Mathf.Max(0f, f.burnRemaining - dt);

            byte smeltedID = GetSmeltResult(f.input.blockID);
            bool canSmelt = smeltedID != 0 && !f.input.IsEmpty
                         && (f.output.IsEmpty || (f.output.blockID == smeltedID && f.output.count < MaxStackFor(smeltedID)));

            if (!canSmelt)
            {
                f.cookProgress = 0f;
                continue;
            }

            if (f.burnRemaining <= 0f)
            {
                float fuelBurn = GetFuelDuration(f.fuel.blockID);
                if (fuelBurn > 0f && !f.fuel.IsEmpty)
                {
                    f.fuel.count--;
                    if (f.fuel.count <= 0) f.fuel.Clear();
                    f.burnRemaining = fuelBurn;
                    f.maxBurnDuration = fuelBurn;
                }
                else
                {
                    f.cookProgress = Mathf.Max(0f, f.cookProgress - dt * 0.5f);
                    continue;
                }
            }

            f.cookProgress += dt / cookTime;
            if (f.cookProgress >= 1f)
            {
                f.cookProgress = 0f;
                f.input.count--;
                if (f.input.count <= 0) f.input.Clear();

                if (f.output.IsEmpty)
                    f.output = new ItemStack { blockID = smeltedID, count = 1 };
                else
                    f.output.count++;
            }
        }
    }

    static byte GetSmeltResult(byte inputID)
    {
        switch (inputID)
        {
            case VoxelBlocks.IronOre: return VoxelBlocks.IronIngot;
            case VoxelBlocks.Sand: return VoxelBlocks.Glass;
            case VoxelBlocks.OakLog: return VoxelBlocks.CoalOre;
            case VoxelBlocks.Stone: return VoxelBlocks.StoneBricks;
            default: return 0;
        }
    }

    static float GetFuelDuration(byte fuelID)
    {
        switch (fuelID)
        {
            case VoxelBlocks.CoalOre: return 24f;
            case VoxelBlocks.OakLog: return 12f;
            case VoxelBlocks.OakPlanks: return 6f;
            default: return 0f;
        }
    }

    public void SetOpen(bool open)
    {
        if (IsOpen == open) return;
        IsOpen = open;

        if (!IsOpen)
        {
            bool wasChest = ActiveContainer == ContainerMode.Chest;
            ActiveContainer = ContainerMode.None;
            ReturnTempItemsToInventory();
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            if (wasChest) OnChestClosed?.Invoke();
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    public ItemStack GetSlot(int index)
        => (index >= 0 && index < TotalSlots) ? slots[index] : default;

    public void SetSlot(int index, ItemStack stack)
    {
        if (index >= 0 && index < TotalSlots)
            slots[index] = stack;
    }

    public void SetCreativeInfiniteMode(bool enabled) => CreativeInfiniteMode = enabled;

    public string GetBlockName(byte blockID)
        => catalog.TryGetValue(blockID, out BlockMeta meta) ? meta.name : string.Empty;

    public Texture2D GetBlockIcon(byte blockID)
        => catalog.TryGetValue(blockID, out BlockMeta meta) ? meta.icon : null;

    static int MaxStackFor(byte id) => VoxelBlocks.IsTool(id) ? 1 : MaxStack;

    public bool AddItem(byte blockID, int amount)
        => AddItemReturnRemainder(blockID, amount) < amount;

    public int AddItemReturnRemainder(byte blockID, int amount)
    {
        if (blockID == VoxelBlocks.Air || amount <= 0 || !catalog.ContainsKey(blockID))
            return amount;

        int maxForID = MaxStackFor(blockID);
        int remaining = amount;

        // First top up existing stacks
        for (int i = 0; i < TotalSlots && remaining > 0; i++)
        {
            if (slots[i].blockID == blockID && slots[i].count < maxForID)
            {
                int add = Mathf.Min(remaining, maxForID - slots[i].count);
                slots[i].count += add;
                remaining -= add;
            }
        }

        // Then fill empty slots
        for (int i = 0; i < TotalSlots && remaining > 0; i++)
        {
            if (slots[i].IsEmpty)
            {
                int add = Mathf.Min(remaining, maxForID);
                slots[i] = new ItemStack { blockID = blockID, count = add };
                remaining -= add;
            }
        }

        return remaining;
    }

    public bool TryConsumeHotbarSlot(int hotbarIndex)
    {
        if (hotbarIndex < 0 || hotbarIndex >= HotbarSize) return false;
        if (slots[hotbarIndex].IsEmpty) return false;
        if (CreativeInfiniteMode) return true;

        slots[hotbarIndex].count--;
        if (slots[hotbarIndex].count <= 0)
            slots[hotbarIndex].Clear();
        return true;
    }

    void ReturnTempItemsToInventory()
    {
        if (!cursorStack.IsEmpty)
        {
            AddItem(cursorStack.blockID, cursorStack.count);
            cursorStack.Clear();
        }

        for (int i = 0; i < craftGrid.Length; i++)
        {
            if (!craftGrid[i].IsEmpty)
            {
                AddItem(craftGrid[i].blockID, craftGrid[i].count);
                craftGrid[i].Clear();
            }
        }
    }

    void OnGUI()
    {
        if (!IsOpen || recipes == null) return;

        EnsureStyles();
        Event e = Event.current;
        Vector2 mousePos = e.mousePosition;

        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), backdropTex);

        const float panelW = 680f;
        const float panelH = 446f;
        float px = (Screen.width - panelW) * 0.5f;
        float py = (Screen.height - panelH) * 0.5f;
        GUI.DrawTexture(new Rect(px, py, panelW, panelH), panelTex);

        // Header + Creative mode toggle
        string title = ActiveContainer == ContainerMode.Chest ? "Chest Storage (E / Esc to close)"
                     : ActiveContainer == ContainerMode.Furnace ? "Furnace Smelting (E / Esc to close)"
                     : ActiveContainer == ContainerMode.CraftingTable ? "Crafting Table 3x3 (E / Esc to close)"
                     : "Inventory & Crafting (E / Esc to close)";
        GUI.Label(new Rect(px + 18f, py + 12f, 380f, 24f), title, headerStyle);
        Rect modeBtn = new Rect(px + panelW - 196f, py + 10f, 178f, 26f);
        GUI.DrawTexture(modeBtn, CreativeInfiniteMode ? buttonTex : slotTex);
        if (GUI.Button(modeBtn, CreativeInfiniteMode ? "Infinite Mode: ON" : "Infinite Mode: OFF", labelStyle))
            CreativeInfiniteMode = !CreativeInfiniteMode;

        const float slotSize = 48f;
        const float gap = 5f;
        string hoveredName = null;

        float invX = px + (panelW - (9f * slotSize + 8f * gap)) * 0.5f;

        if (ActiveContainer == ContainerMode.Chest && chests.TryGetValue(activeContainerPos, out ItemStack[] chestSlots))
        {
            GUI.Label(new Rect(invX, py + 36f, 160f, 18f), "Chest (27 Slots)", labelStyle);
            for (int row = 0; row < 3; row++)
            {
                for (int col = 0; col < 9; col++)
                {
                    int idx = row * 9 + col;
                    Rect rect = new Rect(invX + col * (slotSize + gap), py + 56f + row * (slotSize + gap), slotSize, slotSize);
                    DrawAndHandleSlot(rect, ref chestSlots[idx], mousePos, e, false, ref hoveredName);
                }
            }
        }
        else if (ActiveContainer == ContainerMode.Furnace && furnaces.TryGetValue(activeContainerPos, out FurnaceState furnace))
        {
            float fx = px + 140f;
            float fy = py + 62f;
            GUI.Label(new Rect(fx, fy - 22f, 120f, 18f), "Input (Ore/Sand/Log)", labelStyle);
            DrawAndHandleSlot(new Rect(fx, fy, slotSize, slotSize), ref furnace.input, mousePos, e, false, ref hoveredName);

            GUI.Label(new Rect(fx, fy + 54f, 140f, 18f), furnace.burnRemaining > 0f ? $"Burning: {furnace.burnRemaining:F1}s" : "Fuel (Coal/Log/Planks)", labelStyle);
            DrawAndHandleSlot(new Rect(fx, fy + 74f, slotSize, slotSize), ref furnace.fuel, mousePos, e, false, ref hoveredName);

            Rect progBg = new Rect(fx + 76f, fy + 46f, 120f, 12f);
            GUI.DrawTexture(progBg, slotTex);
            GUI.DrawTexture(new Rect(progBg.x, progBg.y, progBg.width * Mathf.Clamp01(furnace.cookProgress), progBg.height), buttonTex);

            GUI.Label(new Rect(fx + 220f, fy + 16f, 120f, 18f), "Smelted Output", labelStyle);
            DrawAndHandleSlot(new Rect(fx + 220f, fy + 36f, slotSize, slotSize), ref furnace.output, mousePos, e, false, ref hoveredName);
        }
        else
        {
            // 2x2 or 3x3 Crafting Grid
            int gridDim = ActiveContainer == ContainerMode.CraftingTable ? 3 : 2;
            float craftSlot = gridDim == 3 ? 42f : slotSize;
            float craftX = px + 24f;
            float craftY = py + 50f;
            GUI.Label(new Rect(craftX, craftY - 20f, 150f, 18f), $"Crafting ({gridDim}x{gridDim})", labelStyle);
            for (int r = 0; r < gridDim; r++)
            {
                for (int c = 0; c < gridDim; c++)
                {
                    int idx = r * gridDim + c;
                    Rect rect = new Rect(craftX + c * (craftSlot + gap), craftY + r * (craftSlot + gap), craftSlot, craftSlot);
                    DrawAndHandleSlot(rect, ref craftGrid[idx], mousePos, e, false, ref hoveredName);
                }
            }

            // Crafting Output Slot
            float outX = craftX + gridDim * (craftSlot + gap) + 8f;
            GUI.Label(new Rect(outX, craftY + 36f, 26f, 24f), "=>", headerStyle);
            Rect outRect = new Rect(outX + 26f, craftY + 24f, slotSize, slotSize);
            int matchedIdx = FindMatchingGridRecipe();
            ItemStack outputPreview = matchedIdx >= 0
                ? new ItemStack { blockID = recipes[matchedIdx].outputID, count = recipes[matchedIdx].outputCount }
                : default;

            bool outHovered = outRect.Contains(mousePos);
            GUI.DrawTexture(outRect, outHovered ? slotHoverTex : craftOutTex);
            if (!outputPreview.IsEmpty)
            {
                DrawStackContent(outRect, outputPreview, true);
                if (outHovered) hoveredName = GetBlockName(outputPreview.blockID);
            }

            if (outHovered && e.type == EventType.MouseDown && e.button == 0 && matchedIdx >= 0)
            {
                CraftFromGrid(recipes[matchedIdx], e.shift);
                e.Use();
            }

            // Quick-Craft Recipe Panel (top-right, scrollable)
            float recX = px + 276f;
            float recY = py + 52f;
            float recW = panelW - 292f;
            float recH = 140f;
            GUI.Label(new Rect(recX, recY - 20f, 240f, 18f), "Quick Recipes (Scroll)", labelStyle);
            Rect viewRect = new Rect(recX, recY, recW, recH);
            Rect contentRect = new Rect(0f, 0f, recW - 18f, recipes.Length * 30f);
            recipeScroll = GUI.BeginScrollView(viewRect, recipeScroll, contentRect);
            for (int r = 0; r < recipes.Length; r++)
            {
                float rowY = r * 30f;
                CraftingRecipe rec = recipes[r];
                bool canCraft = CreativeInfiniteMode || HasIngredients(rec);

                Texture2D outIcon = GetBlockIcon(rec.outputID);
                if (outIcon != null)
                    GUI.DrawTexture(new Rect(2f, rowY + 3f, 22f, 22f), outIcon);

                GUI.Label(new Rect(28f, rowY + 3f, contentRect.width - 104f, 22f), rec.label, labelStyle);

                Rect craftBtn = new Rect(contentRect.width - 72f, rowY + 1f, 68f, 24f);
                GUI.DrawTexture(craftBtn, canCraft ? buttonTex : buttonDisabledTex);
                if (GUI.Button(craftBtn, "Craft", countStyleCenterFallback()) && canCraft)
                    QuickCraft(rec);
            }
            GUI.EndScrollView();
        }

        // 3x9 Backpack (slots 9..35)
        float invY = py + 220f;
        GUI.Label(new Rect(invX, invY - 20f, 120f, 18f), "Backpack", labelStyle);
        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < 9; col++)
            {
                int slotIdx = HotbarSize + row * 9 + col;
                Rect rect = new Rect(invX + col * (slotSize + gap), invY + row * (slotSize + gap), slotSize, slotSize);
                DrawAndHandleSlot(rect, ref slots[slotIdx], mousePos, e, false, ref hoveredName);
            }
        }

        // 1x9 Hotbar inside inventory panel (slots 0..8)
        float hotY = invY + 3 * (slotSize + gap) + 12f;
        for (int col = 0; col < HotbarSize; col++)
        {
            Rect rect = new Rect(invX + col * (slotSize + gap), hotY, slotSize, slotSize);
            DrawAndHandleSlot(rect, ref slots[col], mousePos, e, false, ref hoveredName);
        }

        // Floating cursor stack
        if (!cursorStack.IsEmpty)
        {
            Rect cursorRect = new Rect(mousePos.x - slotSize * 0.4f, mousePos.y - slotSize * 0.4f, slotSize * 0.8f, slotSize * 0.8f);
            DrawStackContent(cursorRect, cursorStack, true);
        }
        else if (!string.IsNullOrEmpty(hoveredName))
        {
            Vector2 size = tooltipStyle.CalcSize(new GUIContent(hoveredName));
            Rect tipRect = new Rect(mousePos.x + 14f, mousePos.y - 22f, size.x + 14f, 22f);
            GUI.DrawTexture(tipRect, backdropTex);
            GUI.Label(tipRect, hoveredName, tooltipStyle);
        }
    }

    void DrawAndHandleSlot(Rect rect, ref ItemStack slot, Vector2 mousePos, Event e, bool readOnly, ref string hoveredName)
    {
        bool hovered = rect.Contains(mousePos);
        GUI.DrawTexture(rect, hovered ? slotHoverTex : slotTex);

        if (!slot.IsEmpty)
        {
            DrawStackContent(rect, slot, !CreativeInfiniteMode);
            if (hovered) hoveredName = $"{GetBlockName(slot.blockID)} ({slot.count})";
        }

        if (readOnly || !hovered || e.type != EventType.MouseDown)
            return;

        if (e.button == 0)
        {
            HandleLeftClickSlot(ref slot);
            e.Use();
        }
        else if (e.button == 1)
        {
            HandleRightClickSlot(ref slot);
            e.Use();
        }
    }

    void HandleLeftClickSlot(ref ItemStack slot)
    {
        if (cursorStack.IsEmpty)
        {
            if (slot.IsEmpty) return;
            cursorStack = slot;
            slot.Clear();
            return;
        }

        if (slot.IsEmpty)
        {
            slot = cursorStack;
            cursorStack.Clear();
            return;
        }

        if (slot.blockID == cursorStack.blockID)
        {
            int maxForID = MaxStackFor(slot.blockID);
            int space = maxForID - slot.count;
            int transfer = Mathf.Min(space, cursorStack.count);
            slot.count += transfer;
            cursorStack.count -= transfer;
            if (cursorStack.count <= 0) cursorStack.Clear();
            return;
        }

        ItemStack tmp = slot;
        slot = cursorStack;
        cursorStack = tmp;
    }

    void HandleRightClickSlot(ref ItemStack slot)
    {
        if (cursorStack.IsEmpty)
        {
            if (slot.IsEmpty) return;
            int take = (slot.count + 1) / 2;
            cursorStack = new ItemStack { blockID = slot.blockID, count = take };
            slot.count -= take;
            if (slot.count <= 0) slot.Clear();
            return;
        }

        if (slot.IsEmpty)
        {
            slot = new ItemStack { blockID = cursorStack.blockID, count = 1 };
            cursorStack.count--;
            if (cursorStack.count <= 0) cursorStack.Clear();
            return;
        }

        if (slot.blockID == cursorStack.blockID && slot.count < MaxStackFor(slot.blockID))
        {
            slot.count++;
            cursorStack.count--;
            if (cursorStack.count <= 0) cursorStack.Clear();
        }
    }

    void DrawStackContent(Rect rect, ItemStack stack, bool showCount)
    {
        Texture2D icon = GetBlockIcon(stack.blockID);
        if (icon != null)
        {
            float pad = 7f;
            GUI.DrawTexture(new Rect(rect.x + pad, rect.y + pad, rect.width - pad * 2f, rect.height - pad * 2f), icon);
        }

        if (showCount && stack.count > 1)
            GUI.Label(new Rect(rect.x + 2f, rect.y + rect.height - 19f, rect.width - 6f, 18f), stack.count.ToString(), countStyle);
    }

    int FindMatchingGridRecipe()
    {
        for (int r = 0; r < recipes.Length; r++)
        {
            if (MatchesGridCells(recipes[r]))
                return r;
        }
        return -1;
    }

    bool MatchesGridCells(CraftingRecipe recipe)
    {
        int requiredTotal = 0;
        for (int i = 0; i < recipe.ingredients.Length; i++)
            requiredTotal += recipe.ingredients[i].count;

        int occupiedCells = 0;
        for (int g = 0; g < craftGrid.Length; g++)
            if (!craftGrid[g].IsEmpty) occupiedCells++;

        if (occupiedCells != requiredTotal) return false;

        for (int i = 0; i < recipe.ingredients.Length; i++)
        {
            int found = 0;
            byte targetID = recipe.ingredients[i].blockID;
            for (int g = 0; g < craftGrid.Length; g++)
                if (craftGrid[g].blockID == targetID && craftGrid[g].count > 0)
                    found++;

            if (found != recipe.ingredients[i].count)
                return false;
        }
        return true;
    }

    void CraftFromGrid(CraftingRecipe recipe, bool craftAllToInventory)
    {
        if (craftAllToInventory)
        {
            while (MatchesGridCells(recipe))
            {
                if (!AddItem(recipe.outputID, recipe.outputCount))
                    break;
                ConsumeGridIngredients();
            }
            return;
        }

        if (!cursorStack.IsEmpty && (cursorStack.blockID != recipe.outputID || cursorStack.count + recipe.outputCount > MaxStack))
            return;

        if (cursorStack.IsEmpty)
            cursorStack = new ItemStack { blockID = recipe.outputID, count = recipe.outputCount };
        else
            cursorStack.count += recipe.outputCount;

        ConsumeGridIngredients();
    }

    void ConsumeGridIngredients()
    {
        for (int g = 0; g < craftGrid.Length; g++)
        {
            if (craftGrid[g].IsEmpty) continue;
            craftGrid[g].count--;
            if (craftGrid[g].count <= 0)
                craftGrid[g].Clear();
        }
    }

    bool HasIngredients(CraftingRecipe recipe)
    {
        for (int i = 0; i < recipe.ingredients.Length; i++)
        {
            if (CountItem(recipe.ingredients[i].blockID) < recipe.ingredients[i].count)
                return false;
        }
        return true;
    }

    int CountItem(byte blockID)
    {
        int total = 0;
        for (int i = 0; i < TotalSlots; i++)
            if (slots[i].blockID == blockID) total += slots[i].count;
        return total;
    }

    void QuickCraft(CraftingRecipe recipe)
    {
        if (!CreativeInfiniteMode)
        {
            if (!HasIngredients(recipe)) return;
            for (int i = 0; i < recipe.ingredients.Length; i++)
                RemoveItem(recipe.ingredients[i].blockID, recipe.ingredients[i].count);
        }

        AddItem(recipe.outputID, recipe.outputCount);
    }

    void RemoveItem(byte blockID, int amount)
    {
        int remaining = amount;
        for (int i = 0; i < TotalSlots && remaining > 0; i++)
        {
            if (slots[i].blockID != blockID) continue;
            int take = Mathf.Min(remaining, slots[i].count);
            slots[i].count -= take;
            remaining -= take;
            if (slots[i].count <= 0)
                slots[i].Clear();
        }
    }

    void RegisterBlock(byte id, string blockName, Texture2DArray array, int slice)
    {
        catalog[id] = new BlockMeta { name = blockName, icon = ExtractSliceIcon(array, slice) };
    }

    void RegisterCustomItem(byte id, string itemName)
    {
        catalog[id] = new BlockMeta { name = itemName, icon = VoxelTextureBuilder.BuildItemIcon(id) };
    }

    static Texture2D ExtractSliceIcon(Texture2DArray array, int slice)
    {
        Texture2D tex = new Texture2D(array.width, array.height, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point
        };
        tex.SetPixels(array.GetPixels(slice));
        tex.Apply();
        return tex;
    }

    static Texture2D MakeSolidTex(Color col)
    {
        Texture2D tex = new Texture2D(1, 1);
        tex.SetPixel(0, 0, col);
        tex.Apply();
        return tex;
    }

    void EnsureStyles()
    {
        if (headerStyle != null) return;

        headerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 15,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        headerStyle.normal.textColor = Color.white;

        labelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            alignment = TextAnchor.MiddleLeft
        };
        labelStyle.normal.textColor = new Color(0.92f, 0.92f, 0.94f, 1f);

        countStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.LowerRight
        };
        countStyle.normal.textColor = Color.white;

        tooltipStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        tooltipStyle.normal.textColor = Color.white;
    }

    GUIStyle countStyleCenterFallback() => tooltipStyle;

    void OnDestroy()
    {
        foreach (var kvp in catalog)
            if (kvp.Value.icon != null) Destroy(kvp.Value.icon);
        catalog.Clear();

        if (backdropTex != null) Destroy(backdropTex);
        if (panelTex != null) Destroy(panelTex);
        if (slotTex != null) Destroy(slotTex);
        if (slotHoverTex != null) Destroy(slotHoverTex);
        if (craftOutTex != null) Destroy(craftOutTex);
        if (buttonTex != null) Destroy(buttonTex);
        if (buttonDisabledTex != null) Destroy(buttonDisabledTex);
    }
}
