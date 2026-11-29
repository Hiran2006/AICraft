using UnityEngine;

public class VoxelDayNightCycle : MonoBehaviour
{
    [Range(0f, 1f)]
    public float timeOfDay = 0.34f; // 0.0 = Midnight, 0.25 = Sunrise, 0.5 = Noon, 0.75 = Sunset
    public float dayLengthSeconds = 180f;
    public float fastForwardMultiplier = 12f;
    public Light sunLight;
    public bool showClockHUD = true;

    public int DayCount { get; private set; } = 1;
    public bool HideHUD { get; set; }
    public bool PauseTime { get; set; }
    public float TimeScaleMultiplier { get; set; } = 1f;
    public int FogViewDistanceChunks { get; set; } = 5;
    public bool IsEyeUnderwater { get; set; }
    public string CurrentBiomeLabel { get; set; } = "Plains";

    private static readonly int DayNightActiveId = Shader.PropertyToID("_VoxelDayNightActive");
    private static readonly int SkyAmbientId = Shader.PropertyToID("_VoxelSkyAmbient");
    private static readonly int SunColorId = Shader.PropertyToID("_VoxelSunColor");

    private Texture2D hudBgTex;
    private GUIStyle hudStyle;

    void Start()
    {
        if (sunLight == null)
        {
            Light[] lights = FindObjectsByType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional)
                {
                    sunLight = lights[i];
                    break;
                }
            }
        }

        hudBgTex = new Texture2D(1, 1);
        hudBgTex.SetPixel(0, 0, new Color(0.06f, 0.07f, 0.10f, 0.68f));
        hudBgTex.Apply();

        ApplyLighting();
    }

    void Update()
    {
        if (!PauseTime && dayLengthSeconds > 0.1f)
        {
            float speed = (Input.GetKey(KeyCode.T) && !HideHUD) ? fastForwardMultiplier : TimeScaleMultiplier;
            timeOfDay += (Time.deltaTime * speed) / dayLengthSeconds;
            if (timeOfDay >= 1f)
            {
                timeOfDay -= Mathf.Floor(timeOfDay);
                DayCount++;
            }
        }

        // Quick phase skip (Dawn -> Noon -> Sunset -> Midnight)
        if (!HideHUD && Input.GetKeyDown(KeyCode.N))
        {
            if (timeOfDay < 0.23f) timeOfDay = 0.25f;
            else if (timeOfDay < 0.48f) timeOfDay = 0.50f;
            else if (timeOfDay < 0.73f) timeOfDay = 0.75f;
            else { timeOfDay = 0.02f; DayCount++; }
        }

        ApplyLighting();
    }

    void ApplyLighting()
    {
        // Sun angle: 0.25 = 0 deg (horizon east), 0.50 = 90 deg (zenith), 0.75 = 180 deg (horizon west)
        float sunAngle = (timeOfDay - 0.25f) * 360f;
        if (sunLight != null)
            sunLight.transform.rotation = Quaternion.Euler(sunAngle, 155f, 0f);

        float elevation = Mathf.Sin((timeOfDay - 0.25f) * Mathf.PI * 2f); // -1 midnight .. +1 noon
        float dayFactor = Mathf.Clamp01(elevation * 2.4f + 0.25f);
        float twilight = Mathf.Exp(-Mathf.Pow(elevation * 4.5f, 2f)); // Peaks near horizon

        Color nightAmbient = new Color(0.08f, 0.10f, 0.18f);
        Color dayAmbient = new Color(0.39f, 0.42f, 0.48f);
        Color sunsetAmbient = new Color(0.36f, 0.26f, 0.24f);
        Color skyAmbient = Color.Lerp(nightAmbient, dayAmbient, dayFactor);
        skyAmbient = Color.Lerp(skyAmbient, sunsetAmbient, twilight * 0.55f);

        Color noonSun = new Color(0.76f, 0.74f, 0.69f);
        Color goldenSun = new Color(0.88f, 0.50f, 0.26f);
        Color moonSun = new Color(0.06f, 0.08f, 0.16f);
        Color sunColor = Color.Lerp(moonSun, noonSun, Mathf.Clamp01(elevation * 1.8f));
        sunColor = Color.Lerp(sunColor, goldenSun, twilight * 0.75f * Mathf.Clamp01(elevation + 0.25f));

        Shader.SetGlobalFloat(DayNightActiveId, 1f);
        Shader.SetGlobalColor(SkyAmbientId, skyAmbient);
        Shader.SetGlobalColor(SunColorId, sunColor);

        if (sunLight != null)
        {
            sunLight.color = Color.Lerp(new Color(0.35f, 0.45f, 0.75f), Color.Lerp(new Color(1f, 0.62f, 0.35f), Color.white, Mathf.Clamp01(elevation * 2f)), dayFactor);
            sunLight.intensity = Mathf.Lerp(0.15f, 1.9f, Mathf.Clamp01(elevation + 0.1f));
        }

        RenderSettings.ambientLight = skyAmbient;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;

        if (IsEyeUnderwater)
        {
            RenderSettings.fogColor = new Color(0.06f, 0.28f, 0.54f);
            RenderSettings.fogStartDistance = 4f;
            RenderSettings.fogEndDistance = 24f;
        }
        else
        {
            Color dayFog = new Color(0.62f, 0.78f, 0.94f);
            Color sunsetFog = new Color(0.76f, 0.48f, 0.34f);
            Color nightFog = new Color(0.05f, 0.07f, 0.14f);
            Color horizonFog = Color.Lerp(nightFog, dayFog, dayFactor);
            horizonFog = Color.Lerp(horizonFog, sunsetFog, twilight * 0.65f);

            float maxViewDist = Mathf.Max(2, FogViewDistanceChunks) * 16f;
            RenderSettings.fogColor = horizonFog;
            RenderSettings.fogStartDistance = maxViewDist * 0.56f;
            RenderSettings.fogEndDistance = maxViewDist * 0.95f;
        }
    }

    void OnGUI()
    {
        if (!showClockHUD || HideHUD || hudBgTex == null) return;

        if (hudStyle == null)
        {
            hudStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            hudStyle.normal.textColor = Color.white;
        }

        int totalMinutes = Mathf.FloorToInt(timeOfDay * 24f * 60f);
        int hours = (totalMinutes / 60) % 24;
        int minutes = totalMinutes % 60;

        string text = $"Day {DayCount}  {hours:00}:{minutes:00}  |  {CurrentBiomeLabel}  (N: Skip, T: Fast)";
        Vector2 size = hudStyle.CalcSize(new GUIContent(text));
        Rect rect = new Rect(Screen.width - size.x - 28f, 12f, size.x + 18f, 26f);
        GUI.DrawTexture(rect, hudBgTex);
        GUI.Label(rect, text, hudStyle);
    }

    void OnDestroy()
    {
        Shader.SetGlobalFloat(DayNightActiveId, 0f);
        if (hudBgTex != null) Destroy(hudBgTex);
    }
}
