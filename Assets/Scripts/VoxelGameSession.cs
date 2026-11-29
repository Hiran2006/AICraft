public static class VoxelGameSession
{
    public const string MainMenuSceneName = "MainMenu";
    public const string GameSceneName = "SampleScene";
    public const string TestSceneName = "TestWorldScene";

    private static bool hasPendingSelection;
    private static string selectedWorldName;
    private static int selectedSeed;
    private static bool selectedCreative;

    public static void StartWorld(string worldName, int seed, bool creativeMode)
    {
        hasPendingSelection = true;
        selectedWorldName = string.IsNullOrWhiteSpace(worldName) ? "DefaultWorld" : worldName.Trim();
        selectedSeed = seed;
        selectedCreative = creativeMode;
    }

    public static bool ConsumeSelection(out string worldName, out int seed, out bool creativeMode)
    {
        if (!hasPendingSelection)
        {
            worldName = null;
            seed = 0;
            creativeMode = false;
            return false;
        }

        hasPendingSelection = false;
        worldName = selectedWorldName;
        seed = selectedSeed;
        creativeMode = selectedCreative;
        return true;
    }
}
