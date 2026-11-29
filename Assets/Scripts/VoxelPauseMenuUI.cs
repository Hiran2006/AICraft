using UnityEngine;
using UnityEngine.SceneManagement;

public class VoxelPauseMenuUI : MonoBehaviour
{
    public bool IsPaused { get; private set; }

    private VoxelWorld world;
    private VoxelPlayerPhysics playerPhysics;
    private VoxelInventoryUI inventoryUI;
    private VoxelDayNightCycle dayNightCycle;

    private Texture2D backdropTex;
    private Texture2D panelTex;
    private Texture2D buttonTex;
    private Texture2D dangerBtnTex;
    private Texture2D activeBtnTex;

    private GUIStyle titleStyle;
    private GUIStyle labelStyle;
    private GUIStyle btnStyle;
    private float savedFeedbackTimer;
    private float resetConfirmTimer;
    private int daySpeedIndex = 1; // 0 = Paused, 1 = 1x, 2 = 5x

    public void Initialize(VoxelWorld voxelWorld, VoxelPlayerPhysics physics, VoxelInventoryUI inventory, VoxelDayNightCycle dayNight)
    {
        world = voxelWorld;
        playerPhysics = physics;
        inventoryUI = inventory;
        dayNightCycle = dayNight;

        backdropTex = MakeSolidTex(new Color(0f, 0f, 0f, 0.58f));
        panelTex = MakeSolidTex(new Color(0.13f, 0.14f, 0.17f, 0.96f));
        buttonTex = MakeSolidTex(new Color(0.24f, 0.25f, 0.30f, 0.95f));
        activeBtnTex = MakeSolidTex(new Color(0.25f, 0.48f, 0.33f, 0.96f));
        dangerBtnTex = MakeSolidTex(new Color(0.56f, 0.20f, 0.20f, 0.96f));
    }

    public void SetPaused(bool paused)
    {
        if (IsPaused == paused) return;
        IsPaused = paused;
        resetConfirmTimer = 0f;

        if (IsPaused)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    void Update()
    {
        if (savedFeedbackTimer > 0f)
            savedFeedbackTimer -= Time.unscaledDeltaTime;
        if (resetConfirmTimer > 0f)
            resetConfirmTimer -= Time.unscaledDeltaTime;
    }

    void OnGUI()
    {
        if (!IsPaused || world == null) return;
        EnsureStyles();

        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), backdropTex);

        const float w = 440f;
        const float h = 516f;
        float x = (Screen.width - w) * 0.5f;
        float y = (Screen.height - h) * 0.5f;
        GUI.DrawTexture(new Rect(x, y, w, h), panelTex);

        GUI.Label(new Rect(x + 20f, y + 14f, w - 40f, 28f), $"PAUSED  •  {world.worldName} (Seed {world.worldSeed})", titleStyle);

        float cy = y + 54f;

        // Resume
        if (DrawStyledButton(new Rect(x + 28f, cy, w - 56f, 34f), "Resume Game", activeBtnTex))
            SetPaused(false);
        cy += 48f;

        // Render Radius slider
        GUI.Label(new Rect(x + 28f, cy, 240f, 22f), $"Render Radius: {world.renderRadiusChunks} chunks", labelStyle);
        cy += 22f;
        float newRadius = GUI.HorizontalSlider(new Rect(x + 28f, cy, w - 56f, 18f), world.renderRadiusChunks, 2f, 10f);
        int roundedRadius = Mathf.RoundToInt(newRadius);
        if (roundedRadius != world.renderRadiusChunks)
        {
            world.renderRadiusChunks = roundedRadius;
            world.RefreshStreamingAroundPlayer();
        }
        cy += 28f;

        // Mouse Sensitivity slider
        if (playerPhysics != null)
        {
            GUI.Label(new Rect(x + 28f, cy, 240f, 22f), $"Mouse Sensitivity: {playerPhysics.mouseSensitivity:F1}", labelStyle);
            cy += 22f;
            playerPhysics.mouseSensitivity = GUI.HorizontalSlider(new Rect(x + 28f, cy, w - 56f, 18f), playerPhysics.mouseSensitivity, 0.5f, 6.0f);
            cy += 28f;
        }

        // Master Volume slider
        GUI.Label(new Rect(x + 28f, cy, 240f, 22f), $"Master Volume: {Mathf.RoundToInt(AudioListener.volume * 100f)}%", labelStyle);
        cy += 22f;
        AudioListener.volume = GUI.HorizontalSlider(new Rect(x + 28f, cy, w - 56f, 18f), AudioListener.volume, 0f, 1f);
        cy += 32f;

        // Day Cycle speed
        if (dayNightCycle != null)
        {
            GUI.Label(new Rect(x + 28f, cy + 4f, 120f, 24f), "Day Cycle:", labelStyle);
            float bx = x + 150f;
            float bw = (w - 178f - 12f) / 3f;
            if (DrawStyledButton(new Rect(bx, cy, bw, 28f), "Paused", daySpeedIndex == 0 ? activeBtnTex : buttonTex))
                ApplyDaySpeed(0);
            if (DrawStyledButton(new Rect(bx + bw + 6f, cy, bw, 28f), "1x", daySpeedIndex == 1 ? activeBtnTex : buttonTex))
                ApplyDaySpeed(1);
            if (DrawStyledButton(new Rect(bx + (bw + 6f) * 2f, cy, bw, 28f), "5x", daySpeedIndex == 2 ? activeBtnTex : buttonTex))
                ApplyDaySpeed(2);
            cy += 38f;
        }

        // Creative Infinite Mode
        if (inventoryUI != null)
        {
            bool inf = inventoryUI.CreativeInfiniteMode;
            if (DrawStyledButton(new Rect(x + 28f, cy, w - 56f, 32f),
                inf ? "Creative Infinite Mode: ON" : "Creative Infinite Mode: OFF",
                inf ? activeBtnTex : buttonTex))
            {
                inventoryUI.SetCreativeInfiniteMode(!inf);
            }
            cy += 42f;
        }

        // Save World Now
        string saveLabel = savedFeedbackTimer > 0f ? "World Saved!" : "Save World Now";
        if (DrawStyledButton(new Rect(x + 28f, cy, w - 56f, 32f), saveLabel, buttonTex))
        {
            world.SaveWorldNow();
            savedFeedbackTimer = 2f;
        }
        cy += 42f;

        // Reset World (2-click safety)
        string resetLabel = resetConfirmTimer > 0f ? "Confirm Reset World? (Click Again)" : "Reset World";
        if (DrawStyledButton(new Rect(x + 28f, cy, w - 56f, 32f), resetLabel, dangerBtnTex))
        {
            if (resetConfirmTimer > 0f)
            {
                resetConfirmTimer = 0f;
                world.ResetWorldNow();
                SetPaused(false);
            }
            else
            {
                resetConfirmTimer = 3f;
            }
        }
        cy += 42f;

        if (DrawStyledButton(new Rect(x + 28f, cy, w - 56f, 32f), "Save & Main Menu", buttonTex))
        {
            world.SaveWorldNow();
            IsPaused = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SceneManager.LoadScene(VoxelGameSession.MainMenuSceneName);
        }
    }

    void ApplyDaySpeed(int idx)
    {
        daySpeedIndex = idx;
        if (dayNightCycle == null) return;
        dayNightCycle.PauseTime = idx == 0;
        dayNightCycle.TimeScaleMultiplier = idx == 2 ? 5f : 1f;
    }

    bool DrawStyledButton(Rect rect, string text, Texture2D bg)
    {
        GUI.DrawTexture(rect, bg);
        return GUI.Button(rect, text, btnStyle);
    }

    void EnsureStyles()
    {
        if (titleStyle != null) return;

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 17,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        titleStyle.normal.textColor = Color.white;

        labelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            alignment = TextAnchor.MiddleLeft
        };
        labelStyle.normal.textColor = new Color(0.92f, 0.93f, 0.95f, 1f);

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
        if (backdropTex != null) Destroy(backdropTex);
        if (panelTex != null) Destroy(panelTex);
        if (buttonTex != null) Destroy(buttonTex);
        if (dangerBtnTex != null) Destroy(dangerBtnTex);
        if (activeBtnTex != null) Destroy(activeBtnTex);
    }
}
