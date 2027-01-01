using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary> NPC Model Sandbox mode: generates multiple NPCs with randomized characteristics
/// (height, arm/build thickness, skin tone, hairstyles, clothing colors, armor/gear)
/// and provides full per-NPC live customization plus lineup pose & elbow-flex inspection. </summary>
public class npc_sandbox : MonoBehaviour
{
    public enum NPC_POSE_MODE
    {
        IDLE,
        T_POSE,
        A_POSE,
        ARMS_FORWARD,
        ARMS_UP,
        CROUCH,
        STRIDE,
        FISTS_GUARD,
        SWORD_GUARD,
        AXE_GUARD
    }

    class npc_entry
    {
        public character ch;
        public string npc_name;
        public bool is_original_ref;
        public float height_scale;
        public float body_muscle;
        public bool show_shirt = true;
        public bool show_pants = true;
        public Color skin_col;
        public Color top_col;
        public Color bottom_col;
        public Color hair_col;
        public int hair_index = -1; // -1 = None, 0..all_hairstyles.Count-1
        public readonly Dictionary<armour_piece.LOCATION, int> gear_indices = new Dictionary<armour_piece.LOCATION, int>();
        public readonly List<GameObject> hair_visuals = new List<GameObject>();
        public readonly Dictionary<armour_piece.LOCATION, List<GameObject>> gear_visuals = new Dictionary<armour_piece.LOCATION, List<GameObject>>();
        public Vector3 home_pos;
        public bool post_start_applied;
        public readonly List<combat_sandbox.smooth_hand_mesh> hands = new List<combat_sandbox.smooth_hand_mesh>();
    }

    static readonly Color[] CLOTHING_PALETTE =
    {
        new Color(0.40f, 0.30f, 0.20f), // classic brown
        new Color(0.24f, 0.34f, 0.24f), // forest green
        new Color(0.22f, 0.28f, 0.42f), // slate blue
        new Color(0.46f, 0.20f, 0.18f), // burgundy red
        new Color(0.48f, 0.40f, 0.24f), // ochre tan
        new Color(0.28f, 0.28f, 0.30f), // charcoal
        new Color(0.44f, 0.32f, 0.38f), // muted plum
        new Color(0.56f, 0.52f, 0.44f), // linen cream
        new Color(0.20f, 0.36f, 0.38f), // deep teal
        new Color(0.50f, 0.30f, 0.16f)  // rust orange
    };

    static readonly (string label, Color col)[] SKIN_PRESETS =
    {
        ("Pale",  new Color(0.95f, 0.82f, 0.72f)),
        ("Light", new Color(0.88f, 0.70f, 0.56f)),
        ("Warm",  new Color(0.79f, 0.58f, 0.43f)),
        ("Tan",   new Color(0.66f, 0.46f, 0.32f)),
        ("Brown", new Color(0.48f, 0.32f, 0.22f)),
        ("Deep",  new Color(0.30f, 0.20f, 0.14f))
    };

    static readonly (string label, Color col)[] HAIR_PRESETS =
    {
        ("Black",  new Color(0.10f, 0.09f, 0.09f)),
        ("Brown",  new Color(0.28f, 0.18f, 0.11f)),
        ("Auburn", new Color(0.48f, 0.22f, 0.12f)),
        ("Blonde", new Color(0.82f, 0.68f, 0.36f)),
        ("Red",    new Color(0.68f, 0.24f, 0.12f)),
        ("Grey",   new Color(0.55f, 0.55f, 0.56f)),
        ("White",  new Color(0.88f, 0.87f, 0.85f))
    };

    static readonly (string label, Color col)[] CLOTH_PRESETS =
    {
        ("Brown",  new Color(0.40f, 0.30f, 0.20f)),
        ("Green",  new Color(0.24f, 0.34f, 0.24f)),
        ("Blue",   new Color(0.22f, 0.28f, 0.42f)),
        ("Red",    new Color(0.46f, 0.20f, 0.18f)),
        ("Charc",  new Color(0.26f, 0.26f, 0.28f)),
        ("Linen",  new Color(0.58f, 0.53f, 0.45f))
    };

    static readonly armour_piece.LOCATION[] ALL_SLOTS =
    {
        armour_piece.LOCATION.HEAD,
        armour_piece.LOCATION.NECK,
        armour_piece.LOCATION.CHEST,
        armour_piece.LOCATION.SHOULDER,
        armour_piece.LOCATION.FOREARM,
        armour_piece.LOCATION.HAND,
        armour_piece.LOCATION.WAIST,
        armour_piece.LOCATION.THIGH,
        armour_piece.LOCATION.SHIN,
        armour_piece.LOCATION.FOOT
    };

    combat_sandbox host;
    bool active = false;

    readonly List<npc_entry> npcs = new List<npc_entry>();
    readonly List<hairstyle> all_hairstyles = new List<hairstyle>();
    readonly Dictionary<armour_piece.LOCATION, List<armour_piece>> gear_by_slot =
        new Dictionary<armour_piece.LOCATION, List<armour_piece>>();
    readonly List<armour_piece.LOCATION> active_gear_slots = new List<armour_piece.LOCATION>();
    bool resources_loaded = false;

    int target_count = 5;
    int selected_npc_index = 0;
    bool include_original_ref = true;
    NPC_POSE_MODE pose_mode = NPC_POSE_MODE.IDLE;
    bool elbow_flex_test = false;
    float elbow_flex_timer = 0f;
    float hand_cup = 0.22f;
    bool show_labels = true;
    bool show_arms = true;
    bool show_shoulder_tuner = false;
    Vector2 shoulder_tuner_scroll = Vector2.zero;
    float shoulder_copy_flash = 0f;

    // Characteristic randomization toggles
    bool rand_height = true;
    bool rand_body_build = true;
    bool rand_skin = true;
    bool rand_hair = true;
    bool rand_clothes_color = true;
    bool rand_gear = false;

    // Editor section foldouts inside Selected NPC inspector
    bool fold_skin = true;
    bool fold_hair = true;
    bool fold_clothes = true;
    bool fold_armor = true;

    Vector2 panel_scroll;
    GUIStyle label_style;
    GUIStyle label_selected_style;

    public void init(combat_sandbox owner)
    {
        host = owner;
    }

    public bool is_active => active;

    public bool is_mouse_over_extra_panel(Vector2 gui_mouse)
    {
        if (!active || !show_shoulder_tuner) return false;
        float w = 315f;
        float h = Mathf.Min(Screen.height - 24f, 640f);
        Rect r = new Rect(Screen.width - w - 12f, 12f, w, h);
        return r.Contains(gui_mouse);
    }

    void ensure_resources()
    {
        if (resources_loaded) return;
        resources_loaded = true;

        names.initialize();

        foreach (var h in Resources.LoadAll<hairstyle>("items"))
            if (h != null) all_hairstyles.Add(h);
        all_hairstyles.Sort((a, b) => string.Compare(a.name, b.name));

        foreach (var loc in ALL_SLOTS)
            gear_by_slot[loc] = new List<armour_piece>();

        foreach (var a in Resources.LoadAll<armour_piece>("items"))
        {
            if (a == null || a is hairstyle) continue;
            if (!gear_by_slot.ContainsKey(a.location))
                gear_by_slot[a.location] = new List<armour_piece>();
            gear_by_slot[a.location].Add(a);
        }

        active_gear_slots.Clear();
        foreach (var loc in ALL_SLOTS)
        {
            var list = gear_by_slot[loc];
            list.Sort((a, b) => string.Compare(a.name, b.name));
            if (list.Count > 0)
                active_gear_slots.Add(loc);
        }
    }

    string pick_random_name()
    {
        try
        {
            string n = names.random_unisex_name();
            if (!string.IsNullOrEmpty(n))
                return char.ToUpper(n[0]) + n.Substring(1);
        }
        catch { }
        return "Settler " + (npcs.Count + 1);
    }

    static string pretty_item_name(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "None";
        string s = raw.Replace("_hairstyle", "").Replace("_", " ");
        return s.Length > 0 ? char.ToUpper(s[0]) + s.Substring(1) : s;
    }

    public void enter_mode()
    {
        ensure_resources();
        active = true;
        if (npcs.Count == 0)
            spawn_build_comparison_lineup();
        else
        {
            foreach (var e in npcs)
                if (e.ch != null) e.ch.gameObject.SetActive(true);
            frame_camera_for_lineup();
        }
    }

    /// <summary> Spawns the 4-character calibration lineup:
    /// Original (FBX), Lean (M:0.00), Average (M:0.50), and Max Muscle (M:1.00 = Strong). </summary>
    public void spawn_build_comparison_lineup()
    {
        ensure_resources();
        clear_npcs();
        target_count = 3;

        spawn_original_ref_npc();
        spawn_preset_npc("Lean",       muscle: 0.00f, top: new Color(0.24f, 0.34f, 0.24f), bot: new Color(0.22f, 0.26f, 0.34f));
        spawn_preset_npc("Average",    muscle: 0.50f, top: new Color(0.46f, 0.26f, 0.18f), bot: new Color(0.32f, 0.30f, 0.26f));
        spawn_preset_npc("Max Muscle", muscle: 1.00f, top: new Color(0.22f, 0.28f, 0.42f), bot: new Color(0.28f, 0.26f, 0.24f));

        selected_npc_index = 1; // Select Lean by default
        layout_lineup();
        frame_camera_for_lineup();
    }

    void spawn_preset_npc(string label, float muscle, Color top, Color bot)
    {
        var sp = Resources.Load<character>("characters/settler");
        if (sp == null) return;

        var entry = new npc_entry
        {
            npc_name = label,
            is_original_ref = false,
            height_scale = 1.0f,
            body_muscle = Mathf.Clamp01(muscle),
            skin_col = new Color(0.82f, 0.62f, 0.48f),
            top_col = top,
            bottom_col = bot,
            hair_col = new Color(0.28f, 0.18f, 0.11f),
            hair_index = -1
        };

        foreach (var loc in active_gear_slots)
            entry.gear_indices[loc] = -1;

        character ch = Instantiate(sp, Vector3.zero, Quaternion.LookRotation(Vector3.back));
        ch.enabled = false;
        ch.transform.localScale = Vector3.one;
        entry.ch = ch;

        var b = ch.GetComponentInChildren<body>();
        if (b != null)
        {
            b.body_muscle = entry.body_muscle;
            b.show_shirt = entry.show_shirt;
            b.show_pants = entry.show_pants;
        }
        foreach (var a in ch.GetComponentsInChildren<arm>()) a.arm_muscle = entry.body_muscle;
        foreach (var l in ch.GetComponentsInChildren<leg>()) l.leg_muscle = entry.body_muscle;

        apply_clothes_colors(entry);
        apply_skin_color(entry);
        npcs.Add(entry);
    }

    public void exit_mode()
    {
        active = false;
        foreach (var e in npcs)
            if (e.ch != null) e.ch.gameObject.SetActive(false);
    }

    public void clear_npcs()
    {
        for (int i = 0; i < npcs.Count; ++i)
        {
            var e = npcs[i];
            for (int h = 0; h < e.hands.Count; ++h)
                if (e.hands[h].mesh != null) Destroy(e.hands[h].mesh);
            if (e.ch != null) Destroy(e.ch.gameObject);
        }
        npcs.Clear();
        selected_npc_index = 0;
    }

    public void regenerate_all()
    {
        ensure_resources();
        clear_npcs();
        if (include_original_ref)
            spawn_original_ref_npc();
        for (int i = 0; i < target_count; ++i)
            spawn_one_npc(randomize: true);
        selected_npc_index = include_original_ref && npcs.Count > 1 ? 1 : 0;
        layout_lineup();
        frame_camera_for_lineup();
    }

    void spawn_standard_npc()
    {
        ensure_resources();
        clear_npcs();
        target_count = 1;
        if (include_original_ref)
            spawn_original_ref_npc();
        spawn_one_npc(randomize: false);
        selected_npc_index = npcs.Count - 1;
        layout_lineup();
        frame_camera_for_lineup();
    }

    void spawn_original_ref_npc()
    {
        var sp = Resources.Load<character>("characters/settler");
        if (sp == null) return;

        var entry = new npc_entry
        {
            npc_name = "Original",
            is_original_ref = true,
            height_scale = 1.0f,
            body_muscle = 0.25f,
            skin_col = new Color(0.82f, 0.62f, 0.48f),
            top_col = character_colors.clothing_brown,
            bottom_col = character_colors.clothing_brown,
            hair_col = new Color(0.28f, 0.18f, 0.11f),
            hair_index = -1
        };

        foreach (var loc in active_gear_slots)
            entry.gear_indices[loc] = -1;

        character ch = Instantiate(sp, Vector3.zero, Quaternion.LookRotation(Vector3.back));
        ch.enabled = false;
        ch.transform.localScale = Vector3.one;
        entry.ch = ch;

        // Disable all procedural mesh replacements so this NPC stays 100% original human_new.fbx
        var b = ch.GetComponentInChildren<body>();
        if (b != null) b.use_procedural_mesh = false;
        foreach (var a in ch.GetComponentsInChildren<arm>())
            a.use_procedural_mesh = false;
        foreach (var l in ch.GetComponentsInChildren<leg>())
            l.use_procedural_mesh = false;

        apply_clothes_colors(entry);
        apply_skin_color(entry);
        entry.post_start_applied = true; // Do not attach procedural hands to the original reference
        npcs.Add(entry);
    }

    void add_random_npc()
    {
        ensure_resources();
        if (npcs.Count >= 16) return;
        spawn_one_npc(randomize: true);
        target_count = count_procedural_npcs();
        selected_npc_index = npcs.Count - 1;
        layout_lineup();
    }

    int count_procedural_npcs()
    {
        int c = 0;
        for (int i = 0; i < npcs.Count; ++i)
            if (!npcs[i].is_original_ref) c++;
        return c;
    }

    void spawn_one_npc(bool randomize)
    {
        var sp = Resources.Load<character>("characters/settler");
        if (sp == null)
        {
            Debug.LogError("NPC Sandbox: could not load characters/settler");
            return;
        }

        var entry = new npc_entry
        {
            npc_name = randomize ? pick_random_name() : "Standard",
            is_original_ref = false,
            height_scale = (randomize && rand_height) ? Random.Range(0.84f, 1.16f) : 1.0f,
            body_muscle = (randomize && rand_body_build) ? Random.Range(0.0f, 1.0f) : 0.25f,
            skin_col = (randomize && rand_skin) ? character_colors.random_skin_color() : new Color(0.82f, 0.62f, 0.48f),
            top_col = (randomize && rand_clothes_color) ? CLOTHING_PALETTE[Random.Range(0, CLOTHING_PALETTE.Length)] : character_colors.clothing_brown,
            bottom_col = (randomize && rand_clothes_color) ? CLOTHING_PALETTE[Random.Range(0, CLOTHING_PALETTE.Length)] : character_colors.clothing_brown,
            hair_col = character_colors.random_hair_color(),
            hair_index = (randomize && rand_hair && all_hairstyles.Count > 0 && Random.value < 0.88f)
                ? Random.Range(0, all_hairstyles.Count) : -1
        };

        foreach (var loc in active_gear_slots)
            entry.gear_indices[loc] = -1;

        if (randomize && rand_gear)
        {
            foreach (var loc in active_gear_slots)
            {
                if (loc == armour_piece.LOCATION.HEAD) continue; // Keep hair visible unless user picks a hat/helm
                var list = gear_by_slot[loc];
                if (list.Count > 0 && Random.value < 0.35f)
                    entry.gear_indices[loc] = Random.Range(0, list.Count);
            }
        }

        // Face forward toward -Z (toward the camera)
        character ch = Instantiate(sp, Vector3.zero, Quaternion.LookRotation(Vector3.back));
        ch.enabled = false;
        ch.transform.localScale = Vector3.one * entry.height_scale;
        entry.ch = ch;

        // Pass Muscle directly to torso, arms, and legs BEFORE Start() builds the procedural meshes
        var b = ch.GetComponentInChildren<body>();
        if (b != null)
        {
            b.body_muscle = entry.body_muscle;
            b.show_shirt = entry.show_shirt;
            b.show_pants = entry.show_pants;
        }
        foreach (var a in ch.GetComponentsInChildren<arm>()) a.arm_muscle = entry.body_muscle;
        foreach (var l in ch.GetComponentsInChildren<leg>()) l.leg_muscle = entry.body_muscle;

        apply_clothes_colors(entry);
        apply_skin_color(entry);
        rebuild_hair_visuals(entry);
        foreach (var loc in active_gear_slots)
            rebuild_gear_slot_visuals(entry, loc);

        npcs.Add(entry);
    }

    void randomize_single_npc(npc_entry e)
    {
        if (e == null || e.ch == null || e.is_original_ref) return;
        e.npc_name = pick_random_name();
        if (rand_height) set_npc_height(e, Random.Range(0.84f, 1.16f));
        if (rand_body_build) set_npc_body_build(e, Random.Range(0.0f, 1.0f));
        if (rand_skin) { e.skin_col = character_colors.random_skin_color(); apply_skin_color(e); }
        if (rand_clothes_color)
        {
            e.top_col = CLOTHING_PALETTE[Random.Range(0, CLOTHING_PALETTE.Length)];
            e.bottom_col = CLOTHING_PALETTE[Random.Range(0, CLOTHING_PALETTE.Length)];
            apply_clothes_colors(e);
        }
        if (rand_hair && all_hairstyles.Count > 0)
        {
            e.hair_col = character_colors.random_hair_color();
            e.hair_index = Random.value < 0.88f ? Random.Range(0, all_hairstyles.Count) : -1;
            rebuild_hair_visuals(e);
        }
        if (rand_gear)
            randomize_npc_gear(e);
    }

    void set_npc_height(npc_entry e, float h)
    {
        e.height_scale = Mathf.Clamp(h, 0.75f, 1.35f);
        if (e.ch != null)
            e.ch.transform.localScale = Vector3.one * e.height_scale;
    }

    void set_npc_body_build(npc_entry e, float muscle)
    {
        if (e.is_original_ref) return;
        e.body_muscle = Mathf.Clamp01(muscle);
        if (e.ch == null) return;

        // Update arms and legs FIRST so body reads the exact live deltoid & shorts radii
        foreach (var a in e.ch.GetComponentsInChildren<arm>())
            a.set_arm_build(e.body_muscle, e.skin_col);
        foreach (var l in e.ch.GetComponentsInChildren<leg>())
            l.set_leg_build(e.body_muscle, e.skin_col, e.bottom_col);

        var b = e.ch.GetComponentInChildren<body>();
        if (b != null)
            b.set_body_build(e.body_muscle, e.top_col, e.bottom_col);
    }

    static void apply_skin_color(npc_entry e)
    {
        if (e.ch == null) return;
        foreach (var s in e.ch.GetComponentsInChildren<skin>())
            s.color = e.skin_col;
    }

    static void apply_clothes_colors(npc_entry e)
    {
        var st = e.ch as settler;
        if (st == null) return;
        if (st.top_underclothes != null)
            foreach (var r in st.top_underclothes)
                if (r != null) utils.set_color(r.material, e.top_col);
        if (st.bottom_underclothes != null)
            foreach (var r in st.bottom_underclothes)
                if (r != null) utils.set_color(r.material, e.bottom_col);
    }

    static void apply_hair_color_live(npc_entry e)
    {
        for (int i = 0; i < e.hair_visuals.Count; ++i)
        {
            var go = e.hair_visuals[i];
            if (go == null) continue;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
                utils.set_color(r.material, e.hair_col);
        }
    }

    void rebuild_hair_visuals(npc_entry e)
    {
        for (int i = 0; i < e.hair_visuals.Count; ++i)
            if (e.hair_visuals[i] != null) Destroy(e.hair_visuals[i]);
        e.hair_visuals.Clear();

        if (e.ch == null || e.hair_index < 0 || e.hair_index >= all_hairstyles.Count) return;
        var chosen = all_hairstyles[e.hair_index];
        attach_visual_piece(e.ch, chosen, e.height_scale, tint_hair: true, hair_col: e.hair_col, out_spawned: e.hair_visuals);
    }

    void rebuild_gear_slot_visuals(npc_entry e, armour_piece.LOCATION loc)
    {
        if (e.gear_visuals.TryGetValue(loc, out var old_list))
        {
            for (int i = 0; i < old_list.Count; ++i)
                if (old_list[i] != null) Destroy(old_list[i]);
            old_list.Clear();
        }
        else
        {
            old_list = new List<GameObject>();
            e.gear_visuals[loc] = old_list;
        }

        if (e.ch == null) return;
        if (!e.gear_indices.TryGetValue(loc, out int idx) || idx < 0) return;
        if (!gear_by_slot.TryGetValue(loc, out var list) || idx >= list.Count) return;

        attach_visual_piece(e.ch, list[idx], e.height_scale, tint_hair: false, hair_col: Color.white, out_spawned: old_list);
    }

    void equip_full_iron_set(npc_entry e)
    {
        foreach (var loc in active_gear_slots)
        {
            var list = gear_by_slot[loc];
            int iron_idx = -1;
            for (int i = 0; i < list.Count; ++i)
            {
                if (list[i].name.ToLowerInvariant().Contains("iron"))
                {
                    iron_idx = i;
                    break;
                }
            }
            if (iron_idx >= 0)
            {
                e.gear_indices[loc] = iron_idx;
                rebuild_gear_slot_visuals(e, loc);
            }
        }
    }

    void randomize_npc_gear(npc_entry e)
    {
        foreach (var loc in active_gear_slots)
        {
            var list = gear_by_slot[loc];
            float prob = loc == armour_piece.LOCATION.HEAD ? 0.25f : 0.45f;
            e.gear_indices[loc] = (list.Count > 0 && Random.value < prob) ? Random.Range(0, list.Count) : -1;
            rebuild_gear_slot_visuals(e, loc);
        }
    }

    void strip_npc_gear(npc_entry e)
    {
        foreach (var loc in active_gear_slots)
        {
            e.gear_indices[loc] = -1;
            rebuild_gear_slot_visuals(e, loc);
        }
    }

    static void attach_visual_piece(
        character ch, armour_piece prefab, float scale, bool tint_hair, Color hair_col, List<GameObject> out_spawned)
    {
        if (ch == null || prefab == null) return;
        foreach (var al in ch.GetComponentsInChildren<armour_locator>())
        {
            if (al.location != prefab.location) continue;
            if (prefab.handedness != armour_piece.HANDEDNESS.EITHER &&
                al.handedness != armour_piece.HANDEDNESS.EITHER &&
                prefab.handedness != al.handedness)
                continue;

            float x_mod = al.handedness == armour_piece.HANDEDNESS.LEFT ? -1f : 1f;
            var go = new GameObject("sandbox_gear_" + prefab.name);
            go.transform.position = al.transform.position;
            go.transform.rotation = al.transform.rotation;

            // Match armour_locator.cs exact world-space sizing, then parent with worldPositionStays: true
            // so Blender FBX parent scaling on the head/body rig is compensated automatically.
            Vector3 world_scale = new Vector3(
                x_mod * al.size.x / Mathf.Max(prefab.size.x, 1e-4f),
                al.size.y / Mathf.Max(prefab.size.y, 1e-4f),
                al.size.z / Mathf.Max(prefab.size.z, 1e-4f)
            ) * scale;

            // Copy pure visual meshes only so offline sandbox never triggers networked item scripts
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || mf.sharedMesh == null) continue;

                var part = new GameObject(mf.name);
                part.transform.SetParent(go.transform, false);
                part.transform.localPosition = prefab.transform.InverseTransformPoint(mf.transform.position);
                part.transform.localRotation = Quaternion.Inverse(prefab.transform.rotation) * mf.transform.rotation;
                part.transform.localScale = mf.transform.lossyScale;

                part.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var new_mr = part.AddComponent<MeshRenderer>();
                new_mr.sharedMaterials = mr.sharedMaterials;
                if (tint_hair)
                    utils.set_color(new_mr.material, hair_col);
            }

            go.transform.localScale = world_scale;
            go.transform.SetParent(al.transform, worldPositionStays: true);
            out_spawned?.Add(go);
        }
    }

    void layout_lineup()
    {
        int n = npcs.Count;
        if (n == 0) return;

        int max_per_row = 6;
        float spacing_x = 1.15f;
        float spacing_z = 1.35f;
        int rows = Mathf.CeilToInt(n / (float)max_per_row);

        for (int i = 0; i < n; ++i)
        {
            int row = i / max_per_row;
            int col = i % max_per_row;
            int in_this_row = (row == rows - 1) ? (n - row * max_per_row) : max_per_row;

            float x = (col - (in_this_row - 1) * 0.5f) * spacing_x;
            float z = (row - (rows - 1) * 0.5f) * spacing_z;

            var e = npcs[i];
            e.home_pos = new Vector3(x, 0f, z);
            if (e.ch != null)
            {
                e.ch.transform.position = e.home_pos;
                e.ch.transform.rotation = Quaternion.LookRotation(Vector3.back);
            }
        }
    }

    public void frame_camera_for_lineup()
    {
        if (host == null) return;
        int cols = Mathf.Min(Mathf.Max(npcs.Count, 1), 6);
        float dist = Mathf.Clamp(2.2f + cols * 0.85f, 2.8f, 9.5f);
        host.set_camera_view(yaw: 0f, pitch: 14f, distance: dist, pan: Vector3.zero);
    }

    void focus_camera_on_selected()
    {
        if (host == null || npcs.Count == 0) return;
        selected_npc_index = Mathf.Clamp(selected_npc_index, 0, npcs.Count - 1);
        var e = npcs[selected_npc_index];
        host.set_camera_view(yaw: 0f, pitch: 12f, distance: 2.5f, pan: e.home_pos);
    }

    void finalize_npc_post_start(npc_entry e)
    {
        if (e.ch == null) return;

        // Wait until arm.Start() has built procedural skinned arms and positioned hand joints
        var arms = e.ch.GetComponentsInChildren<arm>();
        foreach (var a in arms)
            if (a.total_length < 1e-3f) return;

        e.post_start_applied = true;

        // Re-apply skin & clothes colors so freshly built procedural arms/legs/shorts match identically
        apply_skin_color(e);
        apply_clothes_colors(e);

        // Attach smooth procedural hands scaled to this NPC's height and tinted with their exact skin tone
        Material base_skin = Resources.Load<Material>("materials/standard_shader/skin");
        combat_sandbox.attach_smooth_hands_to(e.ch, base_skin, e.skin_col, e.height_scale, e.hands);
    }

    void Update()
    {
        if (!active) return;

        if (elbow_flex_test)
            elbow_flex_timer += Time.unscaledDeltaTime * 1.4f;

        for (int i = 0; i < npcs.Count; ++i)
        {
            var e = npcs[i];
            if (e.ch == null) continue;

            if (!e.post_start_applied)
            {
                finalize_npc_post_start(e);
                if (!e.post_start_applied) continue;
            }

            e.ch.transform.position = e.home_pos;

            if (elbow_flex_test)
            {
                apply_elbow_flex_preview(e.ch, elbow_flex_timer + i * 0.35f);
                combat_sandbox.update_smooth_hands_list(e.hands, hand_cup, hand_cup);
            }
            else
            {
                apply_pose_to_npc(e);
            }
        }
    }

    void apply_pose_to_npc(npc_entry e)
    {
        character c = e.ch;
        switch (pose_mode)
        {
            case NPC_POSE_MODE.IDLE:
                melee_fight.set_combat_posture(c, false, melee_fight.COMBAT_STANCE.FISTS);
                foreach (var a in c.GetComponentsInChildren<arm>())
                    a.return_to_rest();
                combat_sandbox.update_smooth_hands_list(e.hands, hand_cup, hand_cup);
                break;

            case NPC_POSE_MODE.T_POSE:
                host.apply_model_pose(c, combat_sandbox.MODEL_POSE.T_POSE);
                combat_sandbox.update_smooth_hands_list(e.hands, hand_cup, hand_cup);
                break;

            case NPC_POSE_MODE.A_POSE:
                host.apply_model_pose(c, combat_sandbox.MODEL_POSE.A_POSE);
                combat_sandbox.update_smooth_hands_list(e.hands, hand_cup, hand_cup);
                break;

            case NPC_POSE_MODE.ARMS_FORWARD:
                host.apply_model_pose(c, combat_sandbox.MODEL_POSE.ARMS_FORWARD);
                combat_sandbox.update_smooth_hands_list(e.hands, hand_cup, hand_cup);
                break;

            case NPC_POSE_MODE.ARMS_UP:
                host.apply_model_pose(c, combat_sandbox.MODEL_POSE.ARMS_UP);
                combat_sandbox.update_smooth_hands_list(e.hands, hand_cup, hand_cup);
                break;

            case NPC_POSE_MODE.CROUCH:
                host.apply_model_pose(c, combat_sandbox.MODEL_POSE.CROUCH);
                combat_sandbox.update_smooth_hands_list(e.hands, hand_cup, hand_cup);
                break;

            case NPC_POSE_MODE.STRIDE:
                host.apply_model_pose(c, combat_sandbox.MODEL_POSE.STRIDE);
                combat_sandbox.update_smooth_hands_list(e.hands, hand_cup, hand_cup);
                break;

            case NPC_POSE_MODE.FISTS_GUARD:
            {
                melee_fight.play_guard_stance(c, melee_fight.COMBAT_STANCE.FISTS);
                var sp = combat_anim_clip.get_stance_pose(melee_fight.COMBAT_STANCE.FISTS);
                combat_sandbox.update_smooth_hands_list(e.hands, sp.right_grip, sp.left_grip);
                break;
            }
            case NPC_POSE_MODE.SWORD_GUARD:
            {
                melee_fight.play_guard_stance(c, melee_fight.COMBAT_STANCE.SWORD);
                var sp = combat_anim_clip.get_stance_pose(melee_fight.COMBAT_STANCE.SWORD);
                combat_sandbox.update_smooth_hands_list(e.hands, sp.right_grip, sp.left_grip);
                break;
            }
            case NPC_POSE_MODE.AXE_GUARD:
            {
                melee_fight.play_guard_stance(c, melee_fight.COMBAT_STANCE.AXE);
                var sp = combat_anim_clip.get_stance_pose(melee_fight.COMBAT_STANCE.AXE);
                combat_sandbox.update_smooth_hands_list(e.hands, sp.right_grip, sp.left_grip);
                break;
            }
        }
    }

    static void apply_elbow_flex_preview(character c, float t)
    {
        melee_fight.set_combat_posture(c, false, melee_fight.COMBAT_STANCE.FISTS);
        Vector3 fw = c.transform.forward;
        fw.y = 0f;
        if (fw.sqrMagnitude < 1e-4f) fw = Vector3.back;
        fw.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fw).normalized;

        float wave = 0.5f - 0.5f * Mathf.Cos(t);
        foreach (var a in c.GetComponentsInChildren<arm>())
        {
            if (a.shoulder == null) continue;
            bool is_right = Vector3.Dot(a.transform.position - c.transform.position, right) > 0f;
            float side = is_right ? 1f : -1f;
            float L = a.total_length;

            Vector3 straight_dir = (fw * 0.72f - Vector3.up * 0.62f + right * (side * 0.25f)).normalized * (L * 0.96f);
            Vector3 curled_dir = (fw * 0.30f + Vector3.up * 0.14f + right * (side * 0.08f)) * L;
            Vector3 target = a.shoulder.position + Vector3.Lerp(straight_dir, curled_dir, wave);

            a.update_to_grab(a.nearest_in_reach(target), 0f);
            a.set_wrist_rotation(Quaternion.identity);
        }
    }

    static bool draw_rgb_sliders(string prefix, ref Color c)
    {
        Color before = c;
        GUILayout.BeginHorizontal();
        GUILayout.Label(prefix + " R", GUILayout.Width(54));
        c.r = GUILayout.HorizontalSlider(c.r, 0f, 1f);
        GUILayout.Label(Mathf.RoundToInt(c.r * 255f).ToString(), GUILayout.Width(28));
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label(prefix + " G", GUILayout.Width(54));
        c.g = GUILayout.HorizontalSlider(c.g, 0f, 1f);
        GUILayout.Label(Mathf.RoundToInt(c.g * 255f).ToString(), GUILayout.Width(28));
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label(prefix + " B", GUILayout.Width(54));
        c.b = GUILayout.HorizontalSlider(c.b, 0f, 1f);
        GUILayout.Label(Mathf.RoundToInt(c.b * 255f).ToString(), GUILayout.Width(28));
        GUILayout.EndHorizontal();

        return Mathf.Abs(c.r - before.r) > 1e-4f ||
               Mathf.Abs(c.g - before.g) > 1e-4f ||
               Mathf.Abs(c.b - before.b) > 1e-4f;
    }

    public void draw_gui(Rect panel_rect)
    {
        GUI.Box(panel_rect, "NPC Model Sandbox");
        GUILayout.BeginArea(new Rect(panel_rect.x + 8, panel_rect.y + 24, panel_rect.width - 16, panel_rect.height - 32));
        panel_scroll = GUILayout.BeginScrollView(panel_scroll);

        // Mode switcher bar right at the top
        host.draw_mode_switcher_bar();
        GUILayout.Space(6);

        // 1. Lineup Generation Controls
        GUILayout.Label("Generate Procedural NPCs (" + count_procedural_npcs() + (include_original_ref ? " + 1 Original Ref" : "") + "):");
        GUILayout.BeginHorizontal();
        int[] presets = { 1, 3, 5, 8, 12 };
        foreach (int p in presets)
        {
            string lbl = (target_count == p && count_procedural_npcs() == p) ? ("[" + p + "]") : p.ToString();
            if (GUILayout.Button(lbl, GUILayout.Height(24)))
            {
                target_count = p;
                regenerate_all();
            }
        }
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Build Refs (5)", GUILayout.Height(26)))
            spawn_build_comparison_lineup();
        if (GUILayout.Button("Randomize All", GUILayout.Height(26)))
            regenerate_all();
        if (GUILayout.Button("+1 Random", GUILayout.Height(26)))
            add_random_npc();
        if (GUILayout.Button("1 Standard", GUILayout.Height(26)))
            spawn_standard_npc();
        GUILayout.EndHorizontal();

        if (GUILayout.Button(include_original_ref ? "Original FBX Comparison: ON" : "Original FBX Comparison: OFF", GUILayout.Height(22)))
        {
            include_original_ref = !include_original_ref;
            regenerate_all();
        }

        // 2. Randomization Characteristic Toggles
        GUILayout.BeginHorizontal();
        rand_height = GUILayout.Toggle(rand_height, "Height");
        rand_body_build = GUILayout.Toggle(rand_body_build, "Muscle");
        rand_skin = GUILayout.Toggle(rand_skin, "Skin");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        rand_hair = GUILayout.Toggle(rand_hair, "Hair");
        rand_clothes_color = GUILayout.Toggle(rand_clothes_color, "Clothes");
        rand_gear = GUILayout.Toggle(rand_gear, "Gear");
        GUILayout.EndHorizontal();

        GUILayout.Space(6);

        // 3. Global Pose & Joint Inspection
        GUILayout.Label("Inspect Pose (All NPCs):");
        GUILayout.BeginHorizontal();
        draw_pose_btn("Idle", NPC_POSE_MODE.IDLE);
        draw_pose_btn("T-Pose", NPC_POSE_MODE.T_POSE);
        draw_pose_btn("A-Pose", NPC_POSE_MODE.A_POSE);
        draw_pose_btn("Fwd", NPC_POSE_MODE.ARMS_FORWARD);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        draw_pose_btn("Arms Up", NPC_POSE_MODE.ARMS_UP);
        draw_pose_btn("Crouch", NPC_POSE_MODE.CROUCH);
        draw_pose_btn("Stride", NPC_POSE_MODE.STRIDE);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        draw_pose_btn("Fists", NPC_POSE_MODE.FISTS_GUARD);
        draw_pose_btn("Sword", NPC_POSE_MODE.SWORD_GUARD);
        draw_pose_btn("Axe", NPC_POSE_MODE.AXE_GUARD);
        if (GUILayout.Button(elbow_flex_test ? "[Flex]" : "Flex", GUILayout.Height(24)))
            elbow_flex_test = !elbow_flex_test;
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label("Hand Cup (" + hand_cup.ToString("0.00") + ")", GUILayout.Width(112));
        hand_cup = GUILayout.HorizontalSlider(hand_cup, 0f, 1f);
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("All Nude", GUILayout.Height(22)))
        {
            foreach (var n in npcs)
            {
                if (n.is_original_ref || n.ch == null) continue;
                n.show_shirt = false;
                n.show_pants = false;
                n.ch.GetComponentInChildren<body>()?.set_clothes_visible(false, false);
            }
        }
        if (GUILayout.Button("All Clothed", GUILayout.Height(22)))
        {
            foreach (var n in npcs)
            {
                if (n.is_original_ref || n.ch == null) continue;
                n.show_shirt = true;
                n.show_pants = true;
                n.ch.GetComponentInChildren<body>()?.set_clothes_visible(true, true);
            }
        }
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button(show_labels ? "Labels: ON" : "Labels: OFF", GUILayout.Height(22)))
            show_labels = !show_labels;
        if (GUILayout.Button(show_shoulder_tuner ? "Shoulder Tuner: ON" : "Shoulder Tuner: OFF", GUILayout.Height(22)))
            show_shoulder_tuner = !show_shoulder_tuner;
        if (GUILayout.Button("Frame All", GUILayout.Height(22)))
            frame_camera_for_lineup();
        GUILayout.EndHorizontal();

        // 4. Per-NPC Selector & Live Appearance Editor
        if (npcs.Count > 0)
        {
            selected_npc_index = Mathf.Clamp(selected_npc_index, 0, npcs.Count - 1);
            GUILayout.Space(8);
            GUILayout.Label("Edit Individual NPC (or click label above head):");

            int per_row = 4;
            for (int row_start = 0; row_start < npcs.Count; row_start += per_row)
            {
                GUILayout.BeginHorizontal();
                for (int i = row_start; i < Mathf.Min(row_start + per_row, npcs.Count); ++i)
                {
                    bool sel = (i == selected_npc_index);
                    string btxt = (sel ? "[" : "") + "#" + (i + 1) + " " + npcs[i].npc_name + (sel ? "]" : "");
                    if (GUILayout.Button(btxt, GUILayout.Height(22)))
                        selected_npc_index = i;
                }
                GUILayout.EndHorizontal();
            }

            draw_selected_npc_editor(npcs[selected_npc_index]);
        }

        GUILayout.EndScrollView();
        GUILayout.EndArea();

        if (show_labels)
            draw_npc_labels();

        if (show_shoulder_tuner)
            draw_shoulder_tuner_window();
    }

    void apply_arms_visibility()
    {
        for (int i = 0; i < npcs.Count; ++i)
        {
            var e = npcs[i];
            if (e == null || e.is_original_ref || e.ch == null) continue;
            foreach (var a in e.ch.GetComponentsInChildren<arm>())
            {
                foreach (var smr in a.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    smr.enabled = show_arms;
                if (a.hand != null)
                    foreach (var r in a.hand.GetComponentsInChildren<Renderer>(true))
                        r.enabled = show_arms;
            }
        }
    }

    void rebuild_all_procedural_bodies()
    {
        for (int i = 0; i < npcs.Count; ++i)
        {
            var e = npcs[i];
            if (e == null || e.is_original_ref || e.ch == null) continue;
            set_npc_body_build(e, e.body_muscle);
        }
        apply_arms_visibility();
    }

    static bool draw_tuner_slider(string label, ref float val, float min_v, float max_v, float reset_v, string fmt = "0.00")
    {
        float before = val;
        GUILayout.BeginHorizontal();
        GUILayout.Label(label + " (" + val.ToString(fmt) + ")", GUILayout.Width(132));
        val = GUILayout.HorizontalSlider(val, min_v, max_v);
        if (GUILayout.Button("R", GUILayout.Width(22), GUILayout.Height(18)))
            val = reset_v;
        GUILayout.EndHorizontal();
        return Mathf.Abs(val - before) > 1e-4f;
    }

    void draw_shoulder_tuner_window()
    {
        float w = 315f;
        float h = Mathf.Min(Screen.height - 24f, 640f);
        Rect r = new Rect(Screen.width - w - 12f, 12f, w, h);
        GUI.Box(r, "Shoulder Tuner (Temp)");
        GUILayout.BeginArea(new Rect(r.x + 8f, r.y + 24f, r.width - 16f, r.height - 32f));
        shoulder_tuner_scroll = GUILayout.BeginScrollView(shoulder_tuner_scroll);

        var t = procedural_body.tuning;
        var d = procedural_body.shoulder_tuning.defaults;
        bool changed = false;

        GUILayout.BeginHorizontal();
        if (GUILayout.Button(procedural_body.debug_color_sections ? "Colors: ON" : "Colors: OFF", GUILayout.Height(22)))
        {
            procedural_body.debug_color_sections = !procedural_body.debug_color_sections;
            changed = true;
        }
        if (GUILayout.Button(show_arms ? "Arms: ON" : "Arms: OFF", GUILayout.Height(22)))
        {
            show_arms = !show_arms;
            apply_arms_visibility();
        }
        GUILayout.EndHorizontal();
        if (procedural_body.debug_color_sections)
        {
            GUILayout.Label("Yel=Neck | Cyn=Trap | Grn=Torso | Blu=Pelvis");
            GUILayout.Label("Red=Trapezoid | Org=Arm Deltoid");
        }
        GUILayout.Space(4);

        GUILayout.Label("1. Arm Socket:");
        changed |= draw_tuner_slider("Socket Out", ref t.socket_out, -0.06f, 0.04f, d.socket_out, "0.000");
        changed |= draw_tuner_slider("Arm In/Out", ref t.arm_in_out, -0.06f, 0.06f, d.arm_in_out, "0.000");
        changed |= draw_tuner_slider("Socket Up",  ref t.socket_up,  -0.05f, 0.03f, d.socket_up,  "0.000");

        GUILayout.Space(6);
        GUILayout.Label("2. Trapezius (Cyan):");
        changed |= draw_tuner_slider("Trap Width",   ref t.trap_rx_mult, 0.40f, 1.40f, d.trap_rx_mult);
        changed |= draw_tuner_slider("Trap Side Y",  ref t.trap_side_y,  0.00f, 1.00f, d.trap_side_y);

        GUILayout.Space(6);
        GUILayout.Label("3. Shoulder Trapezoid (Red) & Deltoid (Org):");
        changed |= draw_tuner_slider("Red Width",    ref t.r0_mult,       0.50f, 2.40f, d.r0_mult);
        changed |= draw_tuner_slider("Red Top Lift", ref t.deltoid_lift, -1.50f, 2.50f, d.deltoid_lift);
        changed |= draw_tuner_slider("Armpit Drop",  ref t.armpit_drop,   0.40f, 3.00f, d.armpit_drop);
        changed |= draw_tuner_slider("Armpit Width", ref t.armpit_rx_mult,0.55f, 1.30f, d.armpit_rx_mult);
        changed |= draw_tuner_slider("Lower Red",    ref t.lower_red_drop,-1.50f, 2.50f, d.lower_red_drop);
        changed |= draw_tuner_slider("Org Rad",      ref t.r1_mult,       0.50f, 2.00f, d.r1_mult);

        GUILayout.Space(6);
        GUILayout.Label("4. Waist & Shirt Overlay:");
        changed |= draw_tuner_slider("Waist Width",  ref t.waist_rx_mult,   0.70f, 1.30f, d.waist_rx_mult);
        changed |= draw_tuner_slider("Waist Depth",  ref t.waist_rz_mult,   0.70f, 1.30f, d.waist_rz_mult);
        changed |= draw_tuner_slider("Shirt Sh W",   ref t.shirt_sh_rx_add, 0.10f, 1.40f, d.shirt_sh_rx_add);
        changed |= draw_tuner_slider("Shirt Sh TopY",ref t.shirt_sh_top_y,  0.20f, 1.60f, d.shirt_sh_top_y);
        changed |= draw_tuner_slider("Shirt Sh Dep", ref t.shirt_sh_rz,     0.90f, 1.80f, d.shirt_sh_rz);
        changed |= draw_tuner_slider("Shirt Sh Musc",ref t.shirt_sh_muscle, 0.00f, 0.60f, d.shirt_sh_muscle);
        changed |= draw_tuner_slider("Shirt Clear",  ref t.shirt_cloth_s,   1.01f, 1.20f, d.shirt_cloth_s, "0.000");
        changed |= draw_tuner_slider("Shirt Hem",    ref t.shirt_hem_mult,  0.95f, 1.35f, d.shirt_hem_mult);
        changed |= draw_tuner_slider("Shirt TopCut", ref t.shirt_top_cut,   0.50f, 1.15f, d.shirt_top_cut);
        changed |= draw_tuner_slider("Shirt MidCut", ref t.shirt_mid_cut,   0.45f, 1.15f, d.shirt_mid_cut);
        changed |= draw_tuner_slider("Shirt LowCut", ref t.shirt_low_cut,   0.00f, 1.00f, d.shirt_low_cut);

        GUILayout.Space(6);
        GUILayout.Label("5. Neck & Head:");
        changed |= draw_tuner_slider("Head Drop",    ref t.head_drop,         -0.06f, 0.04f, d.head_drop, "0.000");
        changed |= draw_tuner_slider("Head Width",   ref t.head_width,         0.80f, 1.30f, d.head_width);
        changed |= draw_tuner_slider("Head Height",  ref t.head_height,        0.80f, 1.30f, d.head_height);
        changed |= draw_tuner_slider("Head Depth",   ref t.head_depth,         0.85f, 1.50f, d.head_depth);
        changed |= draw_tuner_slider("Neck Radius",  ref t.neck_r_mult,        0.10f, 0.36f, d.neck_r_mult);
        changed |= draw_tuner_slider("Collar Y",     ref t.collar_y_off,      -0.04f, 0.18f, d.collar_y_off, "0.000");
        changed |= draw_tuner_slider("Neck Width",   ref t.neck_base_width,    0.60f, 1.60f, d.neck_base_width);
        changed |= draw_tuner_slider("Neck Muscle",  ref t.neck_muscle_extra,  0.00f, 0.60f, d.neck_muscle_extra);

        GUILayout.Space(8);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Reset All", GUILayout.Height(26)))
        {
            t = d;
            changed = true;
        }
        string copy_lbl = (Time.realtimeSinceStartup - shoulder_copy_flash < 1.5f) ? "Copied!" : "Copy Settings";
        if (GUILayout.Button(copy_lbl, GUILayout.Height(26)))
        {
            GUIUtility.systemCopyBuffer = t.format_copy();
            shoulder_copy_flash = Time.realtimeSinceStartup;
        }
        GUILayout.EndHorizontal();

        if (changed)
        {
            procedural_body.tuning = t;
            rebuild_all_procedural_bodies();
        }

        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    void draw_selected_npc_editor(npc_entry e)
    {
        if (e == null) return;

        GUILayout.Space(4);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Focus Cam on " + e.npc_name, GUILayout.Height(24)))
            focus_camera_on_selected();
        if (!e.is_original_ref && GUILayout.Button("Randomize " + e.npc_name, GUILayout.Height(24)))
            randomize_single_npc(e);
        GUILayout.EndHorizontal();

        if (e.is_original_ref)
        {
            GUILayout.Label("Reference Model: Original static human_new.fbx (unmodified)");
            return;
        }

        // Single-creation Clothing Overlay toggles (Nude Base Body vs Shirt / Shorts overlays)
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(e.show_shirt ? "Shirt Overlay: ON" : "Shirt Overlay: OFF", GUILayout.Height(22)))
        {
            e.show_shirt = !e.show_shirt;
            e.ch?.GetComponentInChildren<body>()?.set_clothes_visible(e.show_shirt, e.show_pants);
        }
        if (GUILayout.Button(e.show_pants ? "Shorts Overlay: ON" : "Shorts Overlay: OFF", GUILayout.Height(22)))
        {
            e.show_pants = !e.show_pants;
            e.ch?.GetComponentInChildren<body>()?.set_clothes_visible(e.show_shirt, e.show_pants);
        }
        GUILayout.EndHorizontal();

        // Height & Muscle sliders (Muscle scales torso, welded shorts, shoulders, arms, and legs together!)
        GUILayout.BeginHorizontal();
        GUILayout.Label("Height (" + e.height_scale.ToString("0.00") + "x)", GUILayout.Width(105));
        float next_h = GUILayout.HorizontalSlider(e.height_scale, 0.75f, 1.35f);
        if (Mathf.Abs(next_h - e.height_scale) > 0.003f)
            set_npc_height(e, next_h);
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label("Muscle (" + e.body_muscle.ToString("0.00") + ")", GUILayout.Width(105));
        float next_m = GUILayout.HorizontalSlider(e.body_muscle, 0f, 1f);
        if (Mathf.Abs(next_m - e.body_muscle) > 0.01f)
            set_npc_body_build(e, next_m);
        GUILayout.EndHorizontal();

        // --- SKIN ---
        if (GUILayout.Button((fold_skin ? "▼ " : "▶ ") + "Skin Tone", GUILayout.Height(22)))
            fold_skin = !fold_skin;
        if (fold_skin)
        {
            GUILayout.BeginHorizontal();
            foreach (var p in SKIN_PRESETS)
            {
                if (GUILayout.Button(p.label, GUILayout.Height(20)))
                {
                    e.skin_col = p.col;
                    apply_skin_color(e);
                }
            }
            if (GUILayout.Button("Rnd", GUILayout.Width(36), GUILayout.Height(20)))
            {
                e.skin_col = character_colors.random_skin_color();
                apply_skin_color(e);
            }
            GUILayout.EndHorizontal();

            if (draw_rgb_sliders("Skin", ref e.skin_col))
                apply_skin_color(e);
        }

        // --- HAIR ---
        string cur_hair_lbl = (e.hair_index >= 0 && e.hair_index < all_hairstyles.Count)
            ? pretty_item_name(all_hairstyles[e.hair_index].name) : "None";
        if (GUILayout.Button((fold_hair ? "▼ " : "▶ ") + "Hair: " + cur_hair_lbl, GUILayout.Height(22)))
            fold_hair = !fold_hair;
        if (fold_hair)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Style:", GUILayout.Width(44));
            if (GUILayout.Button("<", GUILayout.Width(28)))
            {
                e.hair_index--;
                if (e.hair_index < -1) e.hair_index = all_hairstyles.Count - 1;
                rebuild_hair_visuals(e);
            }
            GUILayout.Box(cur_hair_lbl, GUILayout.ExpandWidth(true));
            if (GUILayout.Button(">", GUILayout.Width(28)))
            {
                e.hair_index++;
                if (e.hair_index >= all_hairstyles.Count) e.hair_index = -1;
                rebuild_hair_visuals(e);
            }
            if (GUILayout.Button("Rnd", GUILayout.Width(36)))
            {
                e.hair_index = all_hairstyles.Count > 0 ? Random.Range(-1, all_hairstyles.Count) : -1;
                rebuild_hair_visuals(e);
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            foreach (var p in HAIR_PRESETS)
            {
                if (GUILayout.Button(p.label, GUILayout.Height(20)))
                {
                    e.hair_col = p.col;
                    apply_hair_color_live(e);
                }
            }
            if (GUILayout.Button("Rnd", GUILayout.Width(36), GUILayout.Height(20)))
            {
                e.hair_col = character_colors.random_hair_color();
                apply_hair_color_live(e);
            }
            GUILayout.EndHorizontal();

            if (draw_rgb_sliders("Hair", ref e.hair_col))
                apply_hair_color_live(e);
        }

        // --- CLOTHES (Top & Bottom) ---
        if (GUILayout.Button((fold_clothes ? "▼ " : "▶ ") + "Clothes (Shirt & Pants)", GUILayout.Height(22)))
            fold_clothes = !fold_clothes;
        if (fold_clothes)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Shirt:", GUILayout.Width(42));
            foreach (var p in CLOTH_PRESETS)
            {
                if (GUILayout.Button(p.label, GUILayout.Height(20)))
                {
                    e.top_col = p.col;
                    apply_clothes_colors(e);
                }
            }
            if (GUILayout.Button("Rnd", GUILayout.Width(36), GUILayout.Height(20)))
            {
                e.top_col = CLOTHING_PALETTE[Random.Range(0, CLOTHING_PALETTE.Length)];
                apply_clothes_colors(e);
            }
            GUILayout.EndHorizontal();
            if (draw_rgb_sliders("Top", ref e.top_col))
                apply_clothes_colors(e);

            GUILayout.BeginHorizontal();
            GUILayout.Label("Pants:", GUILayout.Width(42));
            foreach (var p in CLOTH_PRESETS)
            {
                if (GUILayout.Button(p.label, GUILayout.Height(20)))
                {
                    e.bottom_col = p.col;
                    apply_clothes_colors(e);
                }
            }
            if (GUILayout.Button("Rnd", GUILayout.Width(36), GUILayout.Height(20)))
            {
                e.bottom_col = CLOTHING_PALETTE[Random.Range(0, CLOTHING_PALETTE.Length)];
                apply_clothes_colors(e);
            }
            GUILayout.EndHorizontal();
            if (draw_rgb_sliders("Bot", ref e.bottom_col))
                apply_clothes_colors(e);
        }

        // --- ARMOR / GEAR (Every Slot) ---
        if (GUILayout.Button((fold_armor ? "▼ " : "▶ ") + "Armor & Gear (" + active_gear_slots.Count + " slots)", GUILayout.Height(22)))
            fold_armor = !fold_armor;
        if (fold_armor)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Full Iron Set", GUILayout.Height(22)))
                equip_full_iron_set(e);
            if (GUILayout.Button("Random Gear", GUILayout.Height(22)))
                randomize_npc_gear(e);
            if (GUILayout.Button("Strip Gear", GUILayout.Height(22)))
                strip_npc_gear(e);
            GUILayout.EndHorizontal();

            foreach (var loc in active_gear_slots)
            {
                var list = gear_by_slot[loc];
                int cur_idx = e.gear_indices.TryGetValue(loc, out int v) ? v : -1;
                string item_lbl = (cur_idx >= 0 && cur_idx < list.Count)
                    ? pretty_item_name(list[cur_idx].name) : "None";

                GUILayout.BeginHorizontal();
                GUILayout.Label(loc.ToString(), GUILayout.Width(76));
                if (GUILayout.Button("<", GUILayout.Width(26)))
                {
                    cur_idx--;
                    if (cur_idx < -1) cur_idx = list.Count - 1;
                    e.gear_indices[loc] = cur_idx;
                    rebuild_gear_slot_visuals(e, loc);
                }
                GUILayout.Box(item_lbl, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(">", GUILayout.Width(26)))
                {
                    cur_idx++;
                    if (cur_idx >= list.Count) cur_idx = -1;
                    e.gear_indices[loc] = cur_idx;
                    rebuild_gear_slot_visuals(e, loc);
                }
                GUILayout.EndHorizontal();
            }
        }
    }

    void draw_pose_btn(string label, NPC_POSE_MODE mode)
    {
        bool selected = !elbow_flex_test && pose_mode == mode;
        if (GUILayout.Button(selected ? ("[" + label + "]") : label, GUILayout.Height(22)))
        {
            elbow_flex_test = false;
            pose_mode = mode;
        }
    }

    void draw_npc_labels()
    {
        var cam = Camera.main;
        if (cam == null) return;

        if (label_style == null)
        {
            label_style = new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 11,
                fontStyle = FontStyle.Bold
            };
            label_style.normal.textColor = Color.white;

            label_selected_style = new GUIStyle(label_style);
            label_selected_style.normal.textColor = new Color(1f, 0.92f, 0.4f);
        }

        for (int i = 0; i < npcs.Count; ++i)
        {
            var e = npcs[i];
            if (e.ch == null) continue;

            Vector3 world_top = e.ch.transform.position + Vector3.up * (1.92f * e.height_scale);
            Vector3 sp = cam.WorldToScreenPoint(world_top);
            if (sp.z <= 0f) continue;

            float sx = sp.x;
            float sy = Screen.height - sp.y;
            bool sel = (i == selected_npc_index);
            string txt = e.is_original_ref
                ? (sel ? "★ Original\n(Static FBX)" : "Original\n(Static FBX)")
                : string.Format("{0}{1}\nH:{2:0.00} M:{3:0.00}",
                    sel ? "★ " : "", e.npc_name, e.height_scale, e.body_muscle);
            if (GUI.Button(new Rect(sx - 56f, sy - 34f, 112f, 34f), txt, sel ? label_selected_style : label_style))
                selected_npc_index = i;
        }
    }

    void OnDestroy()
    {
        clear_npcs();
    }
}
