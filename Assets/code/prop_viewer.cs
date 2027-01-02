using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

/// <summary> Reusable procedural prop viewer & auto-tuner.
/// Uses C# reflection on [Range(min, max)] fields so ANY procedural prop gets live on-screen sliders,
/// Day/Night lighting, 1.8m human scale reference, triangle stats, and Copy Values with ZERO per-model UI code.
/// Launch via Unity menu: Tools -> Prop Viewer. </summary>
public class prop_viewer : MonoBehaviour
{
    public class prop_entry
    {
        public string name;
        public object parameters;
        public object default_parameters;
        public Func<object> create_defaults;
        public Action<Transform, object, bool, building_light.VISUAL_LOD, float> build;
        public Vector3 preview_light_offset;
        public Color preview_light_color = new Color(1.0f, 0.68f, 0.42f);
        public float preview_light_intensity = 16f;
        public float preview_light_range = 10f;
        public bool supports_hanging;
        public bool supports_torch_lod;
    }

    readonly List<prop_entry> entries = new List<prop_entry>();
    int selected_idx = 0;
    bool night_mode = false;
    bool lit_mode = true;
    building_light.VISUAL_LOD preview_lod = building_light.VISUAL_LOD.CLOSE_PARTICLES;
    float preview_blend_t = 0f;
    bool auto_dist_lod = true;
    ParticleSystem[] preview_ps;
    float[] preview_ps_rates;
    Renderer preview_core_rend;
    MaterialPropertyBlock preview_mpb;
    bool show_scale_ref = true;
    bool hang_mode = false;
    bool spin_turntable = false;

    Transform prop_root;
    GameObject scale_ref_go;
    GameObject ceiling_ref_go;
    Light sun_light;
    HDAdditionalLightData sun_hd;
    Light preview_light;
    HDAdditionalLightData preview_hd;
    Camera cam;

    // Orbit camera state
    Vector3 pivot = new Vector3(0f, 0.65f, 0f);
    float yaw = 35f;
    float pitch = 18f;
    float dist = 2.6f;

    int last_tris = 0;
    int last_verts = 0;
    Vector2 scroll_pos;
    string copy_feedback = "";
    float copy_feedback_timer = 0f;

    void Start()
    {
        register_default_props();
        setup_stage();
        rebuild_current();
    }

    void register_default_props()
    {
        entries.Clear();

        entries.Add(new prop_entry
        {
            name = "Standing Torch",
            parameters = new building_light.torch_mesh_params(),
            default_parameters = new building_light.torch_mesh_params(),
            create_defaults = () => new building_light.torch_mesh_params(),
            build = (root, p, lit, lod, bt) => building_light.build_preview(building_light.LIGHT_STYLE.STANDING_TORCH, p, root, lit, lod, bt),
            preview_light_offset = new Vector3(0f, 1.48f, 0f),
            preview_light_color = new Color(1.0f, 0.68f, 0.42f),
            preview_light_intensity = 16f,
            preview_light_range = 11f,
            supports_hanging = false,
            supports_torch_lod = true
        });

        entries.Add(new prop_entry
        {
            name = "Lantern",
            parameters = new building_light.lantern_mesh_params(),
            default_parameters = new building_light.lantern_mesh_params(),
            create_defaults = () => new building_light.lantern_mesh_params(),
            build = (root, p, lit, lod, bt) => building_light.build_preview(building_light.LIGHT_STYLE.LANTERN, p, root, lit, lod, bt),
            preview_light_offset = new Vector3(0f, 0.24f, 0f),
            preview_light_color = new Color(1.0f, 0.78f, 0.48f),
            preview_light_intensity = 12.5f,
            preview_light_range = 10.5f,
            supports_hanging = true,
            supports_torch_lod = false
        });
    }

    void setup_stage()
    {
        // Camera
        var cam_go = new GameObject("viewer_camera");
        cam = cam_go.AddComponent<Camera>();
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 200f;
        var hd_cam = cam_go.AddComponent<HDAdditionalCameraData>();
        hd_cam.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
        hd_cam.backgroundColorHDR = new Color(0.18f, 0.22f, 0.28f, 1f);

        // Directional light
        var sun_go = new GameObject("viewer_sun");
        sun_go.transform.rotation = Quaternion.Euler(45f, -35f, 0f);
        sun_light = sun_go.AddComponent<Light>();
        sun_light.type = LightType.Directional;
        sun_light.shadows = LightShadows.Soft;
        sun_hd = sun_go.AddComponent<HDAdditionalLightData>();
        sun_hd.SetIntensity(3.14f, LightUnit.Lux);

        // Preview point light (shows actual night illumination from the prop)
        var pl_go = new GameObject("viewer_preview_light");
        preview_light = pl_go.AddComponent<Light>();
        preview_light.type = LightType.Point;
        preview_light.shadows = LightShadows.None;
        preview_hd = pl_go.AddComponent<HDAdditionalLightData>();
        preview_hd.EnableShadows(false);
        preview_hd.affectsVolumetric = false;
        preview_hd.shapeRadius = 0.14f;
        preview_hd.luxAtDistance = 1f;

        // Ground floor
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "viewer_floor";
        floor.transform.localScale = new Vector3(3f, 1f, 3f);
        var floor_mat = Resources.Load<Material>("materials/standard_shader/stone")
                     ?? Resources.Load<Material>("materials/standard_shader/dirt");
        if (floor_mat != null) floor.GetComponent<MeshRenderer>().sharedMaterial = floor_mat;

        // 1.8m human scale reference pillar (offset to the left)
        scale_ref_go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        scale_ref_go.name = "human_scale_ref_1_8m";
        scale_ref_go.transform.position = new Vector3(-0.95f, 0.90f, 0f);
        scale_ref_go.transform.localScale = new Vector3(0.42f, 0.90f, 0.42f);
        var ref_mat = Resources.Load<Material>("materials/standard_shader/plaster")
                   ?? Resources.Load<Material>("materials/standard_shader/white");
        if (ref_mat != null) scale_ref_go.GetComponent<MeshRenderer>().sharedMaterial = ref_mat;

        // Optional ceiling beam reference for hanging lanterns
        ceiling_ref_go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ceiling_ref_go.name = "ceiling_beam_ref";
        ceiling_ref_go.transform.position = new Vector3(0f, 1.55f, 0f);
        ceiling_ref_go.transform.localScale = new Vector3(1.4f, 0.12f, 0.18f);
        var beam_mat = Resources.Load<Material>("materials/standard_shader/wood_darker")
                    ?? Resources.Load<Material>("materials/standard_shader/wood");
        if (beam_mat != null) ceiling_ref_go.GetComponent<MeshRenderer>().sharedMaterial = beam_mat;
        ceiling_ref_go.SetActive(false);

        prop_root = new GameObject("prop_root").transform;
        apply_lighting_mode();
    }

    void apply_lighting_mode()
    {
        var hd_cam = cam != null ? cam.GetComponent<HDAdditionalCameraData>() : null;
        if (night_mode)
        {
            if (hd_cam != null) hd_cam.backgroundColorHDR = new Color(0.015f, 0.02f, 0.035f, 1f);
            sun_hd.SetIntensity(0.28f, LightUnit.Lux);
            sun_light.color = new Color(0.55f, 0.65f, 0.85f);
        }
        else
        {
            if (hd_cam != null) hd_cam.backgroundColorHDR = new Color(0.24f, 0.30f, 0.38f, 1f);
            sun_hd.SetIntensity(3.14f, LightUnit.Lux);
            sun_light.color = Color.white;
        }
        update_preview_light();
    }

    void update_preview_light()
    {
        if (preview_light == null || entries.Count == 0) return;
        var e = entries[selected_idx];
        bool active = lit_mode && night_mode;
        preview_light.gameObject.SetActive(active);
        if (!active) return;

        preview_light.transform.position = prop_root.TransformPoint(e.preview_light_offset);
        preview_light.color = e.preview_light_color;
        preview_light.range = e.preview_light_range;
        preview_hd.luxAtDistance = 1f;
        preview_hd.SetIntensity(e.preview_light_intensity, LightUnit.Lux);
        preview_hd.lightDimmer = 1f;
    }

    void rebuild_current()
    {
        if (entries.Count == 0 || prop_root == null) return;
        for (int i = prop_root.childCount - 1; i >= 0; --i)
            DestroyImmediate(prop_root.GetChild(i).gameObject);

        var e = entries[selected_idx];
        if (!e.supports_hanging) hang_mode = false;

        prop_root.position = Vector3.zero;
        e.build(prop_root, e.parameters, lit_mode, preview_lod, preview_blend_t);

        // Cache preview particle systems & flame core renderer so 10-25m crossfade updates smoothly without respawning particles
        var flame_tf = prop_root.Find("preview_flame");
        if (flame_tf != null)
        {
            building_light.capture_particle_rates(flame_tf.gameObject, out preview_ps, out preview_ps_rates);
            if (lit_mode && preview_lod == building_light.VISUAL_LOD.CLOSE_PARTICLES)
                building_light.set_particle_rate_scale(preview_ps, preview_ps_rates, 1f - preview_blend_t);
        }
        else { preview_ps = null; preview_ps_rates = null; }
        var core_tf = prop_root.Find("core");
        preview_core_rend = core_tf != null ? core_tf.GetComponent<Renderer>() : null;

        // Position grounded vs hanging from ceiling beam
        if (hang_mode && e.supports_hanging)
        {
            Bounds b = compute_bounds(prop_root);
            float top_y = b.max.y;
            prop_root.position = new Vector3(0f, 1.49f - top_y, 0f);
            ceiling_ref_go.SetActive(true);
        }
        else
        {
            prop_root.position = Vector3.zero;
            ceiling_ref_go.SetActive(false);
        }

        // Count triangles & vertices
        last_tris = 0;
        last_verts = 0;
        foreach (var mf in prop_root.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            last_tris += mf.sharedMesh.triangles.Length / 3;
            last_verts += mf.sharedMesh.vertexCount;
        }

        scale_ref_go.SetActive(show_scale_ref);
        update_preview_light();
    }

    static Bounds compute_bounds(Transform root)
    {
        var rends = root.GetComponentsInChildren<Renderer>();
        if (rends.Length == 0) return new Bounds(Vector3.zero, Vector3.one * 0.5f);
        Bounds b = rends[0].bounds;
        for (int i = 1; i < rends.Length; ++i) b.Encapsulate(rends[i].bounds);
        return b;
    }

    void Update()
    {
        if (copy_feedback_timer > 0f) copy_feedback_timer -= Time.unscaledDeltaTime;

        if (spin_turntable && prop_root != null)
            prop_root.Rotate(0f, 28f * Time.unscaledDeltaTime, 0f, Space.World);

        // Orbit & pan camera (only when mouse is outside left UI panel)
        bool over_ui = Input.mousePosition.x < 330f;
        if (!over_ui)
        {
            if (Input.GetMouseButton(1) || Input.GetMouseButton(0))
            {
                yaw += Input.GetAxis("Mouse X") * 4.5f;
                pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * 3.5f, -45f, 80f);
            }
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.0001f)
                dist = Mathf.Clamp(dist * (1f - scroll * 0.9f), 0.5f, 80f);
        }

        // W/S zooms camera distance directly (synced with Cam Dist slider & scroll wheel!),
        // A/D orbits around the prop, R/F adjusts camera height.
        float dt = Time.unscaledDeltaTime;
        float zoom_spd = Mathf.Max(3.5f, dist * 0.75f) * dt;
        if (Input.GetKey(KeyCode.W)) dist = Mathf.Clamp(dist - zoom_spd, 0.5f, 75f);
        if (Input.GetKey(KeyCode.S)) dist = Mathf.Clamp(dist + zoom_spd, 0.5f, 75f);
        if (Input.GetKey(KeyCode.A)) yaw += 65f * dt;
        if (Input.GetKey(KeyCode.D)) yaw -= 65f * dt;
        if (Input.GetKey(KeyCode.R)) pivot.y += 1.6f * dt;
        if (Input.GetKey(KeyCode.F)) pivot.y -= 1.6f * dt;

        Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
        cam.transform.position = pivot - rot * Vector3.forward * dist;
        cam.transform.LookAt(pivot);

        // Live distance-based LOD / emission softening in Prop Viewer
        if (entries.Count > 0 && prop_root != null)
        {
            float cam_d = Vector3.Distance(cam.transform.position, prop_root.position);
            if (auto_dist_lod && entries[selected_idx].supports_torch_lod)
            {
                building_light.VISUAL_LOD target_lod;
                float target_bt = 0f;
                if (cam_d <= light_manager.PARTICLE_LOD_DIST)
                {
                    target_lod = building_light.VISUAL_LOD.CLOSE_PARTICLES;
                    target_bt = Mathf.InverseLerp(light_manager.PARTICLE_FULL_DIST, light_manager.PARTICLE_LOD_DIST, cam_d);
                }
                else if (cam_d <= light_manager.MED_FLAME_LOD_DIST)
                {
                    target_lod = building_light.VISUAL_LOD.MED_FLAME_SHAPE;
                }
                else
                {
                    target_lod = building_light.VISUAL_LOD.FAR_EMBER_BALL;
                }

                if (target_lod != preview_lod)
                {
                    preview_lod = target_lod;
                    preview_blend_t = target_bt;
                    rebuild_current();
                }
                else if (target_lod == building_light.VISUAL_LOD.CLOSE_PARTICLES && Mathf.Abs(target_bt - preview_blend_t) > 0.01f)
                {
                    preview_blend_t = target_bt;
                    if (lit_mode)
                    {
                        building_light.set_particle_rate_scale(preview_ps, preview_ps_rates, 1f - preview_blend_t);
                        if (preview_core_rend != null)
                        {
                            bool show_core = preview_blend_t > 0.02f;
                            preview_core_rend.enabled = show_core;
                            if (show_core)
                            {
                                var tp = entries[selected_idx].parameters as building_light.torch_mesh_params;
                                building_light.apply_flame_alpha(preview_core_rend, ref preview_mpb, Mathf.SmoothStep(0f, 1f, preview_blend_t), tp);
                            }
                        }
                    }
                }
            }
            else if (!entries[selected_idx].supports_torch_lod && lit_mode && preview_core_rend != null)
            {
                float far_t = Mathf.InverseLerp(15f, 80f, cam_d);
                if (Mathf.Abs(far_t - preview_blend_t) > 0.015f)
                {
                    preview_blend_t = far_t;
                    var lp = entries[selected_idx].parameters as building_light.lantern_mesh_params;
                    building_light.apply_lantern_glow(preview_core_rend, ref preview_mpb, 1f - far_t * 0.65f, lp);
                }
            }
        }
    }

    void OnGUI()
    {
        if (entries.Count == 0) return;
        var entry = entries[selected_idx];

        GUILayout.BeginArea(new Rect(10f, 10f, 315f, Screen.height - 20f), GUI.skin.box);
        GUILayout.Label("<b>Procedural Prop Viewer</b>", rich_header());
        GUILayout.Label("Drag/AD: Orbit | WS/Scroll: Distance | RF: Height", small_label());
        GUILayout.Space(6f);

        // Prop selector buttons
        GUILayout.BeginHorizontal();
        for (int i = 0; i < entries.Count; ++i)
        {
            string label = i == selected_idx ? "[" + entries[i].name + "]" : entries[i].name;
            if (GUILayout.Button(label))
            {
                selected_idx = i;
                pivot = new Vector3(0f, i == 0 ? 0.65f : 0.35f, 0f);
                dist = i == 0 ? 2.6f : 1.4f;
                rebuild_current();
            }
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(4f);
        GUILayout.Label(string.Format("Mesh Stats: <b>{0} tris</b>  |  {1} verts", last_tris, last_verts), rich_label());
        GUILayout.Space(6f);

        // Stage toggles
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(night_mode ? "Lighting: NIGHT" : "Lighting: DAY"))
        {
            night_mode = !night_mode;
            apply_lighting_mode();
        }
        if (GUILayout.Button(lit_mode ? "Core: LIT" : "Core: UNLIT"))
        {
            lit_mode = !lit_mode;
            rebuild_current();
        }
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button(show_scale_ref ? "1.8m Ref: ON" : "1.8m Ref: OFF"))
        {
            show_scale_ref = !show_scale_ref;
            scale_ref_go.SetActive(show_scale_ref);
        }
        if (GUILayout.Button(spin_turntable ? "Spin: ON" : "Spin: OFF"))
            spin_turntable = !spin_turntable;
        GUILayout.EndHorizontal();

        if (entry.supports_torch_lod)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(auto_dist_lod ? "[Auto: Dist]" : "Auto: Dist"))
            {
                auto_dist_lod = !auto_dist_lod;
                if (auto_dist_lod && cam != null && prop_root != null)
                {
                    float d_now = Vector3.Distance(cam.transform.position, prop_root.position);
                    preview_lod = d_now <= light_manager.PARTICLE_LOD_DIST
                        ? building_light.VISUAL_LOD.CLOSE_PARTICLES
                        : (d_now <= light_manager.MED_FLAME_LOD_DIST
                            ? building_light.VISUAL_LOD.MED_FLAME_SHAPE
                            : building_light.VISUAL_LOD.FAR_EMBER_BALL);
                    rebuild_current();
                }
            }
            if (GUILayout.Button(!auto_dist_lod && preview_lod == building_light.VISUAL_LOD.CLOSE_PARTICLES ? "[Close]" : "Close"))
            {
                auto_dist_lod = false;
                preview_lod = building_light.VISUAL_LOD.CLOSE_PARTICLES;
                preview_blend_t = 0f;
                rebuild_current();
            }
            if (GUILayout.Button(!auto_dist_lod && preview_lod == building_light.VISUAL_LOD.MED_FLAME_SHAPE ? "[Med]" : "Med"))
            {
                auto_dist_lod = false;
                preview_lod = building_light.VISUAL_LOD.MED_FLAME_SHAPE;
                preview_blend_t = 0f;
                rebuild_current();
            }
            if (GUILayout.Button(!auto_dist_lod && preview_lod == building_light.VISUAL_LOD.FAR_EMBER_BALL ? "[Far]" : "Far"))
            {
                auto_dist_lod = false;
                preview_lod = building_light.VISUAL_LOD.FAR_EMBER_BALL;
                preview_blend_t = 0f;
                rebuild_current();
            }
            GUILayout.EndHorizontal();

            string lod_desc = preview_lod == building_light.VISUAL_LOD.CLOSE_PARTICLES && preview_blend_t > 0.02f
                ? string.Format("Crossfade ({0:0}%)", preview_blend_t * 100f)
                : preview_lod.ToString();
            GUILayout.Label(string.Format("Active LOD: <b>{0}</b>  (<=10m Fire | 10-25m Fade | 25-30m Shape | >30m Ball)",
                lod_desc), small_label());
        }

        // Camera distance slider available for ALL props (Torch LOD & Lantern distance glow softening)
        GUILayout.BeginHorizontal();
        GUILayout.Label("Cam Dist", GUILayout.Width(62f));
        dist = GUILayout.HorizontalSlider(dist, 0.8f, 75f);
        GUILayout.Label(string.Format("{0:0.0}m", dist), GUILayout.Width(44f));
        GUILayout.EndHorizontal();

        if (entry.supports_hanging)
        {
            if (GUILayout.Button(hang_mode ? "Mount: HANGING (Ceiling)" : "Mount: STANDING (Floor)"))
            {
                hang_mode = !hang_mode;
                pivot = new Vector3(0f, hang_mode ? 1.25f : 0.35f, 0f);
                rebuild_current();
            }
        }

        GUILayout.Space(8f);
        GUILayout.Label("<b>Auto-Generated Parameters</b>", rich_label());

        // Reflection-driven sliders for every [Range(min, max)] field on entry.parameters (with per-slider Reset)
        scroll_pos = GUILayout.BeginScrollView(scroll_pos, GUILayout.ExpandHeight(true));
        bool changed = draw_reflected_sliders(entry.parameters, entry.default_parameters);
        GUILayout.EndScrollView();

        if (changed) rebuild_current();

        GUILayout.Space(6f);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Reset Defaults"))
        {
            entry.parameters = entry.create_defaults();
            rebuild_current();
        }
        if (GUILayout.Button("Copy Values"))
        {
            GUIUtility.systemCopyBuffer = format_parameters(entry.name, entry.parameters);
            copy_feedback = "Copied to clipboard!";
            copy_feedback_timer = 2.0f;
        }
        GUILayout.EndHorizontal();

        if (copy_feedback_timer > 0f)
            GUILayout.Label("<color=#6ee787>" + copy_feedback + "</color>", rich_label());

        GUILayout.EndArea();
    }

    static bool draw_reflected_sliders(object param_obj, object default_obj)
    {
        if (param_obj == null) return false;
        bool changed = false;
        var fields = param_obj.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance);

        foreach (var f in fields)
        {
            var range = f.GetCustomAttribute<RangeAttribute>();
            string nice = format_field_name(f.Name);

            if (f.FieldType == typeof(float) && range != null)
            {
                float cur = (float)f.GetValue(param_obj);
                GUILayout.BeginHorizontal();
                GUILayout.Label(nice, GUILayout.Width(104f));
                float next = GUILayout.HorizontalSlider(cur, range.min, range.max);
                GUILayout.Label(next.ToString("0.000"), GUILayout.Width(40f));
                if (default_obj != null && GUILayout.Button("R", GUILayout.Width(22f)))
                    next = (float)f.GetValue(default_obj);
                GUILayout.EndHorizontal();
                if (Mathf.Abs(next - cur) > 0.0001f)
                {
                    f.SetValue(param_obj, next);
                    changed = true;
                }
            }
            else if (f.FieldType == typeof(int) && range != null)
            {
                int cur = (int)f.GetValue(param_obj);
                GUILayout.BeginHorizontal();
                GUILayout.Label(nice, GUILayout.Width(104f));
                int next = Mathf.RoundToInt(GUILayout.HorizontalSlider(cur, range.min, range.max));
                GUILayout.Label(next.ToString(), GUILayout.Width(40f));
                if (default_obj != null && GUILayout.Button("R", GUILayout.Width(22f)))
                    next = (int)f.GetValue(default_obj);
                GUILayout.EndHorizontal();
                if (next != cur)
                {
                    f.SetValue(param_obj, next);
                    changed = true;
                }
            }
            else if (f.FieldType == typeof(bool))
            {
                bool cur = (bool)f.GetValue(param_obj);
                GUILayout.BeginHorizontal();
                bool next = GUILayout.Toggle(cur, nice);
                if (default_obj != null && GUILayout.Button("R", GUILayout.Width(22f)))
                    next = (bool)f.GetValue(default_obj);
                GUILayout.EndHorizontal();
                if (next != cur)
                {
                    f.SetValue(param_obj, next);
                    changed = true;
                }
            }
        }
        return changed;
    }

    static string format_field_name(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        bool cap = true;
        for (int i = 0; i < raw.Length; ++i)
        {
            char c = raw[i];
            if (c == '_') { sb.Append(' '); cap = true; continue; }
            sb.Append(cap ? char.ToUpperInvariant(c) : c);
            cap = false;
        }
        return sb.ToString();
    }

    static string format_parameters(string title, object param_obj)
    {
        var sb = new StringBuilder();
        sb.Append(title).Append(" Params:\n");
        var fields = param_obj.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance);
        for (int i = 0; i < fields.Length; ++i)
        {
            var f = fields[i];
            object val = f.GetValue(param_obj);
            string v = val is float fv ? fv.ToString("0.000") : val.ToString();
            sb.Append(f.Name).Append('=').Append(v);
            if (i < fields.Length - 1) sb.Append(" | ");
        }
        return sb.ToString();
    }

    static GUIStyle _rich_header, _rich_label, _small_label;
    static GUIStyle rich_header() => _rich_header ??= new GUIStyle(GUI.skin.label) { richText = true, fontSize = 14 };
    static GUIStyle rich_label() => _rich_label ??= new GUIStyle(GUI.skin.label) { richText = true, fontSize = 12 };
    static GUIStyle small_label() => _small_label ??= new GUIStyle(GUI.skin.label) { richText = true, fontSize = 10, normal = { textColor = new Color(0.75f, 0.78f, 0.82f) } };
}
