using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

/// <summary> Centralized high-performance HDRP light pool & LOD manager for placed building lights
/// (torches, lanterns). Every active light is pinned 1-to-1 to its own torch/lantern (zero sliding,
/// zero merging) while protecting FPS even with 300+ placed lights via:
///   1. Sticky 1-to-1 pooled shadowless HDRP point lights (no shadows, no volumetrics, hard active cap)
///   2. Frustum + distance priority (lights in front of the camera win slots; ~1/4 of a biome is in FOV)
///   3. Biome-wide range (75m -> 100m fade) + daytime auto-dim on surface (underground always stays lit)
///   4. Flame ParticleSystem LOD (only lights within 25m run particles; distant lights glow via emissive core)
/// </summary>
public class light_manager : MonoBehaviour
{
    public static int max_active_lights = 300;
    public const int MAX_ACTIVE_PARTICLES = 20;
    public const float MAX_LIGHT_DIST_CAP = 220f;
    public const float RANGE_SHRINK_START = 35f;
    public const float MIN_DISTANT_RANGE = 3.5f;
    public const float MIN_LIGHT_SPACING = 1.2f;
    public const float DENSITY_RADIUS = 9.0f;
    public const float MIN_ADAPTIVE_RANGE = 4.5f;
    public const float PARTICLE_FULL_DIST = 10f;
    public const float PARTICLE_LOD_DIST = 25f;
    public const float MED_FLAME_LOD_DIST = 30f;
    public const float FLICKER_LOD_DIST = 30f;
    const float STICKY_HYSTERESIS = 150f;
    const float UPDATE_INTERVAL = 0.12f;

    static light_manager _instance;
    public static light_manager instance
    {
        get
        {
            if (_instance == null)
            {
                var go = new GameObject("building_light_manager");
                _instance = go.AddComponent<light_manager>();
            }
            return _instance;
        }
    }

    static readonly List<building_light> registered = new List<building_light>();
    static bool density_dirty = true;

    public static void mark_density_dirty()
    {
        density_dirty = true;
    }

    public static void register(building_light bl)
    {
        if (bl == null || registered.Contains(bl)) return;
        registered.Add(bl);
        density_dirty = true;
        var _ = instance;
    }

    public static void unregister(building_light bl)
    {
        if (bl == null) return;
        registered.Remove(bl);
        density_dirty = true;
        if (_instance != null) _instance.release_owner_immediately(bl);
    }

    public static void set_light_cap(int cap)
    {
        max_active_lights = Mathf.Clamp(cap, 1, 512);
        if (_instance != null)
        {
            _instance.ensure_pool_size();
            _instance.update_timer = UPDATE_INTERVAL;
        }
    }

    class pooled_light
    {
        public GameObject go;
        public Light light;
        public HDAdditionalLightData hd;
        public building_light owner;
        public bool releasing;
        public Vector3 pinned_pos;
        public Color target_color;
        public float target_intensity;
        public float target_dimmer;
        public float target_range;
        public float flicker_amt;
        public float flicker_phase;
        public float current_dimmer;
        public float applied_dimmer;
        public float sqr_dist_to_cam;
    }

    struct light_candidate
    {
        public building_light bl;
        public Vector3 pos;
        public float dimmer;
        public float dist;
        public float sqr_dist;
        public float score;
    }

    struct particle_candidate
    {
        public building_light bl;
        public float dist;
        public float score;
    }

    readonly List<pooled_light> pool = new List<pooled_light>(220);
    readonly Dictionary<building_light, pooled_light> owner_map = new Dictionary<building_light, pooled_light>(256);
    readonly List<light_candidate> candidates = new List<light_candidate>(256);
    readonly List<light_candidate> selected = new List<light_candidate>(220);
    readonly List<particle_candidate> particle_candidates = new List<particle_candidate>(64);
    readonly HashSet<building_light> desired_set = new HashSet<building_light>();
    readonly HashSet<building_light> particle_set = new HashSet<building_light>();

    float update_timer = UPDATE_INTERVAL;
    int last_active_lights = 0;
    int last_active_particles = 0;
    int last_in_range_count = 0;
    float last_avg_range = 11f;
    float last_max_dist = 140f;
    float last_base_max_dist = 140f;
    float dynamic_max_dist = 140f;

    // Performance & lighting overlay (toggled via F5 or /perf)
    public static bool show_perf_hud { get; private set; } = false;
    const int FRAME_WINDOW = 60;
    readonly float[] frame_dts = new float[FRAME_WINDOW];
    int frame_idx = 0;
    int frame_count = 0;
    float scene_light_scan_timer = 0f;
    int cached_scene_lights = 0;
    GUIStyle hud_box_style;
    GUIStyle hud_label_style;
    GUIStyle hud_header_style;
    Texture2D hud_bg_tex;

    public static void toggle_perf_hud()
    {
        show_perf_hud = !show_perf_hud;
        if (show_perf_hud)
        {
            var inst = instance;
            inst.scene_light_scan_timer = 1f;
        }
    }

    void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
        ensure_pool_size();
    }

    void OnDestroy()
    {
        if (hud_bg_tex != null) Destroy(hud_bg_tex);
        if (_instance == this) _instance = null;
    }

    void ensure_pool_size()
    {
        while (pool.Count < max_active_lights)
        {
            var go = new GameObject("pooled_building_light_" + pool.Count);
            go.transform.SetParent(transform, false);

            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.shadows = LightShadows.None;
            l.range = 14f;
            l.color = new Color(1.0f, 0.70f, 0.42f);

            var hd = go.AddComponent<HDAdditionalLightData>();
            hd.EnableShadows(false);
            hd.affectsVolumetric = false;
            hd.shapeRadius = 0.14f;
            hd.luxAtDistance = 1f;
            hd.SetIntensity(16f, LightUnit.Lux);
            hd.lightDimmer = 0f;
            hd.volumetricDimmer = 0f;

            go.SetActive(false);

            pool.Add(new pooled_light
            {
                go = go,
                light = l,
                hd = hd,
                flicker_phase = pool.Count * 1.73f
            });
        }
    }

    void release_owner_immediately(building_light bl)
    {
        if (owner_map.TryGetValue(bl, out var pl))
        {
            owner_map.Remove(bl);
            pl.owner = null;
            pl.releasing = false;
            pl.current_dimmer = 0f;
            pl.target_dimmer = 0f;
            if (pl.go != null && pl.go.activeSelf) pl.go.SetActive(false);
        }
    }

    /// <summary> Returns 0 during bright daytime and smoothly ramps to 1 across dusk/dawn/night. </summary>
    public static float surface_night_factor()
    {
        return Mathf.Clamp01(Mathf.InverseLerp(0.84f, 0.34f, time_manager.time_to_brightness));
    }

    public static Vector3 viewer_position()
    {
        active_viewer_pose(out Vector3 pos, out _);
        return pos;
    }

    static void active_viewer_pose(out Vector3 pos, out Vector3 fwd)
    {
        if (player.current != null)
        {
            if (player.current.camera != null)
            {
                var t = player.current.camera.transform;
                pos = t.position;
                fwd = t.forward;
                return;
            }
            pos = player.current.transform.position;
            fwd = player.current.transform.forward;
            return;
        }
        var cam = Camera.main;
        if (cam != null)
        {
            pos = cam.transform.position;
            fwd = cam.transform.forward;
            return;
        }
        pos = Vector3.zero;
        fwd = Vector3.forward;
    }

    void Update()
    {
        if (show_perf_hud)
        {
            frame_dts[frame_idx] = Time.unscaledDeltaTime;
            frame_idx = (frame_idx + 1) % FRAME_WINDOW;
            if (frame_count < FRAME_WINDOW) frame_count++;

            scene_light_scan_timer += Time.unscaledDeltaTime;
            if (scene_light_scan_timer >= 0.5f)
            {
                scene_light_scan_timer = 0f;
                int count = 0;
                foreach (var l in FindObjectsOfType<Light>())
                    if (l != null && l.enabled && l.gameObject.activeInHierarchy) count++;
                cached_scene_lights = count;
            }
        }

        if (registered.Count == 0 && last_active_lights == 0) return;

        update_timer += Time.deltaTime;
        if (update_timer >= UPDATE_INTERVAL)
        {
            update_timer = 0f;
            refresh_assignments_and_lod();
        }

        // Per-frame smooth dimmer & near-only flicker (never calls SetIntensity or moves lights per frame!)
        float dt = Time.deltaTime;
        float t = Time.time;
        float flicker_lod_sqr = FLICKER_LOD_DIST * FLICKER_LOD_DIST;
        int active_now = 0;

        for (int i = 0; i < pool.Count; ++i)
        {
            var pl = pool[i];
            if (pl.owner == null && !pl.releasing)
            {
                if (pl.go.activeSelf) pl.go.SetActive(false);
                continue;
            }

            float goal = (pl.owner != null && !pl.releasing) ? pl.target_dimmer : 0f;
            float fade_speed = pl.releasing ? 2.0f : 1.4f;
            pl.current_dimmer = Mathf.MoveTowards(pl.current_dimmer, goal, dt * fade_speed);

            if (pl.current_dimmer <= 0.002f && (pl.releasing || pl.owner == null))
            {
                pl.releasing = false;
                pl.owner = null;
                pl.current_dimmer = 0f;
                pl.applied_dimmer = -1f;
                if (pl.go.activeSelf) pl.go.SetActive(false);
                continue;
            }

            if (!pl.go.activeSelf) pl.go.SetActive(true);
            active_now++;

            float flicker = 1f;
            if (pl.flicker_amt > 0.001f && pl.sqr_dist_to_cam <= flicker_lod_sqr)
            {
                float wave = Mathf.Sin(t * 7.3f + pl.flicker_phase) * 0.6f
                           + Mathf.Sin(t * 13.1f + pl.flicker_phase * 2.1f) * 0.4f;
                flicker = 1f + wave * pl.flicker_amt;
            }

            // Perceptual squared curve (dimmer^2) matches human logarithmic brightness perception
            // so lights gently bloom on/off instead of flipping abruptly in 2 frames.
            float perceptual = pl.current_dimmer * pl.current_dimmer;
            float final_dimmer = Mathf.Max(0f, perceptual * flicker);
            if (Mathf.Abs(final_dimmer - pl.applied_dimmer) > 0.002f)
            {
                pl.applied_dimmer = final_dimmer;
                pl.hd.lightDimmer = final_dimmer;
            }
        }

        last_active_lights = active_now;
    }

    static void apply_light_properties(pooled_light pl, Vector3 pos, Color color, float intensity, float range)
    {
        if (pl.pinned_pos != pos)
        {
            pl.pinned_pos = pos;
            pl.go.transform.position = pos;
        }
        if (pl.target_color != color)
        {
            pl.target_color = color;
            pl.light.color = color;
        }
        if (Mathf.Abs(pl.target_range - range) > 0.35f)
        {
            pl.target_range = range;
            pl.light.range = range;
        }
        if (Mathf.Abs(pl.target_intensity - intensity) > 0.01f)
        {
            pl.target_intensity = intensity;
            pl.hd.luxAtDistance = 1f;
            pl.hd.SetIntensity(intensity, LightUnit.Lux);
        }
    }

    /// <summary> Recomputes each placed light's density-adaptive range and intensity.
    /// Runs ONLY when a light is placed, removed, or toggled (zero per-frame CPU cost!). </summary>
    static void recompute_adaptive_density()
    {
        density_dirty = false;
        int n = registered.Count;
        if (n == 0) return;

        float rad_sqr = DENSITY_RADIUS * DENSITY_RADIUS;
        float inv_rad = 1f / DENSITY_RADIUS;

        for (int i = 0; i < n; ++i)
        {
            var a = registered[i];
            if (a == null) continue;
            if (!a.is_currently_lit)
            {
                a.effective_range = a.light_range;
                a.effective_intensity = a.light_intensity;
                continue;
            }

            Vector3 pa = a.world_light_position();
            float neighbor_weight = 0f;

            for (int j = 0; j < n; ++j)
            {
                if (i == j) continue;
                var b = registered[j];
                if (b == null || !b.is_currently_lit) continue;

                float sqr_d = (b.world_light_position() - pa).sqrMagnitude;
                if (sqr_d < rad_sqr)
                    neighbor_weight += 1f - Mathf.Sqrt(sqr_d) * inv_rad;
            }

            float range_scale = 1f / Mathf.Pow(1f + neighbor_weight * 0.55f, 0.58f);
            float int_scale = 1f / Mathf.Pow(1f + neighbor_weight * 0.30f, 0.45f);

            a.effective_range = Mathf.Clamp(a.light_range * range_scale, MIN_ADAPTIVE_RANGE, a.light_range);
            a.effective_intensity = Mathf.Clamp(a.light_intensity * int_scale, a.light_intensity * 0.42f, a.light_intensity);
        }
    }

    void refresh_assignments_and_lod()
    {
        ensure_pool_size();
        if (density_dirty) recompute_adaptive_density();

        active_viewer_pose(out Vector3 cam_pos, out Vector3 cam_fwd);
        float surface_night = surface_night_factor();

        // Base horizon from render range, dynamically pulled inward when placed lights exceed the cap
        // so the closest `max_active_lights` torches ALWAYS stay lit and fade smoothly at the boundary.
        float base_max_dist = Mathf.Clamp(game.render_range * 1.4f, 60f, MAX_LIGHT_DIST_CAP);
        last_base_max_dist = base_max_dist;
        float max_light_sqr = base_max_dist * base_max_dist;
        float part_lod_sqr = PARTICLE_LOD_DIST * PARTICLE_LOD_DIST;
        float med_lod_sqr = MED_FLAME_LOD_DIST * MED_FLAME_LOD_DIST;

        candidates.Clear();
        particle_candidates.Clear();

        for (int i = registered.Count - 1; i >= 0; --i)
        {
            var bl = registered[i];
            if (bl == null)
            {
                registered.RemoveAt(i);
                continue;
            }

            bool lit = bl.is_currently_lit;
            Vector3 lpos = bl.world_light_position();
            Vector3 delta = lpos - cam_pos;
            float sqr_d = delta.sqrMagnitude;

            bool underground = lpos.y < world.UNDERGROUND_ROOF;
            float env_factor = (underground || bl.always_lit_in_daytime) ? 1f : surface_night;
            bool active_lit = lit && env_factor > 0.01f;

            // 3-tier visual LOD for torches (10m->25m crossfade, >30m ball) & smooth distance softening for lanterns (15m->80m).
            // Auto-turns off the WHOLE light (particles + flame/glass glow + point light) in bright daytime on surface.
            if (bl.style == building_light.LIGHT_STYLE.LANTERN)
            {
                float far_t = active_lit ? Mathf.InverseLerp(15f, 80f, Mathf.Sqrt(sqr_d)) : 0f;
                bl.set_lod_visuals(active_lit, building_light.VISUAL_LOD.MED_FLAME_SHAPE, far_t);
            }
            else if (active_lit && sqr_d <= part_lod_sqr)
            {
                particle_candidates.Add(new particle_candidate { bl = bl, dist = Mathf.Sqrt(sqr_d), score = sqr_d });
            }
            else
            {
                var lod = sqr_d <= med_lod_sqr
                    ? building_light.VISUAL_LOD.MED_FLAME_SHAPE
                    : building_light.VISUAL_LOD.FAR_EMBER_BALL;
                bl.set_lod_visuals(active_lit, lod, 0f);
            }

            // Skip HDRP point light if extinguished, daytime on surface, or beyond base range
            if (!active_lit || sqr_d > max_light_sqr)
                continue;

            float dist = Mathf.Sqrt(sqr_d);

            // Full 360° distance priority with sticky hysteresis so lights on the edge don't flicker,
            // while closer / newly placed torches ALWAYS outrank distant torches when over the cap.
            float score = sqr_d;
            if (owner_map.ContainsKey(bl))
                score -= STICKY_HYSTERESIS;

            candidates.Add(new light_candidate
            {
                bl = bl,
                pos = lpos,
                dimmer = env_factor,
                dist = dist,
                sqr_dist = sqr_d,
                score = score
            });
        }

        // Apply capped Close-LOD flame particles (top MAX_ACTIVE_PARTICLES get particles + 15-25m crossfade)
        if (particle_candidates.Count > 1)
            particle_candidates.Sort((a, b) => a.score.CompareTo(b.score));
        particle_set.Clear();
        int p_budget = Mathf.Min(particle_candidates.Count, MAX_ACTIVE_PARTICLES);
        for (int i = 0; i < particle_candidates.Count; ++i)
        {
            var pc = particle_candidates[i];
            bool enable_p = i < p_budget;
            if (enable_p)
            {
                float blend_t = Mathf.InverseLerp(PARTICLE_FULL_DIST, PARTICLE_LOD_DIST, pc.dist);
                pc.bl.set_lod_visuals(true, building_light.VISUAL_LOD.CLOSE_PARTICLES, blend_t);
                particle_set.Add(pc.bl);
            }
            else
            {
                pc.bl.set_lod_visuals(true, building_light.VISUAL_LOD.MED_FLAME_SHAPE, 0f);
            }
        }

        last_active_particles = p_budget;
        last_in_range_count = candidates.Count;

        if (candidates.Count > 1)
            candidates.Sort((a, b) => a.score.CompareTo(b.score));

        // Select up to `max_active_lights` closest non-overlapping torches first (1.2m duplicate-stack guard)
        float min_spacing_sqr = MIN_LIGHT_SPACING * MIN_LIGHT_SPACING;
        selected.Clear();
        desired_set.Clear();

        for (int i = 0; i < candidates.Count && selected.Count < max_active_lights; ++i)
        {
            var cand = candidates[i];

            bool too_close = false;
            for (int s = 0; s < selected.Count; ++s)
            {
                if ((selected[s].pos - cand.pos).sqrMagnitude < min_spacing_sqr)
                {
                    too_close = true;
                    break;
                }
            }
            if (too_close) continue;

            selected.Add(cand);
            desired_set.Add(cand.bl);
        }

        // Cap-driven dynamic horizon: when the pool is full, set the fade edge slightly past the
        // farthest selected torch (+12% margin) so all `max_active_lights` slots stay filled while
        // the outer boundary still fades smoothly instead of hard-clipping.
        float target_max_dist = base_max_dist;
        if (selected.Count >= max_active_lights)
            target_max_dist = Mathf.Clamp(selected[selected.Count - 1].dist * 1.12f, 45f, base_max_dist);
        dynamic_max_dist = Mathf.Lerp(dynamic_max_dist, target_max_dist, 0.35f);
        float max_dist = dynamic_max_dist;
        float fade_start = max_dist * 0.85f;
        last_max_dist = max_dist;

        for (int i = 0; i < selected.Count; ++i)
        {
            var cand = selected[i];
            float dist_fade = cand.dist <= fade_start
                ? 1f
                : 1f - Mathf.SmoothStep(fade_start, max_dist, cand.dist);
            cand.dimmer *= Mathf.Max(0.05f, dist_fade);
            selected[i] = cand;
        }

        // 1. Release any currently-owned lights that are no longer in `desired_set` (or exceed cap)
        //    They fade smoothly to 0 in place before their pool slot can be reused -> ZERO sliding!
        int active_slot_limit = Mathf.Min(pool.Count, max_active_lights);
        for (int i = 0; i < pool.Count; ++i)
        {
            var pl = pool[i];
            if (pl.owner == null) continue;
            if (i >= active_slot_limit || !desired_set.Contains(pl.owner))
            {
                owner_map.Remove(pl.owner);
                pl.owner = null;
                pl.releasing = true;
            }
        }

        // 2. Update already-owned lights in place & assign free slots to newly desired lights
        float sum_range = 0f;
        for (int i = 0; i < selected.Count; ++i)
        {
            var cand = selected[i];
            float eff_int = cand.bl.effective_intensity > 0f ? cand.bl.effective_intensity : cand.bl.light_intensity;
            float base_rng = cand.bl.effective_range > 0f ? cand.bl.effective_range : cand.bl.light_range;

            // Distance-scaled range: full up to 35m, shrinks to <=3.5m by 85% max_dist (cuts distant GPU tile overlap),
            // then tapers to 1.5m across the final 85% -> 100% visual fade-out band.
            float eff_rng = base_rng;
            if (cand.dist > RANGE_SHRINK_START)
            {
                float far_rng = Mathf.Min(base_rng, MIN_DISTANT_RANGE);
                if (cand.dist <= fade_start)
                {
                    float t_far = Mathf.InverseLerp(RANGE_SHRINK_START, fade_start, cand.dist);
                    eff_rng = Mathf.Lerp(base_rng, far_rng, t_far);
                }
                else
                {
                    float t_edge = Mathf.InverseLerp(fade_start, max_dist, cand.dist);
                    eff_rng = Mathf.Lerp(far_rng, 1.5f, t_edge);
                }
            }
            sum_range += eff_rng;

            if (owner_map.TryGetValue(cand.bl, out var existing))
            {
                apply_light_properties(existing, cand.pos, cand.bl.light_color, eff_int, eff_rng);
                existing.target_dimmer = cand.dimmer;
                existing.flicker_amt = cand.bl.flicker_amount;
                existing.sqr_dist_to_cam = cand.sqr_dist;
                continue;
            }

            // Find a completely free (invisible) slot within the active cap
            pooled_light free_slot = null;
            for (int p = 0; p < active_slot_limit; ++p)
            {
                if (pool[p].owner == null && !pool[p].releasing)
                {
                    free_slot = pool[p];
                    break;
                }
            }

            if (free_slot == null) break; // Waiting 1-2 frames for a releasing slot to finish fading out

            free_slot.owner = cand.bl;
            free_slot.releasing = false;
            free_slot.current_dimmer = 0f;
            free_slot.applied_dimmer = -1f;
            free_slot.pinned_pos = cand.pos;
            free_slot.go.transform.position = cand.pos; // Snap while completely invisible (dimmer == 0)
            free_slot.target_color = cand.bl.light_color;
            free_slot.light.color = cand.bl.light_color;
            free_slot.target_range = eff_rng;
            free_slot.light.range = eff_rng;
            free_slot.target_intensity = eff_int;
            free_slot.hd.luxAtDistance = 1f;
            free_slot.hd.SetIntensity(eff_int, LightUnit.Lux);
            free_slot.hd.lightDimmer = 0f;
            free_slot.target_dimmer = cand.dimmer;
            free_slot.flicker_amt = cand.bl.flicker_amount;
            free_slot.flicker_phase = cand.bl.GetInstanceID() * 0.37f;
            free_slot.sqr_dist_to_cam = cand.sqr_dist;
            owner_map[cand.bl] = free_slot;
        }
        last_avg_range = selected.Count > 0 ? sum_range / selected.Count : 0f;
    }

    public static string stats_summary()
    {
        int total = registered.Count;
        if (_instance == null) return "Building lights: 0 registered";
        return string.Format(
            "Building lights: {0} placed | {1} in range | max dist {2:0}m (base {3:0}m) | {4}/{5} active HDRP | {6} flame particles | night={7:0.00}",
            total, _instance.last_in_range_count, _instance.last_max_dist, _instance.last_base_max_dist,
            _instance.last_active_lights, max_active_lights, _instance.last_active_particles, surface_night_factor());
    }

    public static string debug_info()
    {
        int total = registered.Count;
        int in_range = _instance != null ? _instance.last_in_range_count : 0;
        int active_n = _instance != null ? _instance.last_active_lights : 0;
        int particles_n = _instance != null ? _instance.last_active_particles : 0;
        float max_d = _instance != null ? _instance.last_max_dist : 0f;
        float base_d = _instance != null ? _instance.last_base_max_dist : 0f;
        return "    Placed lights   : " + total + "\n" +
               "    In range        : " + in_range + " (max dist " + Mathf.RoundToInt(max_d) + "m / base " + Mathf.RoundToInt(base_d) + "m)\n" +
               "    Active HDRP pool: " + active_n + " / " + max_active_lights + "\n" +
               "    Flame particles : " + particles_n + " / " + MAX_ACTIVE_PARTICLES + "\n" +
               "    Night factor    : " + surface_night_factor().ToString("0.00");
    }

    void OnGUI()
    {
        if (!show_perf_hud) return;

        if (hud_bg_tex == null)
        {
            hud_bg_tex = new Texture2D(1, 1);
            hud_bg_tex.SetPixel(0, 0, new Color(0.06f, 0.07f, 0.09f, 0.80f));
            hud_bg_tex.Apply();
        }
        if (hud_box_style == null)
        {
            hud_box_style = new GUIStyle(GUI.skin.box);
            hud_box_style.normal.background = hud_bg_tex;
            hud_box_style.padding = new RectOffset(10, 10, 8, 8);
        }
        if (hud_header_style == null)
        {
            hud_header_style = new GUIStyle(GUI.skin.label);
            hud_header_style.fontStyle = FontStyle.Bold;
            hud_header_style.fontSize = 12;
            hud_header_style.normal.textColor = new Color(1.0f, 0.84f, 0.45f);
        }
        if (hud_label_style == null)
        {
            hud_label_style = new GUIStyle(GUI.skin.label);
            hud_label_style.fontSize = 12;
            hud_label_style.normal.textColor = new Color(0.92f, 0.94f, 0.96f);
            hud_label_style.richText = true;
        }

        float sum_dt = 0f;
        float max_dt = 0f;
        for (int i = 0; i < frame_count; ++i)
        {
            float d = frame_dts[i];
            sum_dt += d;
            if (d > max_dt) max_dt = d;
        }
        float avg_dt = frame_count > 0 ? sum_dt / frame_count : Time.unscaledDeltaTime;
        float avg_fps = avg_dt > 0.0001f ? 1f / avg_dt : 0f;
        float min_fps = max_dt > 0.0001f ? 1f / max_dt : 0f;
        float avg_ms = avg_dt * 1000f;
        float max_ms = max_dt * 1000f;
        float mem_mb = System.GC.GetTotalMemory(false) / (1024f * 1024f);

        string fps_col = avg_fps >= 55f ? "#6ee787" : (avg_fps >= 30f ? "#facc15" : "#f87171");

        GUILayout.BeginArea(new Rect(12f, 12f, 315f, 235f), hud_box_style);
        GUILayout.Label("Performance & Lighting  [F5 / /perf]", hud_header_style);
        GUILayout.Label(string.Format("FPS: <color={0}><b>{1:0}</b></color>  (min {2:0})   |   {3:0.1} ms (peak {4:0.1})",
            fps_col, avg_fps, min_fps, avg_ms, max_ms), hud_label_style);
        GUILayout.Label(string.Format("Managed Mem: {0:0.0} MB   |   Scene Lights: {1}",
            mem_mb, cached_scene_lights), hud_label_style);
        GUILayout.Space(4f);
        GUILayout.Label("Building Lights  (1-to-1 Sticky Pool)", hud_header_style);
        GUILayout.Label(string.Format("Placed: <b>{0}</b>   |   In Range: <b>{1}</b>",
            registered.Count, last_in_range_count), hud_label_style);
        GUILayout.Label(string.Format("Max Distance: <b>{0:0}m</b>   (base {1:0}m)",
            last_max_dist, last_base_max_dist), hud_label_style);
        GUILayout.Label(string.Format("Active HDRP Pool: <b>{0} / {1}</b>   (avg range {2:0.1}m)",
            last_active_lights, max_active_lights, last_avg_range), hud_label_style);
        GUILayout.Label(string.Format("Flame Particles: <b>{0} / {1}</b>   |   Night: <b>{2:0.00}</b>",
            last_active_particles, MAX_ACTIVE_PARTICLES, surface_night_factor()), hud_label_style);
        GUILayout.EndArea();
    }
}
