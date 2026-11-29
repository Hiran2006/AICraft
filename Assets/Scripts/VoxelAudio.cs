using System.Collections.Generic;
using UnityEngine;

public class VoxelAudio : MonoBehaviour
{
    private enum SoundCategory
    {
        Soft,
        Dirt,
        Stone,
        Wood,
        Glass,
        Water,
        Hurt,
        Pickup,
        SheepBaa,
        ZombieGroan,
        ChestOpen,
        ChestClose,
        FurnaceCrackle
    }

    private AudioSource source;
    private readonly Dictionary<SoundCategory, AudioClip> clips = new Dictionary<SoundCategory, AudioClip>();
    private readonly System.Random rng = new System.Random(2026);

    public void Initialize()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;

        clips[SoundCategory.Soft] = BuildNoiseClip("VoxSoft", 0.085f, 180f, 0.28f, 0.25f);
        clips[SoundCategory.Dirt] = BuildThudNoiseClip("VoxDirt", 0.095f, 145f, 0.36f);
        clips[SoundCategory.Stone] = BuildMineralClip("VoxStone", 0.095f, 620f, 1340f, 0.34f);
        clips[SoundCategory.Wood] = BuildWoodClip("VoxWood", 0.105f, 230f, 410f, 0.38f);
        clips[SoundCategory.Glass] = BuildGlassClip("VoxGlass", 0.16f, 0.30f);
        clips[SoundCategory.Water] = BuildWaterClip("VoxWater", 0.22f, 0.34f);
        clips[SoundCategory.Hurt] = BuildThudNoiseClip("VoxHurt", 0.14f, 110f, 0.50f);
        clips[SoundCategory.Pickup] = BuildPickupClip("VoxPickup", 0.08f, 0.28f);
        clips[SoundCategory.SheepBaa] = BuildSheepBaaClip("VoxSheepBaa", 0.36f, 0.32f);
        clips[SoundCategory.ZombieGroan] = BuildZombieGroanClip("VoxZombieGroan", 0.48f, 0.36f);
        clips[SoundCategory.ChestOpen] = BuildChestCreakClip("VoxChestOpen", 0.24f, true, 0.34f);
        clips[SoundCategory.ChestClose] = BuildChestCreakClip("VoxChestClose", 0.20f, false, 0.34f);
        clips[SoundCategory.FurnaceCrackle] = BuildFurnaceCrackleClip("VoxFurnace", 0.38f, 0.28f);
    }

    public void PlayPickupPop() => PlayCategory(SoundCategory.Pickup, 0.36f, 0.94f, 1.15f);

    public void PlaySheepBaa(float volume = 0.32f) => PlayCategory(SoundCategory.SheepBaa, volume, 0.90f, 1.12f);

    public void PlayZombieGroan(float volume = 0.36f) => PlayCategory(SoundCategory.ZombieGroan, volume, 0.85f, 1.08f);

    public void PlayChestOpen() => PlayCategory(SoundCategory.ChestOpen, 0.42f, 0.96f, 1.05f);

    public void PlayChestClose() => PlayCategory(SoundCategory.ChestClose, 0.44f, 0.94f, 1.04f);

    public void PlayFurnaceCrackle(float volume = 0.26f) => PlayCategory(SoundCategory.FurnaceCrackle, volume, 0.88f, 1.15f);

    public void PlayDamageHurt() => PlayCategory(SoundCategory.Hurt, 0.62f, 0.92f, 1.06f);

    public void PlayFootstep(byte blockID)
    {
        if (blockID == VoxelBlocks.Air || blockID == VoxelBlocks.Water) return;
        PlayCategory(ClassifyBlock(blockID), 0.26f, 0.90f, 1.12f);
    }

    public void PlayMiningHit(byte blockID)
    {
        PlayCategory(ClassifyBlock(blockID), 0.28f, 0.85f, 1.05f);
    }

    public void PlayBlockBreak(byte blockID)
    {
        PlayCategory(ClassifyBlock(blockID), 0.58f, 0.88f, 1.08f);
    }

    public void PlayBlockPlace(byte blockID)
    {
        if (blockID == VoxelBlocks.Water)
            PlayWaterSplash(0.45f);
        else
            PlayCategory(ClassifyBlock(blockID), 0.48f, 1.02f, 1.18f);
    }

    public void PlayWaterSplash(float volume = 0.42f)
    {
        PlayCategory(SoundCategory.Water, volume, 0.88f, 1.14f);
    }

    void PlayCategory(SoundCategory category, float volume, float minPitch, float maxPitch)
    {
        if (source == null || !clips.TryGetValue(category, out AudioClip clip) || clip == null)
            return;

        source.pitch = Mathf.Lerp(minPitch, maxPitch, (float)rng.NextDouble());
        source.PlayOneShot(clip, volume);
    }

    static SoundCategory ClassifyBlock(byte id)
    {
        switch (id)
        {
            case VoxelBlocks.Grass:
            case VoxelBlocks.OakLeaves:
            case VoxelBlocks.Snow:
            case VoxelBlocks.Cactus:
                return SoundCategory.Soft;
            case VoxelBlocks.Dirt:
            case VoxelBlocks.Sand:
                return SoundCategory.Dirt;
            case VoxelBlocks.OakLog:
            case VoxelBlocks.OakPlanks:
                return SoundCategory.Wood;
            case VoxelBlocks.Glass:
                return SoundCategory.Glass;
            case VoxelBlocks.Water:
                return SoundCategory.Water;
            default:
                return SoundCategory.Stone;
        }
    }

    AudioClip BuildNoiseClip(string clipName, float duration, float baseFreq, float noiseMix, float amp)
    {
        const int sampleRate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(duration * sampleRate));
        float[] data = new float[samples];
        float lp = 0f;

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float env = Mathf.Exp(-t * 6.5f) * Mathf.Clamp01(t * 20f);
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp = Mathf.Lerp(lp, white, noiseMix);
            float tone = Mathf.Sin(2f * Mathf.PI * baseFreq * (i / (float)sampleRate) * (1f - t * 0.35f));
            data[i] = (lp * 0.8f + tone * 0.2f) * env * amp;
        }

        return CreateClip(clipName, samples, sampleRate, data);
    }

    AudioClip BuildThudNoiseClip(string clipName, float duration, float freq, float amp)
    {
        const int sampleRate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(duration * sampleRate));
        float[] data = new float[samples];
        float lp = 0f;

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float sec = i / (float)sampleRate;
            float env = Mathf.Exp(-t * 7.5f) * Mathf.Clamp01(t * 28f);
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp = Mathf.Lerp(lp, white, 0.35f);
            float thud = Mathf.Sin(2f * Mathf.PI * freq * sec * (1f - 0.5f * t));
            data[i] = (thud * 0.55f + lp * 0.45f) * env * amp;
        }

        return CreateClip(clipName, samples, sampleRate, data);
    }

    AudioClip BuildMineralClip(string clipName, float duration, float f1, float f2, float amp)
    {
        const int sampleRate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(duration * sampleRate));
        float[] data = new float[samples];

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float sec = i / (float)sampleRate;
            float env = Mathf.Exp(-t * 9.5f) * Mathf.Clamp01(t * 40f);
            float white = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.25f;
            float click = Mathf.Sin(2f * Mathf.PI * f1 * sec) * 0.5f + Mathf.Sin(2f * Mathf.PI * f2 * sec) * 0.35f;
            data[i] = (click + white) * env * amp;
        }

        return CreateClip(clipName, samples, sampleRate, data);
    }

    AudioClip BuildWoodClip(string clipName, float duration, float f1, float f2, float amp)
    {
        const int sampleRate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(duration * sampleRate));
        float[] data = new float[samples];

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float sec = i / (float)sampleRate;
            float env = Mathf.Exp(-t * 8.0f) * Mathf.Clamp01(t * 35f);
            float knock = Mathf.Sin(2f * Mathf.PI * f1 * sec) * 0.65f + Mathf.Sin(2f * Mathf.PI * f2 * sec) * 0.25f;
            float tap = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.15f * Mathf.Exp(-t * 16f);
            data[i] = (knock + tap) * env * amp;
        }

        return CreateClip(clipName, samples, sampleRate, data);
    }

    AudioClip BuildGlassClip(string clipName, float duration, float amp)
    {
        const int sampleRate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(duration * sampleRate));
        float[] data = new float[samples];

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float sec = i / (float)sampleRate;
            float env = Mathf.Exp(-t * 6.5f) * Mathf.Clamp01(t * 50f);
            float chime = Mathf.Sin(2f * Mathf.PI * 2240f * sec) * 0.4f
                        + Mathf.Sin(2f * Mathf.PI * 3190f * sec) * 0.35f
                        + Mathf.Sin(2f * Mathf.PI * 4420f * sec) * 0.25f;
            float crackle = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.2f * Mathf.Exp(-t * 14f);
            data[i] = (chime + crackle) * env * amp;
        }

        return CreateClip(clipName, samples, sampleRate, data);
    }

    AudioClip BuildWaterClip(string clipName, float duration, float amp)
    {
        const int sampleRate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(duration * sampleRate));
        float[] data = new float[samples];
        float lp = 0f;

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float sec = i / (float)sampleRate;
            float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t)) * Mathf.Exp(-t * 2.2f);
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp = Mathf.Lerp(lp, white, 0.22f);
            float bubble = Mathf.Sin(2f * Mathf.PI * (320f + 540f * t) * sec) * 0.25f;
            data[i] = (lp * 0.8f + bubble) * env * amp;
        }

        return CreateClip(clipName, samples, sampleRate, data);
    }

    AudioClip BuildPickupClip(string clipName, float duration, float amp)
    {
        const int sampleRate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(duration * sampleRate));
        float[] data = new float[samples];
        float phase = 0f;

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t)) * Mathf.Exp(-t * 2.5f);
            float freq = Mathf.Lerp(540f, 1180f, t);
            phase += 2f * Mathf.PI * freq / sampleRate;
            data[i] = Mathf.Sin(phase) * env * amp;
        }

        return CreateClip(clipName, samples, sampleRate, data);
    }

    AudioClip BuildSheepBaaClip(string clipName, float duration, float amp)
    {
        const int sampleRate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(duration * sampleRate));
        float[] data = new float[samples];
        float phase = 0f;

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float sec = i / (float)sampleRate;
            float env = Mathf.Clamp01(t * 14f) * Mathf.Clamp01((1f - t) * 4.5f);
            float vibrato = 1f + 0.08f * Mathf.Sin(2f * Mathf.PI * 19f * sec);
            float f = Mathf.Lerp(198f, 166f, t) * vibrato;
            phase += 2f * Mathf.PI * f / sampleRate;
            float nasal = Mathf.Sin(phase) * 0.55f + Mathf.Sin(phase * 2f) * 0.30f + Mathf.Sin(phase * 3f) * 0.15f;
            float bleatAM = 0.72f + 0.28f * Mathf.Sin(2f * Mathf.PI * 17f * sec);
            data[i] = nasal * bleatAM * env * amp;
        }

        return CreateClip(clipName, samples, sampleRate, data);
    }

    AudioClip BuildZombieGroanClip(string clipName, float duration, float amp)
    {
        const int sampleRate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(duration * sampleRate));
        float[] data = new float[samples];
        float phase = 0f;
        float lp = 0f;

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float sec = i / (float)sampleRate;
            float env = Mathf.Clamp01(t * 8f) * Mathf.Exp(-t * 2.1f);
            float f = Mathf.Lerp(94f, 64f, t) + 5f * Mathf.Sin(2f * Mathf.PI * 7f * sec);
            phase += 2f * Mathf.PI * f / sampleRate;
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp = Mathf.Lerp(lp, white, 0.14f);
            float growl = Mathf.Sin(phase) * 0.65f + Mathf.Sin(phase * 1.5f) * 0.35f;
            data[i] = (growl * 0.75f + lp * 0.35f) * env * amp;
        }

        return CreateClip(clipName, samples, sampleRate, data);
    }

    AudioClip BuildChestCreakClip(string clipName, float duration, bool opening, float amp)
    {
        const int sampleRate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(duration * sampleRate));
        float[] data = new float[samples];
        float phase = 0f;

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t));
            float f = opening ? Mathf.Lerp(175f, 320f, t) : Mathf.Lerp(300f, 145f, t);
            phase += 2f * Mathf.PI * f / sampleRate;
            float wood = Mathf.Sin(phase) * 0.55f + Mathf.Sin(phase * 2.1f) * 0.25f;
            float latch = (!opening && t > 0.72f)
                ? (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-(t - 0.72f) * 45f) * 0.9f
                : (opening && t < 0.15f ? (float)(rng.NextDouble() * 2.0 - 1.0) * 0.45f : 0f);
            data[i] = (wood * env + latch) * amp;
        }

        return CreateClip(clipName, samples, sampleRate, data);
    }

    AudioClip BuildFurnaceCrackleClip(string clipName, float duration, float amp)
    {
        const int sampleRate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(duration * sampleRate));
        float[] data = new float[samples];
        float lp = 0f;
        float crackEnv = 0f;

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float globalEnv = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t));
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp = Mathf.Lerp(lp, white, 0.08f);

            if (rng.NextDouble() < 0.0025)
                crackEnv = 1.0f;
            crackEnv *= 0.96f;

            data[i] = (lp * 0.55f + white * crackEnv * 0.85f) * globalEnv * amp;
        }

        return CreateClip(clipName, samples, sampleRate, data);
    }

    static AudioClip CreateClip(string clipName, int samples, int sampleRate, float[] data)
    {
        AudioClip clip = AudioClip.Create(clipName, samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    void OnDestroy()
    {
        foreach (var clip in clips.Values)
            if (clip != null) Destroy(clip);
        clips.Clear();
    }
}
