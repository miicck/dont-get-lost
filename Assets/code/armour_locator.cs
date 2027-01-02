using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary> Used to locate a piece of armour on an object. </summary>
public class armour_locator : MonoBehaviour
{
    /// <summary> The size of the bounding box that armour pieces will be stretched to fill. </summary>
    public Vector3 size = Vector3.one;

    /// <summary> The location on the body that this locator corresponds to. </summary>
    public armour_piece.LOCATION location;

    /// <summary> The side of the body that this locator corresponds to. </summary>
    public armour_piece.HANDEDNESS handedness = armour_piece.HANDEDNESS.EITHER;

    /// <summary> Per-slot live-tunable armor fit offsets, rotation & muscle scaling (shared by both in-game
    /// settlers and NPC Sandbox Armor Tuner). </summary>
    public struct slot_tuning
    {
        public Vector3 scale;        // Per-axis scale multiplier on top of locator size
        public Vector3 pos_offset;   // World-meter local offset (X auto-mirrors for LEFT handedness)
        public Vector3 rot_offset;   // Local Euler angle offset in degrees (Y & Z auto-mirror for LEFT handedness)
        public float muscle_scale;   // Extra radial X/Z scale at Muscle=1.0 (scaled by 0.66x like body)

        public static slot_tuning identity => new slot_tuning
        {
            scale = Vector3.one,
            pos_offset = Vector3.zero,
            rot_offset = Vector3.zero,
            muscle_scale = 0f
        };
    }

    static Dictionary<armour_piece.LOCATION, slot_tuning> _tuning;
    public static Dictionary<armour_piece.LOCATION, slot_tuning> tuning
    {
        get
        {
            if (_tuning == null) reset_all_tuning();
            return _tuning;
        }
    }

    public static slot_tuning default_slot_tuning(armour_piece.LOCATION loc)
    {
        switch (loc)
        {
            case armour_piece.LOCATION.HEAD:
                return new slot_tuning { scale = new Vector3(1.00f, 1.00f, 1.00f), pos_offset = new Vector3(0.000f, 0.000f, 0.000f), rot_offset = Vector3.zero, muscle_scale = 0.00f };
            case armour_piece.LOCATION.NECK:
                return new slot_tuning { scale = new Vector3(1.00f, 1.00f, 1.00f), pos_offset = new Vector3(0.000f, 0.000f, 0.000f), rot_offset = Vector3.zero, muscle_scale = 0.20f };
            case armour_piece.LOCATION.SHOULDER:
                return new slot_tuning { scale = new Vector3(1.01f, 0.87f, 1.10f), pos_offset = new Vector3(0.012f, 0.016f, 0.000f), rot_offset = Vector3.zero, muscle_scale = 0.22f };
            case armour_piece.LOCATION.FOREARM:
                return new slot_tuning { scale = new Vector3(1.00f, 0.64f, 0.95f), pos_offset = new Vector3(0.006f, -0.031f, -0.004f), rot_offset = new Vector3(-7.1f, 0f, 0f), muscle_scale = 0.48f };
            case armour_piece.LOCATION.CHEST:
                return new slot_tuning { scale = new Vector3(1.06f, 1.00f, 0.83f), pos_offset = new Vector3(0.000f, 0.000f, -0.002f), rot_offset = Vector3.zero, muscle_scale = 0.60f };
            case armour_piece.LOCATION.HAND:
                return new slot_tuning { scale = new Vector3(0.59f, 1.00f, 1.00f), pos_offset = new Vector3(0.000f, 0.000f, 0.000f), rot_offset = Vector3.zero, muscle_scale = 0.08f };
            case armour_piece.LOCATION.WAIST:
                return new slot_tuning { scale = new Vector3(0.89f, 1.00f, 1.00f), pos_offset = new Vector3(0.000f, 0.000f, 0.000f), rot_offset = Vector3.zero, muscle_scale = 0.22f };
            case armour_piece.LOCATION.THIGH:
                return new slot_tuning { scale = new Vector3(0.96f, 1.01f, 1.12f), pos_offset = new Vector3(0.004f, -0.018f, 0.002f), rot_offset = Vector3.zero, muscle_scale = 0.29f };
            case armour_piece.LOCATION.SHIN:
                return new slot_tuning { scale = new Vector3(0.92f, 0.81f, 1.50f), pos_offset = new Vector3(0.000f, -0.033f, 0.004f), rot_offset = Vector3.zero, muscle_scale = 0.16f };
            case armour_piece.LOCATION.FOOT:
                return new slot_tuning { scale = new Vector3(1.06f, 1.25f, 1.30f), pos_offset = new Vector3(-0.002f, 0.000f, 0.029f), rot_offset = Vector3.zero, muscle_scale = 0.10f };
            default:
                return slot_tuning.identity;
        }
    }

    public static void reset_all_tuning()
    {
        _tuning = new Dictionary<armour_piece.LOCATION, slot_tuning>();
        foreach (armour_piece.LOCATION loc in System.Enum.GetValues(typeof(armour_piece.LOCATION)))
            _tuning[loc] = default_slot_tuning(loc);
    }

    public static slot_tuning get_slot_tuning(armour_piece.LOCATION loc)
    {
        return tuning.TryGetValue(loc, out var st) ? st : default_slot_tuning(loc);
    }

    public static void set_slot_tuning(armour_piece.LOCATION loc, slot_tuning st)
    {
        tuning[loc] = st;
    }

    public static Vector3 compute_tuned_world_scale(
        armour_locator al, armour_piece prefab, float char_scale, float muscle, bool apply_tuning = true)
    {
        float x_mod = al.handedness == armour_piece.HANDEDNESS.LEFT ? -1f : 1f;
        Vector3 base_s = new Vector3(
            x_mod * al.size.x / Mathf.Max(prefab.size.x, 1e-4f),
            al.size.y / Mathf.Max(prefab.size.y, 1e-4f),
            al.size.z / Mathf.Max(prefab.size.z, 1e-4f)
        ) * char_scale;

        if (!apply_tuning) return base_s;

        var st = get_slot_tuning(al.location);
        float m = Mathf.Clamp01(muscle) * 0.66f;
        float m_xz = 1f + m * st.muscle_scale;
        return new Vector3(
            base_s.x * st.scale.x * m_xz,
            base_s.y * st.scale.y,
            base_s.z * st.scale.z * m_xz);
    }

    public static Vector3 compute_tuned_world_offset(
        armour_locator al, float char_scale, float muscle, bool apply_tuning = true)
    {
        if (!apply_tuning) return Vector3.zero;
        var st = get_slot_tuning(al.location);
        float x_mirror = al.handedness == armour_piece.HANDEDNESS.LEFT ? -1f : 1f;
        Vector3 off = new Vector3(st.pos_offset.x * x_mirror, st.pos_offset.y, st.pos_offset.z) * char_scale;
        return al.transform.rotation * off;
    }

    public static Quaternion compute_tuned_world_rotation(
        armour_locator al, bool apply_tuning = true)
    {
        if (!apply_tuning) return al.transform.rotation;
        var st = get_slot_tuning(al.location);
        if (st.rot_offset.sqrMagnitude < 1e-6f) return al.transform.rotation;
        float mirror = al.handedness == armour_piece.HANDEDNESS.LEFT ? -1f : 1f;
        Quaternion local_rot = Quaternion.Euler(st.rot_offset.x, st.rot_offset.y * mirror, st.rot_offset.z * mirror);
        return al.transform.rotation * local_rot;
    }

    public static string format_copy_all()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Armor Tuning:");
        foreach (armour_piece.LOCATION loc in System.Enum.GetValues(typeof(armour_piece.LOCATION)))
        {
            var st = get_slot_tuning(loc);
            sb.AppendFormat(
                System.Globalization.CultureInfo.InvariantCulture,
                "{0}: Scale=({1:0.00}, {2:0.00}, {3:0.00}) | Pos=({4:0.000}, {5:0.000}, {6:0.000}) | Rot=({7:0.#}, {8:0.#}, {9:0.#}) | Musc={10:0.00}\n",
                loc, st.scale.x, st.scale.y, st.scale.z,
                st.pos_offset.x, st.pos_offset.y, st.pos_offset.z,
                st.rot_offset.x, st.rot_offset.y, st.rot_offset.z, st.muscle_scale);
        }
        return sb.ToString().TrimEnd();
    }

    armour_piece _equipped_prefab;

    /// <summary> The pice of armour actually equipped in this location. This should
    /// be set to a prefab, which will be instanced, or null. The previously
    /// equipped piece of armour (if it exists) will be destroyed. </summary>
    public armour_piece equipped
    {
        get => _equipped;
        set
        {
            if (_equipped == value)
                return; // No change

            // Destroy the previously-equipped piece
            if (_equipped != null)
                Destroy(_equipped.gameObject);

            _equipped = value;
            _equipped_prefab = value;

            if (_equipped == null)
                return;

            // Create the newly-equipped piece
            _equipped = _equipped.inst();
            apply_equipped_transform();
        }
    }
    armour_piece _equipped;

    public void refresh_equipped_fit()
    {
        if (_equipped != null && _equipped_prefab != null)
            apply_equipped_transform();
    }

    void apply_equipped_transform()
    {
        if (_equipped == null || _equipped_prefab == null) return;
        var carrier = GetComponentInParent<ICanEquipArmour>();
        float char_scale = carrier != null ? carrier.armour_scale() : 1f;
        Transform root = (carrier as Component)?.transform ?? transform.root;
        var b = root.GetComponentInChildren<body>();
        bool use_proc = b != null && b.use_procedural_mesh && !(_equipped_prefab is hairstyle);
        float muscle = b != null ? b.body_muscle : 0.25f;

        _equipped.transform.SetParent(null);
        _equipped.transform.position = transform.position + compute_tuned_world_offset(this, char_scale, muscle, use_proc);
        _equipped.transform.rotation = compute_tuned_world_rotation(this, use_proc);
        _equipped.transform.localScale = compute_tuned_world_scale(this, _equipped_prefab, char_scale, muscle, use_proc);
        _equipped.transform.SetParent(transform, worldPositionStays: true);
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.white;
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, size);
    }

#if UNITY_EDITOR
    [UnityEditor.CanEditMultipleObjects()]
    [UnityEditor.CustomEditor(typeof(armour_locator))]
    public class editor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();
            var al = (armour_locator)target;
            al.equipped = (armour_piece)UnityEditor.EditorGUILayout.ObjectField
                ("Equipped", al.equipped, typeof(armour_piece), true);
        }
    }
#endif
}