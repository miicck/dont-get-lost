using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class body : MonoBehaviour
{
    public float bob_amplitude = 0.1f;
    public float lean_into_run_amount = 20f;
    public float lean_with_arms_amount = 45f;
    public float lean_lerp_speed = 5f;
    public float lean_velocity_scale = 5f;
    public Transform character;
    public Transform head;
    public float head_bob_amt = 0f;
    public float head_lean_inherit_amt = 0f;

    leg[] legs;
    arm[] arms;
    Vector3 init_local_pos;
    Quaternion init_local_rot = Quaternion.identity;
    Vector3 raw_init_head_local_pos;
    Vector3 init_head_local_pos;
    Quaternion init_head_local_rot = Quaternion.identity;
    Vector3 init_head_local_scale = Vector3.one;
    Quaternion init_head_rel_rot = Quaternion.identity;
    bool has_init_head_rot = false;
    MeshFilter proc_head_mf;
    Mesh proc_head_mesh;
    Vector3[] orig_head_verts;
    float head_min_u, head_max_u;
    Vector3 head_local_up, head_local_right, head_local_fwd;
    Vector3 head_neck_axis_center;
    float lean = 0;

    // Combat stance adjustments (driven smoothly by melee_fight / combat_sandbox)
    public float stance_crouch_y = 0f;
    public float stance_yaw_deg = 0f;
    public float stance_lean_override = 0f;
    public bool in_combat_stance = false;
    float current_crouch_y = 0f;
    float current_stance_yaw = 0f;

    // Procedural nude base body + single-creation clothing overlays (settlers only)
    public bool use_procedural_mesh = true;
    public float body_muscle = 0.25f;
    public bool show_shirt = true;
    public bool show_pants = true;
    bool is_settler_body = false;
    bool proc_body_built = false;
    bool proc_body_landmarks_captured = false;
    leg cached_left_leg, cached_right_leg;
    Vector3 bind_head;
    Transform[] sleeve_joints;
    Quaternion[] tpose_rel_sh_rot;
    bool has_tpose_bind = false;
    Material cached_skin_mat;
    Material cached_shirt_mat;
    Material cached_pants_mat;
    Color? cached_skin_tint;
    procedural_body.body_result proc_body;
    readonly List<Renderer> hidden_orig_top_renderers = new List<Renderer>();

    new Transform transform;

    void Start()
    {
        // Replace my transform with one alligned to the player
        transform = new GameObject("body").transform;
        transform.rotation = character.rotation;
        transform.position = base.transform.position;
        transform.SetParent(base.transform.parent);
        base.transform.SetParent(transform);

        legs = character.GetComponentsInChildren<leg>();
        arms = character.GetComponentsInChildren<arm>();
        is_settler_body = use_procedural_mesh && character != null && character.GetComponent<settler>() != null;
        init_local_pos = transform.localPosition;
        init_local_rot = transform.localRotation;
        if (head != null && character != null)
        {
            raw_init_head_local_pos = head.localPosition;
            init_head_local_pos = raw_init_head_local_pos;
            if (is_settler_body && head.parent != null)
            {
                // Seat the procedural settler head using live-tunable head_drop
                init_head_local_pos = raw_init_head_local_pos + head.parent.InverseTransformVector(Vector3.up * procedural_body.tuning.head_drop);
                head.localPosition = init_head_local_pos;
            }
            init_head_local_scale = head.localScale;
            init_head_local_rot = head.localRotation;
            init_head_rel_rot = Quaternion.Inverse(character.rotation) * head.rotation;
            has_init_head_rot = true;
        }
    }

    /// <summary> Returns the current bob amount, based on info from legs. </summary>
    float bob_amt()
    {
        if (legs.Length > 0) return legs[0].body_bob_amt;
        return Mathf.Sin(Mathf.PI * Time.realtimeSinceStartup);
    }

    private void Update()
    {
        Quaternion saved_head_rotation = Quaternion.identity;
        float saved_head_y = 0;
        if (head != null)
        {
            saved_head_rotation = head.transform.rotation;
            saved_head_y = head.transform.position.y;
        }

        // Smoothly interpolate combat crouch & bladed torso yaw
        float stance_t = Mathf.Clamp01(Time.unscaledDeltaTime * 10f);
        current_crouch_y = Mathf.Lerp(current_crouch_y, in_combat_stance ? stance_crouch_y : 0f, stance_t);
        current_stance_yaw = Mathf.Lerp(current_stance_yaw, in_combat_stance ? stance_yaw_deg : 0f, stance_t);

        // Bob up/down in time with leg (already local units) + combat crouch drop (world meters -> local)
        Vector3 crouch_local = transform.parent != null
            ? transform.parent.InverseTransformVector(Vector3.up * current_crouch_y)
            : Vector3.up * current_crouch_y;
        transform.localPosition = init_local_pos + Vector3.up * (bob_amt() * bob_amplitude) + crouch_local;

        // Work out how much we want to lean
        float lean_target = 0f;
        float vdot = legs.Length > 0 ? Vector3.Dot(legs[0].velocity, transform.forward) : 0f;

        if (!options_menu.get_bool("motion_sickness_mode"))
            lean_target += lean_into_run_amount * utils.tanh(vdot / lean_velocity_scale);

        if (in_combat_stance)
        {
            // Keep athletic controlled forward lean in combat rather than hunching with arm reach
            lean_target += stance_lean_override;
        }
        else if (arms.Length > 0)
        {
            float av_in_front = 0;
            foreach (var a in arms) av_in_front += a.in_front_amount;
            av_in_front /= arms.Length;
            lean_target += lean_with_arms_amount * av_in_front;
        }
        if (float.IsNaN(lean_target)) lean_target = lean;

        // Lerp the actual lean amount
        lean = Mathf.Lerp(lean, lean_target, Time.deltaTime * lean_lerp_speed);
        if (float.IsNaN(lean) || float.IsInfinity(lean)) lean = 0;

        // Apply lean & stance yaw relative to the model's initial local rotation
        // (preserves forward alignment on enemy prefabs whose FBX root is rotated)
        transform.localRotation = init_local_rot * Quaternion.Euler(lean, current_stance_yaw, 0f);

        if (head != null)
        {
            // Keep head anchored to its true neck attachment so squash/stretch & crouch never drift it off the body
            if (has_init_head_rot)
                head.localPosition = init_head_local_pos;

            if (in_combat_stance && character != null && has_init_head_rot)
            {
                // Keep head/eyes level and locked forward relative to character root (preserves FBX head axis)
                head.transform.rotation = character.rotation * init_head_rel_rot;
            }
            else
            {
                if (has_init_head_rot)
                {
                    // Reset to neutral local rotation first so previous crouch/combat counter-tilt never sticks!
                    head.localRotation = init_head_local_rot;
                    Quaternion torso_followed_rot = head.transform.rotation;
                    Quaternion level_head_rot = character != null
                        ? (character.rotation * init_head_rel_rot)
                        : saved_head_rotation;
                    head.transform.rotation = Quaternion.Lerp(
                        level_head_rot, torso_followed_rot, head_lean_inherit_amt);
                }
                else
                {
                    head.transform.rotation = Quaternion.Lerp(
                        saved_head_rotation, head.transform.rotation, head_lean_inherit_amt);
                }

                // Subtle head bob dampening only during normal walking (never accumulates drift)
                Vector3 bob_counter = head.parent != null
                    ? head.parent.InverseTransformVector(Vector3.down * (bob_amt() * bob_amplitude * (1f - head_bob_amt)))
                    : Vector3.zero;
                head.localPosition = init_head_local_pos + bob_counter;
            }
        }
    }

    void LateUpdate()
    {
        if (is_settler_body && !proc_body_built)
            try_init_procedural_body();

        sync_sleeve_joints();
    }

    void sync_sleeve_joints()
    {
        if (sleeve_joints == null || arms == null || transform == null) return;
        for (int i = 0; i < arms.Length && i < sleeve_joints.Length; ++i)
        {
            if (arms[i] == null || arms[i].shoulder == null || sleeve_joints[i] == null) continue;
            sleeve_joints[i].position = arms[i].shoulder.position;
            if (has_tpose_bind && tpose_rel_sh_rot != null && i < tpose_rel_sh_rot.Length)
            {
                // Half-angle relative to T-Pose bind (only +-45 deg max in Idle & Arms Up -> ZERO 180-deg flip or pinch!)
                Quaternion r_tpose = transform.rotation * tpose_rel_sh_rot[i];
                Quaternion delta = Quaternion.Inverse(r_tpose) * arms[i].shoulder.rotation;
                sleeve_joints[i].rotation = r_tpose * Quaternion.Slerp(Quaternion.identity, delta, 0.5f);
            }
            else
            {
                sleeve_joints[i].rotation = Quaternion.Slerp(transform.rotation, arms[i].shoulder.rotation, 0.5f);
            }
        }
    }

    void try_init_procedural_body()
    {
        if (character == null || legs == null || arms == null || legs.Length < 2 || arms.Length < 2) return;
        foreach (var a in arms)
            if (a == null || a.shoulder == null || a.elbow == null || a.total_length < 1e-3f) return;
        foreach (var l in legs)
            if (l == null || l.hip == null) return;

        proc_body_built = true;

        // Capture left/right leg references and head landmark relative to body_root
        Vector3 r_axis = character.right;
        foreach (var l in legs)
        {
            if (Vector3.Dot(l.hip.position - character.position, r_axis) >= 0f) cached_right_leg = l;
            else cached_left_leg = l;
        }
        if (cached_left_leg == null || cached_right_leg == null) return;

        bind_head = head != null ? transform.InverseTransformPoint(head.position)
            : Vector3.up * 0.6f;
        proc_body_landmarks_captured = true;

        // Grab live shirt & pants materials and tints from the settler before hiding the static torso
        var st = character.GetComponent<settler>();
        Color? shirt_tint = null;
        Color? pants_tint = null;

        if (st != null && st.top_underclothes != null)
        {
            for (int i = 0; i < st.top_underclothes.Count; ++i)
            {
                var r = st.top_underclothes[i];
                if (r == null) continue;
                if (cached_shirt_mat == null)
                {
                    cached_shirt_mat = r.sharedMaterial;
                    shirt_tint = utils.get_color(r.material);
                }
                hidden_orig_top_renderers.Add(r);
                r.enabled = false;
            }
        }
        if (st != null && st.bottom_underclothes != null)
        {
            for (int i = 0; i < st.bottom_underclothes.Count; ++i)
            {
                var r = st.bottom_underclothes[i];
                if (r == null) continue;
                cached_pants_mat = r.sharedMaterial;
                pants_tint = utils.get_color(r.material);
                break;
            }
        }

        if (cached_shirt_mat == null) cached_shirt_mat = Resources.Load<Material>("materials/standard_shader/wood_darker");
        if (cached_pants_mat == null) cached_pants_mat = cached_shirt_mat;

        // Grab live skin material & tint from head/character so the continuous nude base body matches seamlessly
        var head_r = head != null ? head.GetComponentInChildren<Renderer>() : null;
        if (head_r != null) cached_skin_mat = head_r.sharedMaterial;
        if (cached_skin_mat == null) cached_skin_mat = Resources.Load<Material>("materials/standard_shader/skin");
        var head_skin = head != null ? head.GetComponentInChildren<skin>() : character.GetComponentInChildren<skin>();
        if (head_skin != null) cached_skin_tint = head_skin.color;

        // Create corrective half-angle shoulder sleeve joints
        sleeve_joints = new Transform[arms.Length];
        tpose_rel_sh_rot = new Quaternion[arms.Length];
        for (int i = 0; i < arms.Length; ++i)
        {
            sleeve_joints[i] = new GameObject("shoulder_sleeve_joint_" + i).transform;
            sleeve_joints[i].SetParent(transform, false);
            tpose_rel_sh_rot[i] = Quaternion.identity;
        }

        build_or_replace_procedural_body(shirt_tint, pants_tint);
    }

    void destroy_procedural_body_objects()
    {
        if (proc_body.nude_body_go != null) Destroy(proc_body.nude_body_go);
        if (proc_body.deltoid_bridge_gos != null)
            for (int i = 0; i < proc_body.deltoid_bridge_gos.Count; ++i)
                if (proc_body.deltoid_bridge_gos[i] != null) Destroy(proc_body.deltoid_bridge_gos[i]);
        if (proc_body.torso_go != null) Destroy(proc_body.torso_go);
        if (proc_body.shorts_go != null) Destroy(proc_body.shorts_go);
        if (proc_body.sleeve_gos != null)
            for (int i = 0; i < proc_body.sleeve_gos.Count; ++i)
                if (proc_body.sleeve_gos[i] != null) Destroy(proc_body.sleeve_gos[i]);
        if (proc_body.meshes != null)
            for (int i = 0; i < proc_body.meshes.Count; ++i)
                if (proc_body.meshes[i] != null) Destroy(proc_body.meshes[i]);
    }

    void build_or_replace_procedural_body(Color? shirt_tint, Color? pants_tint)
    {
        if (!proc_body_landmarks_captured || transform == null || cached_left_leg == null || cached_right_leg == null) return;

        // Remove old procedural renderers from settler lists before destroying
        var st = character != null ? character.GetComponent<settler>() : null;
        if (st != null)
        {
            if (st.top_underclothes != null)
            {
                if (proc_body.torso_renderer != null) st.top_underclothes.Remove(proc_body.torso_renderer);
                if (proc_body.sleeve_renderers != null)
                    foreach (var sr in proc_body.sleeve_renderers) st.top_underclothes.Remove(sr);
            }
            if (st.bottom_underclothes != null && proc_body.shorts_renderer != null)
                st.bottom_underclothes.Remove(proc_body.shorts_renderer);
        }

        destroy_procedural_body_objects();

        // Briefly restore neutral body, arm, and leg bind poses so welded shorts & sleeve bindposes stay 100% exact
        Vector3 saved_body_pos = transform.localPosition;
        Quaternion saved_body_rot = transform.localRotation;
        Quaternion[] saved_sh_rots = new Quaternion[arms.Length];
        Vector3[] saved_el_pos = new Vector3[arms.Length];
        for (int i = 0; i < arms.Length; ++i)
        {
            if (arms[i] != null && arms[i].shoulder != null)
            {
                saved_sh_rots[i] = arms[i].shoulder.localRotation;
                saved_el_pos[i] = arms[i].elbow != null ? arms[i].elbow.position : Vector3.zero;
            }
        }
        var saved_left_leg = cached_left_leg.capture_pose();
        var saved_right_leg = cached_right_leg.capture_pose();

        transform.localPosition = init_local_pos;
        transform.localRotation = init_local_rot;
        for (int i = 0; i < arms.Length; ++i)
            arms[i]?.snap_to_rest_for_bind();
        cached_left_leg.snap_to_rest_for_bind();
        cached_right_leg.snap_to_rest_for_bind();

        // Put arms into the live-tunable A/T-Pose angle (default 45 deg) for welded shoulder bindposes
        Vector3 r_axis = character.right;
        Vector3 u_axis = character.up;
        float bind_rad = Mathf.Clamp(procedural_body.tuning.bind_angle_deg, 5f, 95f) * Mathf.Deg2Rad;
        float sin_b = Mathf.Sin(bind_rad);
        float cos_b = Mathf.Cos(bind_rad);
        for (int i = 0; i < arms.Length; ++i)
        {
            var a = arms[i];
            if (a == null || a.shoulder == null || a.elbow == null) continue;
            float side = Vector3.Dot(a.shoulder.position - character.position, r_axis) >= 0f ? 1f : -1f;
            Vector3 cur_down = a.elbow.position - a.shoulder.position;
            float blen = cur_down.magnitude;
            if (blen > 1e-4f)
            {
                Vector3 target_apose = (r_axis * (side * sin_b) - u_axis * cos_b).normalized;
                Quaternion apose_delta = Quaternion.FromToRotation(cur_down / blen, target_apose);
                a.shoulder.rotation = apose_delta * a.shoulder.rotation;
                a.elbow.position = a.shoulder.position + target_apose * blen;
            }
            if (tpose_rel_sh_rot != null && i < tpose_rel_sh_rot.Length)
                tpose_rel_sh_rot[i] = Quaternion.Inverse(transform.rotation) * a.shoulder.rotation;
        }
        has_tpose_bind = true;
        sync_sleeve_joints();

        // Read LIVE shoulder positions (reflects dynamic Muscle/Fat shoulder widening & height!)
        Transform l_sh = null, r_sh = null;
        foreach (var a in arms)
        {
            if (a == null || a.shoulder == null) continue;
            if (Vector3.Dot(a.shoulder.position - character.position, r_axis) >= 0f) r_sh = a.shoulder;
            else l_sh = a.shoulder;
        }
        if (l_sh == null || r_sh == null)
        {
            transform.localPosition = saved_body_pos;
            transform.localRotation = saved_body_rot;
            cached_left_leg.restore_pose(saved_left_leg);
            cached_right_leg.restore_pose(saved_right_leg);
            return;
        }

        float shorts_world_r = (cached_left_leg.current_shorts_world_radius + cached_right_leg.current_shorts_world_radius) * 0.5f;

        apply_head_and_neck_build(body_muscle);

        var bp = new procedural_body.build_params { muscle = body_muscle };
        proc_body = procedural_body.build_body(
            transform,
            cached_left_leg,
            cached_right_leg,
            l_sh.position,
            r_sh.position,
            transform.TransformPoint(bind_head),
            arms,
            sleeve_joints,
            shorts_world_r,
            bp,
            cached_skin_mat,
            cached_shirt_mat,
            cached_pants_mat);

        // Sync nude base body & deltoid bridge skin tint + single-creation clothing overlay visibility
        if (!procedural_body.debug_color_sections)
        {
            var head_skin = head != null ? head.GetComponentInChildren<skin>() : null;
            Color skin_c = head_skin != null ? head_skin.color : (cached_skin_tint ?? new Color(0.82f, 0.62f, 0.48f));
            if (proc_body.nude_body_go != null)
            {
                var body_skin = proc_body.nude_body_go.GetComponent<skin>();
                if (body_skin != null) body_skin.color = skin_c;
            }
            if (proc_body.deltoid_bridge_gos != null)
                for (int i = 0; i < proc_body.deltoid_bridge_gos.Count; ++i)
                {
                    var br_skin = proc_body.deltoid_bridge_gos[i] != null ? proc_body.deltoid_bridge_gos[i].GetComponent<skin>() : null;
                    if (br_skin != null) br_skin.color = skin_c;
                }
        }
        apply_clothes_visibility();

        // Register procedural renderers into settler.top_underclothes / bottom_underclothes & apply tints
        if (st != null)
        {
            if (st.top_underclothes != null)
            {
                if (proc_body.torso_renderer != null) st.top_underclothes.Add(proc_body.torso_renderer);
                foreach (var sr in proc_body.sleeve_renderers) st.top_underclothes.Add(sr);
            }
            if (st.bottom_underclothes != null && proc_body.shorts_renderer != null)
                st.bottom_underclothes.Add(proc_body.shorts_renderer);
        }

        if (shirt_tint.HasValue)
        {
            if (proc_body.torso_renderer != null) utils.set_color(proc_body.torso_renderer.material, shirt_tint.Value);
            foreach (var sr in proc_body.sleeve_renderers)
                if (sr != null) utils.set_color(sr.material, shirt_tint.Value);
        }
        if (pants_tint.HasValue && proc_body.shorts_renderer != null)
            utils.set_color(proc_body.shorts_renderer.material, pants_tint.Value);

        // Restore live pose immediately
        transform.localPosition = saved_body_pos;
        transform.localRotation = saved_body_rot;
        for (int i = 0; i < arms.Length; ++i)
        {
            if (arms[i] != null && arms[i].shoulder != null)
            {
                arms[i].shoulder.localRotation = saved_sh_rots[i];
                if (arms[i].elbow != null) arms[i].elbow.position = saved_el_pos[i];
            }
        }
        cached_left_leg.restore_pose(saved_left_leg);
        cached_right_leg.restore_pose(saved_right_leg);
        sync_sleeve_joints();
    }

    void apply_clothes_visibility()
    {
        if (proc_body.torso_go != null) proc_body.torso_go.SetActive(show_shirt);
        if (proc_body.shorts_go != null) proc_body.shorts_go.SetActive(show_pants);
        if (proc_body.sleeve_gos != null)
            for (int i = 0; i < proc_body.sleeve_gos.Count; ++i)
                if (proc_body.sleeve_gos[i] != null) proc_body.sleeve_gos[i].SetActive(show_shirt);
    }

    /// <summary> Toggle single-creation Shirt / Pants overlays ON or OFF over the nude base body. </summary>
    public void set_clothes_visible(bool shirt, bool pants)
    {
        show_shirt = shirt;
        show_pants = pants;
        apply_clothes_visibility();
    }

    /// <summary> Live-updates the procedural nude base body and clothing overlays (Muscle 0..1). </summary>
    public void set_body_build(float muscle, Color? shirt_tint = null, Color? pants_tint = null)
    {
        body_muscle = Mathf.Clamp01(muscle);
        if (proc_body_built && proc_body_landmarks_captured)
            build_or_replace_procedural_body(shirt_tint, pants_tint);
    }

    void apply_head_and_neck_build(float raw_muscle)
    {
        if (head == null || character == null) return;
        float m = Mathf.Clamp01(raw_muscle) * 0.66f;
        var t = procedural_body.tuning;

        // Live-update head vertical drop relative to original raw FBX neck attachment
        if (head.parent != null)
        {
            init_head_local_pos = raw_init_head_local_pos + head.parent.InverseTransformVector(Vector3.up * t.head_drop);
            head.localPosition = init_head_local_pos;
            bind_head = transform.InverseTransformPoint(head.position);
        }

        // Character-axis-aware head thickening (fixes thin FBX side profile; hair/eyes/helmets follow automatically)
        Vector3 lr = head.InverseTransformDirection(character.right);
        Vector3 lu = head.InverseTransformDirection(character.up);
        Vector3 lf = head.InverseTransformDirection(character.forward);
        if (lr.sqrMagnitude > 1e-6f) lr.Normalize();
        if (lu.sqrMagnitude > 1e-6f) lu.Normalize();
        if (lf.sqrMagnitude > 1e-6f) lf.Normalize();

        float sx = t.head_width + m * 0.06f;
        float sy = t.head_height;
        float sz = t.head_depth + m * 0.06f;

        // Squared direction cosines always sum to 1.0 for ANY 3D head rotation (fixes Stewie-wide head inflation!)
        Vector3 mult = new Vector3(
            lr.x * lr.x * sx + lu.x * lu.x * sy + lf.x * lf.x * sz,
            lr.y * lr.y * sx + lu.y * lu.y * sy + lf.y * lf.y * sz,
            lr.z * lr.z * sx + lu.z * lu.z * sy + lf.z * lf.z * sz);
        head.localScale = Vector3.Scale(init_head_local_scale, mult);

        // Smoothly thicken the built-in FBX neck region (bottom ~26% of head mesh) with muscle
        // without inflating the skull or causing z-fighting.
        if (proc_head_mf == null)
        {
            var mf = head.GetComponent<MeshFilter>();
            if (mf == null) mf = head.GetComponentInChildren<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                proc_head_mf = mf;
                proc_head_mesh = Instantiate(mf.sharedMesh);
                proc_head_mesh.name = mf.sharedMesh.name + "_proc";
                orig_head_verts = proc_head_mesh.vertices;
                mf.sharedMesh = proc_head_mesh;

                Transform mt = mf.transform;
                head_local_up = mt.InverseTransformDirection(character.up).normalized;
                head_local_right = mt.InverseTransformDirection(character.right).normalized;
                head_local_fwd = mt.InverseTransformDirection(character.forward).normalized;

                head_min_u = float.MaxValue;
                head_max_u = float.MinValue;
                for (int i = 0; i < orig_head_verts.Length; ++i)
                {
                    float u = Vector3.Dot(orig_head_verts[i], head_local_up);
                    if (u < head_min_u) head_min_u = u;
                    if (u > head_max_u) head_max_u = u;
                }

                // Find neck centerline from vertices in the lowest 15% of the head mesh
                float span = Mathf.Max(head_max_u - head_min_u, 1e-4f);
                Vector3 sum = Vector3.zero;
                int cnt = 0;
                for (int i = 0; i < orig_head_verts.Length; ++i)
                {
                    float th = (Vector3.Dot(orig_head_verts[i], head_local_up) - head_min_u) / span;
                    if (th <= 0.16f) { sum += orig_head_verts[i]; cnt++; }
                }
                head_neck_axis_center = cnt > 0 ? (sum / cnt) : Vector3.zero;
            }
        }

        if (proc_head_mesh != null && orig_head_verts != null)
        {
            float span = Mathf.Max(head_max_u - head_min_u, 1e-4f);
            float neck_delta = (t.neck_base_width - 1.0f) + m * t.neck_muscle_extra; // Base neck diameter + muscle scaling
            var verts = new Vector3[orig_head_verts.Length];
            for (int i = 0; i < orig_head_verts.Length; ++i)
            {
                Vector3 v = orig_head_verts[i];
                float th = (Vector3.Dot(v, head_local_up) - head_min_u) / span;
                if (th < 0.26f && Mathf.Abs(neck_delta) > 1e-4f)
                {
                    // Uniform along the straight neck column (<= 0.18), then smoothly fades into the jaw (0.18..0.26)
                    // so the neck stays upright instead of tilting forward!
                    float w = th <= 0.18f ? 1f : (1f - Mathf.SmoothStep(0.18f, 0.26f, th));
                    Vector3 rel = v - head_neck_axis_center;
                    float rx = Vector3.Dot(rel, head_local_right);
                    float rz = Vector3.Dot(rel, head_local_fwd);
                    float rz_mult = neck_delta > 0f ? (rz > 0f ? 0.35f : 0.65f) : 0.70f;
                    v += (head_local_right * rx + head_local_fwd * (rz * rz_mult)) * (neck_delta * w);
                }
                verts[i] = v;
            }
            proc_head_mesh.vertices = verts;
            proc_head_mesh.RecalculateNormals();
            proc_head_mesh.RecalculateBounds();
        }
    }

    void OnDestroy()
    {
        destroy_procedural_body_objects();
        if (proc_head_mesh != null) Destroy(proc_head_mesh);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawLine(
            base.transform.position,
            base.transform.position + Vector3.up * bob_amplitude);
    }
}
