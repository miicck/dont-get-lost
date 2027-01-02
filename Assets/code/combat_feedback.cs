using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary> Local-only visual and physical hit feedback for NPC-vs-enemy combat:
/// hit flash, squash & stretch scale punch, clamped knockback, crisp non-star impact VFX,
/// and procedural death collapse. Never touches the player camera or full-screen effects. </summary>
public class combat_feedback : MonoBehaviour
{
    const float FLASH_DURATION = 0.08f;
    const float SQUASH_DURATION = 0.11f;
    const float KNOCKBACK_DURATION = 0.13f;
    const float COLLAPSE_DURATION = 0.58f;
    const int MAX_ACTIVE_SPARKS = 8;

    static int active_spark_count = 0;
    static Material _streak_material;
    static Material _flash_material;
    static Material _debris_material;
    static Texture2D _streak_tex;

    static Texture2D get_streak_texture()
    {
        if (_streak_tex != null) return _streak_tex;

        // Clean soft-edged oval/needle streak (replaces the game's star-shaped spark texture)
        const int W = 32;
        const int H = 32;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < H; ++y)
        {
            float ny = ((float)y / (H - 1)) * 2f - 1f;
            for (int x = 0; x < W; ++x)
            {
                float nx = ((float)x / (W - 1)) * 2f - 1f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float a = Mathf.Clamp01(1f - r);
                a = a * a;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        _streak_tex = tex;
        return _streak_tex;
    }

    static Material streak_material
    {
        get
        {
            if (_streak_material == null)
            {
                var base_mat = Resources.Load<Material>("materials/portal_trail")
                            ?? Resources.Load<Material>("materials/blue_translucent");
                _streak_material = base_mat != null ? new Material(base_mat) : new Material(Shader.Find("Sprites/Default"));
                var tex = get_streak_texture();
                if (_streak_material.HasProperty("_UnlitColorMap")) _streak_material.SetTexture("_UnlitColorMap", tex);
                if (_streak_material.HasProperty("_BaseColorMap")) _streak_material.SetTexture("_BaseColorMap", tex);
                if (_streak_material.HasProperty("_MainTex")) _streak_material.SetTexture("_MainTex", tex);
                if (_streak_material.HasProperty("_ZWrite")) _streak_material.SetFloat("_ZWrite", 0f);
                if (_streak_material.HasProperty("_TransparentZWrite")) _streak_material.SetFloat("_TransparentZWrite", 0f);
                Color c = new Color(1f, 0.94f, 0.78f, 0.92f);
                _streak_material.color = c;
                if (_streak_material.HasProperty("_UnlitColor")) _streak_material.SetColor("_UnlitColor", c);
                if (_streak_material.HasProperty("_BaseColor")) _streak_material.SetColor("_BaseColor", c);
            }
            return _streak_material;
        }
    }

    static Material flash_material
    {
        get
        {
            if (_flash_material == null)
            {
                var base_mat = Resources.Load<Material>("materials/green");
                _flash_material = base_mat != null ? new Material(base_mat) : new Material(Shader.Find("Sprites/Default"));
                Color c = new Color(1f, 0.96f, 0.85f, 1f);
                _flash_material.color = c;
                if (_flash_material.HasProperty("_UnlitColor")) _flash_material.SetColor("_UnlitColor", c);
                if (_flash_material.HasProperty("_BaseColor")) _flash_material.SetColor("_BaseColor", c);
            }
            return _flash_material;
        }
    }

    static Material debris_material
    {
        get
        {
            if (_debris_material == null)
            {
                var base_mat = Resources.Load<Material>("materials/green");
                _debris_material = base_mat != null ? new Material(base_mat) : new Material(Shader.Find("Sprites/Default"));
                Color c = new Color(1f, 0.82f, 0.38f, 1f);
                _debris_material.color = c;
                if (_debris_material.HasProperty("_UnlitColor")) _debris_material.SetColor("_UnlitColor", c);
                if (_debris_material.HasProperty("_BaseColor")) _debris_material.SetColor("_BaseColor", c);
            }
            return _debris_material;
        }
    }

    // Flash state (uses MaterialPropertyBlock so we never leak Material instances)
    float flash_timer = 0f;
    float flash_duration = FLASH_DURATION;
    Color flash_color = Color.white;
    Renderer[] cached_renderers;
    MaterialPropertyBlock mpb;

    // Squash & stretch state
    float squash_timer = 0f;
    float squash_strength = 0.18f;
    Transform scale_target;
    Vector3 base_scale;
    bool has_base_scale = false;

    // Knockback state
    float knockback_timer = 0f;
    Vector3 knockback_velocity = Vector3.zero;

    // Procedural death collapse animation state
    public bool is_dying { get; private set; } = false;
    public bool death_complete { get; private set; } = false;
    float collapse_age = 0f;
    bool collapse_thud_played = false;
    Vector3 collapse_start_pos;
    Quaternion collapse_start_rot;
    Vector3 collapse_fall_dir;
    Vector3 collapse_fall_axis;
    float collapse_side_roll = 0f;
    float collapse_ground_lift = 0.14f;

    public static combat_feedback get_or_add(character c)
    {
        var fb = c.GetComponent<combat_feedback>();
        if (fb == null) fb = c.gameObject.AddComponent<combat_feedback>();
        return fb;
    }

    void ensure_renderers()
    {
        if (cached_renderers == null || cached_renderers.Length == 0)
            cached_renderers = GetComponentsInChildren<Renderer>();
        if (mpb == null)
            mpb = new MaterialPropertyBlock();
    }

    void ensure_scale_target()
    {
        if (scale_target != null) return;
        var b = GetComponentInChildren<body>();
        scale_target = b != null ? b.transform : transform;
        base_scale = scale_target.localScale;
        has_base_scale = true;
    }

    /// <summary> Triggers target hit reaction: flash, squash & stretch, and knockback. </summary>
    public void play_hit_reaction(Vector3 hit_direction, float weight = 1f)
    {
        weight = Mathf.Clamp(weight, 0.5f, 2f);

        // 1. Damage flash
        trigger_flash(new Color(1f, 0.85f, 0.75f, 1f), FLASH_DURATION * Mathf.Lerp(0.85f, 1.3f, (weight - 0.5f) / 1.5f));

        // 2. Squash & stretch scale punch
        ensure_scale_target();
        squash_strength = 0.14f * weight;
        squash_timer = SQUASH_DURATION;

        // 3. Clamped horizontal knockback away from attacker
        Vector3 dir = hit_direction;
        dir.y = 0f;
        if (dir.sqrMagnitude > 1e-4f)
        {
            dir.Normalize();
            float speed = 2.6f * weight;
            knockback_velocity = dir * speed;
            knockback_timer = KNOCKBACK_DURATION;
        }
    }

    /// <summary> Plays a procedural death collapse: knees buckle, body staggers back from the
    /// killing blow, topples onto the ground with a dust puff + thud, and settles. </summary>
    public void play_death_collapse(Vector3 hit_direction, bool is_settler = false, character dying = null)
    {
        if (is_dying) return;
        is_dying = true;
        death_complete = false;
        collapse_age = 0f;
        collapse_thud_played = false;
        knockback_timer = 0f;

        // Disable procedural locomotion scripts so limbs don't fight the collapse
        foreach (var l in GetComponentsInChildren<leg>()) l.enabled = false;
        foreach (var a in GetComponentsInChildren<arm>()) a.enabled = false;
        foreach (var b in GetComponentsInChildren<body>()) b.enabled = false;
        weapon_trail.clear_on(dying);

        collapse_start_pos = transform.position;
        collapse_start_rot = transform.rotation;

        Vector3 dir = hit_direction;
        dir.y = 0f;
        collapse_fall_dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : -transform.forward;
        collapse_fall_axis = Vector3.Cross(Vector3.up, collapse_fall_dir).normalized;
        collapse_side_roll = Random.Range(-16f, 16f);
        collapse_ground_lift = 0.14f;

        trigger_flash(is_settler ? new Color(1f, 0.35f, 0.3f, 1f) : new Color(1f, 0.9f, 0.7f, 1f), 0.16f);
        combat_audio.play_death(transform.position + Vector3.up * 0.8f, is_settler, dying);
    }

    /// <summary> Brief bright flash on attacker's weapon or body at contact. </summary>
    public void trigger_flash(Color color, float duration = FLASH_DURATION)
    {
        ensure_renderers();
        flash_color = color;
        flash_duration = Mathf.Max(duration, 0.02f);
        flash_timer = flash_duration;
        apply_flash(1f);
    }

    void apply_flash(float intensity)
    {
        if (cached_renderers == null) return;
        // Keep emissive subtle in HDRP so hits read cleanly without blinding bloom
        Color emissive = flash_color * (intensity * 0.45f);

        foreach (var r in cached_renderers)
        {
            if (r == null) continue;
            if (intensity <= 0f)
            {
                r.SetPropertyBlock(null);
            }
            else
            {
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_EmissiveColor", emissive);
                mpb.SetColor("_EmissionColor", emissive);
                r.SetPropertyBlock(mpb);
            }
        }
    }

    /// <summary> Spawns crisp non-star impact VFX at the exact contact point:
    /// velocity-stretched directional hit streaks, a snappy slash-line contact flash,
    /// and a few tiny low-poly hit flecks. </summary>
    public static void spawn_impact_sparks(Vector3 contact_point, Vector3 hit_direction, float weight = 1f)
    {
        if (active_spark_count >= MAX_ACTIVE_SPARKS) return;

        Vector3 dir = hit_direction.sqrMagnitude > 1e-4f ? hit_direction.normalized : Vector3.forward;
        var go = new GameObject("impact_vfx");
        go.transform.position = contact_point;
        go.transform.forward = dir;

        // 1. Velocity-stretched directional impact streaks (clean needles, not star sprites)
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.duration = 0.18f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.09f, 0.19f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3.2f * weight, 6.4f * weight);
        main.startSize = new ParticleSystem.MinMaxCurve(0.032f * weight, 0.058f * weight);
        main.startColor = weight >= 1.3f ? new Color(1f, 0.86f, 0.45f, 1f) : new Color(1f, 0.96f, 0.84f, 1f);
        main.gravityModifier = 0.45f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 18;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        int burst_count = Mathf.Clamp(Mathf.RoundToInt(7 * weight), 5, 14);
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, (short)burst_count) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 42f;
        shape.radius = 0.03f;

        var size_ol = ps.sizeOverLifetime;
        size_ol.enabled = true;
        size_ol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        var ren = go.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.Stretch;
        ren.velocityScale = 0.055f;
        ren.lengthScale = 2.4f;
        ren.material = streak_material;

        // 2. Snappy geometric slash-cross flash right on the contact point (0.10s)
        var slash_root = new GameObject("contact_slash_flash");
        slash_root.transform.SetParent(go.transform, false);
        slash_root.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-35f, 35f));

        var bar_main = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(bar_main.GetComponent<Collider>());
        bar_main.transform.SetParent(slash_root.transform, false);
        bar_main.GetComponent<Renderer>().sharedMaterial = flash_material;

        var bar_cross = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(bar_cross.GetComponent<Collider>());
        bar_cross.transform.SetParent(slash_root.transform, false);
        bar_cross.transform.localRotation = Quaternion.Euler(0f, 0f, 75f);
        bar_cross.GetComponent<Renderer>().sharedMaterial = flash_material;

        // 3. A few tiny tumbling low-poly hit chips inheriting knockback velocity (matches low-poly art style)
        int chip_count = Mathf.Clamp(Mathf.RoundToInt(3 * weight), 2, 5);
        Transform[] chips = new Transform[chip_count];
        Vector3[] chip_vels = new Vector3[chip_count];
        for (int i = 0; i < chip_count; ++i)
        {
            var chip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(chip.GetComponent<Collider>());
            chip.transform.SetParent(go.transform, false);
            chip.transform.localScale = Vector3.one * Random.Range(0.022f, 0.040f) * Mathf.Clamp(weight, 0.8f, 1.3f);
            chip.transform.rotation = Random.rotation;
            chip.GetComponent<Renderer>().sharedMaterial = debris_material;
            chips[i] = chip.transform;
            Vector3 spread = (dir + Random.insideUnitSphere * 0.65f).normalized;
            chip_vels[i] = spread * Random.Range(2.2f, 4.6f) * weight + Vector3.up * Random.Range(0.8f, 2.0f);
        }

        active_spark_count++;
        var tracker = go.AddComponent<spark_lifetime_tracker>();
        tracker.init(bar_main.transform, bar_cross.transform, chips, chip_vels, weight);
        ps.Play();
    }

    /// <summary> Spawns a compact low-poly ground dust puff when a defeated fighter hits the floor. </summary>
    public static void spawn_ground_dust(Vector3 ground_pos)
    {
        if (active_spark_count >= MAX_ACTIVE_SPARKS) return;

        var go = new GameObject("death_dust");
        go.transform.position = ground_pos + Vector3.up * 0.08f;

        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.duration = 0.35f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.22f);
        main.startColor = new Color(0.72f, 0.68f, 0.58f, 0.55f);
        main.gravityModifier = 0.15f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 14;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 10) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.28f;
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var size_ol = ps.sizeOverLifetime;
        size_ol.enabled = true;
        size_ol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        var ren = go.GetComponent<ParticleSystemRenderer>();
        ren.material = streak_material;

        active_spark_count++;
        go.AddComponent<dust_lifetime_tracker>();
        ps.Play();
    }

    class dust_lifetime_tracker : MonoBehaviour
    {
        float age = 0f;
        void Update() { age += Time.deltaTime; if (age > 0.65f) Destroy(gameObject); }
        void OnDestroy() { active_spark_count = Mathf.Max(0, active_spark_count - 1); }
    }

    class spark_lifetime_tracker : MonoBehaviour
    {
        float age = 0f;
        float weight = 1f;
        Transform bar_main;
        Transform bar_cross;
        Transform[] chips;
        Vector3[] chip_vels;

        public void init(Transform main_b, Transform cross_b, Transform[] ch, Vector3[] vels, float w)
        {
            bar_main = main_b;
            bar_cross = cross_b;
            chips = ch;
            chip_vels = vels;
            weight = w;
            update_visuals(0f);
        }

        void update_visuals(float dt)
        {
            // Contact slash cross expands rapidly and thins to zero over 0.11s
            float flash_u = Mathf.Clamp01(age / 0.11f);
            if (bar_main != null && bar_cross != null)
            {
                if (flash_u >= 1f)
                {
                    bar_main.gameObject.SetActive(false);
                    bar_cross.gameObject.SetActive(false);
                }
                else
                {
                    float length = Mathf.Lerp(0.14f, 0.44f, 1f - (1f - flash_u) * (1f - flash_u)) * weight;
                    float thick = Mathf.Lerp(0.036f, 0.002f, flash_u) * Mathf.Clamp(weight, 0.8f, 1.3f);
                    bar_main.localScale = new Vector3(length, thick, thick);
                    bar_cross.localScale = new Vector3(length * 0.55f, thick * 0.85f, thick * 0.85f);
                }
            }

            // Low-poly chips fly outward with gravity and shrink away over 0.28s
            if (chips != null)
            {
                float chip_u = Mathf.Clamp01(age / 0.28f);
                float shrink = Mathf.Clamp01(1f - chip_u * chip_u);
                for (int i = 0; i < chips.Length; ++i)
                {
                    if (chips[i] == null) continue;
                    chip_vels[i] += Vector3.down * (9.8f * dt);
                    chips[i].position += chip_vels[i] * dt;
                    chips[i].Rotate(380f * dt, 520f * dt, 240f * dt);
                    if (chip_u > 0.55f)
                        chips[i].localScale = Vector3.one * (0.03f * shrink);
                }
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            update_visuals(dt);
            if (age > 0.40f) Destroy(gameObject);
        }

        void OnDestroy()
        {
            active_spark_count = Mathf.Max(0, active_spark_count - 1);
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;

        // 1. Update flash decay
        if (flash_timer > 0f)
        {
            flash_timer -= dt;
            if (flash_timer <= 0f)
                apply_flash(0f);
            else
                apply_flash(flash_timer / flash_duration);
        }

        // 2. Update squash & stretch recovery
        if (squash_timer > 0f && has_base_scale && scale_target != null)
        {
            squash_timer -= dt;
            if (squash_timer <= 0f)
            {
                scale_target.localScale = base_scale;
            }
            else
            {
                float t = squash_timer / SQUASH_DURATION;
                float punch = Mathf.Sin(t * Mathf.PI) * squash_strength;
                scale_target.localScale = new Vector3(
                    base_scale.x * (1f + punch * 0.7f),
                    base_scale.y * (1f - punch),
                    base_scale.z * (1f + punch * 0.7f)
                );
            }
        }

        // 3. Update clamped knockback (wall-checked so NPCs don't clip through structures)
        if (knockback_timer > 0f)
        {
            knockback_timer -= dt;
            float decay = Mathf.Clamp01(knockback_timer / KNOCKBACK_DURATION);
            Vector3 step = knockback_velocity * decay * dt;
            if (step.sqrMagnitude > 1e-6f)
            {
                Vector3 origin = transform.position + Vector3.up * 0.6f;
                if (!Physics.Raycast(origin, step.normalized, step.magnitude + 0.35f))
                    transform.position += step;
                else
                    knockback_timer = 0f;
            }
        }

        // 4. Procedural death collapse update (stagger -> gravity topple -> ground thud & bounce settle)
        if (is_dying && !death_complete)
        {
            collapse_age += dt;
            float u = Mathf.Clamp01(collapse_age / COLLAPSE_DURATION);

            float tilt_deg;
            float slide_dist;
            float y_offset;

            if (u < 0.22f)
            {
                // Stage 1: Initial stagger & knee buckle
                float s = u / 0.22f;
                tilt_deg = Mathf.Lerp(0f, 14f, s * s);
                slide_dist = Mathf.Lerp(0f, 0.22f, s);
                y_offset = Mathf.Lerp(0f, -0.06f, s);
            }
            else if (u < 0.78f)
            {
                // Stage 2: Accelerating gravity topple onto the ground
                float s = (u - 0.22f) / 0.56f;
                float g = Mathf.Pow(s, 1.9f);
                tilt_deg = Mathf.Lerp(14f, 90f, g);
                slide_dist = Mathf.Lerp(0.22f, 0.45f, s);
                y_offset = Mathf.Lerp(-0.06f, collapse_ground_lift, g);
            }
            else
            {
                // Stage 3: Ground hit thud + dust puff + subtle settle bounce
                if (!collapse_thud_played)
                {
                    collapse_thud_played = true;
                    Vector3 impact_pos = collapse_start_pos + collapse_fall_dir * 0.85f;
                    combat_audio.play_body_thud(impact_pos);
                    spawn_ground_dust(impact_pos);
                }
                float s = (u - 0.78f) / 0.22f;
                float bounce = Mathf.Sin(s * Mathf.PI) * 5.5f * (1f - s);
                tilt_deg = 90f - bounce;
                slide_dist = 0.45f + 0.04f * s;
                y_offset = collapse_ground_lift + bounce * 0.006f;
            }

            Quaternion tip_rot = Quaternion.AngleAxis(tilt_deg, collapse_fall_axis);
            Quaternion side_rot = Quaternion.AngleAxis(collapse_side_roll * Mathf.Clamp01(u / 0.78f), collapse_fall_dir);
            transform.rotation = side_rot * tip_rot * collapse_start_rot;

            Vector3 desired_pos = collapse_start_pos + collapse_fall_dir * slide_dist + Vector3.up * y_offset;
            Vector3 move = desired_pos - transform.position;
            if (move.sqrMagnitude > 1e-6f && !Physics.Raycast(transform.position + Vector3.up * 0.5f, move.normalized, move.magnitude + 0.2f))
                transform.position = desired_pos;

            if (u >= 1f)
                death_complete = true;
        }
    }

    void OnDestroy()
    {
        if (has_base_scale && scale_target != null)
            scale_target.localScale = base_scale;
        apply_flash(0f);
    }
}
