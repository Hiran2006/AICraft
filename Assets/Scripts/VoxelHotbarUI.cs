using UnityEngine;

public class VoxelHotbarUI : MonoBehaviour
{
    public struct HotbarSlot
    {
        public string name;
        public byte blockID;
        public Texture2D icon;
    }

    public int slotCount = 9;
    public float slotSize = 52f;
    public float slotSpacing = 4f;
    public float bottomMargin = 18f;

    public int SelectedIndex { get; private set; }
    public byte SelectedBlockID => inventoryUI != null
        ? inventoryUI.GetSlot(SelectedIndex).blockID
        : (slots != null ? slots[SelectedIndex].blockID : (byte)0);

    private VoxelInventoryUI inventoryUI;
    private HotbarSlot[] slots;
    private Texture2D bgTex;
    private Texture2D selectedBorderTex;
    private Texture2D slotInnerTex;

    public void Initialize(Texture2DArray blockTextures, VoxelInventoryUI inventory = null)
    {
        inventoryUI = inventory;

        if (inventoryUI == null)
        {
            slots = new HotbarSlot[slotCount];
            slots[0] = new HotbarSlot { name = "Grass", blockID = VoxelBlocks.Grass, icon = ExtractSliceIcon(blockTextures, 1) };
            slots[1] = new HotbarSlot { name = "Dirt", blockID = VoxelBlocks.Dirt, icon = ExtractSliceIcon(blockTextures, 2) };
            slots[2] = new HotbarSlot { name = "Stone", blockID = VoxelBlocks.Stone, icon = ExtractSliceIcon(blockTextures, 3) };
            slots[3] = new HotbarSlot { name = "Oak Log", blockID = VoxelBlocks.OakLog, icon = ExtractSliceIcon(blockTextures, 4) };
            slots[4] = new HotbarSlot { name = "Oak Leaves", blockID = VoxelBlocks.OakLeaves, icon = ExtractSliceIcon(blockTextures, 6) };
            slots[5] = new HotbarSlot { name = "Coal Ore", blockID = VoxelBlocks.CoalOre, icon = ExtractSliceIcon(blockTextures, 7) };
            slots[6] = new HotbarSlot { name = "Iron Ore", blockID = VoxelBlocks.IronOre, icon = ExtractSliceIcon(blockTextures, 8) };
            slots[7] = new HotbarSlot { name = "Glass", blockID = VoxelBlocks.Glass, icon = ExtractSliceIcon(blockTextures, 10) };
            slots[8] = new HotbarSlot { name = "Water", blockID = VoxelBlocks.Water, icon = ExtractSliceIcon(blockTextures, 9) };
        }

        bgTex = MakeSolidTex(new Color(0.08f, 0.08f, 0.08f, 0.78f));
        slotInnerTex = MakeSolidTex(new Color(0.22f, 0.22f, 0.22f, 0.85f));
        selectedBorderTex = MakeSolidTex(new Color(0.95f, 0.95f, 0.95f, 1f));
    }

    public bool TryConsumeSelected()
    {
        if (SelectedBlockID == 0) return false;
        if (inventoryUI != null)
            return inventoryUI.TryConsumeHotbarSlot(SelectedIndex);
        return true;
    }

    public void SetSelectedIndex(int index)
    {
        if (slotCount > 0)
            SelectedIndex = ((index % slotCount) + slotCount) % slotCount;
    }

    void Update()
    {
        if (inventoryUI == null && slots == null) return;
        if (inventoryUI != null && (inventoryUI.IsOpen || inventoryUI.BlockedByPause)) return;

        // Number keys 1..9
        for (int i = 0; i < slotCount; i++)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1 + i))
                SelectedIndex = i;
        }

        // Mouse scroll wheel cycling
        float scroll = Input.GetAxis("Mouse ScrollWheel");
        if (scroll > 0.01f)
            SelectedIndex = (SelectedIndex - 1 + slotCount) % slotCount;
        else if (scroll < -0.01f)
            SelectedIndex = (SelectedIndex + 1) % slotCount;
    }

    void OnGUI()
    {
        if (bgTex == null) return;
        if (inventoryUI == null && slots == null) return;
        if (inventoryUI != null && (inventoryUI.IsOpen || inventoryUI.BlockedByPause)) return;

        float totalWidth = slotCount * slotSize + (slotCount - 1) * slotSpacing + 12f;
        float totalHeight = slotSize + 12f;
        float startX = (Screen.width - totalWidth) * 0.5f;
        float startY = Screen.height - totalHeight - bottomMargin;

        // Outer hotbar frame
        GUI.DrawTexture(new Rect(startX, startY, totalWidth, totalHeight), bgTex);

        GUIStyle numStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.UpperLeft
        };
        numStyle.normal.textColor = new Color(1f, 1f, 1f, 0.85f);

        GUIStyle countStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.LowerRight
        };
        countStyle.normal.textColor = Color.white;

        for (int i = 0; i < slotCount; i++)
        {
            float sx = startX + 6f + i * (slotSize + slotSpacing);
            float sy = startY + 6f;

            // Highlight active slot with a crisp white border
            if (i == SelectedIndex)
                GUI.DrawTexture(new Rect(sx - 3f, sy - 3f, slotSize + 6f, slotSize + 6f), selectedBorderTex);

            GUI.DrawTexture(new Rect(sx, sy, slotSize, slotSize), slotInnerTex);

            Texture2D icon = null;
            int count = 0;
            if (inventoryUI != null)
            {
                ItemStack stack = inventoryUI.GetSlot(i);
                if (!stack.IsEmpty)
                {
                    icon = inventoryUI.GetBlockIcon(stack.blockID);
                    count = stack.count;
                }
            }
            else
            {
                icon = slots[i].icon;
            }

            if (icon != null)
            {
                float pad = 8f;
                GUI.DrawTexture(new Rect(sx + pad, sy + pad, slotSize - pad * 2f, slotSize - pad * 2f), icon);
            }

            GUI.Label(new Rect(sx + 4f, sy + 2f, 20f, 20f), (i + 1).ToString(), numStyle);

            if (inventoryUI != null && !inventoryUI.CreativeInfiniteMode && count > 1)
                GUI.Label(new Rect(sx + 2f, sy + slotSize - 19f, slotSize - 6f, 18f), count.ToString(), countStyle);
        }

        // Display active block name above the hotbar
        string activeName = inventoryUI != null
            ? inventoryUI.GetBlockName(SelectedBlockID)
            : slots[SelectedIndex].name;
        if (!string.IsNullOrEmpty(activeName))
        {
            GUIStyle nameStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            nameStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(startX, startY - 26f, totalWidth, 22f), activeName, nameStyle);
        }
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

    void OnDestroy()
    {
        if (slots != null)
            foreach (var s in slots)
                if (s.icon != null) Destroy(s.icon);

        if (bgTex != null) Destroy(bgTex);
        if (slotInnerTex != null) Destroy(slotInnerTex);
        if (selectedBorderTex != null) Destroy(selectedBorderTex);
    }
}