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
        Pickup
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
    }

    public void PlayPickupPop() => PlayCategory(SoundCategory.Pickup, 0.36f, 0.94f, 1.15f);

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
