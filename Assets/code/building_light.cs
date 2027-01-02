using System.Collections.Generic;
using UnityEngine;

/// <summary> Placeable torch / lantern building object powered by <see cref="light_manager"/>.
/// Uses zero per-object Unity Light components (all real HDRP lights are pooled, 1-to-1 sticky,
/// density/distance-adaptive, and daytime-culled by light_manager).
/// Standing torches use 3-tier visual LOD:
///   - Close (&lt;=20m, top 20): real flame particles only
///   - Medium (20m..55m): stylized low-poly glowing flame shape (0 particle cost)
///   - Far (&gt;55m): compact glowing ember ball (0 particle cost) </summary>
public class building_light : building_material
{
    public enum LIGHT_STYLE
    {
        STANDING_TORCH,
        LANTERN
    }

    public enum VISUAL_LOD
    {
        CLOSE_PARTICLES = 0,
        MED_FLAME_SHAPE = 1,
        FAR_EMBER_BALL = 2
    }

    [System.Serializable]
    public class torch_mesh_params
    {
        [Range(0.70f, 1.70f)] public float stick_height = 1.15f;
        [Range(0.025f, 0.09f)] public float stick_bot_radius = 0.045f;
        [Range(0.025f, 0.09f)] public float stick_top_radius = 0.052f;
        [Range(0.04f, 0.12f)] public float wrap_radius = 0.072f;
        [Range(0.04f, 0.18f)] public float wrap_height = 0.09f;
        [Range(0.04f, 0.13f)] public float head_radius = 0.082f;
        [Range(0.06f, 0.22f)] public float head_height = 0.13f;
        [Range(0.04f, 0.14f)] public float flame_radius = 0.075f;
        [Range(0.10f, 0.35f)] public float flame_height = 0.24f;
        [Range(0.04f, 0.18f)] public float far_ball_radius = 0.095f;
        [Range(0.50f, 12.0f)] public float emission_strength = 4.5f;
        [Range(0.00f, 1.00f)] public float emission_r = 1.00f;
        [Range(0.00f, 1.00f)] public float emission_g = 0.50f;
        [Range(0.00f, 1.00f)] public float emission_b = 0.12f;
    }

    [System.Serializable]
    public class lantern_mesh_params
    {
        [Range(0.08f, 0.22f)] public float base_radius = 0.145f;
        [Range(0.02f, 0.10f)] public float base_height = 0.042f;
        [Range(0.18f, 0.45f)] public float body_height = 0.270f;
        [Range(0.07f, 0.18f)] public float cage_radius = 0.125f;
        [Range(0.01f, 0.035f)] public float strut_thick = 0.018f;
        [Range(0.05f, 0.20f)] public float roof_height = 0.101f;
        [Range(0.00f, 0.06f)] public float roof_overhang = 0.027f;
        [Range(0.03f, 0.10f)] public float cap_radius = 0.055f;
        [Range(0.03f, 0.10f)] public float ring_radius = 0.055f;
        [Range(0.04f, 0.14f)] public float glass_radius = 0.083f;
        [Range(0.12f, 0.36f)] public float glass_height = 0.266f;
        [Range(0.20f, 6.00f)] public float emission_strength = 0.871f;
        [Range(0.00f, 1.00f)] public float emission_r = 1.000f;
        [Range(0.00f, 1.00f)] public float emission_g = 0.760f;
        [Range(0.00f, 1.00f)] public float emission_b = 0.360f;
    }

    public static readonly torch_mesh_params DEFAULT_TORCH_PARAMS = new torch_mesh_params();
    public static readonly lantern_mesh_params DEFAULT_LANTERN_PARAMS = new lantern_mesh_params();

    public LIGHT_STYLE style = LIGHT_STYLE.STANDING_TORCH;
    public Vector3 light_local_offset = new Vector3(0f, 1.48f, 0f);
    public Color light_color = new Color(1.0f, 0.68f, 0.42f);
    public float light_intensity = 16.0f;
    public float light_range = 11.0f;
    public float flicker_amount = 0.08f;
    public bool always_lit_in_daytime = false;

    [System.NonSerialized] public float effective_intensity;
    [System.NonSerialized] public float effective_range;

    static Material shared_torch_emissive_mat;
    static Material shared_torch_flame_mat;
    static Texture2D shared_flame_gradient_tex;
    static Material shared_lantern_emissive_mat;
    static Mesh shared_torch_body_mesh;
    static Mesh shared_torch_med_flame_mesh;
    static Mesh shared_torch_far_ball_mesh;
    static Material[] shared_torch_body_mats;
    static Mesh shared_lantern_body_mesh;
    static Mesh shared_lantern_core_mesh;
    static Material[] shared_lantern_body_mats;

    networked_variables.net_bool net_lit;
    bool visuals_built = false;
    bool started_in_world = false;
    MeshFilter emissive_filter;
    Renderer emissive_renderer;
    Material emissive_mat_lit;
    Material emissive_mat_unlit;
    MaterialPropertyBlock flame_mpb;
    ParticleSystem flame_particles;
    ParticleSystem[] all_flame_ps;
    float[] base_emission_rates;
    bool particles_running = false;
    bool last_visual_lit = true;
    VISUAL_LOD last_lod = VISUAL_LOD.MED_FLAME_SHAPE;
    float last_blend_t = -1f;

    public bool is_currently_lit => net_lit == null || net_lit.value;

    public Vector3 world_light_position() => transform.TransformPoint(light_local_offset);

    public override void on_init_network_variables()
    {
        base.on_init_network_variables();
        net_lit = new networked_variables.net_bool(default_value: true);
        net_lit.on_change = () =>
        {
            if (net_lit.value)
            {
                compute_immediate_lod(out var lod, out float bt);
                apply_visual_state(true, lod, bt);
            }
            else
            {
                apply_visual_state(false, last_lod, 0f);
            }
            light_manager.mark_density_dirty();
        };
    }

    public override void on_first_create()
    {
        base.on_first_create();
        if (net_lit != null) net_lit.value = true;
    }

    void Awake()
    {
        // Build procedural meshes in Awake() so blueprint placement ghosts (which disable this component
        // immediately after Instantiate) already have MeshRenderers for blueprint.Start() to turn blue!
        ensure_visuals();
    }

    void Start()
    {
        effective_intensity = light_intensity;
        effective_range = light_range;
        ensure_visuals();
        // Client-side copies (equipped hotbar items, blueprints, logistics items) manage their own
        // renderer visibility via item.on_equip() / blueprint.Start() — never re-enable renderers here!
        if (is_client_side) return;

        ensure_flame_particles();

        bool lit_now = is_currently_lit;
        if (lit_now)
        {
            compute_immediate_lod(out var lod, out float bt);
            apply_visual_state(true, lod, bt);
        }
        else
        {
            apply_visual_state(false, VISUAL_LOD.MED_FLAME_SHAPE, 0f);
        }

        started_in_world = true;
        light_manager.register(this);
    }

    void compute_immediate_lod(out VISUAL_LOD lod, out float blend_t)
    {
        float d = Vector3.Distance(world_light_position(), light_manager.viewer_position());
        if (style == LIGHT_STYLE.LANTERN)
        {
            lod = VISUAL_LOD.MED_FLAME_SHAPE;
            blend_t = Mathf.InverseLerp(15f, 80f, d);
            return;
        }
        if (d <= light_manager.PARTICLE_LOD_DIST)
        {
            lod = VISUAL_LOD.CLOSE_PARTICLES;
            blend_t = Mathf.InverseLerp(light_manager.PARTICLE_FULL_DIST, light_manager.PARTICLE_LOD_DIST, d);
        }
        else if (d <= light_manager.MED_FLAME_LOD_DIST)
        {
            lod = VISUAL_LOD.MED_FLAME_SHAPE;
            blend_t = 0f;
        }
        else
        {
            lod = VISUAL_LOD.FAR_EMBER_BALL;
            blend_t = 0f;
        }
    }

    void OnEnable()
    {
        if (started_in_world && !is_client_side)
            light_manager.register(this);
    }

    void OnDisable()
    {
        light_manager.unregister(this);
    }

    public override void on_forget(bool deleted)
    {
        light_manager.unregister(this);
        base.on_forget(deleted);
    }

    void OnDestroy()
    {
        light_manager.unregister(this);
    }

    /// <summary> Called by <see cref="light_manager"/> to switch 3-tier visual LOD
    /// (<=10m: full flame particles | 10-25m: particle count fades down + flame mesh alpha fades in |
    /// 25-30m: flame mesh only | >30m: small ember ball). </summary>
    public void set_lod_visuals(bool lit, VISUAL_LOD lod, float blend_t = 0f)
    {
        if (is_client_side) return;
        if (lit == last_visual_lit && lod == last_lod && Mathf.Abs(blend_t - last_blend_t) < 0.025f)
            return;
        apply_visual_state(lit, lod, blend_t);
    }

    void apply_visual_state(bool lit, VISUAL_LOD lod, float blend_t = 0f)
    {
        last_visual_lit = lit;
        last_lod = lod;
        last_blend_t = blend_t;

        if (style == LIGHT_STYLE.STANDING_TORCH)
        {
            bool want_particles = lit && lod == VISUAL_LOD.CLOSE_PARTICLES && flame_particles != null;
            float bt = Mathf.Clamp01(blend_t);
            bool in_crossfade = want_particles && bt > 0.02f;

            if (emissive_renderer != null)
            {
                if (!lit || (want_particles && !in_crossfade))
                {
                    emissive_renderer.enabled = false;
                }
                else
                {
                    emissive_renderer.enabled = true;
                    emissive_renderer.sharedMaterial = emissive_mat_lit;
                    if (emissive_filter != null)
                    {
                        emissive_filter.sharedMesh = lod == VISUAL_LOD.FAR_EMBER_BALL
                            ? shared_torch_far_ball_mesh
                            : shared_torch_med_flame_mesh;
                    }
                    // Full size always — fade opacity cleanly from 0 -> 1 across 10m -> 25m
                    float alpha = in_crossfade ? Mathf.SmoothStep(0f, 1f, bt) : 1f;
                    apply_flame_alpha(emissive_renderer, ref flame_mpb, alpha, DEFAULT_TORCH_PARAMS);
                }
            }

            // Reduce particle emission rate (count) from 100% at 10m -> 0% at 25m (keep full flame size!)
            if (all_flame_ps != null && want_particles)
                set_particle_rate_scale(all_flame_ps, base_emission_rates, 1f - bt);

            if (flame_particles != null && want_particles != particles_running)
            {
                particles_running = want_particles;
                if (want_particles)
                {
                    if (!flame_particles.gameObject.activeSelf)
                        flame_particles.gameObject.SetActive(true);
                    flame_particles.Play(true);
                }
                else if (!lit)
                {
                    flame_particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    flame_particles.gameObject.SetActive(false);
                }
                else
                {
                    // Soft burn-out so existing sparks fade naturally when switching to Medium LOD
                    flame_particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }
        else // LANTERN
        {
            if (emissive_renderer != null)
            {
                emissive_renderer.enabled = true;
                emissive_renderer.sharedMaterial = lit ? emissive_mat_lit : emissive_mat_unlit;
                if (lit)
                {
                    // blend_t carries distance factor (0 = close <=15m, 1 = far >=80m) so distant lanterns soften gently
                    apply_lantern_glow(emissive_renderer, ref flame_mpb, 1f - Mathf.Clamp01(blend_t) * 0.65f, DEFAULT_LANTERN_PARAMS);
                }
            }
        }
    }

    public static void apply_lantern_glow(Renderer r, ref MaterialPropertyBlock mpb, float strength_scale, lantern_mesh_params p)
    {
        if (r == null) return;
        if (mpb == null) mpb = new MaterialPropertyBlock();
        var lp = p ?? DEFAULT_LANTERN_PARAMS;
        float str = lp.emission_strength * Mathf.Clamp01(strength_scale);
        Color col = new Color(lp.emission_r, lp.emission_g, lp.emission_b, 1f);
        Color hdr = new Color(col.r * str, col.g * str, col.b * str, 1f);
        r.GetPropertyBlock(mpb);
        mpb.SetColor("_BaseColor", col);
        mpb.SetColor("_EmissiveColor", hdr);
        mpb.SetColor("_EmissiveColorLDR", col);
        r.SetPropertyBlock(mpb);
    }

    public static void capture_particle_rates(GameObject root, out ParticleSystem[] systems, out float[] rates)
    {
        systems = root.GetComponentsInChildren<ParticleSystem>(true);
        rates = new float[systems.Length];
        for (int i = 0; i < systems.Length; ++i)
            rates[i] = systems[i].emission.rateOverTimeMultiplier;
    }

    public static void set_particle_rate_scale(ParticleSystem[] systems, float[] base_rates, float scale)
    {
        if (systems == null || base_rates == null) return;
        float s = Mathf.Clamp01(scale);
        for (int i = 0; i < systems.Length; ++i)
        {
            if (systems[i] == null) continue;
            var em = systems[i].emission;
            em.rateOverTimeMultiplier = base_rates[i] * s;
        }
    }

    public static void apply_flame_alpha(Renderer r, ref MaterialPropertyBlock mpb, float alpha, torch_mesh_params p)
    {
        if (r == null) return;
        if (mpb == null) mpb = new MaterialPropertyBlock();
        float a = Mathf.Clamp01(alpha);
        // Slightly translucent even at full LOD (max ~0.78) so the flame feels airy like real fire
        float a_vis = a * a * 0.78f;
        float boost = Mathf.Lerp(0.8f, 1.8f, Mathf.InverseLerp(0.5f, 12f, p != null ? p.emission_strength : DEFAULT_TORCH_PARAMS.emission_strength));
        float rgb = a_vis * boost;
        r.GetPropertyBlock(mpb);
        mpb.SetColor("_UnlitColor", new Color(rgb, rgb, rgb, a_vis));
        mpb.SetColor("_BaseColor", new Color(rgb, rgb, rgb, a_vis));
        mpb.SetColor("_EmissiveColor", Color.black);
        r.SetPropertyBlock(mpb);
    }

    void ensure_visuals()
    {
        if (visuals_built) return;
        visuals_built = true;

        // If the prefab already has child renderers (e.g. a custom FBX mesh), use them;
        // otherwise build clean faceted low-poly visuals matching the game's art style.
        if (GetComponentInChildren<MeshRenderer>() != null)
            return;

        load_default_materials(out Material wood_mat, out Material wrap_mat, out Material metal_mat, out Material charred_mat, out Material unlit_mat);
        emissive_mat_lit = style == LIGHT_STYLE.STANDING_TORCH
            ? get_shared_flame_gradient_material()
            : get_shared_emissive_material(style);
        emissive_mat_unlit = unlit_mat;

        ensure_shared_meshes(wood_mat, wrap_mat, metal_mat, charred_mat);

        var visuals = new GameObject("visuals").transform;
        visuals.SetParent(transform, false);
        visuals.gameObject.layer = gameObject.layer;

        if (style == LIGHT_STYLE.STANDING_TORCH)
        {
            add_mesh_part(visuals, "body", shared_torch_body_mesh, shared_torch_body_mats, Vector3.zero, Vector3.one, true);

            float head_top_y = torch_head_top_y(DEFAULT_TORCH_PARAMS);
            var core_go = add_mesh_part(visuals, "flame_lod_core", shared_torch_med_flame_mesh, new[] { emissive_mat_lit },
                new Vector3(0f, head_top_y, 0f), Vector3.one, false);
            emissive_filter = core_go.GetComponent<MeshFilter>();
            emissive_renderer = core_go.GetComponent<MeshRenderer>();
        }
        else // LANTERN
        {
            add_mesh_part(visuals, "body", shared_lantern_body_mesh, shared_lantern_body_mats, Vector3.zero, Vector3.one, true);

            var glass = add_mesh_part(visuals, "lantern_glow", shared_lantern_core_mesh, new[] { emissive_mat_lit },
                Vector3.zero, Vector3.one, false);
            emissive_filter = glass.GetComponent<MeshFilter>();
            emissive_renderer = glass.GetComponent<MeshRenderer>();
        }
    }

    void ensure_flame_particles()
    {
        if (style != LIGHT_STYLE.STANDING_TORCH || flame_particles != null) return;
        var visuals = transform.Find("visuals") ?? transform;
        var fire_prefab = Resources.Load<GameObject>("particle_systems/furnace_fire");
        if (fire_prefab == null) return;

        var fgo = Instantiate(fire_prefab, visuals);
        fgo.name = "torch_flame";
        float head_top_y = torch_head_top_y(DEFAULT_TORCH_PARAMS);
        fgo.transform.localPosition = new Vector3(0f, head_top_y - 0.01f, 0f);
        fgo.transform.localScale = Vector3.one * 0.28f;
        capture_particle_rates(fgo, out all_flame_ps, out base_emission_rates);
        flame_particles = fgo.GetComponentInChildren<ParticleSystem>();
        if (flame_particles != null)
        {
            particles_running = false;
            flame_particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            fgo.SetActive(false);
        }
    }

    //##################################//
    // PROCEDURAL LOW-POLY MESH BUILDER //
    //##################################//

    public static void load_default_materials(out Material wood_mat, out Material wrap_mat, out Material metal_mat, out Material charred_mat, out Material unlit_mat)
    {
        wood_mat = Resources.Load<Material>("materials/standard_shader/wood")
                ?? Resources.Load<Material>("materials/standard_shader/wood_darker");
        wrap_mat = Resources.Load<Material>("materials/standard_shader/leather")
                ?? Resources.Load<Material>("materials/standard_shader/string")
                ?? wood_mat;
        metal_mat = Resources.Load<Material>("materials/standard_shader/black_metal")
                 ?? Resources.Load<Material>("materials/standard_shader/metal");
        charred_mat = Resources.Load<Material>("materials/standard_shader/charred") ?? wood_mat;
        unlit_mat = Resources.Load<Material>("materials/standard_shader/glass") ?? charred_mat;
    }

    static void ensure_shared_meshes(Material wood_mat, Material wrap_mat, Material metal_mat, Material charred_mat)
    {
        if (shared_torch_body_mesh == null)
        {
            build_torch_meshes(DEFAULT_TORCH_PARAMS, out shared_torch_body_mesh, out shared_torch_med_flame_mesh, out shared_torch_far_ball_mesh);
            shared_torch_body_mats = new[] { wood_mat, wrap_mat, charred_mat };
        }
        if (shared_lantern_body_mesh == null)
        {
            build_lantern_meshes(DEFAULT_LANTERN_PARAMS, out shared_lantern_body_mesh, out shared_lantern_core_mesh);
            shared_lantern_body_mats = new[] { metal_mat };
        }
    }

    public static float torch_head_top_y(torch_mesh_params p)
    {
        float wrap_y1 = p.stick_height + p.wrap_height * 0.15f;
        return (wrap_y1 - 0.01f) + p.head_height;
    }

    /// <summary> Builds a rugged primitive stick torch (~76 tris body) plus its Medium-LOD stylized
    /// low-poly flame tongue (~40 tris, local y=0 at head top) and Far-LOD compact ember ball (~12 tris). </summary>
    public static void build_torch_meshes(torch_mesh_params p, out Mesh body_mesh, out Mesh med_flame_mesh, out Mesh far_ball_mesh)
    {
        var wood = new poly_builder();
        var wrap = new poly_builder();
        var charred = new poly_builder();

        // 1. Primitive 5-sided slightly organic wooden stick staked straight into the ground
        float mid_y = p.stick_height * 0.52f;
        float mid_r = Mathf.Lerp(p.stick_bot_radius, p.stick_top_radius, 0.45f) * 0.94f;
        wood.add_frustum_offset(5, 0f, mid_y, p.stick_bot_radius, mid_r, Vector3.zero, new Vector3(0.012f, 0f, -0.008f), true, false);
        wood.add_frustum_offset(5, mid_y, p.stick_height, mid_r, p.stick_top_radius, new Vector3(0.012f, 0f, -0.008f), Vector3.zero, false, true);

        // 2. Tied cloth/rope binding collar right under the pitch-soaked torch head
        float wrap_y0 = p.stick_height - p.wrap_height * 0.85f;
        float wrap_y1 = p.stick_height + p.wrap_height * 0.15f;
        wrap.add_frustum(6, wrap_y0, wrap_y1, p.wrap_radius * 0.90f, p.wrap_radius, true, true);

        // 3. Charred pitch-soaked rag head wrapped around top of stick
        float head_y0 = wrap_y1 - 0.01f;
        float head_y1 = head_y0 + p.head_height;
        charred.add_frustum(6, head_y0, head_y0 + p.head_height * 0.65f, p.wrap_radius * 0.96f, p.head_radius, true, false);
        charred.add_frustum(6, head_y0 + p.head_height * 0.65f, head_y1, p.head_radius, p.head_radius * 0.62f, false, true);

        body_mesh = poly_builder.combine_submeshes("standing_torch_stick_lp", wood, wrap, charred);

        // 4. Medium-range LOD: stylized low-poly licking flame tongue (anchored at local y=0 so crossfade scaling stays seated!)
        var med = new poly_builder();
        float flame_y0 = -0.025f;
        med.add_flame_tongue(5, new Vector3(0f, flame_y0, 0f), p.flame_radius, p.flame_height, new Vector3(0.015f, 0f, 0.01f));
        med.add_flame_tongue(4, new Vector3( p.flame_radius * 0.38f, flame_y0 - 0.01f,  0.015f), p.flame_radius * 0.52f, p.flame_height * 0.68f, new Vector3( 0.03f, 0f,  0.01f));
        med.add_flame_tongue(4, new Vector3(-p.flame_radius * 0.34f, flame_y0 - 0.01f, -0.020f), p.flame_radius * 0.48f, p.flame_height * 0.60f, new Vector3(-0.025f, 0f, -0.015f));
        med_flame_mesh = med.to_mesh("standing_torch_med_flame_lp");

        // 5. Far-range LOD: 12-tri glowing flame-colored ball/oval (same gradient & footprint, ~4x fewer tris)
        var far = new poly_builder();
        far.add_ember_ball(6, p.far_ball_radius * 0.95f, p.far_ball_radius);
        far_ball_mesh = far.to_mesh("standing_torch_far_ball_lp");
    }

    /// <summary> Builds a crisp flat-shaded low-poly lantern (~140 tris total):
    /// beveled octagonal iron base, 4 tapered corner struts, sloped pyramidal roof,
    /// chimney cap, hanging ring, and a warm faceted glass core. </summary>
    public static void build_lantern_meshes(lantern_mesh_params p, out Mesh body_mesh, out Mesh core_mesh)
    {
        var metal = new poly_builder();

        // 1. Beveled octagonal base
        metal.add_frustum(8, 0f, p.base_height, p.base_radius, p.base_radius * 0.84f, true, true);

        // 2. Top frame rim & 4 corner struts
        float body_y0 = p.base_height;
        float body_y1 = body_y0 + p.body_height;
        float rim_h = 0.025f;
        metal.add_frustum(8, body_y1 - rim_h, body_y1, p.cage_radius * 0.96f, p.cage_radius * 1.06f, true, true);

        float r_bot = p.cage_radius * 0.86f;
        float r_top = p.cage_radius * 0.94f;
        for (int i = 0; i < 4; ++i)
        {
            float ang = (i * 0.5f + 0.25f) * Mathf.PI;
            Vector3 p0 = new Vector3(Mathf.Cos(ang) * r_bot, body_y0 - 0.005f, Mathf.Sin(ang) * r_bot);
            Vector3 p1 = new Vector3(Mathf.Cos(ang) * r_top, body_y1, Mathf.Sin(ang) * r_top);
            metal.add_strut(p0, p1, p.strut_thick);
        }

        // 3. Sloped octagonal/pyramidal roof + chimney cap
        float roof_y0 = body_y1;
        float roof_y1 = roof_y0 + p.roof_height;
        metal.add_frustum(8, roof_y0, roof_y1, p.cage_radius + p.roof_overhang, p.cap_radius, true, true);

        float cap_y1 = roof_y1 + 0.032f;
        metal.add_frustum(8, roof_y1, cap_y1, p.cap_radius * 1.08f, p.cap_radius * 0.72f, false, true);

        // 4. Stylized diamond hanging ring at top (clean 4-strut loop)
        float ring_cy = cap_y1 + p.ring_radius * 0.85f;
        Vector3 r_b = new Vector3(0f, cap_y1 - 0.005f, 0f);
        Vector3 r_t = new Vector3(0f, cap_y1 + p.ring_radius * 1.7f, 0f);
        Vector3 r_l = new Vector3(-p.ring_radius * 0.85f, ring_cy, 0f);
        Vector3 r_r = new Vector3( p.ring_radius * 0.85f, ring_cy, 0f);
        float ring_t = p.strut_thick * 0.72f;
        metal.add_strut(r_b, r_l, ring_t);
        metal.add_strut(r_l, r_t, ring_t);
        metal.add_strut(r_t, r_r, ring_t);
        metal.add_strut(r_r, r_b, ring_t);

        body_mesh = metal.to_mesh("lantern_body_lp");

        // 5. Faceted glowing glass cylinder inside the iron cage
        var core = new poly_builder();
        float glass_cy = body_y0 + p.body_height * 0.5f;
        float g_y0 = glass_cy - p.glass_height * 0.5f;
        float g_y1 = glass_cy + p.glass_height * 0.5f;
        core.add_frustum(6, g_y0, g_y1, p.glass_radius * 0.92f, p.glass_radius, true, true);
        core_mesh = core.to_mesh("lantern_glass_lp");
    }

    /// <summary> Spawns a live preview of either style under <paramref name="parent"/> for <see cref="prop_viewer"/>. </summary>
    public static Renderer build_preview(LIGHT_STYLE style, object param_obj, Transform parent, bool lit, VISUAL_LOD torch_lod = VISUAL_LOD.MED_FLAME_SHAPE, float blend_t = 0f)
    {
        load_default_materials(out Material wood_mat, out Material wrap_mat, out Material metal_mat, out Material charred_mat, out Material unlit_mat);
        Material em_mat = unlit_mat;

        if (style == LIGHT_STYLE.STANDING_TORCH)
        {
            var tp = param_obj as torch_mesh_params ?? DEFAULT_TORCH_PARAMS;
            build_torch_meshes(tp, out Mesh body_m, out Mesh med_m, out Mesh far_m);
            add_mesh_part(parent, "body", body_m, new[] { wood_mat, wrap_mat, charred_mat }, Vector3.zero, Vector3.one, true);

            float head_top_y = torch_head_top_y(tp);
            float bt = Mathf.Clamp01(blend_t);
            bool want_particles = lit && torch_lod == VISUAL_LOD.CLOSE_PARTICLES;
            bool in_crossfade = want_particles && bt > 0.02f;

            // Always instantiate particle system for standing torch preview so prop_viewer can fade rate live without respawning
            var fire_prefab = Resources.Load<GameObject>("particle_systems/furnace_fire");
            if (fire_prefab != null)
            {
                var fgo = Instantiate(fire_prefab, parent);
                fgo.name = "preview_flame";
                fgo.transform.localPosition = new Vector3(0f, head_top_y - 0.01f, 0f);
                fgo.transform.localScale = Vector3.one * 0.28f;
                if (!want_particles)
                {
                    var ps = fgo.GetComponentInChildren<ParticleSystem>();
                    if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    fgo.SetActive(false);
                }
            }

            // Spawn full-size flame/ball core with transparent red/orange/yellow gradient material
            em_mat = get_shared_flame_gradient_material();
            Mesh core_m = torch_lod == VISUAL_LOD.FAR_EMBER_BALL ? far_m : med_m;
            var core_go = add_mesh_part(parent, "core", core_m, new[] { em_mat },
                new Vector3(0f, head_top_y, 0f), Vector3.one, false);
            var mr = core_go.GetComponent<MeshRenderer>();
            if (!lit || (want_particles && !in_crossfade))
            {
                mr.enabled = false;
            }
            else
            {
                mr.enabled = true;
                MaterialPropertyBlock mpb = null;
                float alpha = in_crossfade ? Mathf.SmoothStep(0f, 1f, bt) : 1f;
                apply_flame_alpha(mr, ref mpb, alpha, tp);
            }
            return mr;
        }
        else
        {
            var lp = param_obj as lantern_mesh_params ?? DEFAULT_LANTERN_PARAMS;
            build_lantern_meshes(lp, out Mesh body_m, out Mesh core_m);
            add_mesh_part(parent, "body", body_m, new[] { metal_mat }, Vector3.zero, Vector3.one, true);
            if (lit)
                em_mat = get_shared_emissive_material(style);
            var core_go = add_mesh_part(parent, "core", core_m, new[] { em_mat }, Vector3.zero, Vector3.one, false);
            var mr = core_go.GetComponent<MeshRenderer>();
            if (lit)
            {
                MaterialPropertyBlock mpb = null;
                apply_lantern_glow(mr, ref mpb, 1f - Mathf.Clamp01(blend_t) * 0.65f, lp);
            }
            return mr;
        }
    }

    static GameObject add_mesh_part(Transform parent, string name, Mesh mesh, Material[] mats, Vector3 pos, Vector3 scale, bool cast_shadows)
    {
        var go = new GameObject(name);
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = mats;
        if (!cast_shadows)
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    /// <summary> Transparent HDRP/Unlit material with a vertical yellow -> orange -> red flame gradient
    /// so the Medium/Far torch flame mesh matches real fire colors and smoothly fades in opacity via MaterialPropertyBlock. </summary>
    public static Material get_shared_flame_gradient_material()
    {
        if (shared_torch_flame_mat != null) return shared_torch_flame_mat;

        if (shared_flame_gradient_tex == null)
        {
            const int H = 32;
            shared_flame_gradient_tex = new Texture2D(1, H, TextureFormat.RGBA32, false)
            {
                name = "torch_flame_gradient_tex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color c_bot = new Color(0.68f, 0.06f, 0.01f, 0.85f); // deep fiery red at base
            Color c_mid = new Color(0.95f, 0.28f, 0.02f, 0.78f); // vivid orange-red lower-mid
            Color c_hi  = new Color(1.00f, 0.62f, 0.08f, 0.70f); // bright orange upper
            Color c_tip = new Color(1.00f, 0.94f, 0.32f, 0.58f); // glowing yellow translucent tip
            for (int y = 0; y < H; ++y)
            {
                float v = y / (float)(H - 1);
                Color c;
                if (v < 0.32f) c = Color.Lerp(c_bot, c_mid, v / 0.32f);
                else if (v < 0.68f) c = Color.Lerp(c_mid, c_hi, (v - 0.32f) / 0.36f);
                else c = Color.Lerp(c_hi, c_tip, (v - 0.68f) / 0.32f);
                shared_flame_gradient_tex.SetPixel(0, y, c);
            }
            shared_flame_gradient_tex.Apply();
        }

        var base_mat = Resources.Load<Material>("materials/red_translucent");
        Material mat = base_mat != null
            ? new Material(base_mat)
            : new Material(Shader.Find("HDRP/Unlit"));
        mat.name = "torch_flame_gradient_runtime";
        if (mat.HasProperty("_UnlitColorMap")) mat.SetTexture("_UnlitColorMap", shared_flame_gradient_tex);
        if (mat.HasProperty("_BaseColorMap")) mat.SetTexture("_BaseColorMap", shared_flame_gradient_tex);
        if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", new Color(1.2f, 1.2f, 1.2f, 1f));
        if (mat.HasProperty("_EmissiveColor")) mat.SetColor("_EmissiveColor", Color.black);
        mat.enableInstancing = true;
        shared_torch_flame_mat = mat;
        return mat;
    }

    public static Material get_shared_emissive_material(LIGHT_STYLE style)
    {
        if (style == LIGHT_STYLE.STANDING_TORCH && shared_torch_emissive_mat != null)
            return shared_torch_emissive_mat;
        if (style == LIGHT_STYLE.LANTERN && shared_lantern_emissive_mat != null)
            return shared_lantern_emissive_mat;

        var base_mat = Resources.Load<Material>("materials/standard_shader/glowing_embers")
                    ?? Resources.Load<Material>("materials/standard_shader/lava");
        Material mat = base_mat != null
            ? new Material(base_mat)
            : new Material(Shader.Find("HDRP/Lit"));

        Color base_col = style == LIGHT_STYLE.LANTERN
            ? new Color(DEFAULT_LANTERN_PARAMS.emission_r, DEFAULT_LANTERN_PARAMS.emission_g, DEFAULT_LANTERN_PARAMS.emission_b, 1f)
            : new Color(DEFAULT_TORCH_PARAMS.emission_r, DEFAULT_TORCH_PARAMS.emission_g, DEFAULT_TORCH_PARAMS.emission_b, 1f);
        float strength = style == LIGHT_STYLE.LANTERN
            ? DEFAULT_LANTERN_PARAMS.emission_strength
            : DEFAULT_TORCH_PARAMS.emission_strength;

        mat.name = style == LIGHT_STYLE.LANTERN ? "lantern_glow_runtime" : "torch_ember_runtime";
        apply_emissive_values(mat, base_col, strength);
        mat.enableInstancing = true;

        if (style == LIGHT_STYLE.STANDING_TORCH) shared_torch_emissive_mat = mat;
        else shared_lantern_emissive_mat = mat;
        return mat;
    }

    static void apply_emissive_values(Material mat, Color color, float strength)
    {
        if (mat == null) return;
        Color hdr_col = new Color(color.r * strength, color.g * strength, color.b * strength, 1f);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_EmissiveColor")) mat.SetColor("_EmissiveColor", hdr_col);
        if (mat.HasProperty("_EmissiveColorLDR")) mat.SetColor("_EmissiveColorLDR", color);
        if (mat.HasProperty("_EmissiveIntensity")) mat.SetFloat("_EmissiveIntensity", strength);
        if (mat.HasProperty("_UseEmissiveIntensity")) mat.SetFloat("_UseEmissiveIntensity", 0f);
    }

    /// <summary> Lightweight flat-shaded low-poly geometry builder (no Unity primitives). </summary>
    class poly_builder
    {
        readonly List<Vector3> verts = new List<Vector3>(128);
        readonly List<Vector2> uvs = new List<Vector2>(128);
        readonly List<int> tris = new List<int>(192);

        void add_tri(Vector3 a, Vector3 b, Vector3 c)
        {
            add_tri_uv(a, b, c, Vector2.zero, Vector2.zero, Vector2.zero);
        }

        void add_tri_uv(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            int i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            uvs.Add(ua); uvs.Add(ub); uvs.Add(uc);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
        }

        void add_quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            add_tri(a, b, c);
            add_tri(a, c, d);
        }

        void add_quad_uv(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            add_tri_uv(a, b, c, ua, ub, uc);
            add_tri_uv(a, c, d, ua, uc, ud);
        }

        public void add_frustum(int sides, float y0, float y1, float r0, float r1, bool cap_bottom, bool cap_top)
        {
            add_frustum_offset(sides, y0, y1, r0, r1, Vector3.zero, Vector3.zero, cap_bottom, cap_top);
        }

        public void add_frustum_offset(int sides, float y0, float y1, float r0, float r1, Vector3 off0, Vector3 off1, bool cap_bottom, bool cap_top)
        {
            float step = Mathf.PI * 2f / sides;
            Vector3 cb = new Vector3(off0.x, y0, off0.z);
            Vector3 ct = new Vector3(off1.x, y1, off1.z);

            for (int i = 0; i < sides; ++i)
            {
                float a0 = i * step;
                float a1 = (i + 1) * step;
                float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
                float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);

                Vector3 b0 = new Vector3(off0.x + c0 * r0, y0, off0.z + s0 * r0);
                Vector3 b1 = new Vector3(off0.x + c1 * r0, y0, off0.z + s1 * r0);
                Vector3 t0 = new Vector3(off1.x + c0 * r1, y1, off1.z + s0 * r1);
                Vector3 t1 = new Vector3(off1.x + c1 * r1, y1, off1.z + s1 * r1);

                add_quad(b0, t0, t1, b1);

                if (cap_bottom && r0 > 0.0001f) add_tri(cb, b0, b1);
                if (cap_top && r1 > 0.0001f) add_tri(ct, t1, t0);
            }
        }

        public void add_strut(Vector3 p0, Vector3 p1, float thickness)
        {
            Vector3 dir = p1 - p0;
            float len = dir.magnitude;
            if (len < 0.0001f) return;
            dir /= len;

            Vector3 ref_up = Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > 0.92f ? Vector3.right : Vector3.up;
            Vector3 u = Vector3.Cross(dir, ref_up).normalized * (thickness * 0.5f);
            Vector3 v = Vector3.Cross(dir, u).normalized * (thickness * 0.5f);

            Vector3 b0 = p0 - u - v, b1 = p0 + u - v, b2 = p0 + u + v, b3 = p0 - u + v;
            Vector3 t0 = p1 - u - v, t1 = p1 + u - v, t2 = p1 + u + v, t3 = p1 - u + v;

            add_quad(b0, b1, t1, t0);
            add_quad(b1, b2, t2, t1);
            add_quad(b2, b3, t3, t2);
            add_quad(b3, b0, t0, t3);
            add_quad(b3, b2, b1, b0);
            add_quad(t0, t1, t2, t3);
        }

        /// <summary> Stylized tapered teardrop flame tongue with vertical UVs (0=yellow base -> 1=red tip). </summary>
        public void add_flame_tongue(int sides, Vector3 base_pos, float radius, float height, Vector3 tip_lean)
        {
            float y_mid1 = base_pos.y + height * 0.28f;
            float y_mid2 = base_pos.y + height * 0.62f;
            Vector3 bot = base_pos;
            Vector3 tip = base_pos + new Vector3(tip_lean.x, height, tip_lean.z);
            Vector3 mid2_off = tip_lean * 0.45f;
            float r1 = radius;
            float r2 = radius * 0.55f;
            float step = Mathf.PI * 2f / sides;

            Vector2 uv_bot = new Vector2(0.5f, 0.00f);
            Vector2 uv_m1 = new Vector2(0.5f, 0.32f);
            Vector2 uv_m2 = new Vector2(0.5f, 0.72f);
            Vector2 uv_tip = new Vector2(0.5f, 1.00f);

            for (int i = 0; i < sides; ++i)
            {
                float a0 = i * step;
                float a1 = (i + 1) * step;
                float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
                float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);

                Vector3 m10 = new Vector3(base_pos.x + c0 * r1, y_mid1, base_pos.z + s0 * r1);
                Vector3 m11 = new Vector3(base_pos.x + c1 * r1, y_mid1, base_pos.z + s1 * r1);
                Vector3 m20 = new Vector3(base_pos.x + mid2_off.x + c0 * r2, y_mid2, base_pos.z + mid2_off.z + s0 * r2);
                Vector3 m21 = new Vector3(base_pos.x + mid2_off.x + c1 * r2, y_mid2, base_pos.z + mid2_off.z + s1 * r2);

                add_tri_uv(bot, m10, m11, uv_bot, uv_m1, uv_m1);
                add_quad_uv(m10, m20, m21, m11, uv_m1, uv_m2, uv_m2, uv_m1);
                add_tri_uv(tip, m21, m20, uv_tip, uv_m2, uv_m2);
            }
        }

        /// <summary> Compact 12-tri faceted glowing flame ball/oval with red->orange->yellow vertical UVs. </summary>
        public void add_ember_ball(int sides, float cy, float radius)
        {
            float ry = radius * 1.35f;
            Vector3 bot = new Vector3(0f, cy - ry, 0f);
            Vector3 top = new Vector3(0f, cy + ry, 0f);
            Vector2 uv_bot = new Vector2(0.5f, 0.05f);
            Vector2 uv_mid = new Vector2(0.5f, 0.50f);
            Vector2 uv_top = new Vector2(0.5f, 0.95f);
            float step = Mathf.PI * 2f / sides;
            for (int i = 0; i < sides; ++i)
            {
                float a0 = i * step;
                float a1 = (i + 1) * step;
                Vector3 m0 = new Vector3(Mathf.Cos(a0) * radius, cy, Mathf.Sin(a0) * radius);
                Vector3 m1 = new Vector3(Mathf.Cos(a1) * radius, cy, Mathf.Sin(a1) * radius);
                add_tri_uv(bot, m0, m1, uv_bot, uv_mid, uv_mid);
                add_tri_uv(top, m1, m0, uv_top, uv_mid, uv_mid);
            }
        }

        public Mesh to_mesh(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        public static Mesh combine_submeshes(string name, params poly_builder[] builders)
        {
            var all_verts = new List<Vector3>();
            var sub_tris = new int[builders.Length][];
            for (int s = 0; s < builders.Length; ++s)
            {
                int offset = all_verts.Count;
                all_verts.AddRange(builders[s].verts);
                var st = new int[builders[s].tris.Count];
                for (int i = 0; i < st.Length; ++i)
                    st[i] = builders[s].tris[i] + offset;
                sub_tris[s] = st;
            }
            var m = new Mesh { name = name, subMeshCount = builders.Length };
            m.SetVertices(all_verts);
            for (int s = 0; s < builders.Length; ++s)
                m.SetTriangles(sub_tris[s], s);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }

    //#####################//
    // IPlayerInteractable //
    //#####################//

    player_interaction[] light_interactions;

    public override player_interaction[] player_interactions(RaycastHit hit)
    {
        if (is_client_side) return base.player_interactions(hit);
        if (light_interactions == null)
            light_interactions = base.player_interactions(hit).prepend(new toggle_interaction(this));
        return light_interactions;
    }

    class toggle_interaction : player_interaction
    {
        building_light bl;
        public toggle_interaction(building_light bl) { this.bl = bl; }
        public override controls.BIND keybind => controls.BIND.USE_ITEM;
        public override string context_tip() => bl.is_currently_lit ? "extinguish" : "light";
        protected override bool on_start_interaction(player player)
        {
            if (bl != null && bl.net_lit != null)
                bl.net_lit.value = !bl.net_lit.value;
            return true;
        }
    }
}
