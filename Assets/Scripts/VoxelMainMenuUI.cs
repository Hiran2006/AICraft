using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

public class VoxelMainMenuUI : MonoBehaviour
{
    private List<VoxelSaveSystem.WorldMeta> worlds = new List<VoxelSaveSystem.WorldMeta>();
    private Vector2 worldListScroll;

    private string newWorldName = "NewWorld";
    private string newSeedText = "42";
    private bool newCreativeMode;
    private string pendingDeleteWorld;
    private float deleteConfirmTimer;

    private Texture2D bgTex;
    private Texture2D panelTex;
    private Texture2D cardTex;
    private Texture2D btnTex;
    private Texture2D primaryBtnTex;
    private Texture2D dangerBtnTex;

    private GUIStyle titleStyle;
    private GUIStyle subtitleStyle;
    private GUIStyle sectionStyle;
    private GUIStyle labelStyle;
    private GUIStyle btnStyle;

    void Start()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        RefreshWorldList();
        newSeedText = UnityEngine.Random.Range(1, 999999).ToString();

        bgTex = MakeSolidTex(new Color(0.08f, 0.11f, 0.16f, 1f));
        panelTex = MakeSolidTex(new Color(0.13f, 0.15f, 0.20f, 0.96f));
        cardTex = MakeSolidTex(new Color(0.19f, 0.22f, 0.28f, 0.95f));
        btnTex = MakeSolidTex(new Color(0.25f, 0.28f, 0.35f, 0.96f));
        primaryBtnTex = MakeSolidTex(new Color(0.22f, 0.50f, 0.33f, 0.98f));
        dangerBtnTex = MakeSolidTex(new Color(0.58f, 0.21f, 0.21f, 0.96f));
    }

    void RefreshWorldList()
    {
        worlds = VoxelSaveSystem.ListSavedWorlds();
    }

    void Update()
    {
        if (deleteConfirmTimer > 0f)
        {
            deleteConfirmTimer -= Time.unscaledDeltaTime;
            if (deleteConfirmTimer <= 0f)
                pendingDeleteWorld = null;
        }
    }

    void OnGUI()
    {
        EnsureStyles();
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), bgTex);

        const float w = 740f;
        const float h = 500f;
        float x = (Screen.width - w) * 0.5f;
        float y = (Screen.height - h) * 0.5f;
        GUI.DrawTexture(new Rect(x, y, w, h), panelTex);

        GUI.Label(new Rect(x + 24f, y + 18f, w - 48f, 38f), "AICRAFT", titleStyle);
        GUI.Label(new Rect(x + 24f, y + 54f, w - 48f, 22f), "High-Performance Burst Voxel Engine", subtitleStyle);

        // Left: Saved Worlds
        float leftX = x + 24f;
        float colY = y + 92f;
        float leftW = 350f;
        GUI.Label(new Rect(leftX, colY, leftW, 24f), "Saved Worlds", sectionStyle);

        Rect listArea = new Rect(leftX, colY + 28f, leftW, 290f);
        GUI.DrawTexture(listArea, cardTex);

        if (worlds.Count == 0)
        {
            GUI.Label(new Rect(leftX + 16f, colY + 120f, leftW - 32f, 48f),
                "No saved worlds yet.\nCreate a world on the right or Quick Start!", subtitleStyle);
        }
        else
        {
            Rect content = new Rect(0f, 0f, leftW - 20f, worlds.Count * 62f);
            worldListScroll = GUI.BeginScrollView(listArea, worldListScroll, content);
            for (int i = 0; i < worlds.Count; i++)
            {
                VoxelSaveSystem.WorldMeta meta = worlds[i];
                float ry = i * 62f + 6f;
                Rect row = new Rect(6f, ry, content.width - 12f, 54f);
                GUI.DrawTexture(row, panelTex);

                string modeStr = meta.creativeDefault ? "Creative" : "Survival";
                GUI.Label(new Rect(row.x + 10f, row.y + 6f, 185f, 22f), meta.worldName, sectionStyle);
                GUI.Label(new Rect(row.x + 10f, row.y + 28f, 185f, 20f), $"Seed: {meta.seed} • {modeStr}", labelStyle);

                if (DrawButton(new Rect(row.x + row.width - 134f, row.y + 11f, 66f, 32f), "Play", primaryBtnTex))
                    LaunchWorld(meta.worldName, meta.seed, meta.creativeDefault);

                bool confirming = pendingDeleteWorld == meta.worldName;
                if (DrawButton(new Rect(row.x + row.width - 62f, row.y + 11f, 54f, 32f), confirming ? "Sure?" : "Del", dangerBtnTex))
                {
                    if (confirming)
                    {
                        VoxelSaveSystem.DeleteWorld(meta.worldName);
                        pendingDeleteWorld = null;
                        RefreshWorldList();
                    }
                    else
                    {
                        pendingDeleteWorld = meta.worldName;
                        deleteConfirmTimer = 3f;
                    }
                }
            }
            GUI.EndScrollView();
        }

        // Right: Create New World
        float rightX = leftX + leftW + 24f;
        float rightW = w - (rightX - x) - 24f;
        GUI.Label(new Rect(rightX, colY, rightW, 24f), "Create New World", sectionStyle);

        Rect createBox = new Rect(rightX, colY + 28f, rightW, 290f);
        GUI.DrawTexture(createBox, cardTex);

        float cy = createBox.y + 18f;
        GUI.Label(new Rect(rightX + 16f, cy, rightW - 32f, 20f), "World Name", labelStyle);
        cy += 22f;
        newWorldName = SanitizeName(GUI.TextField(new Rect(rightX + 16f, cy, rightW - 32f, 28f), newWorldName, 24));
        cy += 42f;

        GUI.Label(new Rect(rightX + 16f, cy, rightW - 32f, 20f), "World Seed", labelStyle);
        cy += 22f;
        newSeedText = GUI.TextField(new Rect(rightX + 16f, cy, rightW - 122f, 28f), newSeedText, 12);
        if (DrawButton(new Rect(rightX + rightW - 100f, cy, 84f, 28f), "Random", btnTex))
            newSeedText = UnityEngine.Random.Range(1, 999999).ToString();
        cy += 44f;

        GUI.Label(new Rect(rightX + 16f, cy, rightW - 32f, 20f), "Starting Mode", labelStyle);
        cy += 24f;
        float halfBtn = (rightW - 40f) * 0.5f;
        if (DrawButton(new Rect(rightX + 16f, cy, halfBtn, 32f), "Survival", !newCreativeMode ? primaryBtnTex : btnTex))
            newCreativeMode = false;
        if (DrawButton(new Rect(rightX + 24f + halfBtn, cy, halfBtn, 32f), "Creative", newCreativeMode ? primaryBtnTex : btnTex))
            newCreativeMode = true;
        cy += 52f;

        if (DrawButton(new Rect(rightX + 16f, cy, rightW - 32f, 40f), "Create & Play", primaryBtnTex))
        {
            string finalName = string.IsNullOrWhiteSpace(newWorldName) ? "NewWorld" : newWorldName;
            int seed = int.TryParse(newSeedText, out int parsed) ? parsed : finalName.GetHashCode();
            VoxelSaveSystem.SaveWorldMeta(finalName, seed, newCreativeMode);
            LaunchWorld(finalName, seed, newCreativeMode);
        }

        // Bottom Bar: Direct Test World & Quit
        float botY = y + h - 62f;
        if (DrawButton(new Rect(leftX, botY, 220f, 38f), "Quick Play (DefaultWorld)", btnTex))
        {
            int seed = 42;
            bool creative = false;
            VoxelSaveSystem.LoadWorldMeta("DefaultWorld", out seed, out creative);
            LaunchWorld("DefaultWorld", seed, creative);
        }

        if (DrawButton(new Rect(leftX + 234f, botY, 270f, 38f), "Direct Test World (Sandbox)", btnTex))
            SceneManager.LoadScene(VoxelGameSession.TestSceneName);

        if (DrawButton(new Rect(x + w - 134f, botY, 110f, 38f), "Quit", dangerBtnTex))
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }

    void LaunchWorld(string worldName, int seed, bool creativeMode)
    {
        VoxelGameSession.StartWorld(worldName, seed, creativeMode);
        SceneManager.LoadScene(VoxelGameSession.GameSceneName);
    }

    static string SanitizeName(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return string.Empty;
        char[] invalid = Path.GetInvalidFileNameChars();
        for (int i = 0; i < invalid.Length; i++)
            raw = raw.Replace(invalid[i].ToString(), string.Empty);
        return raw;
    }

    bool DrawButton(Rect rect, string text, Texture2D bg)
    {
        GUI.DrawTexture(rect, bg);
        return GUI.Button(rect, text, btnStyle);
    }

    void EnsureStyles()
    {
        if (titleStyle != null) return;

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 30,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        titleStyle.normal.textColor = Color.white;

        subtitleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            alignment = TextAnchor.MiddleCenter
        };
        subtitleStyle.normal.textColor = new Color(0.75f, 0.80f, 0.88f, 1f);

        sectionStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 15,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        sectionStyle.normal.textColor = Color.white;

        labelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            alignment = TextAnchor.MiddleLeft
        };
        labelStyle.normal.textColor = new Color(0.84f, 0.87f, 0.92f, 1f);

        btnStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        btnStyle.normal.textColor = Color.white;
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
        if (bgTex != null) Destroy(bgTex);
        if (panelTex != null) Destroy(panelTex);
        if (cardTex != null) Destroy(cardTex);
        if (btnTex != null) Destroy(btnTex);
        if (primaryBtnTex != null) Destroy(primaryBtnTex);
        if (dangerBtnTex != null) Destroy(dangerBtnTex);
    }
}
