using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary> Procedural C# audio synthesizer for combat sound effects (unsheath, sheath, etc.).
/// Generates AudioClips mathematically so no extra .mp3/.wav assets are required. </summary>
public static class combat_audio
{
    const int SAMPLE_RATE = 44100;

    // Battle-scale voice throttling so large 10-30+ fighter brawls never clip or turn into noise
    const float MIN_SWING_SFX_GAP = 0.06f;
    const float MIN_HIT_SFX_GAP = 0.045f;
    const float SWING_MAX_DIST = 11f;
    const float HIT_MAX_DIST = 18f;
    static float last_swing_sfx_time = -10f;
    static float last_hit_sfx_time = -10f;

    static AudioClip _sword_unsheath;
    static AudioClip _axe_unsheath;
    static AudioClip _sheath;

    static AudioClip _sword_slash;
    static AudioClip _sword_stab;
    static AudioClip _axe_whoosh;
    static AudioClip _fist_whoosh;
    static AudioClip _impact_thud;
    static AudioClip _impact_slice;
    static AudioClip _impact_finisher;
    static AudioClip _body_thud;
    static AudioClip _settler_death;

    // Cached existing in-game sound assets layered with procedural synthesis
    static bool _loaded_game_clips = false;
    static AudioClip _game_swoosh;
    static AudioClip _game_axe_hit;
    static AudioClip _game_metal_thud;
    static AudioClip _game_soft_hit;
    static AudioClip _game_bone_rattle;
    static AudioClip _game_zombie_injury;

    static void ensure_game_clips()
    {
        if (_loaded_game_clips) return;
        _loaded_game_clips = true;
        _game_swoosh = Resources.Load<AudioClip>("sounds/swoosh_1");
        _game_axe_hit = Resources.Load<AudioClip>("sounds/axe_hit");
        _game_metal_thud = Resources.Load<AudioClip>("sounds/metalic_thud");
        _game_soft_hit = Resources.Load<AudioClip>("sounds/soft_hit_1");
        _game_bone_rattle = Resources.Load<AudioClip>("sounds/bone_rattle_1");
        _game_zombie_injury = Resources.Load<AudioClip>("sounds/zombie_injury");
    }

    static AudioClip sword_unsheath_clip()
    {
        if (_sword_unsheath != null) return _sword_unsheath;

        float duration = 0.28f;
        int samples = Mathf.RoundToInt(SAMPLE_RATE * duration);
        float[] data = new float[samples];
        System.Random rng = new System.Random(1337);

        // Simple 2-pole resonant band-pass state for metallic steel scrape
        float y1 = 0f, y2 = 0f;
        for (int i = 0; i < samples; ++i)
        {
            float t = (float)i / SAMPLE_RATE;
            float u = t / duration;

            // Rising center frequency (1600 Hz -> 4200 Hz) as the blade clears the scabbard
            float freq = Mathf.Lerp(1600f, 4200f, u * u);
            float w = 2f * Mathf.PI * freq / SAMPLE_RATE;
            float r = 0.965f;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            float bp = (1f - r) * noise + 2f * r * Mathf.Cos(w) * y1 - r * r * y2;
            y2 = y1;
            y1 = bp;

            // Smooth fade-in scrape envelope peaking near draw completion
            float scrape_env = Mathf.Sin(Mathf.Clamp01(u / 0.85f) * Mathf.PI) * (0.4f + 0.6f * u);
            float scrape = bp * scrape_env * 0.55f;

            // Subtle steel "shing" harmonic shimmer near the end of the draw
            float ring = 0f;
            if (u > 0.45f)
            {
                float rt = (t - duration * 0.45f);
                float ring_env = Mathf.Exp(-rt * 18f) * Mathf.Clamp01(rt / 0.015f);
                ring = (Mathf.Sin(2f * Mathf.PI * 2650f * t) * 0.55f +
                        Mathf.Sin(2f * Mathf.PI * 4120f * t) * 0.30f +
                        Mathf.Sin(2f * Mathf.PI * 5890f * t) * 0.15f) * ring_env * 0.22f;
            }

            data[i] = Mathf.Clamp(scrape + ring, -1f, 1f);
        }

        _sword_unsheath = AudioClip.Create("proc_sword_unsheath", samples, 1, SAMPLE_RATE, false);
        _sword_unsheath.SetData(data, 0);
        return _sword_unsheath;
    }

    static AudioClip axe_unsheath_clip()
    {
        if (_axe_unsheath != null) return _axe_unsheath;

        float duration = 0.22f;
        int samples = Mathf.RoundToInt(SAMPLE_RATE * duration);
        float[] data = new float[samples];
        System.Random rng = new System.Random(4242);

        float lp = 0f;
        for (int i = 0; i < samples; ++i)
        {
            float t = (float)i / SAMPLE_RATE;
            float u = t / duration;

            // Leather/wood pull rustle
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp = Mathf.Lerp(lp, noise, 0.18f);
            float rustle_env = Mathf.Sin(u * Mathf.PI);
            float rustle = lp * rustle_env * 0.45f;

            // Heavy wooden/metal grip thump
            float thump_freq = Mathf.Lerp(180f, 85f, u);
            float thump_env = Mathf.Exp(-t * 24f);
            float thump = Mathf.Sin(2f * Mathf.PI * thump_freq * t) * thump_env * 0.35f;

            // Brief metallic clink at end
            float clink = 0f;
            if (u > 0.55f)
            {
                float rt = t - duration * 0.55f;
                clink = Mathf.Sin(2f * Mathf.PI * 1950f * t) * Mathf.Exp(-rt * 35f) * 0.18f;
            }

            data[i] = Mathf.Clamp(rustle + thump + clink, -1f, 1f);
        }

        _axe_unsheath = AudioClip.Create("proc_axe_unsheath", samples, 1, SAMPLE_RATE, false);
        _axe_unsheath.SetData(data, 0);
        return _axe_unsheath;
    }

    static AudioClip sheath_clip()
    {
        if (_sheath != null) return _sheath;

        float duration = 0.18f;
        int samples = Mathf.RoundToInt(SAMPLE_RATE * duration);
        float[] data = new float[samples];
        System.Random rng = new System.Random(9001);

        float y1 = 0f, y2 = 0f;
        for (int i = 0; i < samples; ++i)
        {
            float t = (float)i / SAMPLE_RATE;
            float u = t / duration;

            // Falling metallic slide (3200 Hz -> 1100 Hz)
            float freq = Mathf.Lerp(3200f, 1100f, u);
            float w = 2f * Mathf.PI * freq / SAMPLE_RATE;
            float r = 0.94f;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            float bp = (1f - r) * noise + 2f * r * Mathf.Cos(w) * y1 - r * r * y2;
            y2 = y1;
            y1 = bp;

            float slide = bp * Mathf.Sin(Mathf.Clamp01(u / 0.8f) * Mathf.PI) * 0.40f;

            // Soft click/stop as hilt seats against the belt
            float click = 0f;
            if (u > 0.72f)
            {
                float ct = t - duration * 0.72f;
                click = Mathf.Sin(2f * Mathf.PI * 240f * ct) * Mathf.Exp(-ct * 55f) * 0.40f;
            }

            data[i] = Mathf.Clamp(slide + click, -1f, 1f);
        }

        _sheath = AudioClip.Create("proc_sheath", samples, 1, SAMPLE_RATE, false);
        _sheath.SetData(data, 0);
        return _sheath;
    }

    static AudioClip sword_slash_clip()
    {
        if (_sword_slash != null) return _sword_slash;

        float duration = 0.21f;
        int samples = Mathf.RoundToInt(SAMPLE_RATE * duration);
        float[] data = new float[samples];
        System.Random rng = new System.Random(2025);

        // Two-stage resonant bandpass for sharp steel air-cut
        float y1 = 0f, y2 = 0f;
        float h1 = 0f, h2 = 0f;
        for (int i = 0; i < samples; ++i)
        {
            float t = (float)i / SAMPLE_RATE;
            float u = t / duration;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);

            // Mid-body air sweep (650 Hz -> 2300 Hz -> 520 Hz)
            float arch = Mathf.Sin(u * Mathf.PI);
            float f_mid = Mathf.Lerp(580f, 2350f, arch * arch);
            float w1 = 2f * Mathf.PI * f_mid / SAMPLE_RATE;
            float r1 = 0.90f;
            float bp1 = (1f - r1) * noise + 2f * r1 * Mathf.Cos(w1) * y1 - r1 * r1 * y2;
            y2 = y1; y1 = bp1;

            // High razor whistle overtone (2600 Hz -> 5400 Hz)
            float f_hi = Mathf.Lerp(2600f, 5400f, arch);
            float w2 = 2f * Mathf.PI * f_hi / SAMPLE_RATE;
            float r2 = 0.955f;
            float bp2 = (1f - r2) * noise + 2f * r2 * Mathf.Cos(w2) * h1 - r2 * r2 * h2;
            h2 = h1; h1 = bp2;

            // Fast whip envelope peaking around u = 0.42
            float env = Mathf.Pow(Mathf.Sin(Mathf.Pow(u, 0.72f) * Mathf.PI), 1.3f);
            float sample = (bp1 * 1.15f + bp2 * 0.48f) * env;
            data[i] = Mathf.Clamp(sample, -1f, 1f);
        }

        _sword_slash = AudioClip.Create("proc_sword_slash", samples, 1, SAMPLE_RATE, false);
        _sword_slash.SetData(data, 0);
        return _sword_slash;
    }

    static AudioClip sword_stab_clip()
    {
        if (_sword_stab != null) return _sword_stab;

        float duration = 0.15f;
        int samples = Mathf.RoundToInt(SAMPLE_RATE * duration);
        float[] data = new float[samples];
        System.Random rng = new System.Random(2029);

        float y1 = 0f, y2 = 0f;
        for (int i = 0; i < samples; ++i)
        {
            float t = (float)i / SAMPLE_RATE;
            float u = t / duration;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);

            // Tight, fast high-velocity lunge hiss (1400 Hz -> 3600 Hz -> 1200 Hz)
            float freq = Mathf.Lerp(1400f, 3600f, Mathf.Sin(u * Mathf.PI));
            float w = 2f * Mathf.PI * freq / SAMPLE_RATE;
            float r = 0.93f;
            float bp = (1f - r) * noise + 2f * r * Mathf.Cos(w) * y1 - r * r * y2;
            y2 = y1; y1 = bp;

            float env = Mathf.Pow(Mathf.Sin(Mathf.Pow(u, 0.65f) * Mathf.PI), 1.15f);
            data[i] = Mathf.Clamp(bp * env * 1.35f, -1f, 1f);
        }

        _sword_stab = AudioClip.Create("proc_sword_stab", samples, 1, SAMPLE_RATE, false);
        _sword_stab.SetData(data, 0);
        return _sword_stab;
    }

    static AudioClip axe_whoosh_clip()
    {
        if (_axe_whoosh != null) return _axe_whoosh;

        float duration = 0.27f;
        int samples = Mathf.RoundToInt(SAMPLE_RATE * duration);
        float[] data = new float[samples];
        System.Random rng = new System.Random(3031);

        float y1 = 0f, y2 = 0f;
        for (int i = 0; i < samples; ++i)
        {
            float t = (float)i / SAMPLE_RATE;
            float u = t / duration;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);

            // Deeper, heavy air sweep (260 Hz -> 1050 Hz -> 220 Hz)
            float arch = Mathf.Sin(u * Mathf.PI);
            float freq = Mathf.Lerp(240f, 1050f, arch * arch);
            float w = 2f * Mathf.PI * freq / SAMPLE_RATE;
            float r = 0.89f;
            float bp = (1f - r) * noise + 2f * r * Mathf.Cos(w) * y1 - r * r * y2;
            y2 = y1; y1 = bp;

            float env = Mathf.Pow(Mathf.Sin(Mathf.Pow(u, 0.78f) * Mathf.PI), 1.25f);
            data[i] = Mathf.Clamp(bp * env * 1.45f, -1f, 1f);
        }

        _axe_whoosh = AudioClip.Create("proc_axe_whoosh", samples, 1, SAMPLE_RATE, false);
        _axe_whoosh.SetData(data, 0);
        return _axe_whoosh;
    }

    static AudioClip fist_whoosh_clip()
    {
        if (_fist_whoosh != null) return _fist_whoosh;

        float duration = 0.12f;
        int samples = Mathf.RoundToInt(SAMPLE_RATE * duration);
        float[] data = new float[samples];
        System.Random rng = new System.Random(4041);

        float y1 = 0f, y2 = 0f;
        for (int i = 0; i < samples; ++i)
        {
            float t = (float)i / SAMPLE_RATE;
            float u = t / duration;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);

            float freq = Mathf.Lerp(450f, 1300f, Mathf.Sin(u * Mathf.PI));
            float w = 2f * Mathf.PI * freq / SAMPLE_RATE;
            float r = 0.86f;
            float bp = (1f - r) * noise + 2f * r * Mathf.Cos(w) * y1 - r * r * y2;
            y2 = y1; y1 = bp;

            float env = Mathf.Sin(u * Mathf.PI);
            data[i] = Mathf.Clamp(bp * env * 1.15f, -1f, 1f);
        }

        _fist_whoosh = AudioClip.Create("proc_fist_whoosh", samples, 1, SAMPLE_RATE, false);
        _fist_whoosh.SetData(data, 0);
        return _fist_whoosh;
    }

    static AudioClip impact_thud_clip()
    {
        if (_impact_thud != null) return _impact_thud;

        float duration = 0.18f;
        int samples = Mathf.RoundToInt(SAMPLE_RATE * duration);
        float[] data = new float[samples];
        System.Random rng = new System.Random(5051);

        float phase = 0f;
        float lp = 0f;
        for (int i = 0; i < samples; ++i)
        {
            float t = (float)i / SAMPLE_RATE;
            // Punchy pitch-dropping body thud (155 Hz -> 46 Hz)
            float freq = 46f + 109f * Mathf.Exp(-t * 36f);
            phase += 2f * Mathf.PI * freq / SAMPLE_RATE;
            float body = Mathf.Sin(phase) * Mathf.Exp(-t * 22f) * 0.78f;

            // Crisp contact slap transient in the first 25ms
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp = Mathf.Lerp(lp, noise, 0.35f);
            float crack = lp * Mathf.Exp(-t * 85f) * 0.65f;

            data[i] = Mathf.Clamp(body + crack, -1f, 1f);
        }

        _impact_thud = AudioClip.Create("proc_impact_thud", samples, 1, SAMPLE_RATE, false);
        _impact_thud.SetData(data, 0);
        return _impact_thud;
    }

    static AudioClip impact_slice_clip()
    {
        if (_impact_slice != null) return _impact_slice;

        float duration = 0.15f;
        int samples = Mathf.RoundToInt(SAMPLE_RATE * duration);
        float[] data = new float[samples];
        System.Random rng = new System.Random(6061);

        float y1 = 0f, y2 = 0f;
        for (int i = 0; i < samples; ++i)
        {
            float t = (float)i / SAMPLE_RATE;
            float u = t / duration;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);

            // High-frequency blade bite & crisp cut (3800 Hz -> 1600 Hz)
            float freq = Mathf.Lerp(3800f, 1600f, u);
            float w = 2f * Mathf.PI * freq / SAMPLE_RATE;
            float r = 0.92f;
            float bp = (1f - r) * noise + 2f * r * Mathf.Cos(w) * y1 - r * r * y2;
            y2 = y1; y1 = bp;

            float bite = bp * Mathf.Exp(-t * 32f) * 0.95f;
            // Subtle metallic ping on blade contact
            float ping = (Mathf.Sin(2f * Mathf.PI * 2280f * t) * 0.6f +
                          Mathf.Sin(2f * Mathf.PI * 3710f * t) * 0.4f) * Mathf.Exp(-t * 48f) * 0.18f;

            data[i] = Mathf.Clamp(bite + ping, -1f, 1f);
        }

        _impact_slice = AudioClip.Create("proc_impact_slice", samples, 1, SAMPLE_RATE, false);
        _impact_slice.SetData(data, 0);
        return _impact_slice;
    }

    static AudioClip impact_finisher_clip()
    {
        if (_impact_finisher != null) return _impact_finisher;

        float duration = 0.28f;
        int samples = Mathf.RoundToInt(SAMPLE_RATE * duration);
        float[] data = new float[samples];

        float phase = 0f;
        for (int i = 0; i < samples; ++i)
        {
            float t = (float)i / SAMPLE_RATE;
            float freq = 38f + 92f * Mathf.Exp(-t * 24f);
            phase += 2f * Mathf.PI * freq / SAMPLE_RATE;
            float sub = Mathf.Sin(phase) * Mathf.Exp(-t * 12f) * 0.75f;
            float ring = Mathf.Sin(2f * Mathf.PI * 1480f * t) * Mathf.Exp(-t * 18f) * 0.16f;
            data[i] = Mathf.Clamp(sub + ring, -1f, 1f);
        }

        _impact_finisher = AudioClip.Create("proc_impact_finisher", samples, 1, SAMPLE_RATE, false);
        _impact_finisher.SetData(data, 0);
        return _impact_finisher;
    }

    static AudioClip body_thud_clip()
    {
        if (_body_thud != null) return _body_thud;

        float duration = 0.24f;
        int samples = Mathf.RoundToInt(SAMPLE_RATE * duration);
        float[] data = new float[samples];
        System.Random rng = new System.Random(7071);

        float phase = 0f;
        float lp = 0f;
        for (int i = 0; i < samples; ++i)
        {
            float t = (float)i / SAMPLE_RATE;
            // Heavy dull ground drop thud (95 Hz -> 34 Hz) + soft dirt/grass rustle
            float freq = 34f + 61f * Mathf.Exp(-t * 26f);
            phase += 2f * Mathf.PI * freq / SAMPLE_RATE;
            float thump = Mathf.Sin(phase) * Mathf.Exp(-t * 16f) * 0.72f;

            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp = Mathf.Lerp(lp, noise, 0.12f);
            float rustle = lp * Mathf.Exp(-t * 22f) * 0.45f;

            data[i] = Mathf.Clamp(thump + rustle, -1f, 1f);
        }

        _body_thud = AudioClip.Create("proc_body_thud", samples, 1, SAMPLE_RATE, false);
        _body_thud.SetData(data, 0);
        return _body_thud;
    }

    static AudioClip settler_death_clip()
    {
        if (_settler_death != null) return _settler_death;

        float duration = 0.48f;
        int samples = Mathf.RoundToInt(SAMPLE_RATE * duration);
        float[] data = new float[samples];

        // Subtle falling solemn minor-fifth chime + low thump so a fallen settler never goes unnoticed
        float p1 = 0f;
        for (int i = 0; i < samples; ++i)
        {
            float t = (float)i / SAMPLE_RATE;
            float thump_f = 42f + 78f * Mathf.Exp(-t * 20f);
            p1 += 2f * Mathf.PI * thump_f / SAMPLE_RATE;
            float thump = Mathf.Sin(p1) * Mathf.Exp(-t * 12f) * 0.55f;

            float tone_env = Mathf.Clamp01(t / 0.02f) * Mathf.Exp(-t * 5.5f);
            float tone = (Mathf.Sin(2f * Mathf.PI * 293.66f * t) * 0.45f +
                          Mathf.Sin(2f * Mathf.PI * 220.00f * t) * 0.55f) * tone_env * 0.28f;

            data[i] = Mathf.Clamp(thump + tone, -1f, 1f);
        }

        _settler_death = AudioClip.Create("proc_settler_death", samples, 1, SAMPLE_RATE, false);
        _settler_death.SetData(data, 0);
        return _settler_death;
    }

    static void play_one_shot(AudioClip clip, Vector3 position, float volume, float pitch, float min_dist = 2.0f, float max_dist = 16f)
    {
        if (clip == null) return;
        var go = new GameObject("combat_sfx");
        go.transform.position = position;
        var src = go.AddComponent<AudioSource>();
        src.clip = clip;
        src.volume = volume;
        src.pitch = pitch;
        src.spatialBlend = 1.0f; // Full 3D falloff so distant fighters stay quiet
        src.rolloffMode = AudioRolloffMode.Logarithmic;
        src.minDistance = min_dist;
        src.maxDistance = max_dist;
        src.Play();
        Object.Destroy(go, clip.length / Mathf.Max(pitch, 0.25f) + 0.1f);
    }

    public static void play_unsheath(Vector3 position, melee_fight.COMBAT_STANCE stance)
    {
        if (stance == melee_fight.COMBAT_STANCE.FISTS) return;
        var clip = stance == melee_fight.COMBAT_STANCE.AXE ? axe_unsheath_clip() : sword_unsheath_clip();
        play_one_shot(clip, position, 0.42f, Random.Range(0.95f, 1.06f), 2.0f, 14f);
    }

    public static void play_sheath(Vector3 position, melee_fight.COMBAT_STANCE stance)
    {
        if (stance == melee_fight.COMBAT_STANCE.FISTS) return;
        play_one_shot(sheath_clip(), position, 0.34f, Random.Range(0.94f, 1.05f), 2.0f, 12f);
    }

    /// <summary> Plays a subtle, proximity-focused weapon slash/whoosh (throttled for large battles). </summary>
    public static void play_swing(Vector3 position, melee_fight.COMBAT_STANCE stance, melee_fight.ATTACK_TYPE? attack = null)
    {
        // Prevent dozens of simultaneous swings from stacking into a loud wash
        if (Time.unscaledTime - last_swing_sfx_time < MIN_SWING_SFX_GAP) return;
        var cam = Camera.main;
        if (cam != null && (cam.transform.position - position).sqrMagnitude > SWING_MAX_DIST * SWING_MAX_DIST)
            return;
        last_swing_sfx_time = Time.unscaledTime;

        ensure_game_clips();

        AudioClip proc_clip;
        float vol;
        float pitch_min = 0.92f;
        float pitch_max = 1.08f;

        if (stance == melee_fight.COMBAT_STANCE.SWORD)
        {
            bool is_stab = attack.HasValue && attack.Value == melee_fight.ATTACK_TYPE.SWORD_STAB;
            proc_clip = is_stab ? sword_stab_clip() : sword_slash_clip();
            vol = is_stab ? 0.19f : 0.23f;
        }
        else if (stance == melee_fight.COMBAT_STANCE.AXE)
        {
            proc_clip = axe_whoosh_clip();
            vol = 0.26f;
            pitch_min = 0.88f;
            pitch_max = 1.02f;
        }
        else
        {
            proc_clip = fist_whoosh_clip();
            vol = 0.15f;
        }

        float p = Random.Range(pitch_min, pitch_max);
        play_one_shot(proc_clip, position, vol, p, 1.6f, SWING_MAX_DIST);

        // Very subtle blend of the game's existing swoosh_1 when close
        if (_game_swoosh != null)
        {
            float game_pitch = stance == melee_fight.COMBAT_STANCE.AXE ? p * 0.84f
                             : (stance == melee_fight.COMBAT_STANCE.SWORD ? p * 1.12f : p * 1.05f);
            play_one_shot(_game_swoosh, position, vol * 0.22f, game_pitch, 1.6f, SWING_MAX_DIST);
        }
    }

    /// <summary> Plays layered impact audio on exact contact:
    /// low thud/crack base + high-frequency slice/weapon bite + existing game material/target clips. </summary>
    public static void play_hit(
        Vector3 position,
        melee_fight.COMBAT_STANCE stance,
        float weight = 1f,
        character defender = null,
        bool killing_blow = false)
    {
        // Throttle dense simultaneous impacts (always allow killing blows through)
        if (!killing_blow && Time.unscaledTime - last_hit_sfx_time < MIN_HIT_SFX_GAP) return;
        var cam = Camera.main;
        if (cam != null && (cam.transform.position - position).sqrMagnitude > HIT_MAX_DIST * HIT_MAX_DIST)
            return;
        last_hit_sfx_time = Time.unscaledTime;

        ensure_game_clips();
        weight = Mathf.Clamp(weight, 0.5f, 2f);

        // Heavier hits pitch slightly lower for audible weight
        float weight_pitch = Mathf.Lerp(1.12f, 0.82f, (weight - 0.5f) / 1.5f) * Random.Range(0.95f, 1.05f);

        // 1. Procedural low-end body thud/crack base
        play_one_shot(impact_thud_clip(), position, Mathf.Clamp(0.36f * weight, 0.24f, 0.58f), weight_pitch, 2.2f, HIT_MAX_DIST);

        // 2. Weapon-specific high-frequency bite + existing in-game hit clip
        if (stance == melee_fight.COMBAT_STANCE.SWORD)
        {
            play_one_shot(impact_slice_clip(), position, Mathf.Clamp(0.34f * weight, 0.22f, 0.52f), Random.Range(0.94f, 1.10f), 2.2f, HIT_MAX_DIST);
            if (_game_metal_thud != null)
                play_one_shot(_game_metal_thud, position, 0.26f, Random.Range(1.05f, 1.22f), 2.2f, HIT_MAX_DIST);
        }
        else if (stance == melee_fight.COMBAT_STANCE.AXE)
        {
            play_one_shot(impact_slice_clip(), position, Mathf.Clamp(0.28f * weight, 0.20f, 0.45f), Random.Range(0.76f, 0.90f), 2.2f, HIT_MAX_DIST);
            if (_game_axe_hit != null)
                play_one_shot(_game_axe_hit, position, 0.42f, Random.Range(0.88f, 1.04f), 2.2f, HIT_MAX_DIST);
        }
        else
        {
            if (_game_soft_hit != null)
                play_one_shot(_game_soft_hit, position, Mathf.Clamp(0.38f * weight, 0.24f, 0.55f), weight_pitch, 2.2f, HIT_MAX_DIST);
        }

        // 3. Optional target material/vocalization layer from existing game sounds
        if (defender != null)
        {
            string dn = defender.name.ToLowerInvariant();
            if (dn.Contains("skeleton") && _game_bone_rattle != null)
                play_one_shot(_game_bone_rattle, position, 0.34f, Random.Range(0.92f, 1.12f), 2.0f, HIT_MAX_DIST);
            else if (dn.Contains("zombie") && _game_zombie_injury != null && Random.value < 0.40f)
                play_one_shot(_game_zombie_injury, position, 0.28f, Random.Range(0.92f, 1.08f), 2.0f, HIT_MAX_DIST);
        }

        // 4. Distinct deeper finisher thump on killing blow
        if (killing_blow)
            play_one_shot(impact_finisher_clip(), position, 0.54f, Random.Range(0.94f, 1.04f), 2.5f, HIT_MAX_DIST + 4f);
    }

    public static void play_body_thud(Vector3 position)
    {
        play_one_shot(body_thud_clip(), position, 0.52f, Random.Range(0.92f, 1.08f), 2.5f, HIT_MAX_DIST);
    }

    public static void play_death(Vector3 position, bool is_settler, character dying = null)
    {
        ensure_game_clips();
        if (is_settler)
        {
            play_one_shot(settler_death_clip(), position, 0.58f, Random.Range(0.96f, 1.04f), 3.0f, 26f);
        }
        else
        {
            play_one_shot(impact_finisher_clip(), position, 0.48f, Random.Range(0.85f, 0.98f), 2.5f, HIT_MAX_DIST + 4f);
            if (dying != null)
            {
                string dn = dying.name.ToLowerInvariant();
                if (dn.Contains("skeleton") && _game_bone_rattle != null)
                    play_one_shot(_game_bone_rattle, position, 0.48f, Random.Range(0.78f, 0.92f), 2.5f, HIT_MAX_DIST);
                else if (dn.Contains("zombie") && _game_zombie_injury != null)
                    play_one_shot(_game_zombie_injury, position, 0.44f, Random.Range(0.76f, 0.88f), 2.5f, HIT_MAX_DIST);
            }
        }
    }
}
