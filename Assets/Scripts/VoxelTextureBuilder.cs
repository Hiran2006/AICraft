using UnityEngine;

public static class VoxelTextureBuilder
{
    // Builds a 16x16 crisp pixel-art Texture2DArray in memory:
    // Slice 0: Grass Top | Slice 1: Grass Side | Slice 2: Dirt | Slice 3: Stone
    public static Texture2DArray BuildDefaultTextureArray()
    {
        const int size = 16;
        Texture2DArray texArray = new Texture2DArray(size, size, 4, TextureFormat.RGBA32, true)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Repeat
        };

        Color[] grassTop = new Color[size * size];
        Color[] grassSide = new Color[size * size];
        Color[] dirt = new Color[size * size];
        Color[] stone = new Color[size * size];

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
            }
        }

        texArray.SetPixels(grassTop, 0);
        texArray.SetPixels(grassSide, 1);
        texArray.SetPixels(dirt, 2);
        texArray.SetPixels(stone, 3);
        texArray.Apply(true);

        return texArray;
    }
}