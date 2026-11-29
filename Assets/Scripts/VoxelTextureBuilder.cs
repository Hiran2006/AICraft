using UnityEngine;

public static class VoxelTextureBuilder
{
    // Builds a 16x16 crisp pixel-art Texture2DArray in memory:
    // 0: Grass Top | 1: Grass Side | 2: Dirt | 3: Stone | 4: Oak Log Side
    // 5: Oak Log Top | 6: Oak Leaves | 7: Coal Ore | 8: Iron Ore | 9: Water | 10: Glass
    // 11: Oak Planks | 12: Stone Bricks | 13: Glowstone
    // 14: Sand | 15: Sandstone | 16: Snow | 17: Cactus Side | 18: Cactus Top
    // 19: Table Top | 20: Table Side | 21: Furnace Front | 22: Furnace Side | 23: Chest Front | 24: Chest Side
    public static Texture2DArray BuildDefaultTextureArray()
    {
        const int size = 16;
        Texture2DArray texArray = new Texture2DArray(size, size, 25, TextureFormat.RGBA32, true)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Repeat
        };

        Color[] grassTop = new Color[size * size];
        Color[] grassSide = new Color[size * size];
        Color[] dirt = new Color[size * size];
        Color[] stone = new Color[size * size];
        Color[] logSide = new Color[size * size];
        Color[] logTop = new Color[size * size];
        Color[] leaves = new Color[size * size];
        Color[] coalOre = new Color[size * size];
        Color[] ironOre = new Color[size * size];
        Color[] water = new Color[size * size];
        Color[] glass = new Color[size * size];
        Color[] oakPlanks = new Color[size * size];
        Color[] stoneBricks = new Color[size * size];
        Color[] glowstone = new Color[size * size];
        Color[] sand = new Color[size * size];
        Color[] sandstone = new Color[size * size];
        Color[] snow = new Color[size * size];
        Color[] cactusSide = new Color[size * size];
        Color[] cactusTop = new Color[size * size];
        Color[] tableTop = new Color[size * size];
        Color[] tableSide = new Color[size * size];
        Color[] furnaceFront = new Color[size * size];
        Color[] furnaceSide = new Color[size * size];
        Color[] chestFront = new Color[size * size];
        Color[] chestSide = new Color[size * size];

        System.Random rng = new System.Random(42);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int i = x + y * size;
                float grain = (float)(rng.NextDouble() * 0.14 - 0.07);

                Color gCol = new Color(0.28f + grain, 0.62f + grain, 0.22f + grain);
                Color dCol = new Color(0.48f + grain, 0.32f + grain, 0.19f + grain);
                Color sCol = new Color(0.50f + grain, 0.50f + grain, 0.52f + grain);

                grassTop[i] = gCol;
                dirt[i] = dCol;
                stone[i] = sCol;
                grassSide[i] = (y >= size - 3 - (x % 2)) ? gCol : dCol;

                // Oak bark (vertical stripes) & tree rings
                float barkStreak = ((x % 3 == 0) ? -0.08f : 0.03f) + grain * 0.5f;
                logSide[i] = new Color(0.36f + barkStreak, 0.24f + barkStreak * 0.8f, 0.12f + barkStreak * 0.5f);

                float distCenter = Mathf.Max(Mathf.Abs(x - 7.5f), Mathf.Abs(y - 7.5f));
                bool isBarkRing = distCenter > 6.2f;
                bool isInnerRing = Mathf.Abs(distCenter - 3.5f) < 0.8f;
                logTop[i] = isBarkRing
                    ? new Color(0.34f + grain, 0.22f + grain, 0.11f + grain)
                    : new Color((isInnerRing ? 0.52f : 0.64f) + grain, (isInnerRing ? 0.38f : 0.48f) + grain, (isInnerRing ? 0.21f : 0.28f) + grain);

                // Dense leafy foliage
                float leafShade = ((x + y) % 2 == 0 ? 0.05f : -0.05f) + grain;
                leaves[i] = new Color(0.18f + leafShade, 0.48f + leafShade, 0.14f + leafShade);

                // Ore flecks embedded in stone
                bool isOreSpeck = ((x * 7 + y * 13) % 19 < 4) && x > 1 && x < 14 && y > 1 && y < 14;
                coalOre[i] = isOreSpeck ? new Color(0.12f + grain * 0.3f, 0.12f + grain * 0.3f, 0.14f + grain * 0.3f) : sCol;
                ironOre[i] = isOreSpeck ? new Color(0.82f + grain * 0.5f, 0.66f + grain * 0.5f, 0.53f + grain * 0.5f) : sCol;

                // Translucent water with subtle horizontal ripple bands
                float ripple = (((x + y * 2) % 7 == 0) ? 0.06f : -0.02f) + grain * 0.25f;
                water[i] = new Color(0.14f + ripple * 0.5f, 0.48f + ripple, 0.85f + ripple * 0.4f, 0.58f);

                // Framed glass block with diagonal glint streaks
                bool isFrame = x == 0 || x == size - 1 || y == 0 || y == size - 1;
                bool isGlint = (x == y + 3 && x >= 3 && x <= 7) || (x == y - 4 && x >= 8 && x <= 11);
                if (isFrame)
                    glass[i] = new Color(0.78f, 0.90f, 0.96f, 0.82f);
                else if (isGlint)
                    glass[i] = new Color(0.92f, 0.98f, 1.0f, 0.52f);
                else
                    glass[i] = new Color(0.72f, 0.88f, 0.96f, 0.16f);

                // Oak planks (4 horizontal boards with dark seams)
                bool isPlankSeam = (y % 4 == 0) || (x == ((y / 4) * 7 + 3) % size);
                float plankShade = isPlankSeam ? -0.14f : ((y / 4) % 2 == 0 ? 0.03f : -0.02f);
                oakPlanks[i] = new Color(0.68f + plankShade + grain * 0.6f, 0.50f + plankShade + grain * 0.5f, 0.28f + plankShade * 0.7f + grain * 0.4f);

                // Stone bricks (staggered mortar lines)
                int brickRow = y / 4;
                bool isMortarH = y % 4 == 0;
                bool isMortarV = ((x + (brickRow % 2) * 4) % 8) == 0;
                float brickShade = (isMortarH || isMortarV) ? -0.16f : ((brickRow % 2 == 0) ? 0.02f : -0.02f);
                stoneBricks[i] = new Color(0.49f + brickShade + grain * 0.6f, 0.49f + brickShade + grain * 0.6f, 0.52f + brickShade + grain * 0.6f);

                // Warm crystalline Glowstone
                bool isGlowBorder = x == 0 || x == size - 1 || y == 0 || y == size - 1;
                bool isGlowCore = ((x * 5 + y * 9) % 11) < 5;
                if (isGlowBorder)
                    glowstone[i] = new Color(0.58f + grain * 0.4f, 0.40f + grain * 0.4f, 0.14f + grain * 0.3f);
                else if (isGlowCore)
                    glowstone[i] = new Color(1.00f, 0.92f + grain * 0.3f, 0.56f + grain * 0.4f);
                else
                    glowstone[i] = new Color(0.86f + grain * 0.5f, 0.64f + grain * 0.5f, 0.25f + grain * 0.4f);

                // Warm desert sand
                sand[i] = new Color(0.86f + grain * 0.7f, 0.79f + grain * 0.6f, 0.55f + grain * 0.5f);

                // Layered sandstone strata
                float strata = (y % 4 == 0) ? -0.06f : ((y / 4) % 2 == 0 ? 0.03f : -0.02f);
                sandstone[i] = new Color(0.80f + strata + grain * 0.5f, 0.72f + strata + grain * 0.5f, 0.50f + strata + grain * 0.4f);

                // Crisp alpine snow
                snow[i] = new Color(0.92f + grain * 0.35f, 0.95f + grain * 0.35f, 0.98f + grain * 0.25f);

                // Ribbed cactus with small light spines
                bool isRib = (x % 4 == 0);
                bool isSpine = isRib && ((y + x) % 5 == 0);
                if (isSpine)
                    cactusSide[i] = new Color(0.84f, 0.88f, 0.76f);
                else
                    cactusSide[i] = new Color(0.14f + (isRib ? -0.05f : 0.02f) + grain * 0.4f, 0.50f + (isRib ? -0.08f : 0.04f) + grain * 0.4f, 0.16f + grain * 0.3f);

                float cDist = Mathf.Max(Mathf.Abs(x - 7.5f), Mathf.Abs(y - 7.5f));
                cactusTop[i] = cDist > 5.8f
                    ? new Color(0.11f + grain * 0.3f, 0.40f + grain * 0.3f, 0.13f + grain * 0.3f)
                    : new Color(0.24f + grain * 0.4f, 0.58f + grain * 0.4f, 0.22f + grain * 0.4f);

                // Crafting Table Top (3x3 dark grid over oak) & Side
                bool tBorder = x == 0 || x == 15 || y == 0 || y == 15;
                bool tGrid = (x == 5 || x == 10 || y == 5 || y == 10) && !tBorder;
                tableTop[i] = tBorder
                    ? new Color(0.42f + grain * 0.4f, 0.26f + grain * 0.3f, 0.13f)
                    : (tGrid ? new Color(0.24f, 0.15f, 0.08f) : new Color(0.72f + grain * 0.5f, 0.54f + grain * 0.4f, 0.31f));
                bool tSideTool = (y >= 4 && y <= 11) && (x == 4 || x == 11);
                tableSide[i] = tBorder
                    ? new Color(0.40f + grain * 0.4f, 0.25f, 0.12f)
                    : (tSideTool ? new Color(0.62f, 0.64f, 0.68f) : new Color(0.58f + grain * 0.5f, 0.40f + grain * 0.4f, 0.21f));

                // Furnace Front (stone body + glowing hearth + top slot) & Side
                bool fRim = x <= 1 || x >= 14 || y <= 1 || y >= 14;
                bool fMouth = x >= 4 && x <= 11 && y >= 2 && y <= 6;
                bool fSlot = x >= 4 && x <= 11 && y >= 10 && y <= 12;
                furnaceSide[i] = fRim ? new Color(0.36f + grain * 0.4f, 0.36f + grain * 0.4f, 0.38f) : sCol;
                if (fMouth)
                    furnaceFront[i] = (y <= 3 || (x + y) % 3 == 0) ? new Color(0.98f, 0.54f, 0.14f) : new Color(0.16f, 0.10f, 0.08f);
                else if (fSlot)
                    furnaceFront[i] = new Color(0.16f, 0.16f, 0.18f);
                else
                    furnaceFront[i] = furnaceSide[i];

                // Chest Front (plank body + dark rim + iron/gold latch) & Side
                bool chRim = x == 0 || x == 15 || y == 0 || y == 15 || y == 10;
                bool chLatch = x >= 6 && x <= 9 && y >= 8 && y <= 11;
                chestSide[i] = chRim ? new Color(0.28f, 0.17f, 0.08f) : new Color(0.64f + grain * 0.5f, 0.43f + grain * 0.4f, 0.19f);
                chestFront[i] = chLatch ? new Color(0.88f, 0.78f, 0.28f) : chestSide[i];
            }
        }

        texArray.SetPixels(grassTop, 0);
        texArray.SetPixels(grassSide, 1);
        texArray.SetPixels(dirt, 2);
        texArray.SetPixels(stone, 3);
        texArray.SetPixels(logSide, 4);
        texArray.SetPixels(logTop, 5);
        texArray.SetPixels(leaves, 6);
        texArray.SetPixels(coalOre, 7);
        texArray.SetPixels(ironOre, 8);
        texArray.SetPixels(water, 9);
        texArray.SetPixels(glass, 10);
        texArray.SetPixels(oakPlanks, 11);
        texArray.SetPixels(stoneBricks, 12);
        texArray.SetPixels(glowstone, 13);
        texArray.SetPixels(sand, 14);
        texArray.SetPixels(sandstone, 15);
        texArray.SetPixels(snow, 16);
        texArray.SetPixels(cactusSide, 17);
        texArray.SetPixels(cactusTop, 18);
        texArray.SetPixels(tableTop, 19);
        texArray.SetPixels(tableSide, 20);
        texArray.SetPixels(furnaceFront, 21);
        texArray.SetPixels(furnaceSide, 22);
        texArray.SetPixels(chestFront, 23);
        texArray.SetPixels(chestSide, 24);
        texArray.Apply(true);

        return texArray;
    }

    // Generates crisp 16x16 pixel-art item & tool icons with transparent backgrounds
    public static Texture2D BuildItemIcon(byte itemID)
    {
        const int size = 16;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        Color[] px = new Color[size * size];
        Color clear = new Color(0f, 0f, 0f, 0f);
        for (int i = 0; i < px.Length; i++) px[i] = clear;

        if (itemID == VoxelBlocks.Apple)
        {
            Color red = new Color(0.86f, 0.14f, 0.16f, 1f);
            Color hi = new Color(0.98f, 0.44f, 0.40f, 1f);
            Color dark = new Color(0.54f, 0.08f, 0.10f, 1f);
            for (int y = 2; y <= 11; y++)
            {
                for (int x = 3; x <= 12; x++)
                {
                    float dx = (x - 7.5f) / 4.8f;
                    float dy = (y - 6.5f) / 4.8f;
                    float r = dx * dx + dy * dy;
                    if (r <= 1.0f)
                    {
                        if (y == 11 && (x == 7 || x == 8)) continue;
                        if (r > 0.72f) px[x + y * size] = dark;
                        else if (x <= 6 && y >= 7) px[x + y * size] = hi;
                        else px[x + y * size] = red;
                    }
                }
            }
            px[7 + 12 * size] = new Color(0.45f, 0.28f, 0.12f, 1f);
            px[8 + 13 * size] = new Color(0.45f, 0.28f, 0.12f, 1f);
            px[9 + 13 * size] = new Color(0.24f, 0.68f, 0.22f, 1f);
            px[10 + 13 * size] = new Color(0.24f, 0.68f, 0.22f, 1f);
            px[9 + 12 * size] = new Color(0.18f, 0.54f, 0.16f, 1f);
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        if (itemID == VoxelBlocks.IronIngot)
        {
            Color body = new Color(0.78f, 0.80f, 0.84f, 1f);
            Color hi = new Color(0.95f, 0.96f, 0.98f, 1f);
            Color sh = new Color(0.45f, 0.48f, 0.52f, 1f);
            for (int y = 4; y <= 11; y++)
            {
                for (int x = 2 + (y - 4) / 3; x <= 13 - (y - 4) / 3; x++)
                {
                    if (y == 4 || x == 2 + (y - 4) / 3) px[x + y * size] = sh;
                    else if (y >= 9) px[x + y * size] = hi;
                    else px[x + y * size] = body;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        Color handle = new Color(0.48f, 0.30f, 0.14f, 1f);
        Color handleShade = new Color(0.35f, 0.21f, 0.09f, 1f);

        Color headCol;
        Color headHi;
        if (itemID == VoxelBlocks.WoodPickaxe || itemID == VoxelBlocks.WoodAxe || itemID == VoxelBlocks.WoodShovel || itemID == VoxelBlocks.WoodSword)
        {
            headCol = new Color(0.66f, 0.46f, 0.24f, 1f);
            headHi = new Color(0.80f, 0.58f, 0.32f, 1f);
        }
        else if (itemID == VoxelBlocks.StonePickaxe || itemID == VoxelBlocks.StoneAxe || itemID == VoxelBlocks.StoneShovel || itemID == VoxelBlocks.StoneSword)
        {
            headCol = new Color(0.55f, 0.56f, 0.58f, 1f);
            headHi = new Color(0.74f, 0.75f, 0.78f, 1f);
        }
        else
        {
            headCol = new Color(0.82f, 0.85f, 0.89f, 1f);
            headHi = new Color(0.97f, 0.98f, 1.00f, 1f);
        }

        if (itemID == VoxelBlocks.WoodSword || itemID == VoxelBlocks.StoneSword || itemID == VoxelBlocks.IronSword)
        {
            for (int k = 2; k <= 4; k++) px[k + k * size] = handle;
            px[3 + 6 * size] = handleShade;
            px[4 + 5 * size] = handleShade;
            px[5 + 4 * size] = handleShade;
            px[6 + 3 * size] = handleShade;
            for (int k = 6; k <= 13; k++)
            {
                px[k + k * size] = headHi;
                if (k < 13) px[(k + 1) + k * size] = headCol;
                if (k < 13) px[k + (k + 1) * size] = headCol;
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        // Diagonal wooden handle
        for (int k = 2; k <= 12; k++)
        {
            px[k + k * size] = handle;
            if (k + 1 < size) px[(k + 1) + k * size] = handleShade;
        }

        if (itemID == VoxelBlocks.WoodPickaxe || itemID == VoxelBlocks.StonePickaxe || itemID == VoxelBlocks.IronPickaxe)
        {
            for (int x = 5; x <= 13; x++)
            {
                px[x + 13 * size] = headHi;
                px[x + 12 * size] = headCol;
            }
            px[13 + 11 * size] = headCol;
            px[13 + 10 * size] = headCol;
            px[12 + 11 * size] = headHi;
            px[13 + 9 * size] = headCol;
            px[13 + 8 * size] = headCol;
            px[4 + 12 * size] = headCol;
        }
        else if (itemID == VoxelBlocks.WoodAxe || itemID == VoxelBlocks.StoneAxe || itemID == VoxelBlocks.IronAxe)
        {
            for (int y = 9; y <= 14; y++)
                for (int x = 8; x <= 13; x++)
                    if (x + y >= 19 && x - y <= 2)
                        px[x + y * size] = (y >= 13 || x == 8) ? headHi : headCol;
        }
        else if (itemID == VoxelBlocks.WoodShovel || itemID == VoxelBlocks.StoneShovel || itemID == VoxelBlocks.IronShovel)
        {
            for (int y = 10; y <= 14; y++)
                for (int x = 10; x <= 14; x++)
                    if (x + y >= 21 && x + y <= 27)
                        px[x + y * size] = (x == 14 || y == 14) ? headHi : headCol;
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }
}