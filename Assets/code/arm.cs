using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public interface IArmController
{
    public void control_arm(arm a);
    public bool arm_control_ended();
    public void draw_arm_control_gizmos();
}

/// <summary> Like a leg, but higher. </summary>
public class arm : MonoBehaviour, IArmController
{
    //##############//
    // Public state //
    //##############//

    public Transform shoulder;
    public Transform elbow;
    public Transform hand;
    public Transform elbow_bend_direction_override;

    public leg following;
    public float swing_multiplier = 3f;

    public Transform to_grab;
    public bool elbow_bends_backwards = false;
    public bool use_procedural_mesh = true;
    public float arm_muscle = 0.25f;

    public IArmController controller
    {
        get
        {
            if (_controller == null ||
                _controller.arm_control_ended())
                _controller = this;
            return _controller;
        }

        set => _controller = value;
    }
    IArmController _controller;

    public float total_length => bicep_length + forearm_length;
    public float bicep_ratio => total_length > 1e-4f ? bicep_length / total_length : 0.5f;
    public float forearm_ratio => total_length > 1e-4f ? forearm_length / total_length : 0.5f;
    public float extension => (hand.position - shoulder.position).magnitude / total_length;
    public float in_front_amount => Vector3.Dot(hand.position - shoulder.position, shoulder.forward) / total_length;
    public bool is_right_arm => elbow_side > 0f;
    public float current_deltoid_world_radius =>
        (measured_arm_radius > 0f ? measured_arm_radius : bicep_length * 0.115f)
        * (0.86f + Mathf.Clamp01(arm_muscle) * 0.66f * 0.38f);

    //###############//
    // Private state //
    //###############//

    float bicep_length;
    float forearm_length;

    Transform initial_shoulder;
    Transform initial_elbow;
    Transform elbow_joint;
    Vector3 init_arm_local_pos;
    bool has_init_arm_local_pos = false;
    float measured_arm_radius = -1f;
    Material cached_skin_mat;
    Color? initial_skin_tint;
    GameObject procedural_arm_go;
    procedural_limb.smooth_hand_mesh procedural_hand;
    float elbow_side = 1f;
    int external_control_frame = -1;
    readonly List<Mesh> runtime_forearm_meshes = new List<Mesh>();

    //#########//
    // Methods //
    //#########//

    private void Update()
    {
        // Skip default leg-swing update on frames driven directly by combat/external IK
        if (Time.frameCount - external_control_frame <= 1) return;

        // Run the controller
        controller.control_arm(this);
    }

    private void LateUpdate()
    {
        sync_elbow_joint();
    }

    void sync_elbow_joint()
    {
        if (elbow_joint == null || shoulder == null || elbow == null) return;
        elbow_joint.position = elbow.position;
        elbow_joint.rotation = Quaternion.Slerp(shoulder.rotation, elbow.rotation, 0.5f);
    }

    public void control_arm(arm arm)
    {
        // Default control
        if (arm.to_grab == null) arm.update_with_leg();
        else arm.update_to_grab(arm.to_grab.position);
    }

    public bool arm_control_ended() { return false; }

    public void draw_arm_control_gizmos()
    {
        if (to_grab == null) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(to_grab.position, 0.025f);
    }

    private void Start()
    {
        // Get the shoulder-to-arm vector
        Vector3 whole_arm = hand.position - shoulder.position;

        // The direction the elbow sticks out
        Vector3 elbow_bend_dir = elbow.position - shoulder.position;
        elbow_bend_dir -= Vector3.Project(elbow_bend_dir, whole_arm);
        if (elbow_bend_direction_override != null)
            elbow_bend_dir = elbow_bend_direction_override.forward;

        Vector3 right = Vector3.Cross(elbow_bend_dir, -whole_arm);

        // Create a new shoulder object with
        // rotation so that down points towards elbow
        Transform raw_shoulder = shoulder;
        Transform shoulder_new = new GameObject("shoulder").transform;
        shoulder_new.position = raw_shoulder.position;
        Vector3 shoulder_up = raw_shoulder.position - elbow.position;
        Vector3 shoulder_forward = Vector3.Cross(right, shoulder_up);
        shoulder_new.rotation = Quaternion.LookRotation(shoulder_forward, shoulder_up);
        shoulder_new.SetParent(transform);
        raw_shoulder.SetParent(shoulder_new);
        shoulder = shoulder_new;

        // Create a new elbow object with
        // rotation so that down points towards hand
        Transform raw_elbow = elbow;
        Transform elbow_new = new GameObject("elbow").transform;
        elbow_new.position = raw_elbow.position;
        Vector3 elbow_up = raw_elbow.position - hand.position;
        Vector3 elbow_forward = Vector3.Cross(right, elbow_up);
        elbow_new.rotation = Quaternion.LookRotation(elbow_forward, elbow_up);
        elbow_new.SetParent(transform);

        float orig_forearm_length = (hand.position - elbow_new.position).magnitude;

        // Reparent hand directly under elbow_new BEFORE scaling the forearm mesh so hand/weapons stay uniform scale
        hand.transform.SetParent(elbow_new, worldPositionStays: true);

        // Trim the settler's over-long forearm (original FBX had no hands so the forearm ran to fingertip length)
        bool is_settler = GetComponentInParent<settler>() != null;
        bool use_proc_settler = is_settler && use_procedural_mesh;
        float forearm_scale = use_proc_settler ? 0.66f : 1.0f;
        raw_elbow.SetParent(elbow_new, worldPositionStays: true);
        if (Mathf.Abs(forearm_scale - 1f) > 1e-3f)
        {
            hand.position = elbow_new.position - elbow_new.up * (orig_forearm_length * forearm_scale);
            // Shift forearm armour_locator(s) smoothly along the trimmed forearm WITHOUT non-uniform parent scaling
            // (non-uniform parent scale would shear rotated forearm armor!)
            foreach (var al in raw_elbow.GetComponentsInChildren<armour_locator>(true))
            {
                if (al.location != armour_piece.LOCATION.FOREARM) continue;
                Vector3 rel = al.transform.position - elbow_new.position;
                float along = Vector3.Dot(rel, -elbow_new.up);
                al.transform.position -= (-elbow_new.up) * (along * (1f - forearm_scale));
                al.refresh_equipped_fit();
            }
        }

        elbow = elbow_new;

        bicep_length = (elbow.position - shoulder.position).magnitude;
        forearm_length = orig_forearm_length * forearm_scale;

        // Replace settler's rigid overlapping bicep/forearm cylinders with one continuous GPU-skinned
        // procedural arm mesh driven by shoulder, a corrective half-angle elbow_joint bone, and elbow.
        if (use_proc_settler)
        {
            setup_procedural_skinned_arm(raw_shoulder, raw_elbow);
        }

        // Record the initial shoulder location + rotation
        initial_shoulder = new GameObject("initial_shoulder").transform;
        initial_shoulder.rotation = shoulder.rotation;
        initial_shoulder.position = shoulder.position;
        initial_shoulder.SetParent(transform);

        // Record the initial elbow location + rotation
        initial_elbow = new GameObject("initial_elbow").transform;
        initial_elbow.rotation = elbow.rotation;
        initial_elbow.position = elbow.position;
        initial_elbow.SetParent(transform);

        // Remember whether this is a right (+1) or left (-1) arm for a stable elbow pole vector
        character owner = GetComponentInParent<character>();
        Vector3 body_center = owner != null ? owner.transform.position
            : (transform.parent != null ? transform.parent.position : transform.position);
        elbow_side = Vector3.Dot(shoulder.position - body_center, initial_shoulder.right) >= 0f ? 1f : -1f;

        // Capture initial shoulder socket placement & apply procedural shoulder height/width scaling with Muscle
        init_arm_local_pos = transform.localPosition;
        has_init_arm_local_pos = true;
        if (use_proc_settler)
        {
            apply_shoulder_placement();
            setup_procedural_hand(owner);
        }
    }

    void setup_procedural_hand(character owner)
    {
        if (hand == null || procedural_hand != null) return;
        // Align hand transform straight with the forearm (clears Blender FBX 90-deg local rotation)
        hand.localRotation = Quaternion.identity;
        bool is_right = elbow_side > 0f;
        float palm_sign = is_right ? -1f : 1f;
        float char_scale = owner != null ? Mathf.Max(owner.transform.lossyScale.y, 1e-3f) : 1f;
        procedural_hand = procedural_limb.attach_procedural_hand(
            hand, palm_sign, is_right, char_scale, cached_skin_mat, initial_skin_tint, initial_grip: 0.22f);
    }

    /// <summary> Smoothly updates this arm's procedural hand grip (0 = open flat, 1 = full cup/fist). </summary>
    public void set_hand_grip(float grip)
    {
        if (procedural_hand != null)
            procedural_limb.update_hand_grip(procedural_hand, grip);
    }

    void apply_shoulder_placement()
    {
        if (!has_init_arm_local_pos || transform.parent == null) return;
        float m = Mathf.Clamp01(arm_muscle) * 0.66f;

        // Lower the shoulder socket slightly so the arm top sits cleanly under the curved shoulder dome
        // (matching Original FBX's shoulder height) and broadens subtly with Muscle.
        Vector3 world_right = initial_shoulder != null ? initial_shoulder.right : transform.right;
        Vector3 world_up = initial_shoulder != null ? initial_shoulder.up : Vector3.up;
        float out_m = elbow_side * (procedural_body.tuning.socket_out + procedural_body.tuning.arm_in_out + m * 0.054f);
        float up_m = procedural_body.tuning.socket_up + m * 0.008f;
        Vector3 local_shift = transform.parent.InverseTransformVector(world_right * out_m + world_up * up_m);
        transform.localPosition = init_arm_local_pos + local_shift;
    }

    /// <summary> Replaces the settler's two rigid bicep/forearm cylinder renderers with one continuous
    /// GPU-skinned procedural arm mesh using a corrective half-angle elbow_joint bone. </summary>
    void setup_procedural_skinned_arm(Transform raw_shoulder, Transform raw_elbow)
    {
        // Measure the character's exact arm cross-section radius and grab the live skin material
        float fallback_r = bicep_length * 0.115f;
        measured_arm_radius = procedural_limb.measure_segment_radius(raw_shoulder, shoulder, bicep_length, fallback_r);

        Material skin_mat = null;
        Renderer orig_rend = raw_shoulder != null ? raw_shoulder.GetComponentInChildren<Renderer>() : null;
        if (orig_rend != null) skin_mat = orig_rend.sharedMaterial;
        if (skin_mat == null && raw_elbow != null)
        {
            var er = raw_elbow.GetComponentInChildren<Renderer>();
            if (er != null) skin_mat = er.sharedMaterial;
        }
        if (skin_mat == null)
            skin_mat = Resources.Load<Material>("materials/standard_shader/skin");
        cached_skin_mat = skin_mat;

        // Create corrective half-angle elbow_joint bone (prevents elbow pinching/collapse even at 148 deg bend)
        elbow_joint = new GameObject("elbow_joint").transform;
        elbow_joint.SetParent(transform, false);
        sync_elbow_joint();

        initial_skin_tint = null;
        if (orig_rend != null)
        {
            var orig_skin = orig_rend.GetComponent<skin>();
            if (orig_skin != null) initial_skin_tint = orig_skin.color;
        }

        build_or_replace_procedural_arm(initial_skin_tint);

        // Disable ONLY the rigid bicep/forearm skin MeshRenderers (keep armor locators & hand attachments intact!)
        disable_limb_skin_renderers(raw_shoulder);
        disable_limb_skin_renderers(raw_elbow);
    }

    void build_or_replace_procedural_arm(Color? skin_tint)
    {
        if (measured_arm_radius <= 0f || shoulder == null || elbow == null || elbow_joint == null || hand == null) return;

        // Snapshot current bone transforms and briefly restore bind pose so bindposes stay exact
        Quaternion saved_s_rot = shoulder.rotation;
        Vector3 saved_e_pos = elbow.position;
        Quaternion saved_e_rot = elbow.rotation;
        if (initial_shoulder != null && initial_elbow != null)
        {
            shoulder.rotation = initial_shoulder.rotation;
            elbow.position = initial_elbow.position;
            elbow.rotation = initial_elbow.rotation;
            sync_elbow_joint();
        }

        if (procedural_arm_go != null)
        {
            var old_smr = procedural_arm_go.GetComponent<SkinnedMeshRenderer>();
            if (old_smr != null && old_smr.sharedMesh != null)
            {
                runtime_forearm_meshes.Remove(old_smr.sharedMesh);
                Destroy(old_smr.sharedMesh);
            }
            Destroy(procedural_arm_go);
            procedural_arm_go = null;
        }

        Mesh proc_mesh = procedural_limb.build_skinned_arm(
            transform, shoulder, elbow_joint, elbow, hand, measured_arm_radius, arm_muscle, cached_skin_mat, out SkinnedMeshRenderer smr);
        if (proc_mesh != null)
            runtime_forearm_meshes.Add(proc_mesh);
        if (smr != null)
        {
            procedural_arm_go = smr.gameObject;
            if (skin_tint.HasValue)
            {
                var new_skin = smr.GetComponent<skin>();
                if (new_skin != null) new_skin.color = skin_tint.Value;
            }
        }

        // Restore live pose immediately
        if (initial_shoulder != null && initial_elbow != null)
        {
            shoulder.rotation = saved_s_rot;
            elbow.position = saved_e_pos;
            elbow.rotation = saved_e_rot;
            sync_elbow_joint();
        }
    }

    /// <summary> Temporarily snaps shoulder & elbow to bind pose for procedural sleeve skinning. </summary>
    public void snap_to_rest_for_bind()
    {
        if (initial_shoulder == null || initial_elbow == null || shoulder == null || elbow == null) return;
        shoulder.rotation = initial_shoulder.rotation;
        elbow.position = initial_elbow.position;
        elbow.rotation = initial_elbow.rotation;
        sync_elbow_joint();
    }

    /// <summary> Live-updates the procedural skinned arm Muscle (0..1) morph
    /// and repositions the shoulder socket smoothly. </summary>
    public void set_arm_build(float muscle, Color? skin_tint = null)
    {
        arm_muscle = Mathf.Clamp01(muscle);
        if (use_procedural_mesh)
        {
            apply_shoulder_placement();
            if (measured_arm_radius > 0f)
                build_or_replace_procedural_arm(skin_tint);
        }
    }

    static void disable_limb_skin_renderers(Transform root)
    {
        if (root == null) return;
        foreach (var mr in root.GetComponentsInChildren<MeshRenderer>())
        {
            if (mr.GetComponentInParent<armour_locator>() != null) continue;
            mr.enabled = false;
        }
    }

    private void OnDestroy()
    {
        for (int i = 0; i < runtime_forearm_meshes.Count; ++i)
            if (runtime_forearm_meshes[i] != null) Destroy(runtime_forearm_meshes[i]);
        runtime_forearm_meshes.Clear();
        if (procedural_hand != null && procedural_hand.mesh != null)
        {
            Destroy(procedural_hand.mesh);
            procedural_hand.mesh = null;
        }
    }

    /// <summary> Smoothly returns the arm and wrist to their natural resting pose. </summary>
    public void return_to_rest(float degrees_per_sec = 360f)
    {
        if (initial_shoulder == null || initial_elbow == null) return;
        external_control_frame = Time.frameCount;
        controller = null;
        utils.rotate_towards(shoulder, initial_shoulder.rotation, Time.unscaledDeltaTime * degrees_per_sec);
        elbow.position = shoulder.position - shoulder.up * bicep_length;
        utils.rotate_towards(elbow, initial_elbow.rotation, Time.unscaledDeltaTime * degrees_per_sec);
        if (hand != null)
            hand.localRotation = Quaternion.Slerp(hand.localRotation, Quaternion.identity, Time.unscaledDeltaTime * 12f);
    }

    /// <summary> Rotates the wrist/hand joint relative to the forearm (for dynamic sword/axe angles). </summary>
    public void set_wrist_rotation(Quaternion local_rot)
    {
        if (hand != null)
            hand.localRotation = local_rot;
    }

    /// <summary> The arm follows the leg, so it looks like we're running </summary>
    void update_with_leg()
    {
        if (following == null) return;

        float s = swing_multiplier *
            Mathf.Sin(following.progress * Mathf.PI) *
            following.step_length_boost;

        Vector3 shoulder_forward = initial_shoulder.forward + initial_shoulder.up * s / 2f;
        utils.rotate_towards(shoulder, Quaternion.LookRotation(shoulder_forward, initial_shoulder.up), Time.deltaTime * 360f);

        elbow.position = shoulder.position - shoulder.up * bicep_length;

        if (s < -0.5f) s = -0.5f;
        Vector3 elbow_forward = initial_elbow.forward + initial_elbow.up * s;
        utils.rotate_towards(elbow, Quaternion.LookRotation(elbow_forward, initial_elbow.up), Time.deltaTime * 360f);
    }

    /// <summary> The arm grabs grab_position using 2-bone IK with a smooth circular anatomical elbow pole,
    /// optional manual elbow In/Out swivel (degrees), and physical shoulder + elbow joint limits. </summary>
    public void update_to_grab(Vector3 to_grab, float elbow_out_deg = 0f)
    {
        external_control_frame = Time.frameCount;
        Vector3 dvec = to_grab - shoulder.position;
        float d = dvec.magnitude;
        if (d < 1e-4f) return;

        Vector3 dir = dvec / d;

        float a = bicep_length;
        float b = forearm_length;
        // Physical elbow hinge limits: min flexion angle ~32 deg (cos=0.848), max extension ~170 deg (0.985*(a+b))
        float min_flex_d = Mathf.Sqrt(Mathf.Max(0f, a * a + b * b - 2f * a * b * 0.848f));
        float min_reach = Mathf.Max(Mathf.Abs(a - b) + 0.01f * (a + b), min_flex_d);
        float max_reach = 0.985f * (a + b);
        float d_clamped = Mathf.Clamp(d, min_reach, max_reach);

        // Shoulder-local target direction for dynamic anatomical elbow pole
        float ly = Vector3.Dot(dir, initial_shoulder.up);
        float lz = Vector3.Dot(dir, initial_shoulder.forward);

        // Low/mid pole matches resting/sword/T-pose angles; raising the arm overhead smoothly swings
        // the elbow pole outward & slightly forward in a circular arc instead of flipping over backward
        Vector3 low_pole = (-initial_shoulder.up - initial_shoulder.forward * 0.45f + initial_shoulder.right * (elbow_side * 0.12f)).normalized;
        Vector3 high_pole = (initial_shoulder.right * (elbow_side * 0.78f) - initial_shoulder.up * 0.42f + initial_shoulder.forward * 0.48f).normalized;
        float high_blend = Mathf.SmoothStep(0f, 1f, (ly - 0.15f) / 0.55f);
        Vector3 pole = Vector3.Slerp(low_pole, high_pole, high_blend);

        // When reaching behind the torso, flare the elbow smoothly outward around the ribs
        float back_blend = Mathf.SmoothStep(0f, 1f, (-lz - 0.25f) / 0.55f);
        if (back_blend > 1e-3f)
        {
            Vector3 back_pole = (initial_shoulder.right * (elbow_side * 0.65f) - initial_shoulder.up * 0.65f - initial_shoulder.forward * 0.38f).normalized;
            pole = Vector3.Slerp(pole, back_pole, back_blend * 0.6f);
        }

        Vector3 elbow_bend_dir = pole - Vector3.Dot(pole, dir) * dir;
        if (elbow_bend_dir.sqrMagnitude < 1e-4f)
        {
            Vector3 fallback = initial_shoulder.right * elbow_side;
            elbow_bend_dir = fallback - Vector3.Dot(fallback, dir) * dir;
        }
        elbow_bend_dir.Normalize();

        // Optional manual elbow In/Out swivel around the shoulder->hand axis (+ = outward/up, - = inward/tucked)
        if (Mathf.Abs(elbow_out_deg) > 1e-3f)
        {
            elbow_bend_dir = (Quaternion.AngleAxis(elbow_side * elbow_out_deg, dir) * elbow_bend_dir).normalized;
        }

        // Exact signed Law of Cosines for ideal 2-bone elbow position
        float d1 = (d_clamped * d_clamped + a * a - b * b) / (2f * d_clamped);
        float lambda = Mathf.Sqrt(Mathf.Max(0f, a * a - d1 * d1));
        Vector3 bicep_dir = (d1 * dir + lambda * elbow_bend_dir).normalized;

        // Enforce physical shoulder joint limits on bicep direction in initial_shoulder space
        float bx = Vector3.Dot(bicep_dir, initial_shoulder.right);
        float by = Vector3.Dot(bicep_dir, initial_shoulder.up);
        float bz = Vector3.Dot(bicep_dir, initial_shoulder.forward);
        bool shoulder_clamped = false;

        // 1. Backward extension limit: stricter overhead (~20 deg back) than low (~51 deg back)
        float min_bz = Mathf.Lerp(-0.78f, -0.35f, Mathf.SmoothStep(0f, 1f, (by - 0.15f) / 0.50f));
        if (bz < min_bz)
        {
            bz = min_bz;
            float rem = Mathf.Sqrt(Mathf.Max(0f, 1f - bz * bz));
            float xy_mag = Mathf.Sqrt(bx * bx + by * by);
            if (xy_mag > 1e-4f) { bx = bx / xy_mag * rem; by = by / xy_mag * rem; }
            else { bx = elbow_side * rem; by = 0f; }
            shoulder_clamped = true;
        }

        // 2. Torso clearance limit: elbow cannot clip inward through the ribs/back behind the frontal plane
        float out_x = bx * elbow_side;
        if (bz < 0.20f && out_x < -0.22f)
        {
            bx = -0.22f * elbow_side;
            float rem = Mathf.Sqrt(Mathf.Max(0f, 1f - bx * bx));
            float yz_mag = Mathf.Sqrt(by * by + bz * bz);
            if (yz_mag > 1e-4f) { by = by / yz_mag * rem; bz = bz / yz_mag * rem; }
            else { by = -rem; bz = 0f; }
            shoulder_clamped = true;
        }

        if (shoulder_clamped)
        {
            bicep_dir = (initial_shoulder.right * bx + initial_shoulder.up * by + initial_shoulder.forward * bz).normalized;
        }

        elbow.position = shoulder.position + bicep_dir * a;
        Vector3 ref_right = Vector3.Cross(dir, elbow_bend_dir);
        Vector3 target_pos;
        Vector3 right;

        if (!shoulder_clamped)
        {
            target_pos = shoulder.position + dir * d_clamped;
            right = ref_right;
        }
        else
        {
            // Keep forearm physically hinged at the elbow (32..172 deg) when shoulder hits its physical limit
            Vector3 fore_raw = to_grab - elbow.position;
            Vector3 fore_dir = fore_raw.sqrMagnitude > 1e-5f ? fore_raw.normalized : bicep_dir;

            // Clamp inner angle between (-bicep_dir) and fore_dir to [32 deg, 172 deg]
            float cos_ang = Vector3.Dot(-bicep_dir, fore_dir);
            const float COS_MIN_ANGLE = 0.848f;  // 32 deg min flexion
            const float COS_MAX_ANGLE = -0.990f; // 172 deg max extension
            if (cos_ang > COS_MIN_ANGLE || cos_ang < COS_MAX_ANGLE)
            {
                float clamped_cos = Mathf.Clamp(cos_ang, COS_MAX_ANGLE, COS_MIN_ANGLE);
                float clamped_sin = Mathf.Sqrt(Mathf.Max(0f, 1f - clamped_cos * clamped_cos));
                Vector3 perp = fore_dir - Vector3.Dot(fore_dir, -bicep_dir) * (-bicep_dir);
                if (perp.sqrMagnitude < 1e-4f)
                    perp = -elbow_bend_dir - Vector3.Dot(-elbow_bend_dir, bicep_dir) * bicep_dir;
                fore_dir = (-bicep_dir * clamped_cos + perp.normalized * clamped_sin).normalized;
            }

            target_pos = elbow.position + fore_dir * b;

            // Recompute hinge right vector consistently without flipping hemisphere
            Vector3 bend_plane_n = Vector3.Cross(fore_dir, bicep_dir);
            if (bend_plane_n.sqrMagnitude > 1e-4f)
            {
                bend_plane_n.Normalize();
                right = Vector3.Dot(bend_plane_n, ref_right) >= 0f ? bend_plane_n : -bend_plane_n;
            }
            else
            {
                right = ref_right;
            }
        }

        Vector3 shoulder_up = shoulder.position - elbow.position;
        Vector3 sholder_fw = Vector3.Cross(right, shoulder_up);
        if (sholder_fw.sqrMagnitude > 1e-6f)
            shoulder.rotation = Quaternion.LookRotation(sholder_fw, shoulder_up);

        Vector3 elbow_up = elbow.position - target_pos;
        Vector3 elbow_fw = Vector3.Cross(right, elbow_up);
        if (elbow_fw.sqrMagnitude > 1e-6f)
            elbow.rotation = Quaternion.LookRotation(elbow_fw, elbow_up);

        sync_elbow_joint();
    }

    public Vector3 nearest_in_reach(Vector3 target)
    {
        Vector3 dvec = target - shoulder.transform.position;
        float max_reach = 0.985f * total_length;
        if (dvec.magnitude > max_reach)
            dvec = dvec.normalized * max_reach;
        return dvec + shoulder.transform.position;
    }

    private void OnDrawGizmos()
    {
        controller?.draw_arm_control_gizmos();

        if (shoulder != null && elbow != null)
        {
            Gizmos.color = Color.blue;
            Gizmos.DrawLine(shoulder.position, elbow.position);
        }

        if (elbow != null && hand != null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawLine(elbow.position, hand.position);
        }

        if (to_grab != null)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(to_grab.position, 0.05f);
        }
    }

#if UNITY_EDITOR
    [UnityEditor.CanEditMultipleObjects()]
    [UnityEditor.CustomEditor(typeof(arm))]
    class editor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();
            if (UnityEditor.EditorGUILayout.Toggle("auto setup", false))
            {
                var a = (arm)target;
                foreach (Transform t in a.transform)
                {
                    if (t.name.Contains("upper") || t.name.Contains("shoulder")) a.shoulder = t;
                    else if (t.name.Contains("lower") || t.name.Contains("elbow")) a.elbow = t;
                    else if (t.name.Contains("hand")) a.hand = t;
                }
            }
        }
    }
#endif

}
