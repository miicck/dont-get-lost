using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary> Standalone offline sandbox for previewing and tuning procedural NPC combat
/// animations, weapon grip/scale, hitstop, sparks, flash, squash & stretch, and knockback
/// with zero world generation or networking overhead. </summary>
public class combat_sandbox : MonoBehaviour
{
    // NonSerialized so updated code defaults aren't overwritten by old values saved in combat_sandbox.unity
    [System.NonSerialized] public float fighter_spacing = 0.90f;
    [System.NonSerialized] public float time_scale = 1.0f;
    [System.NonSerialized] public float weapon_scale = 0.75f;
    [System.NonSerialized] public Vector3 weapon_local_pos_offset = new Vector3(0.00f, -0.04f, -0.01f);
    [System.NonSerialized] public Vector3 weapon_local_rot_offset = new Vector3(90f, 0f, 0f);
    [System.NonSerialized] public Vector3 sheath_local_pos_offset = new Vector3(-0.12f, 0.01f, 0.00f);
    [System.NonSerialized] public Vector3 sheath_local_rot_offset = new Vector3(180f, 0f, 0f);
    [System.NonSerialized] public float attack_cycle_time = 0.9f;
    [System.NonSerialized] public float hitstop_seconds = 0.065f;
    [System.NonSerialized] public float impact_weight = 1.2f;
    [System.NonSerialized] public bool reset_positions_each_cycle = true;

    [Header("Camera Orbit & Pan")]
    public float camera_distance = 3.2f;
    public float camera_yaw = 0f;
    public float camera_pitch = 16f;
    public float orbit_sensitivity = 4f;
    public float pan_speed = 3.0f;
    Vector3 camera_pan_offset = Vector3.zero;

    // Sandbox UI state
    List<string> weapon_options = new List<string>();
    List<string> enemy_options = new List<string>();
    int selected_weapon_index = 0;
    int selected_enemy_index = 0;
    bool weapon_dropdown_open = false;
    bool enemy_dropdown_open = false;
    bool combat_stance_enabled = false;
    bool auto_duel_enabled = false;
    bool full_battle_active = false;
    bool full_battle_finished = false;
    bool use_collapse_death = true;
    string battle_winner_text = "";
    int settler_hp = 100;
    int settler_max_hp = 100;
    int enemy_hp = 100;
    int enemy_max_hp = 100;
    readonly List<GameObject> crumble_debris = new List<GameObject>();
    struct floating_dmg
    {
        public Vector3 world_pos;
        public string text;
        public Color color;
        public float age;
    }
    readonly List<floating_dmg> dmg_popups = new List<floating_dmg>();
    static Texture2D _ui_white_tex;
    bool show_xyz_gizmo = true;
    bool show_hit_zone_box = true;
    bool show_orient_markers = true;
    bool show_weapon_trail = true;
    bool edit_stance_hands_tab = true; // true = edit Stance Hand poses, false = edit Weapon-in-Hand grip offset
    float preview_hand_cup = 0.0f;     // Live cup/grip slider (0 = flat open, 1 = full closed circle) for non-combat / check poses
    bool override_hand_cup = false;
    melee_fight.COMBAT_STANCE selected_stance = melee_fight.COMBAT_STANCE.SWORD;
    melee_fight.ATTACK_HEIGHT selected_height = melee_fight.ATTACK_HEIGHT.MEDIUM;

    public enum SANDBOX_MODE
    {
        PICKER,
        NPC_SANDBOX,
        COMBAT_SANDBOX
    }
    SANDBOX_MODE current_mode = SANDBOX_MODE.PICKER;
    npc_sandbox npc_mode;

    public enum MODEL_POSE
    {
        NONE,
        T_POSE,
        A_POSE,
        ARMS_FORWARD,
        ARMS_UP,
        CROUCH,
        STRIDE
    }
    MODEL_POSE active_model_pose = MODEL_POSE.NONE;
    GameObject world_xyz_gizmo;
    List<GameObject> hand_axis_markers = new List<GameObject>();
    public class smooth_hand_mesh
    {
        public Mesh mesh;
        public Vector3[] work_verts;
        public float palm_sign;
        public bool is_right;
        public float last_grip = -999f;
    }
    List<smooth_hand_mesh> smooth_hands = new List<smooth_hand_mesh>();
    GameObject weapon_orient_markers;
    GameObject hit_zone_root;
    GameObject hit_zone_low;
    GameObject hit_zone_med;
    GameObject hit_zone_high;
    GameObject hit_zone_dir_arrow;
    Material mat_wire_neutral;
    Material mat_wire_active_red;
    Material mat_dir_arrow;

    // Smooth unsheath/sheath transition state
    const float DRAW_TRANSITION_TIME = 0.28f;
    float draw_transition_timer = -1f;
    bool draw_transition_drawing = false;
    bool weapon_currently_in_hand = false;

    // Single-shot attack playback & live Keypoint (1/2/3) editor
    bool playing_single_attack = false;
    bool scrub_mode = false;
    int editing_kp_index = -1; // 1 = Windup, 2 = Impact, 3 = Follow-through (-1 = none)
    melee_fight.ATTACK_TYPE active_single_attack = melee_fight.ATTACK_TYPE.SWORD_DIAGONAL_SLASH;
    float single_attack_phase = 0f;
    bool single_attack_swoosh_played = false;
    bool single_attack_hit_landed = false;

    character settler_char;
    character enemy_char;
    melee_weapon weapon_prefab;
    Transform held_weapon_root;
    weapon_trail held_weapon_trail;
    float applied_weapon_scale = -1f;
    bool applied_weapon_drawn = false;

    Vector3 settler_home;
    Vector3 enemy_home;

    float phase_settler = 0f;
    float phase_enemy = 0.45f;
    float pause_settler = 0f;
    float pause_enemy = 0f;
    bool swoosh_settler = false;
    bool swoosh_enemy = false;
    bool hit_settler = false;
    bool hit_enemy = false;
    int swing_settler = 0;
    int swing_enemy = 0;

    Rect panel_rect = new Rect(12, 12, 430, 640);
    Vector2 dropdown_scroll;
    Vector2 panel_scroll;
    Dictionary<string, string> text_buffers = new Dictionary<string, string>();
    float copy_feedback_until = -1f;

    void Start()
    {
        settler_home = Vector3.zero;
        enemy_home = new Vector3(fighter_spacing, 0f, 0f);

        // Populate weapon dropdown dynamically
        weapon_options.Add("none");
        foreach (var mw in Resources.LoadAll<melee_weapon>("items"))
            weapon_options.Add(mw.name);
        weapon_options.Sort((a, b) => a == "none" ? -1 : (b == "none" ? 1 : string.Compare(a, b)));
        int sword_idx = weapon_options.IndexOf("iron_sword");
        selected_weapon_index = sword_idx >= 0 ? sword_idx : 0;

        // Populate enemy dropdown
        string[] known_enemies = new string[]
        {
            "thin_zombie", "skeleton", "smoke_spider", "small_smoke_spider",
            "crocodile", "scorpion", "polar_bear"
        };
        foreach (var e in known_enemies)
            if (Resources.Load<character>("characters/" + e) != null)
                enemy_options.Add(e);
        if (enemy_options.Count == 0) enemy_options.Add("thin_zombie");

        // Ensure the sandbox camera has an AudioListener so procedural unsheath/sheath SFX are audible
        if (FindObjectOfType<AudioListener>() == null && Camera.main != null)
            Camera.main.gameObject.AddComponent<AudioListener>();

        // Create physical 3D XYZ axis tripod on the corner of the grass map + 3-section Target Hit-Zone Box
        create_world_xyz_gizmo();
        create_hit_zone_boxes();
        if (hit_zone_root != null) hit_zone_root.SetActive(false);

        // Attach companion NPC Model Sandbox controller; start on the 2-mode Picker screen
        npc_mode = GetComponent<npc_sandbox>();
        if (npc_mode == null) npc_mode = gameObject.AddComponent<npc_sandbox>();
        npc_mode.init(this);
        current_mode = SANDBOX_MODE.PICKER;
    }

    public bool show_xyz_gizmo_flag => show_xyz_gizmo;

    public void toggle_xyz_gizmo()
    {
        show_xyz_gizmo = !show_xyz_gizmo;
        if (world_xyz_gizmo != null) world_xyz_gizmo.SetActive(show_xyz_gizmo);
    }

    public void set_camera_view(float yaw, float pitch, float distance, Vector3 pan)
    {
        camera_yaw = yaw;
        camera_pitch = pitch;
        camera_distance = Mathf.Clamp(distance, 1.2f, 18f);
        camera_pan_offset = pan;
    }

    public void switch_mode(SANDBOX_MODE next)
    {
        if (current_mode == next) return;

        // Cleanly deactivate previous mode
        if (current_mode == SANDBOX_MODE.COMBAT_SANDBOX)
        {
            if (full_battle_active) stop_full_battle();
            weapon_trail.clear_on(settler_char);
            if (settler_char != null) settler_char.gameObject.SetActive(false);
            if (enemy_char != null) enemy_char.gameObject.SetActive(false);
            if (hit_zone_root != null) hit_zone_root.SetActive(false);
        }
        else if (current_mode == SANDBOX_MODE.NPC_SANDBOX)
        {
            if (npc_mode != null) npc_mode.exit_mode();
        }

        current_mode = next;
        Time.timeScale = 1f;

        if (current_mode == SANDBOX_MODE.NPC_SANDBOX)
        {
            if (npc_mode != null) npc_mode.enter_mode();
        }
        else if (current_mode == SANDBOX_MODE.COMBAT_SANDBOX)
        {
            if (settler_char == null)
                spawn_settler();
            else
                settler_char.gameObject.SetActive(true);
            if (enemy_char != null) enemy_char.gameObject.SetActive(true);
            refresh_hit_zone_boxes();
            set_camera_view(yaw: 0f, pitch: 16f, distance: 3.2f, pan: Vector3.zero);
        }
    }

    public void draw_mode_switcher_bar()
    {
        GUILayout.BeginHorizontal();
        bool in_npc = current_mode == SANDBOX_MODE.NPC_SANDBOX;
        bool in_combat = current_mode == SANDBOX_MODE.COMBAT_SANDBOX;
        if (GUILayout.Button(in_npc ? "[NPC Sandbox]" : "NPC Sandbox", GUILayout.Height(24)))
            switch_mode(SANDBOX_MODE.NPC_SANDBOX);
        if (GUILayout.Button(in_combat ? "[Combat Sandbox]" : "Combat Sandbox", GUILayout.Height(24)))
            switch_mode(SANDBOX_MODE.COMBAT_SANDBOX);
        GUILayout.EndHorizontal();
    }

    Material make_unlit_color_mat(Color c)
    {
        var m = new Material(Resources.Load<Material>("materials/green"));
        m.color = c;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
        return m;
    }

    void add_axis_bar(Transform parent, string axis_name, Vector3 dir, Color color, float length)
    {
        var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = axis_name;
        Destroy(bar.GetComponent<Collider>());
        bar.transform.SetParent(parent, false);
        bar.transform.localPosition = dir * (length * 0.5f);
        bar.transform.localRotation = Quaternion.FromToRotation(Vector3.up, dir);
        bar.transform.localScale = new Vector3(0.05f, length, 0.05f);
        bar.GetComponent<Renderer>().material = make_unlit_color_mat(color);

        // Tip cap so +direction is unmistakable
        var tip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        tip.name = axis_name + "_tip";
        Destroy(tip.GetComponent<Collider>());
        tip.transform.SetParent(parent, false);
        tip.transform.localPosition = dir * length;
        tip.transform.localScale = Vector3.one * 0.12f;
        tip.GetComponent<Renderer>().material = make_unlit_color_mat(color);
    }

    void create_world_xyz_gizmo()
    {
        if (world_xyz_gizmo != null) Destroy(world_xyz_gizmo);
        world_xyz_gizmo = new GameObject("World_XYZ_Indicator");
        // Place physically on the exact top-left corner of the 8m x 8m grass plane (when facing the NPC)
        world_xyz_gizmo.transform.position = new Vector3(-4.0f, 0.02f, -4.0f);

        var origin = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(origin.GetComponent<Collider>());
        origin.transform.SetParent(world_xyz_gizmo.transform, false);
        origin.transform.localScale = Vector3.one * 0.11f;
        origin.GetComponent<Renderer>().material = make_unlit_color_mat(Color.white);

        add_axis_bar(world_xyz_gizmo.transform, "X_Red", Vector3.right, new Color(1f, 0.2f, 0.2f), 0.75f);
        add_axis_bar(world_xyz_gizmo.transform, "Y_Green", Vector3.up, new Color(0.2f, 1f, 0.25f), 0.75f);
        add_axis_bar(world_xyz_gizmo.transform, "Z_Blue", Vector3.forward, new Color(0.25f, 0.55f, 1f), 0.75f);
        world_xyz_gizmo.SetActive(show_xyz_gizmo);
    }

    GameObject build_wireframe_box(Transform parent, string box_name, Vector3 centre, Vector3 size, Material mat)
    {
        var go = new GameObject(box_name);
        go.transform.SetParent(parent, false);
        Vector3 min = centre - size * 0.5f;
        Vector3 max = centre + size * 0.5f;

        Vector3 b0 = new Vector3(min.x, min.y, min.z);
        Vector3 b1 = new Vector3(max.x, min.y, min.z);
        Vector3 b2 = new Vector3(max.x, min.y, max.z);
        Vector3 b3 = new Vector3(min.x, min.y, max.z);
        Vector3 t0 = new Vector3(min.x, max.y, min.z);
        Vector3 t1 = new Vector3(max.x, max.y, min.z);
        Vector3 t2 = new Vector3(max.x, max.y, max.z);
        Vector3 t3 = new Vector3(min.x, max.y, max.z);

        Vector3[][] segs = new Vector3[][]
        {
            new[] { b0, b1, b2, b3, b0 },
            new[] { t0, t1, t2, t3, t0 },
            new[] { b0, t0 }, new[] { b1, t1 }, new[] { b2, t2 }, new[] { b3, t3 }
        };

        for (int i = 0; i < segs.Length; ++i)
        {
            var e = new GameObject("e_" + i);
            e.transform.SetParent(go.transform, false);
            var lr = e.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.positionCount = segs[i].Length;
            lr.SetPositions(segs[i]);
            lr.widthMultiplier = 0.018f;
            lr.material = mat;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
        }
        return go;
    }

    void set_wireframe_material(GameObject box, Material mat, float width)
    {
        if (box == null) return;
        foreach (var lr in box.GetComponentsInChildren<LineRenderer>())
        {
            lr.material = mat;
            lr.widthMultiplier = width;
        }
    }

    void create_hit_zone_boxes()
    {
        if (hit_zone_root != null) Destroy(hit_zone_root);

        mat_wire_neutral = make_unlit_color_mat(new Color(0.85f, 0.85f, 0.85f, 1f));
        mat_wire_active_red = make_unlit_color_mat(new Color(1f, 0.18f, 0.18f, 1f));
        mat_dir_arrow = make_unlit_color_mat(new Color(1f, 0.85f, 0.15f, 1f));

        hit_zone_root = new GameObject("Target_Hit_Zones");
        hit_zone_root.transform.position = new Vector3(fighter_spacing, 0f, 0f);
        hit_zone_root.transform.rotation = Quaternion.LookRotation(Vector3.right);

        // Human-sized base box split into Low (0..0.85m) and Medium (0.85..1.75m), plus High (1.75..2.60m) on top
        const float W = 0.72f;
        const float D = 0.72f;
        hit_zone_low = build_wireframe_box(hit_zone_root.transform, "Zone_Low", new Vector3(0f, 0.425f, 0f), new Vector3(W, 0.85f, D), mat_wire_neutral);
        hit_zone_med = build_wireframe_box(hit_zone_root.transform, "Zone_Medium", new Vector3(0f, 1.30f, 0f), new Vector3(W, 0.90f, D), mat_wire_active_red);
        hit_zone_high = build_wireframe_box(hit_zone_root.transform, "Zone_High", new Vector3(0f, 2.175f, 0f), new Vector3(W, 0.85f, D), mat_wire_active_red);

        // Attack direction arrow rendered inside the active hit-zone box
        hit_zone_dir_arrow = new GameObject("Attack_Direction_Arrow");
        hit_zone_dir_arrow.transform.SetParent(hit_zone_root.transform, false);
        var shaft = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(shaft.GetComponent<Collider>());
        shaft.transform.SetParent(hit_zone_dir_arrow.transform, false);
        shaft.transform.localScale = new Vector3(0.04f, 0.48f, 0.04f);
        shaft.GetComponent<Renderer>().material = mat_dir_arrow;

        var tip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(tip.GetComponent<Collider>());
        tip.transform.SetParent(hit_zone_dir_arrow.transform, false);
        tip.transform.localPosition = Vector3.up * 0.27f;
        tip.transform.localScale = Vector3.one * 0.11f;
        tip.GetComponent<Renderer>().material = mat_dir_arrow;
    }

    Vector3 attack_direction_local(melee_fight.ATTACK_TYPE atk)
    {
        // Local space of hit_zone_root: +Z = away from NPC (forward), +X = NPC right, +Y = up
        switch (atk)
        {
            case melee_fight.ATTACK_TYPE.SWORD_DIAGONAL_SLASH: return new Vector3(-0.75f, -0.66f, 0f).normalized;
            case melee_fight.ATTACK_TYPE.SWORD_HORIZONTAL_SLASH: return Vector3.left;
            case melee_fight.ATTACK_TYPE.SWORD_STAB: return Vector3.forward;
            case melee_fight.ATTACK_TYPE.AXE_OVERHEAD_CLEAVE: return Vector3.down;
            case melee_fight.ATTACK_TYPE.AXE_RIGHT_SWEEP: return Vector3.left;
            case melee_fight.ATTACK_TYPE.AXE_LEFT_SWEEP: return new Vector3(0.75f, -0.45f, 0.25f).normalized;
            case melee_fight.ATTACK_TYPE.FISTS_LEFT_JAB: return Vector3.forward;
            case melee_fight.ATTACK_TYPE.FISTS_RIGHT_CROSS: return Vector3.forward;
            case melee_fight.ATTACK_TYPE.FISTS_RIGHT_HOOK: return Vector3.left;
            default: return Vector3.forward;
        }
    }

    void refresh_hit_zone_boxes()
    {
        if (hit_zone_root == null) return;

        hit_zone_root.SetActive(show_hit_zone_box);
        if (!show_hit_zone_box) return;

        Vector3 fw = settler_char != null ? settler_char.transform.forward : Vector3.right;
        fw.y = 0f;
        if (fw.sqrMagnitude < 1e-4f) fw = Vector3.right;
        fw.Normalize();
        hit_zone_root.transform.position = settler_home + fw * fighter_spacing;
        hit_zone_root.transform.rotation = Quaternion.LookRotation(fw, Vector3.up);

        // Low & Medium form the human-sized base box; High adds the 3rd box on top
        hit_zone_low.SetActive(true);
        hit_zone_med.SetActive(true);
        hit_zone_high.SetActive(selected_height == melee_fight.ATTACK_HEIGHT.HIGH);

        set_wireframe_material(hit_zone_low, selected_height == melee_fight.ATTACK_HEIGHT.LOW ? mat_wire_active_red : mat_wire_neutral,
            selected_height == melee_fight.ATTACK_HEIGHT.LOW ? 0.024f : 0.014f);
        set_wireframe_material(hit_zone_med, selected_height == melee_fight.ATTACK_HEIGHT.MEDIUM ? mat_wire_active_red : mat_wire_neutral,
            selected_height == melee_fight.ATTACK_HEIGHT.MEDIUM ? 0.024f : 0.014f);
        set_wireframe_material(hit_zone_high, mat_wire_active_red, 0.024f);

        // Position & orient the yellow attack direction arrow in the centre of the active red box
        float y = selected_height == melee_fight.ATTACK_HEIGHT.LOW ? 0.425f
                : (selected_height == melee_fight.ATTACK_HEIGHT.HIGH ? 2.175f : 1.30f);
        hit_zone_dir_arrow.transform.localPosition = new Vector3(0f, y, 0f);
        hit_zone_dir_arrow.transform.localRotation = Quaternion.FromToRotation(Vector3.up, attack_direction_local(active_single_attack));
    }

    void spawn_settler()
    {
        if (settler_char != null) Destroy(settler_char.gameObject);

        var sp = Resources.Load<character>("characters/settler");
        if (sp == null)
        {
            Debug.LogError("Combat Sandbox: could not load characters/settler");
            return;
        }

        settler_home = Vector3.zero;
        settler_char = Instantiate(sp, settler_home, Quaternion.LookRotation(Vector3.right));
        settler_char.enabled = false;
        add_hand_markers(settler_char);
        apply_selected_weapon();
    }

    void add_mini_axes(Transform parent, float offset_dist, float dot_size)
    {
        // Subtle RGB orientation dots (+X Red, +Y Green, +Z Blue) — no bulky bars
        Vector3[] dirs = { Vector3.right, Vector3.up, Vector3.forward };
        Color[] cols = { new Color(1f, 0.25f, 0.25f), new Color(0.25f, 1f, 0.3f), new Color(0.3f, 0.6f, 1f) };
        for (int i = 0; i < 3; ++i)
        {
            var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(dot.GetComponent<Collider>());
            dot.transform.SetParent(parent, false);
            dot.transform.localPosition = dirs[i] * offset_dist;
            dot.transform.localScale = Vector3.one * dot_size;
            dot.GetComponent<Renderer>().material = make_unlit_color_mat(cols[i]);
        }
    }

    Material get_character_skin_material(character c)
    {
        if (c != null)
        {
            var sk = c.GetComponentInChildren<skin>();
            if (sk != null)
            {
                var r = sk.GetComponent<Renderer>();
                if (r != null && r.sharedMaterial != null)
                    return r.sharedMaterial;
            }
        }
        return Resources.Load<Material>("materials/standard_shader/skin")
            ?? make_unlit_color_mat(new Color(0.82f, 0.65f, 0.52f, 1f));
    }

    // Main hand ring cross-sections: (half_thickness_x, half_width_z, superellipse_exp)
    static readonly float[] HAND_RING_RX  = { 0.017f, 0.018f, 0.016f, 0.014f, 0.012f, 0.010f, 0.005f };
    static readonly float[] HAND_RING_RZ  = { 0.020f, 0.024f, 0.031f, 0.032f, 0.030f, 0.024f, 0.014f };
    static readonly float[] HAND_RING_EXP = { 1.00f,  0.92f,  0.78f,  0.74f,  0.74f,  0.80f,  0.92f  };
    static readonly float[] HAND_SEG_LEN  = { 0.020f, 0.026f, 0.026f, 0.028f, 0.024f, 0.014f }; // r0->r1 .. r5->r6
    // Target cumulative bend angles (deg) at grip=1.0: negative = palm bows outward (-palm_sign*X),
    // positive = fingers curl around bottom & up front of the X=0 cup hole in line with the forearm
    static readonly float[] HAND_SEG_ANG1 = { 0f, -36f, -24f, 44f, 118f, 168f };

    // 2-segment thumb ring cross-sections & segment lengths
    static readonly float[] THUMB_RING_RX = { 0.012f, 0.011f, 0.010f, 0.008f, 0.005f };
    static readonly float[] THUMB_RING_RZ = { 0.014f, 0.013f, 0.011f, 0.009f, 0.006f };
    static readonly float[] THUMB_SEG_LEN = { 0.018f, 0.018f, 0.015f, 0.009f }; // T0->T1 .. T3->T4

    /// <summary> Builds ONE continuous smooth low-poly lofted hand mesh (wrist -> palm -> fingers -> rounded tip
    /// + 2-segment articulated thumb) with a kinematic spine so cupping bows the palm slightly outward,
    /// keeps the cup hole centered in line with the forearm, and bends the thumb oppositely parallel to the index side. </summary>
    static smooth_hand_mesh build_smooth_hand_mesh(float palm_sign, bool is_right)
    {
        const int SIDES = 8;
        const int MAIN_RINGS = 7;
        const int THUMB_RINGS = 5;
        // Main: 7*8 + wrist_cap + tip = 58 verts; Thumb: 5*8 + base_cap + tip = 42 verts -> 100 verts total
        int total_verts = MAIN_RINGS * SIDES + 2 + THUMB_RINGS * SIDES + 2;
        var tris = new List<int>(440);

        void stitch_rings(int r0, int r1)
        {
            for (int k = 0; k < SIDES; ++k)
            {
                int kn = (k + 1) % SIDES;
                int v00 = r0 + k;
                int v01 = r0 + kn;
                int v10 = r1 + k;
                int v11 = r1 + kn;
                tris.Add(v00); tris.Add(v01); tris.Add(v11);
                tris.Add(v00); tris.Add(v11); tris.Add(v10);
            }
        }

        // Main hand triangles
        int r_base = 0;
        for (int r = 0; r < MAIN_RINGS - 1; ++r)
            stitch_rings(r_base + r * SIDES, r_base + (r + 1) * SIDES);

        int wrist_cap_idx = MAIN_RINGS * SIDES;
        for (int k = 0; k < SIDES; ++k)
        {
            int kn = (k + 1) % SIDES;
            tris.Add(r_base + kn); tris.Add(r_base + k); tris.Add(wrist_cap_idx);
        }

        int tip_idx = wrist_cap_idx + 1;
        int last_ring = (MAIN_RINGS - 1) * SIDES;
        for (int k = 0; k < SIDES; ++k)
        {
            int kn = (k + 1) % SIDES;
            tris.Add(last_ring + k); tris.Add(last_ring + kn); tris.Add(tip_idx);
        }

        // 2-segment thumb triangles
        int thumb_start = tip_idx + 1;
        for (int r = 0; r < THUMB_RINGS - 1; ++r)
            stitch_rings(thumb_start + r * SIDES, thumb_start + (r + 1) * SIDES);

        int t_base_cap_idx = thumb_start + THUMB_RINGS * SIDES;
        for (int k = 0; k < SIDES; ++k)
        {
            int kn = (k + 1) % SIDES;
            tris.Add(thumb_start + kn); tris.Add(thumb_start + k); tris.Add(t_base_cap_idx);
        }

        int t_tip_idx = t_base_cap_idx + 1;
        int t_last = thumb_start + (THUMB_RINGS - 1) * SIDES;
        for (int k = 0; k < SIDES; ++k)
        {
            int kn = (k + 1) % SIDES;
            tris.Add(t_last + k); tris.Add(t_last + kn); tris.Add(t_tip_idx);
        }

        var sh = new smooth_hand_mesh
        {
            mesh = new Mesh { name = "smooth_lowpoly_hand" },
            work_verts = new Vector3[total_verts],
            palm_sign = palm_sign,
            is_right = is_right
        };
        sh.mesh.MarkDynamic();
        write_hand_verts_for_grip(sh, 0f);
        sh.mesh.SetVertices(sh.work_verts);
        sh.mesh.SetTriangles(tris, 0);
        sh.mesh.RecalculateNormals();
        sh.mesh.RecalculateBounds();
        sh.last_grip = 0f;
        return sh;
    }

    static void write_hand_verts_for_grip(smooth_hand_mesh sh, float g)
    {
        const int SIDES = 8;
        const int MAIN_RINGS = 7;
        const int THUMB_RINGS = 5;
        float s = sh.palm_sign;
        Vector3[] verts = sh.work_verts;

        // --- 1. Main hand kinematic spine (constant segment lengths at every grip 0..1) ---
        Vector3[] m_pos = new Vector3[MAIN_RINGS];
        float[] m_ang = new float[MAIN_RINGS];
        m_pos[0] = new Vector3(0f, +0.024f, 0f);
        m_ang[0] = 0f;

        for (int i = 0; i < MAIN_RINGS - 1; ++i)
        {
            float seg_deg = HAND_SEG_ANG1[i] * g;
            float rad = seg_deg * Mathf.Deg2Rad;
            Vector3 step = new Vector3(s * Mathf.Sin(rad), -Mathf.Cos(rad), 0f) * HAND_SEG_LEN[i];
            m_pos[i + 1] = m_pos[i] + step;
            // Smooth ring normal tilt as average of incoming and outgoing segment angles
            float next_deg = (i + 1 < HAND_SEG_ANG1.Length) ? HAND_SEG_ANG1[i + 1] * g : seg_deg;
            m_ang[i + 1] = (i == MAIN_RINGS - 2) ? seg_deg : 0.5f * (seg_deg + next_deg);
        }

        int idx = 0;
        for (int r = 0; r < MAIN_RINGS; ++r)
        {
            Quaternion rot = Quaternion.Euler(0f, 0f, s * m_ang[r]);
            float rx = HAND_RING_RX[r];
            float rz = HAND_RING_RZ[r];
            float exp = HAND_RING_EXP[r];
            for (int k = 0; k < SIDES; ++k)
            {
                float a = (k / (float)SIDES) * Mathf.PI * 2f;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                Vector3 local_pt = new Vector3(
                    Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), exp) * rx,
                    0f,
                    Mathf.Sign(sa) * Mathf.Pow(Mathf.Abs(sa), exp) * rz);
                verts[idx++] = m_pos[r] + rot * local_pt;
            }
        }

        // Wrist cap
        verts[idx++] = new Vector3(0f, +0.027f, 0f);
        // Fingertip vertex
        float tip_rad = (188f * g) * Mathf.Deg2Rad;
        verts[idx++] = m_pos[MAIN_RINGS - 1] + new Vector3(s * Mathf.Sin(tip_rad), -Mathf.Cos(tip_rad), 0f) * 0.006f;

        // --- 2. 2-Segment Thumb kinematic spine (stays parallel to +Z index edge, bends opposite to meet fingertips) ---
        Vector3 t_open_dir = new Vector3(s * 0.16f, -0.74f, 0.65f).normalized;
        Vector3[] t_cup_dirs =
        {
            new Vector3(s * 0.72f, -0.10f,  0.68f).normalized, // T0->T1: emerge to +Z index edge & forward
            new Vector3(s * 0.96f, -0.22f,  0.16f).normalized, // T1->T2: arch over top of X=0 cup hole (parallel to index side)
            new Vector3(-s * 0.08f, -0.99f, -0.10f).normalized, // T2->T3: bend DOWN opposite to fingers
            new Vector3(-s * 0.35f, -0.92f, -0.16f).normalized  // T3->T4: curl slightly inward to meet fingertips
        };

        Vector3[] t_pos = new Vector3[THUMB_RINGS];
        Vector3[] t_seg_dir = new Vector3[THUMB_RINGS - 1];
        // Root follows the slight outward palm bow so the thumb never detaches from the palm
        t_pos[0] = Vector3.Lerp(m_pos[1], m_pos[2], 0.45f) + new Vector3(0f, 0f, 0.015f);

        for (int i = 0; i < THUMB_RINGS - 1; ++i)
        {
            t_seg_dir[i] = Vector3.Slerp(t_open_dir, t_cup_dirs[i], g).normalized;
            t_pos[i + 1] = t_pos[i] + t_seg_dir[i] * THUMB_SEG_LEN[i];
        }

        for (int r = 0; r < THUMB_RINGS; ++r)
        {
            Vector3 tan = (r == 0) ? t_seg_dir[0]
                        : (r == THUMB_RINGS - 1) ? t_seg_dir[THUMB_RINGS - 2]
                        : (t_seg_dir[r - 1] + t_seg_dir[r]).normalized;
            Quaternion rot = Quaternion.FromToRotation(Vector3.down, tan);
            float rx = THUMB_RING_RX[r];
            float rz = THUMB_RING_RZ[r];
            for (int k = 0; k < SIDES; ++k)
            {
                float a = (k / (float)SIDES) * Mathf.PI * 2f;
                Vector3 local_pt = new Vector3(Mathf.Cos(a) * rx, 0f, Mathf.Sin(a) * rz);
                verts[idx++] = t_pos[r] + rot * local_pt;
            }
        }

        // Thumb base cap & tip cap
        verts[idx++] = t_pos[0] - t_seg_dir[0] * 0.003f;
        verts[idx++] = t_pos[THUMB_RINGS - 1] + t_seg_dir[THUMB_RINGS - 2] * 0.004f;
    }

    void clear_smooth_hands()
    {
        for (int i = 0; i < smooth_hands.Count; ++i)
            if (smooth_hands[i].mesh != null) Destroy(smooth_hands[i].mesh);
        smooth_hands.Clear();
    }

    void add_hand_markers(character c)
    {
        hand_axis_markers.Clear();
        clear_smooth_hands();
        if (c == null) return;
        Material skin_mat = get_character_skin_material(c);

        // Single continuous smooth low-poly hand mesh per hand (matches the foot's blended low-poly style)
        foreach (var a in c.GetComponentsInChildren<arm>())
        {
            if (a.hand == null) continue;
            bool is_right = Vector3.Dot(a.transform.position - c.transform.position, c.transform.right) > 0f;
            float palm_sign = is_right ? -1f : 1f; // -X is palm on right hand, +X is palm on left hand

            var sh = build_smooth_hand_mesh(palm_sign, is_right);
            smooth_hands.Add(sh);

            var hand_go = new GameObject("hand_smooth_lowpoly");
            hand_go.transform.position = a.hand.position;
            hand_go.transform.rotation = a.hand.rotation;
            hand_go.AddComponent<MeshFilter>().sharedMesh = sh.mesh;
            hand_go.AddComponent<MeshRenderer>().sharedMaterial = skin_mat;
            hand_go.transform.SetParent(a.hand, worldPositionStays: true);

            // Subtle RGB dots on the hand so wrist pitch/yaw/roll directions stay readable without clutter
            var triad = new GameObject("hand_axes");
            triad.transform.position = a.hand.position;
            triad.transform.rotation = a.hand.rotation;
            add_mini_axes(triad.transform, 0.085f, 0.020f);
            triad.transform.SetParent(a.hand, worldPositionStays: true);
            triad.SetActive(show_orient_markers);
            hand_axis_markers.Add(triad);
        }
    }

    /// <summary> Attaches single continuous smooth low-poly procedural hands to every arm on a character,
    /// scaled cleanly to height_scale and tinted with skin_col. </summary>
    public static void attach_smooth_hands_to(
        character c, Material base_skin_mat, Color skin_col, float height_scale, List<smooth_hand_mesh> out_hands)
    {
        if (c == null || out_hands == null) return;
        foreach (var a in c.GetComponentsInChildren<arm>())
        {
            if (a.hand == null) continue;
            bool is_right = Vector3.Dot(a.transform.position - c.transform.position, c.transform.right) > 0f;
            float palm_sign = is_right ? -1f : 1f;

            var sh = build_smooth_hand_mesh(palm_sign, is_right);
            out_hands.Add(sh);

            var hand_go = new GameObject("hand_smooth_lowpoly");
            hand_go.transform.position = a.hand.position;
            hand_go.transform.rotation = a.hand.rotation;
            hand_go.transform.localScale = Vector3.one * height_scale;
            hand_go.AddComponent<MeshFilter>().sharedMesh = sh.mesh;
            var mr = hand_go.AddComponent<MeshRenderer>();
            if (base_skin_mat != null) mr.sharedMaterial = base_skin_mat;
            utils.set_color(mr.material, skin_col);
            hand_go.AddComponent<skin>();
            hand_go.transform.SetParent(a.hand, worldPositionStays: true);
        }
    }

    public static void update_smooth_hands_list(List<smooth_hand_mesh> hands, float right_grip, float left_grip)
    {
        if (hands == null) return;
        for (int h = 0; h < hands.Count; ++h)
        {
            var sh = hands[h];
            if (sh.mesh == null) continue;

            float g = Mathf.Clamp01(sh.is_right ? right_grip : left_grip);
            if (Mathf.Abs(sh.last_grip - g) < 0.002f) continue;
            sh.last_grip = g;

            write_hand_verts_for_grip(sh, g);
            sh.mesh.SetVertices(sh.work_verts);
            sh.mesh.RecalculateNormals();
            sh.mesh.RecalculateBounds();
        }
    }

    /// <summary> Smoothly cups/grips each hand independently from 0.0 (completely flat open hand)
    /// to 1.0 (full O-shaped cup centered on the forearm line, with the 2-segment thumb meeting the fingertips). </summary>
    void update_hand_grip(float right_grip, float left_grip)
    {
        update_smooth_hands_list(smooth_hands, right_grip, left_grip);
    }

    void reset_weapon_transforms()
    {
        weapon_scale = 0.75f;
        weapon_local_pos_offset = new Vector3(0.00f, -0.04f, -0.01f);
        weapon_local_rot_offset = new Vector3(90f, 0f, 0f);
        sheath_local_pos_offset = new Vector3(-0.12f, 0.01f, 0.00f);
        sheath_local_rot_offset = new Vector3(180f, 0f, 0f);

        // Clear numeric buffers so every input box refreshes to the reset defaults
        string[] keys = { "weapon_scale", "hp_x", "hp_y", "hp_z", "hr_x", "hr_y", "hr_z", "sp_x", "sp_y", "sp_z", "sr_x", "sr_y", "sr_z" };
        foreach (var k in keys) text_buffers.Remove(k);
        attach_weapon();
    }

    void spawn_enemy()
    {
        despawn_enemy();
        if (enemy_options.Count == 0) return;

        string enemy_name = enemy_options[selected_enemy_index];
        var ep = Resources.Load<character>("characters/" + enemy_name);
        if (ep == null)
        {
            Debug.LogError("Combat Sandbox: could not load characters/" + enemy_name);
            return;
        }

        // Keep NPC stationary at origin and spawn enemy directly in front of them
        Vector3 fw = settler_char != null ? settler_char.transform.forward : Vector3.right;
        fw.y = 0f;
        if (fw.sqrMagnitude < 1e-4f) fw = Vector3.right;
        fw.Normalize();

        enemy_home = settler_home + fw * fighter_spacing;
        enemy_char = Instantiate(ep, enemy_home, Quaternion.LookRotation(-fw));
        enemy_char.enabled = false;

        phase_settler = 0f;
        phase_enemy = 0.45f;
        swoosh_settler = false;
        swoosh_enemy = false;
        hit_settler = false;
        hit_enemy = false;
        swing_settler = 0;
        swing_enemy = 0;
    }

    void despawn_enemy()
    {
        clear_crumble_debris();
        if (enemy_char != null)
        {
            Destroy(enemy_char.gameObject);
            enemy_char = null;
        }

        // Keep NPC in place and reset their rotation cleanly
        if (settler_char != null)
        {
            settler_char.transform.position = settler_home;
            settler_char.transform.rotation = Quaternion.LookRotation(Vector3.right);
        }
    }

    void clear_crumble_debris()
    {
        for (int i = 0; i < crumble_debris.Count; ++i)
            if (crumble_debris[i] != null) Destroy(crumble_debris[i]);
        crumble_debris.Clear();
    }

    void start_full_battle()
    {
        clear_crumble_debris();
        dmg_popups.Clear();

        active_model_pose = MODEL_POSE.NONE;
        auto_duel_enabled = false;
        playing_single_attack = false;
        scrub_mode = false;
        editing_kp_index = -1;
        draw_transition_timer = -1f;

        // Fresh upright fighters for every battle / rematch
        combat_stance_enabled = true;
        weapon_currently_in_hand = true;
        spawn_settler();
        spawn_enemy();

        settler_max_hp = settler_char != null ? Mathf.Max(settler_char.max_health, 100) : 100;
        settler_hp = settler_max_hp;
        enemy_max_hp = enemy_char != null ? Mathf.Max(enemy_char.max_health, 20) : 100;
        enemy_hp = enemy_max_hp;

        phase_settler = 0f;
        phase_enemy = 0f;
        pause_settler = 0.20f;
        pause_enemy = 0.65f; // Stagger opening strikes so both fighters don't swing in lockstep
        swoosh_settler = false;
        swoosh_enemy = false;
        hit_settler = false;
        hit_enemy = false;
        swing_settler = 0;
        swing_enemy = 0;

        full_battle_active = true;
        full_battle_finished = false;
        battle_winner_text = "";
    }

    void stop_full_battle()
    {
        full_battle_active = false;
        full_battle_finished = false;
        battle_winner_text = "";
        dmg_popups.Clear();
        clear_crumble_debris();

        // Restore upright settler & clear any dead enemy
        spawn_settler();
        if (enemy_char != null)
            spawn_enemy();
    }

    void spawn_crumble_death(character dying, Vector3 hit_dir, bool is_settler)
    {
        if (dying == null) return;
        weapon_trail.clear_on(dying);
        combat_audio.play_death(dying.transform.position + Vector3.up * 0.8f, is_settler, dying);
        combat_feedback.spawn_ground_dust(dying.transform.position);

        Vector3 push = hit_dir;
        push.y = 0f;
        push = push.sqrMagnitude > 1e-4f ? push.normalized : -dying.transform.forward;

        var root = new GameObject("crumble_death_pieces");
        crumble_debris.Add(root);

        foreach (var mr in dying.GetComponentsInChildren<MeshRenderer>())
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            if (mr.transform.parent != null && (mr.transform.parent.name == "hand_axes" || mr.transform.parent.name == "weapon_orient_markers"))
                continue;

            var piece = new GameObject("piece_" + mr.name);
            piece.transform.SetParent(root.transform, false);
            piece.transform.position = mr.transform.position;
            piece.transform.rotation = mr.transform.rotation;
            piece.transform.localScale = mr.transform.lossyScale;

            piece.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            piece.AddComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
            var bc = piece.AddComponent<BoxCollider>();
            var rb = piece.AddComponent<Rigidbody>();
            rb.maxAngularVelocity = 3f;
            rb.velocity = push * Random.Range(1.2f, 2.8f) + Vector3.up * Random.Range(0.6f, 1.8f) + Random.insideUnitSphere * 0.6f;

            mr.enabled = false;
        }
    }

    void trigger_battle_hit(character attacker, character defender, bool attacker_is_settler, melee_fight.COMBAT_STANCE stance)
    {
        if (attacker == null || defender == null) return;

        int dmg = attacker_is_settler
            ? Mathf.Max(attacker.attack_damage, 5) + (weapon_prefab != null ? weapon_prefab.damage : 0)
            : Mathf.Max(attacker.attack_damage, 5);

        bool killing_blow;
        if (attacker_is_settler)
        {
            enemy_hp = Mathf.Max(0, enemy_hp - dmg);
            killing_blow = (enemy_hp <= 0);
        }
        else
        {
            settler_hp = Mathf.Max(0, settler_hp - dmg);
            killing_blow = (settler_hp <= 0);
        }

        Vector3 hit_dir = defender.transform.position - attacker.transform.position;
        Vector3 contact = Vector3.Lerp(attacker.transform.position, defender.transform.position, 0.65f)
            + Vector3.up * (defender.height * 0.65f);

        float freeze = killing_blow ? 0.095f : hitstop_seconds;
        float weight = killing_blow ? 1.65f : (attacker_is_settler ? impact_weight : impact_weight * 0.85f);

        attacker.apply_hitstop(freeze);
        defender.apply_hitstop(freeze);

        combat_feedback.get_or_add(attacker).trigger_flash(new Color(1f, 0.95f, 0.8f, 1f), 0.055f);
        weapon_trail.pulse_impact_on(attacker);
        combat_feedback.spawn_impact_sparks(contact, hit_dir, weight);
        combat_audio.play_hit(contact, stance, weight, defender, killing_blow);

        dmg_popups.Add(new floating_dmg
        {
            world_pos = contact + Vector3.up * 0.25f + Random.insideUnitSphere * 0.12f,
            text = "-" + dmg,
            color = attacker_is_settler ? new Color(1f, 0.9f, 0.35f) : new Color(1f, 0.35f, 0.3f),
            age = 0f
        });

        if (killing_blow)
        {
            full_battle_finished = true;
            weapon_trail.set_emitting_on(settler_char, false);
            string winner = attacker_is_settler
                ? "SETTLER WINS!"
                : ((string.IsNullOrEmpty(attacker.display_name) ? enemy_options[selected_enemy_index] : attacker.display_name).ToUpperInvariant() + " WINS!");
            battle_winner_text = winner;

            bool defender_is_settler = !attacker_is_settler;
            if (use_collapse_death)
                combat_feedback.get_or_add(defender).play_death_collapse(hit_dir, defender_is_settler, defender);
            else
                spawn_crumble_death(defender, hit_dir, defender_is_settler);
        }
        else
        {
            combat_feedback.get_or_add(defender).play_hit_reaction(hit_dir, weight);
        }
    }

    void apply_selected_weapon()
    {
        string wname = weapon_options[selected_weapon_index];
        weapon_prefab = wname == "none" ? null : Resources.Load<melee_weapon>("items/" + wname);
        selected_stance = melee_fight.stance_for_weapon(weapon_prefab);
        sync_attack_to_stance();
        clear_stance_text_buffers();
        attach_weapon();
    }

    void select_stance_and_weapon(melee_fight.COMBAT_STANCE stance)
    {
        selected_stance = stance;

        if (stance == melee_fight.COMBAT_STANCE.FISTS)
        {
            int none_idx = weapon_options.IndexOf("none");
            selected_weapon_index = none_idx >= 0 ? none_idx : 0;
            weapon_prefab = null;
        }
        else if (melee_fight.stance_for_weapon(weapon_prefab) != stance)
        {
            string preferred = stance == melee_fight.COMBAT_STANCE.AXE ? "iron_axe" : "iron_sword";
            int picked = weapon_options.IndexOf(preferred);
            if (picked < 0)
            {
                for (int i = 0; i < weapon_options.Count; ++i)
                {
                    if (weapon_options[i] == "none") continue;
                    var mw = Resources.Load<melee_weapon>("items/" + weapon_options[i]);
                    if (melee_fight.stance_for_weapon(mw) == stance)
                    {
                        picked = i;
                        break;
                    }
                }
            }
            if (picked >= 0)
            {
                selected_weapon_index = picked;
                weapon_prefab = Resources.Load<melee_weapon>("items/" + weapon_options[picked]);
            }
        }

        sync_attack_to_stance();
        clear_stance_text_buffers();
        attach_weapon();
    }

    void sync_attack_to_stance()
    {
        var attacks = melee_fight.attacks_for_stance(selected_stance);
        if (attacks.Length > 0 && System.Array.IndexOf(attacks, active_single_attack) < 0)
        {
            active_single_attack = attacks[0];
            editing_kp_index = -1;
            scrub_mode = false;
            playing_single_attack = false;
        }
    }

    void clear_stance_text_buffers()
    {
        string[] keys =
        {
            "st_rx", "st_ry", "st_rz", "st_rebend", "st_reout", "st_rebf", "st_rwx", "st_rwy", "st_rwz", "st_rgrip",
            "st_lx", "st_ly", "st_lz", "st_lebend", "st_leout", "st_lebf", "st_lwx", "st_lwy", "st_lwz", "st_lgrip",
            "st_yaw"
        };
        foreach (var k in keys) text_buffers.Remove(k);
    }

    string format_stance_for_copy()
    {
        var p = combat_anim_clip.get_stance_pose(selected_stance);
        return string.Format(
            "Stance: {0}\n" +
            "Right Hand=({1:0.00}, {2:0.00}, {3:0.00}) | Right Wrist=({4:0.#}, {5:0.#}, {6:0.#}) | R Grip={7:0.00} | R ElbowOut={8:0.#}\n" +
            "Left Hand=({9:0.00}, {10:0.00}, {11:0.00}) | Left Wrist=({12:0.#}, {13:0.#}, {14:0.#}) | L Grip={15:0.00} | L ElbowOut={16:0.#} | Torso Yaw={17:0.#}",
            selected_stance,
            p.right_hand.x, p.right_hand.y, p.right_hand.z,
            p.right_wrist.x, p.right_wrist.y, p.right_wrist.z, p.right_grip, p.right_elbow_out,
            p.left_hand.x, p.left_hand.y, p.left_hand.z,
            p.left_wrist.x, p.left_wrist.y, p.left_wrist.z, p.left_grip, p.left_elbow_out,
            p.torso_yaw
        );
    }

    Transform find_right_hand(character c)
    {
        foreach (var a in c.GetComponentsInChildren<arm>())
        {
            if (a.hand == null) continue;
            Vector3 delta = a.transform.position - c.transform.position;
            if (Vector3.Dot(delta, c.transform.right) > 0f)
                return a.hand;
        }
        return null;
    }

    Transform find_belt_anchor(character c)
    {
        var b = c.GetComponentInChildren<body>();
        return b != null ? b.transform : c.transform;
    }

    void toggle_combat_stance()
    {
        active_model_pose = MODEL_POSE.NONE;
        combat_stance_enabled = !combat_stance_enabled;
        playing_single_attack = false;
        scrub_mode = false;
        editing_kp_index = -1;
        draw_transition_drawing = combat_stance_enabled;
        draw_transition_timer = 0f;

        if (settler_char != null && weapon_prefab != null)
        {
            if (combat_stance_enabled)
                combat_audio.play_unsheath(settler_char.transform.position, selected_stance);
            else
                combat_audio.play_sheath(settler_char.transform.position, selected_stance);
        }
    }

    void trigger_single_attack(melee_fight.ATTACK_TYPE atk)
    {
        active_model_pose = MODEL_POSE.NONE;
        if (!combat_stance_enabled)
            toggle_combat_stance();

        // Finish draw immediately if an attack is triggered mid-draw
        if (draw_transition_timer >= 0f)
        {
            draw_transition_timer = -1f;
            weapon_currently_in_hand = true;
            attach_weapon();
        }

        active_single_attack = atk;
        single_attack_phase = 0f;
        single_attack_swoosh_played = false;
        single_attack_hit_landed = false;
        scrub_mode = false;
        editing_kp_index = -1;
        playing_single_attack = true;
        weapon_trail.clear_on(settler_char);
        refresh_hit_zone_boxes();
    }

    void select_keypoint_for_edit(int kp_idx)
    {
        active_model_pose = MODEL_POSE.NONE;
        var attacks = melee_fight.attacks_for_stance(selected_stance);
        if (System.Array.IndexOf(attacks, active_single_attack) < 0)
            active_single_attack = attacks[0];

        var clip = combat_anim_clip.get(active_single_attack);
        if (kp_idx < 1 || kp_idx >= clip.keypoints.Length - 1) return;

        editing_kp_index = kp_idx;
        scrub_mode = true;
        playing_single_attack = false;
        single_attack_phase = clip.keypoints[kp_idx].time;

        // Clear numeric buffers so sliders refresh cleanly to this keypoint's values
        text_buffers.Remove("kp_hx"); text_buffers.Remove("kp_hy"); text_buffers.Remove("kp_hz");
        text_buffers.Remove("kp_ebend"); text_buffers.Remove("kp_eout"); text_buffers.Remove("kp_ebf");
        text_buffers.Remove("kp_wx"); text_buffers.Remove("kp_wy"); text_buffers.Remove("kp_wz");
        text_buffers.Remove("kp_tw"); text_buffers.Remove("phase_scrub");
    }

    string format_keypoints_for_copy(melee_fight.ATTACK_TYPE atk)
    {
        var clip = combat_anim_clip.get(atk);
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.AppendLine("Attack: " + melee_fight.attack_display_name(atk) + " (" + atk + ")");
        for (int i = 1; i < clip.keypoints.Length - 1; ++i)
        {
            var kp = clip.keypoints[i];
            sb.AppendFormat(
                "KP {0} (t={1:0.00}): Hand=({2:0.00}, {3:0.00}, {4:0.00}) | Wrist=({5:0.#}, {6:0.#}, {7:0.#}) | Twist={8:0.#} | ElbowOut={9:0.#}\n",
                i, kp.time,
                kp.hand_offset.x, kp.hand_offset.y, kp.hand_offset.z,
                kp.wrist_euler.x, kp.wrist_euler.y, kp.wrist_euler.z,
                kp.torso_twist, kp.elbow_out);
        }
        return sb.ToString().TrimEnd();
    }

    string format_all_stance_keypoints_for_copy()
    {
        var attacks = melee_fight.attacks_for_stance(selected_stance);
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        foreach (var atk in attacks)
        {
            sb.AppendLine(format_keypoints_for_copy(atk));
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd();
    }

    void attach_weapon()
    {
        if (held_weapon_root != null)
        {
            Destroy(held_weapon_root.gameObject);
            held_weapon_root = null;
            held_weapon_trail = null;
        }

        applied_weapon_scale = weapon_scale;
        applied_weapon_drawn = weapon_currently_in_hand;
        if (weapon_prefab == null || settler_char == null) return;

        Transform anchor = weapon_currently_in_hand ? find_right_hand(settler_char) : find_belt_anchor(settler_char);
        if (anchor == null) return;

        var root = new GameObject("sandbox_weapon");
        if (weapon_currently_in_hand)
        {
            root.transform.position = anchor.position + anchor.TransformDirection(weapon_local_pos_offset);
            root.transform.rotation = anchor.rotation * Quaternion.Euler(weapon_local_rot_offset);
        }
        else
        {
            root.transform.position = anchor.position + settler_char.transform.TransformDirection(sheath_local_pos_offset);
            root.transform.rotation = settler_char.transform.rotation * Quaternion.Euler(sheath_local_rot_offset);
        }

        foreach (var mf in weapon_prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            var mr = mf.GetComponent<MeshRenderer>();
            if (mr == null || mf.sharedMesh == null) continue;

            var part = new GameObject(mf.name);
            part.transform.SetParent(root.transform, false);
            part.transform.localPosition = weapon_prefab.transform.InverseTransformPoint(mf.transform.position) * weapon_scale;
            part.transform.localRotation = Quaternion.Inverse(weapon_prefab.transform.rotation) * mf.transform.rotation;
            part.transform.localScale = mf.transform.lossyScale * weapon_scale;

            part.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            part.AddComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
        }

        // Add subtle dot markers on the weapon: tiny cyan blade tip dot + yellow cutting-edge dot
        var w_mark = new GameObject("weapon_orient_markers");
        w_mark.transform.SetParent(root.transform, false);

        // Compute farthest mesh point from hilt in root local space to place the cyan tip dot accurately
        Bounds w_bounds = new Bounds(Vector3.zero, Vector3.zero);
        bool has_wb = false;
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 local_v = mb.center + Vector3.Scale(mb.extents, new Vector3(sx, sy, sz));
                        Vector3 root_v = root.transform.InverseTransformPoint(mf.transform.TransformPoint(local_v));
                        if (!has_wb) { w_bounds = new Bounds(root_v, Vector3.zero); has_wb = true; }
                        else w_bounds.Encapsulate(root_v);
                    }
        }
        if (has_wb)
        {
            // Find which extent end is farthest from the hilt origin (0,0,0) -> that's the blade tip
            Vector3 tip_pt = new Vector3(0f, Mathf.Abs(w_bounds.max.y) >= Mathf.Abs(w_bounds.min.y) ? w_bounds.max.y : w_bounds.min.y, 0f);
            if (w_bounds.size.z > w_bounds.size.y && w_bounds.size.z >= w_bounds.size.x)
                tip_pt = new Vector3(0f, 0f, Mathf.Abs(w_bounds.max.z) >= Mathf.Abs(w_bounds.min.z) ? w_bounds.max.z : w_bounds.min.z);
            else if (w_bounds.size.x > w_bounds.size.y && w_bounds.size.x > w_bounds.size.z)
                tip_pt = new Vector3(Mathf.Abs(w_bounds.max.x) >= Mathf.Abs(w_bounds.min.x) ? w_bounds.max.x : w_bounds.min.x, 0f, 0f);

            var tip_dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(tip_dot.GetComponent<Collider>());
            tip_dot.transform.SetParent(w_mark.transform, false);
            tip_dot.transform.localPosition = tip_pt;
            tip_dot.transform.localScale = Vector3.one * 0.028f;
            tip_dot.GetComponent<Renderer>().material = make_unlit_color_mat(Color.cyan);

            // Tiny yellow dot on the +Z leading edge midway down the blade
            var edge_dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(edge_dot.GetComponent<Collider>());
            edge_dot.transform.SetParent(w_mark.transform, false);
            edge_dot.transform.localPosition = tip_pt * 0.55f + Vector3.forward * (Mathf.Max(w_bounds.extents.z, 0.02f) + 0.01f);
            edge_dot.transform.localScale = Vector3.one * 0.024f;
            edge_dot.GetComponent<Renderer>().material = make_unlit_color_mat(Color.yellow);
        }
        w_mark.SetActive(show_orient_markers);
        weapon_orient_markers = w_mark;

        root.transform.SetParent(anchor, worldPositionStays: true);
        held_weapon_root = root.transform;
        held_weapon_trail = weapon_currently_in_hand
            ? weapon_trail.attach_to_weapon(held_weapon_root, selected_stance)
            : null;
    }

    void pose_idle(character c)
    {
        melee_fight.set_combat_posture(c, false, selected_stance);
        foreach (var a in c.GetComponentsInChildren<arm>())
            a.return_to_rest();
    }

    void pose_combat_guard(character c)
    {
        melee_fight.play_guard_stance(c, selected_stance);
    }

    public void apply_model_pose(character c, MODEL_POSE pose)
    {
        if (c == null || pose == MODEL_POSE.NONE) return;

        Vector3 fw = c.transform.forward;
        fw.y = 0f;
        if (fw.sqrMagnitude < 1e-4f) fw = Vector3.right;
        fw.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fw).normalized;

        float crouch_y = 0f;
        float foot_widen = 0f;
        float foot_stagger = 0f;
        float torso_lean = 0f;
        float torso_yaw = 0f;

        switch (pose)
        {
            case MODEL_POSE.T_POSE:
                // Classic bind/proportion check: upright torso, straight legs, arms straight out horizontally
                break;
            case MODEL_POSE.A_POSE:
                // Modern game-dev standard: upright torso, slight hip-width stance, arms 45 deg down & out
                foot_widen = 0.04f;
                break;
            case MODEL_POSE.ARMS_FORWARD:
                // Reach & weapon grip alignment check: upright torso, both arms straight forward
                break;
            case MODEL_POSE.ARMS_UP:
                // Shoulder joint & pole-vector check: upright torso, both arms straight overhead
                break;
            case MODEL_POSE.CROUCH:
                // Deep knee IK & pelvis height check
                crouch_y = -0.24f;
                foot_widen = 0.08f;
                torso_lean = 10f;
                break;
            case MODEL_POSE.STRIDE:
                // Mid-walk opposite arm/leg swing & hip/shoulder twist check
                crouch_y = -0.04f;
                foot_stagger = 0.24f;
                torso_yaw = -10f;
                torso_lean = 6f;
                break;
        }

        foreach (var l in c.GetComponentsInChildren<leg>())
        {
            bool is_right = Vector3.Dot(l.transform.position - c.transform.position, right) > 0f;
            Vector3 foot_offset = right * (is_right ? foot_widen : -foot_widen)
                                + fw * (is_right ? -foot_stagger : foot_stagger);
            l.set_stance_pose(crouch_y, foot_offset);
        }

        var b = c.GetComponentInChildren<body>();
        if (b != null)
        {
            b.in_combat_stance = true;
            b.stance_crouch_y = crouch_y;
            b.stance_yaw_deg = torso_yaw;
            b.stance_lean_override = torso_lean;
        }

        foreach (var a in c.GetComponentsInChildren<arm>())
        {
            if (a.shoulder == null) continue;
            bool is_right = Vector3.Dot(a.transform.position - c.transform.position, right) > 0f;
            float side = is_right ? 1f : -1f;
            float L = a.total_length;

            Vector3 dir;
            switch (pose)
            {
                case MODEL_POSE.T_POSE:
                    dir = right * side;
                    break;
                case MODEL_POSE.A_POSE:
                    dir = (right * (side * 0.707f) - Vector3.up * 0.707f).normalized;
                    break;
                case MODEL_POSE.ARMS_FORWARD:
                    dir = fw;
                    break;
                case MODEL_POSE.ARMS_UP:
                    dir = (Vector3.up * 0.98f + right * (side * 0.18f)).normalized;
                    break;
                case MODEL_POSE.CROUCH:
                    dir = (fw * 0.72f - Vector3.up * 0.45f + right * (side * 0.35f)).normalized;
                    break;
                case MODEL_POSE.STRIDE:
                    // Opposite arm swings forward relative to the forward left leg
                    dir = is_right
                        ? (fw * 0.58f - Vector3.up * 0.78f + right * 0.12f).normalized
                        : (-fw * 0.52f - Vector3.up * 0.82f - right * 0.12f).normalized;
                    break;
                default:
                    dir = -Vector3.up;
                    break;
            }

            float reach = pose == MODEL_POSE.CROUCH ? 0.78f : (pose == MODEL_POSE.STRIDE ? 0.86f : 0.985f);
            Vector3 target = a.shoulder.position + dir * (L * reach);
            a.update_to_grab(a.nearest_in_reach(target));

            // Align wrists anatomically in T-Pose (palms down, thumbs straight forward)
            // and A-Pose (palms inward-down, thumbs straight forward)
            Quaternion wrist_rot = Quaternion.identity;
            if (pose == MODEL_POSE.T_POSE)
                wrist_rot = Quaternion.Euler(0f, is_right ? -65.77f : 65.77f, 0f);
            else if (pose == MODEL_POSE.A_POSE)
                wrist_rot = Quaternion.Euler(0f, is_right ? -54.1f : 54.1f, 0f);
            a.set_wrist_rotation(wrist_rot);
        }
    }

    void trigger_sandbox_hit(character attacker, character defender, float weight, melee_fight.COMBAT_STANCE stance)
    {
        Vector3 hit_dir = defender.transform.position - attacker.transform.position;
        Vector3 contact = Vector3.Lerp(attacker.transform.position, defender.transform.position, 0.65f)
            + Vector3.up * (defender.height * 0.65f);

        attacker.apply_hitstop(hitstop_seconds);
        defender.apply_hitstop(hitstop_seconds);

        combat_feedback.get_or_add(attacker).trigger_flash(new Color(1f, 0.95f, 0.8f, 1f), 0.055f);
        weapon_trail.pulse_impact_on(attacker);
        combat_feedback.spawn_impact_sparks(contact, hit_dir, weight);
        combat_feedback.get_or_add(defender).play_hit_reaction(hit_dir, weight);
        combat_audio.play_hit(contact, stance, weight, defender, killing_blow: false);
    }

    bool mouse_over_panel()
    {
        Vector2 gui_mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
        if (panel_rect.Contains(gui_mouse)) return true;
        if (npc_mode != null && npc_mode.is_mouse_over_extra_panel(gui_mouse)) return true;
        return false;
    }

    void update_camera_orbit()
    {
        var cam = Camera.main;
        if (cam == null) return;

        if (current_mode != SANDBOX_MODE.PICKER && !mouse_over_panel())
        {
            if (Input.GetMouseButton(0) || Input.GetMouseButton(1))
            {
                camera_yaw += Input.GetAxis("Mouse X") * orbit_sensitivity;
                camera_pitch = Mathf.Clamp(camera_pitch - Input.GetAxis("Mouse Y") * orbit_sensitivity, -10f, 75f);
            }

            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 1e-4f)
                camera_distance = Mathf.Clamp(camera_distance - scroll * 3f, 1.2f, 18f);
        }

        // WASD panning (plus Q/E vertical) when not typing inside a numeric text box
        if (current_mode != SANDBOX_MODE.PICKER && GUIUtility.keyboardControl == 0)
        {
            Vector3 cam_fw = cam.transform.forward;
            cam_fw.y = 0f;
            if (cam_fw.sqrMagnitude > 1e-4f) cam_fw.Normalize();
            Vector3 cam_right = cam.transform.right;
            cam_right.y = 0f;
            if (cam_right.sqrMagnitude > 1e-4f) cam_right.Normalize();

            Vector3 move = Vector3.zero;
            if (Input.GetKey(KeyCode.W)) move += cam_fw;
            if (Input.GetKey(KeyCode.S)) move -= cam_fw;
            if (Input.GetKey(KeyCode.D)) move += cam_right;
            if (Input.GetKey(KeyCode.A)) move -= cam_right;
            if (Input.GetKey(KeyCode.E)) move += Vector3.up;
            if (Input.GetKey(KeyCode.Q)) move -= Vector3.up;

            if (move.sqrMagnitude > 1e-4f)
                camera_pan_offset += move.normalized * (pan_speed * Time.unscaledDeltaTime);
        }

        // Orbit pivot centers on the NPC when solo, or midpoint when enemy is present, plus WASD pan
        Vector3 base_pivot = (current_mode == SANDBOX_MODE.COMBAT_SANDBOX && enemy_char != null)
            ? Vector3.Lerp(settler_home, enemy_home, 0.5f)
            : (current_mode == SANDBOX_MODE.COMBAT_SANDBOX ? settler_home : Vector3.zero);
        Vector3 pivot = base_pivot + Vector3.up * 1.0f + camera_pan_offset;
        Quaternion rot = Quaternion.Euler(camera_pitch, camera_yaw, 0f);
        cam.transform.position = pivot - rot * Vector3.forward * camera_distance;
        cam.transform.LookAt(pivot);
    }

    void Update()
    {
        Time.timeScale = current_mode == SANDBOX_MODE.COMBAT_SANDBOX ? time_scale : 1f;
        update_camera_orbit();

        if (current_mode != SANDBOX_MODE.COMBAT_SANDBOX) return;
        if (settler_char == null) return;

        // Rebuild weapon mesh if scale slider or drawn/sheathed state changed
        if (weapon_prefab != null &&
            (Mathf.Abs(weapon_scale - applied_weapon_scale) > 0.005f ||
             weapon_currently_in_hand != applied_weapon_drawn))
            attach_weapon();

        // Live-update weapon position/rotation offset in hand or on belt
        if (held_weapon_root != null && held_weapon_root.parent != null)
        {
            if (weapon_currently_in_hand)
            {
                held_weapon_root.position = held_weapon_root.parent.position +
                    held_weapon_root.parent.TransformDirection(weapon_local_pos_offset);
                held_weapon_root.rotation = held_weapon_root.parent.rotation *
                    Quaternion.Euler(weapon_local_rot_offset);
            }
            else
            {
                held_weapon_root.position = held_weapon_root.parent.position +
                    settler_char.transform.TransformDirection(sheath_local_pos_offset);
                held_weapon_root.rotation = settler_char.transform.rotation *
                    Quaternion.Euler(sheath_local_rot_offset);
            }
        }

        float dt = Time.deltaTime;
        float cycle = Mathf.Max(attack_cycle_time, 0.35f);

        // Tick floating damage popups
        for (int i = dmg_popups.Count - 1; i >= 0; --i)
        {
            var dp = dmg_popups[i];
            dp.age += dt;
            dp.world_pos += Vector3.up * (0.65f * dt);
            if (dp.age >= 0.9f) dmg_popups.RemoveAt(i);
            else dmg_popups[i] = dp;
        }

        // Full Battle Mode: fighters trade real-stat blows until 0 HP -> death animation
        if (full_battle_active)
        {
            if (settler_char != null && settler_hp > 0)
            {
                var sp = combat_anim_clip.get_stance_pose(selected_stance);
                update_hand_grip(sp.right_grip, sp.left_grip);
            }

            if (full_battle_finished || enemy_char == null)
            {
                weapon_trail.set_emitting_on(settler_char, false);
                if (settler_hp > 0 && settler_char != null)
                    pose_combat_guard(settler_char);
                if (enemy_hp > 0 && enemy_char != null)
                    pose_idle(enemy_char);
                return;
            }

            bool b_sf = settler_char.tick_hitstop(dt);
            bool b_ef = enemy_char.tick_hitstop(dt);

            // Readable weapon-weighted swing durations + brief guard pause between strikes
            float s_cycle = selected_stance == melee_fight.COMBAT_STANCE.AXE ? 1.15f
                          : (selected_stance == melee_fight.COMBAT_STANCE.SWORD ? 0.95f : 0.82f);
            float s_pause_dur = selected_stance == melee_fight.COMBAT_STANCE.AXE ? 0.42f
                              : (selected_stance == melee_fight.COMBAT_STANCE.SWORD ? 0.32f : 0.24f);
            float e_cycle = Mathf.Clamp(enemy_char.attack_time * 1.25f, 1.00f, 1.45f);
            float e_pause_dur = 0.38f;

            if (!b_sf && settler_hp > 0 && enemy_hp > 0)
            {
                settler_char.transform.position = Vector3.Lerp(settler_char.transform.position, settler_home, dt * 1.5f);

                if (pause_settler > 0f)
                {
                    pause_settler -= dt;
                    weapon_trail.set_emitting_on(settler_char, false);
                    pose_combat_guard(settler_char);
                }
                else
                {
                    var s_attacks = melee_fight.attacks_for_stance(selected_stance);
                    var s_atk = s_attacks[Mathf.Abs(swing_settler) % s_attacks.Length];
                    var s_clip = combat_anim_clip.get(s_atk);
                    float release_s = s_clip.keypoints.Length > 1 ? s_clip.keypoints[1].time : 0.32f;
                    float follow_s = s_clip.keypoints.Length > 3 ? s_clip.keypoints[3].time : 0.70f;

                    phase_settler += dt / s_cycle;
                    if (!swoosh_settler && phase_settler >= release_s)
                    {
                        swoosh_settler = true;
                        combat_audio.play_swing(settler_char.transform.position + Vector3.up * 1.1f, selected_stance, s_atk);
                    }
                    if (!hit_settler && phase_settler >= s_clip.impact_time)
                    {
                        hit_settler = true;
                        trigger_battle_hit(settler_char, enemy_char, attacker_is_settler: true, selected_stance);
                    }
                    if (phase_settler >= 1f)
                    {
                        phase_settler = 0f;
                        pause_settler = s_pause_dur + Random.Range(-0.06f, 0.10f);
                        swoosh_settler = false;
                        hit_settler = false;
                        swing_settler++;
                    }
                    bool s_trail_on = !full_battle_finished && show_weapon_trail && phase_settler >= release_s - 0.03f && phase_settler <= follow_s + 0.07f;
                    weapon_trail.set_emitting_on(settler_char, s_trail_on, selected_stance == melee_fight.COMBAT_STANCE.FISTS, s_clip.use_left_arm);

                    if (!full_battle_finished)
                    {
                        if (pause_settler > 0f) pose_combat_guard(settler_char);
                        else melee_fight.play_fight_animation(settler_char, enemy_char, phase_settler, swing_settler, weapon_prefab, selected_stance, null, selected_height);
                    }
                }
            }

            if (!b_ef && !full_battle_finished && enemy_hp > 0 && settler_hp > 0)
            {
                enemy_char.transform.position = Vector3.Lerp(enemy_char.transform.position, enemy_home, dt * 1.5f);

                if (pause_enemy > 0f)
                {
                    pause_enemy -= dt;
                    melee_fight.play_guard_stance(enemy_char, melee_fight.COMBAT_STANCE.FISTS);
                }
                else
                {
                    var e_attacks = melee_fight.attacks_for_stance(melee_fight.COMBAT_STANCE.FISTS);
                    var e_atk = e_attacks[Mathf.Abs(swing_enemy) % e_attacks.Length];
                    var e_clip = combat_anim_clip.get(e_atk);
                    float release_e = e_clip.keypoints.Length > 1 ? e_clip.keypoints[1].time : 0.28f;

                    phase_enemy += dt / e_cycle;
                    if (!swoosh_enemy && phase_enemy >= release_e)
                    {
                        swoosh_enemy = true;
                        combat_audio.play_swing(enemy_char.transform.position + Vector3.up * 1.0f, melee_fight.COMBAT_STANCE.FISTS, e_atk);
                    }
                    if (!hit_enemy && phase_enemy >= e_clip.impact_time)
                    {
                        hit_enemy = true;
                        trigger_battle_hit(enemy_char, settler_char, attacker_is_settler: false, melee_fight.COMBAT_STANCE.FISTS);
                    }
                    if (phase_enemy >= 1f)
                    {
                        phase_enemy = 0f;
                        pause_enemy = e_pause_dur + Random.Range(-0.06f, 0.12f);
                        swoosh_enemy = false;
                        hit_enemy = false;
                        swing_enemy++;
                    }
                    if (!full_battle_finished)
                    {
                        if (pause_enemy > 0f) melee_fight.play_guard_stance(enemy_char, melee_fight.COMBAT_STANCE.FISTS);
                        else melee_fight.play_fight_animation(enemy_char, settler_char, phase_enemy, swing_enemy, null, melee_fight.COMBAT_STANCE.FISTS);
                    }
                }
            }
            return;
        }

        // Update hand cup/grip (0 = flat open hand -> 1 = complete circle with 2-segment thumb)
        if (override_hand_cup)
        {
            update_hand_grip(preview_hand_cup, preview_hand_cup);
        }
        else if (active_model_pose == MODEL_POSE.T_POSE || active_model_pose == MODEL_POSE.A_POSE ||
                 active_model_pose == MODEL_POSE.ARMS_FORWARD || active_model_pose == MODEL_POSE.ARMS_UP)
        {
            update_hand_grip(0f, 0f);
        }
        else if (combat_stance_enabled || playing_single_attack || scrub_mode)
        {
            var sp = combat_anim_clip.get_stance_pose(selected_stance);
            update_hand_grip(sp.right_grip, sp.left_grip);
        }
        else
        {
            update_hand_grip(0.22f, 0.22f);
        }

        // Model Check Pose override (T-Pose, A-Pose, Arms Fwd, Arms Up, Crouch, Stride)
        if (active_model_pose != MODEL_POSE.NONE)
        {
            weapon_trail.clear_on(settler_char);
            apply_model_pose(settler_char, active_model_pose);
            if (enemy_char != null) apply_model_pose(enemy_char, active_model_pose);
            return;
        }

        // Smooth reach-to-belt draw/sheath transition
        if (draw_transition_timer >= 0f)
        {
            draw_transition_timer += dt;
            float prog = Mathf.Clamp01(draw_transition_timer / DRAW_TRANSITION_TIME);

            // Switch weapon between belt and hand right when the hand reaches the hilt
            if (draw_transition_drawing && prog >= 0.45f && !weapon_currently_in_hand)
            {
                weapon_currently_in_hand = true;
                attach_weapon();
            }
            else if (!draw_transition_drawing && prog >= 0.55f && weapon_currently_in_hand)
            {
                weapon_currently_in_hand = false;
                attach_weapon();
            }

            melee_fight.play_draw_transition(settler_char, selected_stance, prog, draw_transition_drawing);
            if (enemy_char != null) pose_idle(enemy_char);

            if (prog >= 1f)
            {
                draw_transition_timer = -1f;
                weapon_currently_in_hand = draw_transition_drawing;
            }
            return;
        }

        // Single-shot attack playback or manual keypoint scrubbing
        if (playing_single_attack || scrub_mode)
        {
            if (scrub_mode)
            {
                weapon_trail.clear_on(settler_char);
                melee_fight.play_fight_animation(
                    settler_char, enemy_char, single_attack_phase, 0, weapon_prefab,
                    selected_stance, active_single_attack, selected_height);
                if (enemy_char != null) pose_idle(enemy_char);
                return;
            }

            bool s_frozen = settler_char.tick_hitstop(dt);
            if (enemy_char != null) enemy_char.tick_hitstop(dt);

            if (!s_frozen)
            {
                var clip = combat_anim_clip.get(active_single_attack);
                float release_t = clip.keypoints.Length > 1 ? clip.keypoints[1].time : 0.32f;
                float follow_t = clip.keypoints.Length > 3 ? clip.keypoints[3].time : 0.70f;

                single_attack_phase += dt / cycle;
                if (!single_attack_swoosh_played && single_attack_phase >= release_t)
                {
                    single_attack_swoosh_played = true;
                    combat_audio.play_swing(settler_char.transform.position + Vector3.up * 1.1f, selected_stance, active_single_attack);
                }
                if (!single_attack_hit_landed && single_attack_phase >= clip.impact_time)
                {
                    single_attack_hit_landed = true;
                    if (enemy_char != null)
                        trigger_sandbox_hit(settler_char, enemy_char, impact_weight, selected_stance);
                }

                if (single_attack_phase >= 1f)
                {
                    playing_single_attack = false;
                    weapon_trail.set_emitting_on(settler_char, false);
                    if (enemy_char != null && reset_positions_each_cycle)
                        enemy_char.transform.position = Vector3.Lerp(enemy_char.transform.position, enemy_home, 0.7f);
                    pose_combat_guard(settler_char);
                }
                else
                {
                    bool trail_on = show_weapon_trail && single_attack_phase >= release_t - 0.03f && single_attack_phase <= follow_t + 0.07f;
                    weapon_trail.set_emitting_on(settler_char, trail_on, selected_stance == melee_fight.COMBAT_STANCE.FISTS, clip.use_left_arm);
                    melee_fight.play_fight_animation(
                        settler_char, enemy_char, single_attack_phase, 0, weapon_prefab,
                        selected_stance, active_single_attack, selected_height);
                }
            }

            if (enemy_char != null && !enemy_char.in_hitstop)
                pose_idle(enemy_char);
            return;
        }

        // Peace / idle stance
        if (!combat_stance_enabled)
        {
            weapon_trail.set_emitting_on(settler_char, false);
            pose_idle(settler_char);
            if (enemy_char != null) pose_idle(enemy_char);
            return;
        }

        // Combat stance ON, without auto-duel -> hold athletic bent-knee guard stance
        if (enemy_char == null || !auto_duel_enabled)
        {
            weapon_trail.set_emitting_on(settler_char, false);
            pose_combat_guard(settler_char);
            if (enemy_char != null) pose_idle(enemy_char);
            return;
        }

        // Auto-duel ON with enemy spawned -> continuous procedural duel
        bool sf = settler_char.tick_hitstop(dt);
        bool ef = enemy_char.tick_hitstop(dt);

        if (!sf)
        {
            var s_attacks = melee_fight.attacks_for_stance(selected_stance);
            var s_atk = s_attacks[Mathf.Abs(swing_settler) % s_attacks.Length];
            var s_clip = combat_anim_clip.get(s_atk);
            float release_s = s_clip.keypoints.Length > 1 ? s_clip.keypoints[1].time : 0.32f;
            float follow_s = s_clip.keypoints.Length > 3 ? s_clip.keypoints[3].time : 0.70f;

            phase_settler += dt / cycle;
            if (!swoosh_settler && phase_settler >= release_s)
            {
                swoosh_settler = true;
                combat_audio.play_swing(settler_char.transform.position + Vector3.up * 1.1f, selected_stance, s_atk);
            }
            if (!hit_settler && phase_settler >= s_clip.impact_time)
            {
                hit_settler = true;
                trigger_sandbox_hit(settler_char, enemy_char, impact_weight, selected_stance);
            }
            if (phase_settler >= 1f)
            {
                phase_settler -= 1f;
                swoosh_settler = false;
                hit_settler = false;
                swing_settler++;
                if (reset_positions_each_cycle)
                    enemy_char.transform.position = Vector3.Lerp(enemy_char.transform.position, enemy_home, 0.7f);
            }
            bool duel_trail_on = show_weapon_trail && phase_settler >= release_s - 0.03f && phase_settler <= follow_s + 0.07f;
            weapon_trail.set_emitting_on(settler_char, duel_trail_on, selected_stance == melee_fight.COMBAT_STANCE.FISTS, s_clip.use_left_arm);
            melee_fight.play_fight_animation(settler_char, enemy_char, phase_settler, swing_settler, weapon_prefab, selected_stance, null, selected_height);
        }

        if (!ef)
        {
            var e_attacks = melee_fight.attacks_for_stance(melee_fight.COMBAT_STANCE.FISTS);
            var e_atk = e_attacks[Mathf.Abs(swing_enemy) % e_attacks.Length];
            var e_clip = combat_anim_clip.get(e_atk);
            float release_e = e_clip.keypoints.Length > 1 ? e_clip.keypoints[1].time : 0.28f;

            phase_enemy += dt / (cycle * 1.15f);
            if (!swoosh_enemy && phase_enemy >= release_e)
            {
                swoosh_enemy = true;
                combat_audio.play_swing(enemy_char.transform.position + Vector3.up * 1.0f, melee_fight.COMBAT_STANCE.FISTS, e_atk);
            }
            if (!hit_enemy && phase_enemy >= e_clip.impact_time)
            {
                hit_enemy = true;
                trigger_sandbox_hit(enemy_char, settler_char, impact_weight * 0.8f, melee_fight.COMBAT_STANCE.FISTS);
            }
            if (phase_enemy >= 1f)
            {
                phase_enemy -= 1f;
                swoosh_enemy = false;
                hit_enemy = false;
                swing_enemy++;
                if (reset_positions_each_cycle)
                    settler_char.transform.position = Vector3.Lerp(settler_char.transform.position, settler_home, 0.7f);
            }
            melee_fight.play_fight_animation(enemy_char, settler_char, phase_enemy, swing_enemy, null, melee_fight.COMBAT_STANCE.FISTS);
        }
    }

    static readonly Color COL_X = new Color(1f, 0.3f, 0.3f);
    static readonly Color COL_Y = new Color(0.3f, 1f, 0.35f);
    static readonly Color COL_Z = new Color(0.35f, 0.65f, 1f);
    static readonly Color COL_TWIST = new Color(1f, 0.85f, 0.25f);
    static readonly Color COL_ELBOW = new Color(0.85f, 0.55f, 1f);

    void get_arm_ratios(out float a_r, out float b_r)
    {
        a_r = 0.52f;
        b_r = 0.48f;
        if (settler_char == null) return;
        foreach (var a in settler_char.GetComponentsInChildren<arm>())
        {
            if (a.total_length > 1e-4f)
            {
                a_r = a.bicep_ratio;
                b_r = a.forearm_ratio;
                return;
            }
        }
    }

    // Current elbow bend angle in degrees: 0 = straight (180 deg inner), 90 = right angle, 148 = tight max flex
    float hand_offset_to_elbow_bend(Vector3 offset)
    {
        get_arm_ratios(out float a, out float b);
        float min_r = Mathf.Max(Mathf.Abs(a - b) + 0.01f, Mathf.Sqrt(Mathf.Max(0f, a * a + b * b - 2f * a * b * 0.848f)));
        float r = Mathf.Clamp(offset.magnitude, min_r, 0.985f);
        float cos_inner = Mathf.Clamp((a * a + b * b - r * r) / Mathf.Max(2f * a * b, 1e-4f), -1f, 1f);
        return Mathf.Clamp(180f - Mathf.Acos(cos_inner) * Mathf.Rad2Deg, 0f, 148f);
    }

    // Scales hand_offset along its current direction to hit the requested elbow bend angle in degrees
    Vector3 apply_elbow_bend_to_offset(Vector3 offset, float bend_deg)
    {
        get_arm_ratios(out float a, out float b);
        float clamped_bend = Mathf.Clamp(bend_deg, 10f, 148f);
        float inner_rad = (180f - clamped_bend) * Mathf.Deg2Rad;
        float target_r = Mathf.Sqrt(Mathf.Max(0f, a * a + b * b - 2f * a * b * Mathf.Cos(inner_rad)));
        target_r = Mathf.Clamp(target_r, Mathf.Abs(a - b) + 0.01f, 0.985f);
        Vector3 dir = offset.sqrMagnitude > 1e-5f ? offset.normalized : Vector3.forward;
        return dir * target_r;
    }

    // Mirrors arm.cs's anatomical circular elbow pole in normalized shoulder-local (right, up, forward) space
    Vector3 compute_base_elbow_bend_dir(Vector3 dir, bool is_right)
    {
        float side = is_right ? 1f : -1f;
        Vector3 low_pole = new Vector3(side * 0.12f, -1f, -0.45f).normalized;
        Vector3 high_pole = new Vector3(side * 0.78f, -0.42f, 0.48f).normalized;
        float high_blend = Mathf.SmoothStep(0f, 1f, (dir.y - 0.15f) / 0.55f);
        Vector3 pole = Vector3.Slerp(low_pole, high_pole, high_blend);

        float back_blend = Mathf.SmoothStep(0f, 1f, (-dir.z - 0.25f) / 0.55f);
        if (back_blend > 1e-3f)
        {
            Vector3 back_pole = new Vector3(side * 0.65f, -0.65f, -0.38f).normalized;
            pole = Vector3.Slerp(pole, back_pole, back_blend * 0.6f);
        }

        Vector3 bend = pole - Vector3.Dot(pole, dir) * dir;
        if (bend.sqrMagnitude < 1e-4f)
        {
            Vector3 fallback = new Vector3(side, 0f, 0f);
            bend = fallback - Vector3.Dot(fallback, dir) * dir;
        }
        return bend.normalized;
    }

    // Predicts elbow position relative to shoulder (in normalized arm-length units) for a given hand_offset + elbow_out
    Vector3 predict_elbow_offset(Vector3 hand_offset, float elbow_out_deg, bool is_right)
    {
        get_arm_ratios(out float a, out float b);
        float d = hand_offset.magnitude;
        Vector3 dir = d > 1e-4f ? hand_offset / d : Vector3.forward;

        float min_flex_d = Mathf.Sqrt(Mathf.Max(0f, a * a + b * b - 2f * a * b * 0.848f));
        float min_reach = Mathf.Max(Mathf.Abs(a - b) + 0.01f, min_flex_d);
        float d_clamped = Mathf.Clamp(d, min_reach, 0.985f);

        Vector3 bend = compute_base_elbow_bend_dir(dir, is_right);
        if (Mathf.Abs(elbow_out_deg) > 1e-3f)
        {
            float side = is_right ? 1f : -1f;
            bend = (Quaternion.AngleAxis(side * elbow_out_deg, dir) * bend).normalized;
        }

        float d1 = (d_clamped * d_clamped + a * a - b * b) / (2f * d_clamped);
        float lambda = Mathf.Sqrt(Mathf.Max(0f, a * a - d1 * d1));
        return dir * d1 + bend * lambda;
    }

    // Current elbow Back/Forward position as fraction of bicep length (-0.80 = back, 0 = under shoulder, +0.95 = forward)
    float compute_elbow_bf(Vector3 hand_offset, float elbow_out_deg, bool is_right)
    {
        get_arm_ratios(out float a, out _);
        Vector3 e = predict_elbow_offset(hand_offset, elbow_out_deg, is_right);
        return Mathf.Clamp(e.z / Mathf.Max(a, 1e-4f), -0.80f, 0.95f);
    }

    // Swings the bicep forward/backward around the shoulder to hit target_bf while carrying the forearm smoothly
    // and updating hand_offset + elbow_out to match the new elbow position seamlessly.
    void apply_elbow_bf_to_pose(ref Vector3 hand_offset, ref float elbow_out_deg, float target_bf, bool is_right)
    {
        get_arm_ratios(out float a, out float b);
        Vector3 e_old = predict_elbow_offset(hand_offset, elbow_out_deg, is_right);
        Vector3 f_raw = hand_offset - e_old;
        Vector3 f_dir = f_raw.sqrMagnitude > 1e-5f ? f_raw.normalized : Vector3.forward;

        float ez = Mathf.Clamp(target_bf, -0.80f, 0.95f) * a;
        float max_ex = Mathf.Sqrt(Mathf.Max(0f, a * a - ez * ez));
        float ex = Mathf.Clamp(e_old.x, -max_ex, max_ex);
        float ey_mag = Mathf.Sqrt(Mathf.Max(0f, a * a - ex * ex - ez * ez));
        float ey = (e_old.y > 0.08f ? 1f : -1f) * ey_mag;
        Vector3 e_new = new Vector3(ex, ey, ez);

        // Keep elbow hinge angle within physical limits [32 deg, 170 deg]
        Vector3 neg_bicep = -e_new.normalized;
        float cos_ang = Vector3.Dot(neg_bicep, f_dir);
        const float COS_MIN_ANGLE = 0.848f;  // 32 deg min flexion
        const float COS_MAX_ANGLE = -0.985f; // 170 deg max extension
        if (cos_ang > COS_MIN_ANGLE || cos_ang < COS_MAX_ANGLE)
        {
            float clamped_cos = Mathf.Clamp(cos_ang, COS_MAX_ANGLE, COS_MIN_ANGLE);
            float clamped_sin = Mathf.Sqrt(Mathf.Max(0f, 1f - clamped_cos * clamped_cos));
            Vector3 perp = f_dir - Vector3.Dot(f_dir, neg_bicep) * neg_bicep;
            if (perp.sqrMagnitude < 1e-4f) perp = Vector3.up;
            f_dir = (neg_bicep * clamped_cos + perp.normalized * clamped_sin).normalized;
        }

        Vector3 h_new = e_new + f_dir * b;
        float h_mag = h_new.magnitude;
        if (h_mag > 1e-4f)
        {
            Vector3 dir = h_new / h_mag;
            Vector3 base_bend = compute_base_elbow_bend_dir(dir, is_right);
            Vector3 e_perp = e_new - Vector3.Dot(e_new, dir) * dir;
            if (e_perp.sqrMagnitude > 1e-5f)
            {
                float side = is_right ? 1f : -1f;
                elbow_out_deg = Mathf.Clamp(side * Vector3.SignedAngle(base_bend, e_perp.normalized, dir), -90f, 90f);
            }
        }

        hand_offset = h_new;
    }

    float draw_float_control(string id, string label, float value, float min, float max, float step, string format = "0.00", Color? dot_color = null)
    {
        if (!text_buffers.TryGetValue(id, out string buf))
            buf = value.ToString(format);

        GUILayout.BeginHorizontal();
        if (dot_color.HasValue)
        {
            Color saved = GUI.color;
            GUI.color = dot_color.Value;
            GUILayout.Label("●", GUILayout.Width(14));
            GUI.color = saved;
            GUILayout.Label(label, GUILayout.Width(72));
        }
        else
        {
            GUILayout.Label(label, GUILayout.Width(86));
        }
        if (GUILayout.Button("<", GUILayout.Width(20)))
        {
            value = Mathf.Clamp(value - step, min, max);
            buf = value.ToString(format);
        }

        string next_buf = GUILayout.TextField(buf, GUILayout.Width(52));
        if (next_buf != buf)
        {
            buf = next_buf;
            if (float.TryParse(buf, out float parsed))
                value = Mathf.Clamp(parsed, min, max);
        }

        if (GUILayout.Button(">", GUILayout.Width(20)))
        {
            value = Mathf.Clamp(value + step, min, max);
            buf = value.ToString(format);
        }

        if (GUILayout.Button("0", GUILayout.Width(20)))
        {
            value = Mathf.Clamp(0f, min, max);
            buf = value.ToString(format);
        }

        float slid = GUILayout.HorizontalSlider(value, min, max);
        if (Mathf.Abs(slid - value) > 1e-4f)
        {
            value = slid;
            buf = value.ToString(format);
        }
        GUILayout.EndHorizontal();

        text_buffers[id] = buf;
        return value;
    }

    string format_coords_for_copy()
    {
        string cur_weapon = weapon_options.Count > 0 ? weapon_options[selected_weapon_index] : "none";
        return string.Format(
            "Weapon: {0} | Stance: {1} | Scale: {2:0.00}\n" +
            "Hand Pos: ({3:0.00}, {4:0.00}, {5:0.00}) | Hand Rot: ({6:0.#}, {7:0.#}, {8:0.#})\n" +
            "Sheath Pos: ({9:0.00}, {10:0.00}, {11:0.00}) | Sheath Rot: ({12:0.#}, {13:0.#}, {14:0.#})",
            cur_weapon, selected_stance, weapon_scale,
            weapon_local_pos_offset.x, weapon_local_pos_offset.y, weapon_local_pos_offset.z,
            weapon_local_rot_offset.x, weapon_local_rot_offset.y, weapon_local_rot_offset.z,
            sheath_local_pos_offset.x, sheath_local_pos_offset.y, sheath_local_pos_offset.z,
            sheath_local_rot_offset.x, sheath_local_rot_offset.y, sheath_local_rot_offset.z
        );
    }

    void draw_mode_picker_gui()
    {
        float w = 440f;
        float h = 230f;
        Rect r = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);

        GUI.Box(r, "Select Sandbox Mode");
        GUILayout.BeginArea(new Rect(r.x + 18, r.y + 34, r.width - 36, r.height - 46));

        GUILayout.Label("Choose a workspace (you can switch modes anytime from the top bar):");
        GUILayout.Space(10);

        if (GUILayout.Button("NPC Model Sandbox\nGenerate multiple randomized NPCs, test proportions, hair, gear & joints", GUILayout.Height(62)))
            switch_mode(SANDBOX_MODE.NPC_SANDBOX);

        GUILayout.Space(10);

        if (GUILayout.Button("Combat Sandbox\nTune weapon stances, 3-keypoint attacks, hit zones, VFX/audio & full battles", GUILayout.Height(62)))
            switch_mode(SANDBOX_MODE.COMBAT_SANDBOX);

        GUILayout.EndArea();
    }

    void OnGUI()
    {
        if (current_mode == SANDBOX_MODE.PICKER)
        {
            draw_mode_picker_gui();
            return;
        }

        float max_height = Mathf.Max(360f, Screen.height - 24f);
        panel_rect = new Rect(12, 12, 465, Mathf.Min(660f, max_height));

        if (current_mode == SANDBOX_MODE.NPC_SANDBOX)
        {
            if (npc_mode != null) npc_mode.draw_gui(panel_rect);
            return;
        }

        GUI.Box(panel_rect, "Combat Sandbox");
        GUILayout.BeginArea(new Rect(panel_rect.x + 8, panel_rect.y + 24, panel_rect.width - 16, panel_rect.height - 32));
        panel_scroll = GUILayout.BeginScrollView(panel_scroll);

        // Mode switcher bar right at the top
        draw_mode_switcher_bar();
        GUILayout.Space(6);

        // 1. Weapon Dropdown
        GUILayout.Label("Weapon:");
        string cur_weapon = weapon_options.Count > 0 ? weapon_options[selected_weapon_index] : "none";
        if (GUILayout.Button(cur_weapon + (weapon_dropdown_open ? " ▲" : " ▼")))
        {
            weapon_dropdown_open = !weapon_dropdown_open;
            enemy_dropdown_open = false;
        }
        if (weapon_dropdown_open)
        {
            dropdown_scroll = GUILayout.BeginScrollView(dropdown_scroll, GUILayout.Height(120));
            for (int i = 0; i < weapon_options.Count; ++i)
            {
                if (GUILayout.Button(weapon_options[i]))
                {
                    selected_weapon_index = i;
                    weapon_dropdown_open = false;
                    apply_selected_weapon();
                }
            }
            GUILayout.EndScrollView();
        }

        GUILayout.Space(4);

        // 2. Enemy Dropdown
        GUILayout.Label("Enemy:");
        string cur_enemy = enemy_options.Count > 0 ? enemy_options[selected_enemy_index] : "none";
        if (GUILayout.Button(cur_enemy + (enemy_dropdown_open ? " ▲" : " ▼")))
        {
            enemy_dropdown_open = !enemy_dropdown_open;
            weapon_dropdown_open = false;
        }
        if (enemy_dropdown_open)
        {
            dropdown_scroll = GUILayout.BeginScrollView(dropdown_scroll, GUILayout.Height(120));
            for (int i = 0; i < enemy_options.Count; ++i)
            {
                if (GUILayout.Button(enemy_options[i]))
                {
                    selected_enemy_index = i;
                    enemy_dropdown_open = false;
                    if (enemy_char != null) spawn_enemy();
                }
            }
            GUILayout.EndScrollView();
        }

        GUILayout.Space(6);

        // 3. Combat Stance selector (Fists / Sword / Axe) + toggle
        GUILayout.Label("Stance (switches matching weapon):");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(selected_stance == melee_fight.COMBAT_STANCE.FISTS ? "[Fists]" : "Fists"))
            select_stance_and_weapon(melee_fight.COMBAT_STANCE.FISTS);
        if (GUILayout.Button(selected_stance == melee_fight.COMBAT_STANCE.SWORD ? "[Sword]" : "Sword"))
            select_stance_and_weapon(melee_fight.COMBAT_STANCE.SWORD);
        if (GUILayout.Button(selected_stance == melee_fight.COMBAT_STANCE.AXE ? "[Axe]" : "Axe"))
            select_stance_and_weapon(melee_fight.COMBAT_STANCE.AXE);
        GUILayout.EndHorizontal();

        string stance_label = combat_stance_enabled ? "Combat Stance: ON (Drawn)" : "Combat Stance: OFF (Sheathed)";
        if (GUILayout.Button(stance_label, GUILayout.Height(26)))
            toggle_combat_stance();

        // 3a. Standard Model-Check Poses (T-Pose, A-Pose, etc.)
        GUILayout.Label("Model Check Pose:");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(active_model_pose == MODEL_POSE.NONE ? "[Off]" : "Off"))
            active_model_pose = MODEL_POSE.NONE;
        if (GUILayout.Button(active_model_pose == MODEL_POSE.T_POSE ? "[T-Pose]" : "T-Pose"))
            { active_model_pose = MODEL_POSE.T_POSE; playing_single_attack = false; scrub_mode = false; }
        if (GUILayout.Button(active_model_pose == MODEL_POSE.A_POSE ? "[A-Pose]" : "A-Pose"))
            { active_model_pose = MODEL_POSE.A_POSE; playing_single_attack = false; scrub_mode = false; }
        if (GUILayout.Button(active_model_pose == MODEL_POSE.ARMS_FORWARD ? "[Fwd]" : "Fwd"))
            { active_model_pose = MODEL_POSE.ARMS_FORWARD; playing_single_attack = false; scrub_mode = false; }
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(active_model_pose == MODEL_POSE.ARMS_UP ? "[Arms Up]" : "Arms Up"))
            { active_model_pose = MODEL_POSE.ARMS_UP; playing_single_attack = false; scrub_mode = false; }
        if (GUILayout.Button(active_model_pose == MODEL_POSE.CROUCH ? "[Crouch]" : "Crouch"))
            { active_model_pose = MODEL_POSE.CROUCH; playing_single_attack = false; scrub_mode = false; }
        if (GUILayout.Button(active_model_pose == MODEL_POSE.STRIDE ? "[Stride]" : "Stride"))
            { active_model_pose = MODEL_POSE.STRIDE; playing_single_attack = false; scrub_mode = false; }
        GUILayout.EndHorizontal();

        // Live hand cup test slider when in check pose / peace mode (0 = flat, 1 = full circle with thumb)
        if (!combat_stance_enabled || active_model_pose != MODEL_POSE.NONE)
        {
            float next_cup = draw_float_control("preview_cup", "Hand Cup", preview_hand_cup, 0f, 1f, 0.05f, "0.00");
            if (Mathf.Abs(next_cup - preview_hand_cup) > 1e-4f)
            {
                preview_hand_cup = next_cup;
                override_hand_cup = true;
            }
        }
        else
        {
            override_hand_cup = false;
        }

        // 3b. Attack Height (Low / Med / High) + Three dedicated attack buttons + Keypoint (1/2/3) Editor
        GUILayout.Label("Target Height (Low=Small, Med=Human, High=Tall):");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(selected_height == melee_fight.ATTACK_HEIGHT.LOW ? "[Low]" : "Low"))
        {
            selected_height = melee_fight.ATTACK_HEIGHT.LOW;
            refresh_hit_zone_boxes();
        }
        if (GUILayout.Button(selected_height == melee_fight.ATTACK_HEIGHT.MEDIUM ? "[Med]" : "Med"))
        {
            selected_height = melee_fight.ATTACK_HEIGHT.MEDIUM;
            refresh_hit_zone_boxes();
        }
        if (GUILayout.Button(selected_height == melee_fight.ATTACK_HEIGHT.HIGH ? "[High]" : "High"))
        {
            selected_height = melee_fight.ATTACK_HEIGHT.HIGH;
            refresh_hit_zone_boxes();
        }
        GUILayout.EndHorizontal();

        if (combat_stance_enabled)
        {
            GUILayout.Label("Play Attack (" + selected_stance + "):");
            var attacks = melee_fight.attacks_for_stance(selected_stance);
            foreach (var atk in attacks)
            {
                bool is_cur = (atk == active_single_attack);
                string btn_txt = (is_cur ? "▶ [" : "▶ ") + melee_fight.attack_display_name(atk) + (is_cur ? "]" : "");
                if (GUILayout.Button(btn_txt, GUILayout.Height(24)))
                    trigger_single_attack(atk);
            }

            GUILayout.Label("Edit Keypoints (1=Windup, 2=Impact, 3=Follow):");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(editing_kp_index == 1 ? "[1]" : "1", GUILayout.Height(24))) select_keypoint_for_edit(1);
            if (GUILayout.Button(editing_kp_index == 2 ? "[2]" : "2", GUILayout.Height(24))) select_keypoint_for_edit(2);
            if (GUILayout.Button(editing_kp_index == 3 ? "[3]" : "3", GUILayout.Height(24))) select_keypoint_for_edit(3);
            if (GUILayout.Button(scrub_mode ? "Exit Edit" : "Scrub", GUILayout.Height(24)))
            {
                scrub_mode = !scrub_mode;
                if (!scrub_mode) editing_kp_index = -1;
            }
            GUILayout.EndHorizontal();

            // Always visible while Combat Stance is ON so copying never hides after previewing
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Copy Keypoints", GUILayout.Height(24)))
            {
                GUIUtility.systemCopyBuffer = format_keypoints_for_copy(active_single_attack);
                copy_feedback_until = Time.unscaledTime + 1.5f;
            }
            if (GUILayout.Button("Copy All " + selected_stance, GUILayout.Height(24)))
            {
                GUIUtility.systemCopyBuffer = format_all_stance_keypoints_for_copy();
                copy_feedback_until = Time.unscaledTime + 1.5f;
            }
            GUILayout.EndHorizontal();

            if (scrub_mode)
            {
                single_attack_phase = draw_float_control("phase_scrub", "Phase", single_attack_phase, 0f, 1f, 0.02f, "0.00");

                if (editing_kp_index >= 1)
                {
                    var clip = combat_anim_clip.get(active_single_attack);
                    if (editing_kp_index < clip.keypoints.Length - 1)
                    {
                        var kp = clip.keypoints[editing_kp_index];
                        bool kp_is_right = !clip.use_left_arm;
                        Vector3 hand_before = kp.hand_offset;
                        float eout_before = kp.elbow_out;
                        GUILayout.Label("Editing " + melee_fight.attack_display_name(active_single_attack) + " KP " + editing_kp_index + ":");
                        kp.hand_offset.x = draw_float_control("kp_hx", "Arm L/R", kp.hand_offset.x, -1.2f, 1.2f, 0.05f, "0.00", COL_X);
                        kp.hand_offset.y = draw_float_control("kp_hy", "Arm D/U", kp.hand_offset.y, -1.2f, 1.2f, 0.05f, "0.00", COL_Y);
                        kp.hand_offset.z = draw_float_control("kp_hz", "Arm B/F", kp.hand_offset.z, -1.0f, 1.2f, 0.05f, "0.00", COL_Z);
                        if (kp.hand_offset != hand_before)
                        {
                            text_buffers.Remove("kp_ebend");
                            text_buffers.Remove("kp_ebf");
                        }

                        float cur_bend = hand_offset_to_elbow_bend(kp.hand_offset);
                        float next_bend = draw_float_control("kp_ebend", "Elbow Bend", cur_bend, 0f, 148f, 4f, "0.#", COL_ELBOW);
                        if (Mathf.Abs(next_bend - cur_bend) > 0.05f)
                        {
                            kp.hand_offset = apply_elbow_bend_to_offset(kp.hand_offset, next_bend);
                            text_buffers.Remove("kp_hx"); text_buffers.Remove("kp_hy"); text_buffers.Remove("kp_hz");
                            text_buffers.Remove("kp_ebf");
                        }
                        kp.elbow_out = draw_float_control("kp_eout", "Elbow I/O", kp.elbow_out, -90f, 90f, 5f, "0.#", COL_ELBOW);
                        if (Mathf.Abs(kp.elbow_out - eout_before) > 0.05f)
                            text_buffers.Remove("kp_ebf");

                        float cur_ebf = compute_elbow_bf(kp.hand_offset, kp.elbow_out, kp_is_right);
                        float next_ebf = draw_float_control("kp_ebf", "Elbow B/F", cur_ebf, -0.80f, 0.95f, 0.05f, "0.00", COL_ELBOW);
                        if (Mathf.Abs(next_ebf - cur_ebf) > 0.005f)
                        {
                            apply_elbow_bf_to_pose(ref kp.hand_offset, ref kp.elbow_out, next_ebf, kp_is_right);
                            text_buffers.Remove("kp_hx"); text_buffers.Remove("kp_hy"); text_buffers.Remove("kp_hz");
                            text_buffers.Remove("kp_ebend"); text_buffers.Remove("kp_eout");
                        }

                        kp.wrist_euler.x = draw_float_control("kp_wx", "Wrist X", kp.wrist_euler.x, -180f, 180f, 5f, "0.#", COL_X);
                        kp.wrist_euler.y = draw_float_control("kp_wy", "Wrist Y", kp.wrist_euler.y, -180f, 180f, 5f, "0.#", COL_Y);
                        kp.wrist_euler.z = draw_float_control("kp_wz", "Wrist Z", kp.wrist_euler.z, -180f, 180f, 5f, "0.#", COL_Z);
                        kp.torso_twist = draw_float_control("kp_tw", "Twist", kp.torso_twist, -60f, 60f, 2f, "0.#", COL_TWIST);
                        clip.keypoints[editing_kp_index] = kp;
                        single_attack_phase = kp.time;
                    }
                }
            }
        }

        // 4. Spawn / Remove Enemy, Auto-Duel & Full Battle Mode (with health bars + death animations)
        GUILayout.BeginHorizontal();
        string enemy_btn = enemy_char == null ? "Spawn Enemy" : "Remove Enemy";
        if (GUILayout.Button(enemy_btn, GUILayout.Height(26)))
        {
            if (full_battle_active) stop_full_battle();
            else if (enemy_char == null) spawn_enemy();
            else despawn_enemy();
        }
        if (GUILayout.Button(auto_duel_enabled ? "Auto-Duel: ON" : "Auto-Duel: OFF", GUILayout.Height(26)))
        {
            if (full_battle_active) stop_full_battle();
            auto_duel_enabled = !auto_duel_enabled;
        }
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button(full_battle_active ? "Stop Battle" : "Full Battle", GUILayout.Height(26)))
        {
            if (full_battle_active) stop_full_battle();
            else start_full_battle();
        }
        if (full_battle_active && GUILayout.Button("Rematch", GUILayout.Height(26)))
            start_full_battle();
        if (GUILayout.Button(use_collapse_death ? "Death: Collapse" : "Death: Crumble", GUILayout.Height(26)))
            use_collapse_death = !use_collapse_death;
        GUILayout.EndHorizontal();

        GUILayout.Space(8);

        // 5. Live Tuning Controls (arrows + numeric input + slider)
        time_scale = draw_float_control("time_scale", "Time Scale", time_scale, 0.05f, 1.5f, 0.05f, "0.00");
        weapon_scale = draw_float_control("weapon_scale", "Wpn Scale", weapon_scale, 0.10f, 2.0f, 0.05f, "0.00");

        GUILayout.Space(4);

        if (combat_stance_enabled)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(edit_stance_hands_tab ? "[Stance Hands]" : "Stance Hands", GUILayout.Height(24)))
                edit_stance_hands_tab = true;
            if (GUILayout.Button(!edit_stance_hands_tab ? "[Weapon Grip]" : "Weapon Grip", GUILayout.Height(24)))
                edit_stance_hands_tab = false;
            GUILayout.EndHorizontal();

            if (edit_stance_hands_tab)
            {
                var sp = combat_anim_clip.get_stance_pose(selected_stance);
                var sp_before = sp;

                GUILayout.Label(selected_stance + " Stance — Right Hand:");
                Vector3 rh_before = sp.right_hand;
                float reout_before = sp.right_elbow_out;
                sp.right_hand.x = draw_float_control("st_rx", "R Arm L/R", sp.right_hand.x, -1.0f, 1.0f, 0.04f, "0.00", COL_X);
                sp.right_hand.y = draw_float_control("st_ry", "R Arm D/U", sp.right_hand.y, -1.0f, 1.0f, 0.04f, "0.00", COL_Y);
                sp.right_hand.z = draw_float_control("st_rz", "R Arm B/F", sp.right_hand.z, -0.8f, 1.0f, 0.04f, "0.00", COL_Z);
                if (sp.right_hand != rh_before)
                {
                    text_buffers.Remove("st_rebend");
                    text_buffers.Remove("st_rebf");
                }
                float r_bend = hand_offset_to_elbow_bend(sp.right_hand);
                float r_bend_next = draw_float_control("st_rebend", "R Elb Bend", r_bend, 0f, 148f, 4f, "0.#", COL_ELBOW);
                if (Mathf.Abs(r_bend_next - r_bend) > 0.05f)
                {
                    sp.right_hand = apply_elbow_bend_to_offset(sp.right_hand, r_bend_next);
                    text_buffers.Remove("st_rx"); text_buffers.Remove("st_ry"); text_buffers.Remove("st_rz");
                    text_buffers.Remove("st_rebf");
                }
                sp.right_elbow_out = draw_float_control("st_reout", "R Elb I/O", sp.right_elbow_out, -90f, 90f, 5f, "0.#", COL_ELBOW);
                if (Mathf.Abs(sp.right_elbow_out - reout_before) > 0.05f)
                    text_buffers.Remove("st_rebf");
                float r_ebf = compute_elbow_bf(sp.right_hand, sp.right_elbow_out, true);
                float r_ebf_next = draw_float_control("st_rebf", "R Elb B/F", r_ebf, -0.80f, 0.95f, 0.05f, "0.00", COL_ELBOW);
                if (Mathf.Abs(r_ebf_next - r_ebf) > 0.005f)
                {
                    apply_elbow_bf_to_pose(ref sp.right_hand, ref sp.right_elbow_out, r_ebf_next, true);
                    text_buffers.Remove("st_rx"); text_buffers.Remove("st_ry"); text_buffers.Remove("st_rz");
                    text_buffers.Remove("st_rebend"); text_buffers.Remove("st_reout");
                }
                sp.right_wrist.x = draw_float_control("st_rwx", "R Wrist X", sp.right_wrist.x, -180f, 180f, 5f, "0.#", COL_X);
                sp.right_wrist.y = draw_float_control("st_rwy", "R Wrist Y", sp.right_wrist.y, -180f, 180f, 5f, "0.#", COL_Y);
                sp.right_wrist.z = draw_float_control("st_rwz", "R Wrist Z", sp.right_wrist.z, -180f, 180f, 5f, "0.#", COL_Z);
                sp.right_grip = draw_float_control("st_rgrip", "R Cup/Grip", sp.right_grip, 0f, 1f, 0.05f, "0.00");

                GUILayout.Label(selected_stance + " Stance — Left Hand:");
                Vector3 lh_before = sp.left_hand;
                float leout_before = sp.left_elbow_out;
                sp.left_hand.x = draw_float_control("st_lx", "L Arm L/R", sp.left_hand.x, -1.0f, 1.0f, 0.04f, "0.00", COL_X);
                sp.left_hand.y = draw_float_control("st_ly", "L Arm D/U", sp.left_hand.y, -1.0f, 1.0f, 0.04f, "0.00", COL_Y);
                sp.left_hand.z = draw_float_control("st_lz", "L Arm B/F", sp.left_hand.z, -0.8f, 1.0f, 0.04f, "0.00", COL_Z);
                if (sp.left_hand != lh_before)
                {
                    text_buffers.Remove("st_lebend");
                    text_buffers.Remove("st_lebf");
                }
                float l_bend = hand_offset_to_elbow_bend(sp.left_hand);
                float l_bend_next = draw_float_control("st_lebend", "L Elb Bend", l_bend, 0f, 148f, 4f, "0.#", COL_ELBOW);
                if (Mathf.Abs(l_bend_next - l_bend) > 0.05f)
                {
                    sp.left_hand = apply_elbow_bend_to_offset(sp.left_hand, l_bend_next);
                    text_buffers.Remove("st_lx"); text_buffers.Remove("st_ly"); text_buffers.Remove("st_lz");
                    text_buffers.Remove("st_lebf");
                }
                sp.left_elbow_out = draw_float_control("st_leout", "L Elb I/O", sp.left_elbow_out, -90f, 90f, 5f, "0.#", COL_ELBOW);
                if (Mathf.Abs(sp.left_elbow_out - leout_before) > 0.05f)
                    text_buffers.Remove("st_lebf");
                float l_ebf = compute_elbow_bf(sp.left_hand, sp.left_elbow_out, false);
                float l_ebf_next = draw_float_control("st_lebf", "L Elb B/F", l_ebf, -0.80f, 0.95f, 0.05f, "0.00", COL_ELBOW);
                if (Mathf.Abs(l_ebf_next - l_ebf) > 0.005f)
                {
                    apply_elbow_bf_to_pose(ref sp.left_hand, ref sp.left_elbow_out, l_ebf_next, false);
                    text_buffers.Remove("st_lx"); text_buffers.Remove("st_ly"); text_buffers.Remove("st_lz");
                    text_buffers.Remove("st_lebend"); text_buffers.Remove("st_leout");
                }
                sp.left_wrist.x = draw_float_control("st_lwx", "L Wrist X", sp.left_wrist.x, -180f, 180f, 5f, "0.#", COL_X);
                sp.left_wrist.y = draw_float_control("st_lwy", "L Wrist Y", sp.left_wrist.y, -180f, 180f, 5f, "0.#", COL_Y);
                sp.left_wrist.z = draw_float_control("st_lwz", "L Wrist Z", sp.left_wrist.z, -180f, 180f, 5f, "0.#", COL_Z);
                sp.left_grip = draw_float_control("st_lgrip", "L Cup/Grip", sp.left_grip, 0f, 1f, 0.05f, "0.00");

                sp.torso_yaw = draw_float_control("st_yaw", "Torso Yaw", sp.torso_yaw, -60f, 60f, 2f, "0.#", COL_TWIST);

                if (sp.right_hand != sp_before.right_hand || sp.right_wrist != sp_before.right_wrist ||
                    Mathf.Abs(sp.right_grip - sp_before.right_grip) > 1e-4f ||
                    Mathf.Abs(sp.right_elbow_out - sp_before.right_elbow_out) > 1e-4f ||
                    sp.left_hand != sp_before.left_hand || sp.left_wrist != sp_before.left_wrist ||
                    Mathf.Abs(sp.left_grip - sp_before.left_grip) > 1e-4f ||
                    Mathf.Abs(sp.left_elbow_out - sp_before.left_elbow_out) > 1e-4f ||
                    Mathf.Abs(sp.torso_yaw - sp_before.torso_yaw) > 1e-4f)
                {
                    combat_anim_clip.set_stance_pose(selected_stance, sp);
                }

                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Copy Stance", GUILayout.Height(24)))
                {
                    GUIUtility.systemCopyBuffer = format_stance_for_copy();
                    copy_feedback_until = Time.unscaledTime + 1.5f;
                }
                if (GUILayout.Button("Reset Stance", GUILayout.Height(24)))
                {
                    combat_anim_clip.reset_stance_pose(selected_stance);
                    clear_stance_text_buffers();
                }
                GUILayout.EndHorizontal();
            }
            else
            {
                GUILayout.Label("Weapon Grip (In Hand):");
                weapon_local_pos_offset.x = draw_float_control("hp_x", "Wpn Pos X", weapon_local_pos_offset.x, -0.5f, 0.5f, 0.01f, "0.00", COL_X);
                weapon_local_pos_offset.y = draw_float_control("hp_y", "Wpn Pos Y", weapon_local_pos_offset.y, -0.5f, 0.5f, 0.01f, "0.00", COL_Y);
                weapon_local_pos_offset.z = draw_float_control("hp_z", "Wpn Pos Z", weapon_local_pos_offset.z, -0.5f, 0.5f, 0.01f, "0.00", COL_Z);
                weapon_local_rot_offset.x = draw_float_control("hr_x", "Wpn Rot X", weapon_local_rot_offset.x, -180f, 180f, 5f, "0.#", COL_X);
                weapon_local_rot_offset.y = draw_float_control("hr_y", "Wpn Rot Y", weapon_local_rot_offset.y, -180f, 180f, 5f, "0.#", COL_Y);
                weapon_local_rot_offset.z = draw_float_control("hr_z", "Wpn Rot Z", weapon_local_rot_offset.z, -180f, 180f, 5f, "0.#", COL_Z);

                GUILayout.BeginHorizontal();
                string grip_copy_lbl = Time.unscaledTime < copy_feedback_until ? "Copied!" : "Copy Weapon Grip";
                if (GUILayout.Button(grip_copy_lbl, GUILayout.Height(24)))
                {
                    GUIUtility.systemCopyBuffer = format_coords_for_copy();
                    copy_feedback_until = Time.unscaledTime + 1.5f;
                }
                if (GUILayout.Button("Reset Grip", GUILayout.Height(24)))
                {
                    weapon_scale = 0.75f;
                    weapon_local_pos_offset = new Vector3(0.00f, -0.04f, -0.01f);
                    weapon_local_rot_offset = new Vector3(90f, 0f, 0f);
                    string[] gkeys = { "weapon_scale", "hp_x", "hp_y", "hp_z", "hr_x", "hr_y", "hr_z" };
                    foreach (var k in gkeys) text_buffers.Remove(k);
                    attach_weapon();
                }
                GUILayout.EndHorizontal();
            }
        }
        else
        {
            GUILayout.Label("Sheathed (Belt) Weapon:");
            sheath_local_pos_offset.x = draw_float_control("sp_x", "Belt Pos X", sheath_local_pos_offset.x, -0.5f, 0.5f, 0.01f, "0.00", COL_X);
            sheath_local_pos_offset.y = draw_float_control("sp_y", "Belt Pos Y", sheath_local_pos_offset.y, -0.5f, 0.5f, 0.01f, "0.00", COL_Y);
            sheath_local_pos_offset.z = draw_float_control("sp_z", "Belt Pos Z", sheath_local_pos_offset.z, -0.5f, 0.5f, 0.01f, "0.00", COL_Z);
            sheath_local_rot_offset.x = draw_float_control("sr_x", "Belt Rot X", sheath_local_rot_offset.x, -180f, 180f, 5f, "0.#", COL_X);
            sheath_local_rot_offset.y = draw_float_control("sr_y", "Belt Rot Y", sheath_local_rot_offset.y, -180f, 180f, 5f, "0.#", COL_Y);
            sheath_local_rot_offset.z = draw_float_control("sr_z", "Belt Rot Z", sheath_local_rot_offset.z, -180f, 180f, 5f, "0.#", COL_Z);

            string sheath_copy_lbl = Time.unscaledTime < copy_feedback_until ? "Copied!" : "Copy Sheath Coords";
            if (GUILayout.Button(sheath_copy_lbl, GUILayout.Height(24)))
            {
                GUIUtility.systemCopyBuffer = format_coords_for_copy();
                copy_feedback_until = Time.unscaledTime + 1.5f;
            }
        }

        GUILayout.Space(8);

        // 6. Copy Coordinates, Reset Transform & Reset Camera
        GUILayout.BeginHorizontal();
        string copy_label = Time.unscaledTime < copy_feedback_until ? "Copied!" : "Copy Coords";
        if (GUILayout.Button(copy_label, GUILayout.Height(26)))
        {
            GUIUtility.systemCopyBuffer = format_coords_for_copy();
            copy_feedback_until = Time.unscaledTime + 1.5f;
        }
        if (GUILayout.Button("Reset Scale/Pos", GUILayout.Height(26)))
            reset_weapon_transforms();
        if (GUILayout.Button("Reset Cam", GUILayout.Height(26)))
            camera_pan_offset = Vector3.zero;
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button(show_xyz_gizmo ? "XYZ: ON" : "XYZ: OFF", GUILayout.Height(24)))
        {
            show_xyz_gizmo = !show_xyz_gizmo;
            if (world_xyz_gizmo != null) world_xyz_gizmo.SetActive(show_xyz_gizmo);
        }
        if (GUILayout.Button(show_hit_zone_box ? "HitBox: ON" : "HitBox: OFF", GUILayout.Height(24)))
        {
            show_hit_zone_box = !show_hit_zone_box;
            refresh_hit_zone_boxes();
        }
        if (GUILayout.Button(show_orient_markers ? "Axes: ON" : "Axes: OFF", GUILayout.Height(24)))
        {
            show_orient_markers = !show_orient_markers;
            foreach (var h in hand_axis_markers) if (h != null) h.SetActive(show_orient_markers);
            if (weapon_orient_markers != null) weapon_orient_markers.SetActive(show_orient_markers);
        }
        if (GUILayout.Button(show_weapon_trail ? "Trail: ON" : "Trail: OFF", GUILayout.Height(24)))
        {
            show_weapon_trail = !show_weapon_trail;
            if (!show_weapon_trail) weapon_trail.clear_on(settler_char);
        }
        GUILayout.EndHorizontal();

        GUILayout.EndScrollView();
        GUILayout.EndArea();

        if (full_battle_active)
            draw_battle_hud();
    }

    static Texture2D ui_white_tex()
    {
        if (_ui_white_tex == null)
        {
            _ui_white_tex = new Texture2D(1, 1);
            _ui_white_tex.SetPixel(0, 0, Color.white);
            _ui_white_tex.Apply();
        }
        return _ui_white_tex;
    }

    void draw_world_health_bar(character c, string label, int hp, int max_hp)
    {
        var cam = Camera.main;
        if (cam == null || c == null) return;

        Vector3 world_pos = c.transform.position + Vector3.up * (Mathf.Max(c.height, 1.2f) + 0.32f);
        Vector3 sp = cam.WorldToScreenPoint(world_pos);
        if (sp.z <= 0f) return;

        float sx = sp.x;
        float sy = Screen.height - sp.y;
        const float W = 136f;
        const float H = 18f;
        Rect bg = new Rect(sx - W * 0.5f, sy - H * 0.5f, W, H);

        float pct = Mathf.Clamp01(max_hp > 0 ? (float)hp / max_hp : 0f);
        Color bar_col = pct > 0.5f ? new Color(0.22f, 0.78f, 0.30f, 0.95f)
                      : (pct > 0.25f ? new Color(0.92f, 0.72f, 0.18f, 0.95f)
                      : new Color(0.88f, 0.22f, 0.20f, 0.95f));

        Color saved = GUI.color;
        GUI.color = new Color(0.08f, 0.08f, 0.08f, 0.85f);
        GUI.DrawTexture(new Rect(bg.x - 2, bg.y - 2, bg.width + 4, bg.height + 4), ui_white_tex());
        GUI.color = new Color(0.22f, 0.22f, 0.22f, 0.9f);
        GUI.DrawTexture(bg, ui_white_tex());
        GUI.color = bar_col;
        GUI.DrawTexture(new Rect(bg.x, bg.y, bg.width * pct, bg.height), ui_white_tex());

        GUI.color = Color.white;
        var st = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 11
        };
        GUI.Label(bg, label + "  " + hp + "/" + max_hp, st);
        GUI.color = saved;
    }

    void draw_battle_hud()
    {
        draw_world_health_bar(settler_char, "Settler", settler_hp, settler_max_hp);
        if (enemy_char != null)
        {
            string ename = string.IsNullOrEmpty(enemy_char.display_name)
                ? (enemy_options.Count > 0 ? enemy_options[selected_enemy_index] : "Enemy")
                : enemy_char.display_name;
            draw_world_health_bar(enemy_char, ename, enemy_hp, enemy_max_hp);
        }

        // Floating damage popups
        var cam = Camera.main;
        if (cam != null)
        {
            var dmg_style = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 16
            };
            Color saved = GUI.color;
            for (int i = 0; i < dmg_popups.Count; ++i)
            {
                var dp = dmg_popups[i];
                Vector3 sp = cam.WorldToScreenPoint(dp.world_pos);
                if (sp.z <= 0f) continue;
                float alpha = Mathf.Clamp01(1f - dp.age / 0.9f);
                GUI.color = new Color(dp.color.r, dp.color.g, dp.color.b, alpha);
                GUI.Label(new Rect(sp.x - 40f, Screen.height - sp.y - 14f, 80f, 28f), dp.text, dmg_style);
            }
            GUI.color = saved;
        }

        // Top-center victory banner with quick Rematch button
        if (full_battle_finished && !string.IsNullOrEmpty(battle_winner_text))
        {
            float bw = 260f;
            float bh = 74f;
            float bx = Mathf.Max(panel_rect.xMax + 16f, (Screen.width - bw) * 0.5f);
            Rect banner = new Rect(bx, 18f, bw, bh);
            GUI.Box(banner, "");

            var title_style = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 16
            };
            GUI.Label(new Rect(banner.x, banner.y + 8f, banner.width, 26f), battle_winner_text, title_style);
            if (GUI.Button(new Rect(banner.x + 65f, banner.y + 40f, 130f, 24f), "Rematch"))
                start_full_battle();
        }
    }

    void OnDestroy()
    {
        clear_crumble_debris();
        clear_smooth_hands();
        Time.timeScale = 1f;
    }
}
