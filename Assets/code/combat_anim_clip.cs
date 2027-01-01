using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary> Data-driven keypoint system for procedural melee animations.
/// Each attack is defined as an ordered sequence of keypoints (time 0..1) specifying
/// shoulder-relative hand offsets, wrist/blade rotation, off-hand balance, and torso twist. </summary>
public class combat_anim_clip
{
    public struct keypoint
    {
        public float time;              // Normalized time in [0, 1]
        public Vector3 hand_offset;     // Active hand target relative to shoulder: (right, up, forward) * arm_length
        public Vector3 wrist_euler;     // Wrist/blade local rotation offset (pitch, yaw, roll) in degrees
        public Vector3 offhand_offset;  // Off-hand balance target relative to off-shoulder: (right, up, forward) * arm_length
        public float torso_twist;       // Torso yaw twist in degrees (+ coils right, - swings left)
        public float elbow_out;         // Elbow swivel in degrees (- = tucked inward, 0 = auto, + = flared outward)

        public keypoint(float time, Vector3 hand_offset, Vector3 wrist_euler, Vector3 offhand_offset, float torso_twist, float elbow_out = 0f)
        {
            this.time = time;
            this.hand_offset = hand_offset;
            this.wrist_euler = wrist_euler;
            this.offhand_offset = offhand_offset;
            this.torso_twist = torso_twist;
            this.elbow_out = elbow_out;
        }
    }

    public struct sampled_pose
    {
        public Vector3 hand_offset;
        public Quaternion wrist_rot;
        public Vector3 offhand_offset;
        public float torso_twist;
        public float elbow_out;
    }

    public readonly melee_fight.ATTACK_TYPE attack_type;
    public readonly bool use_left_arm;
    public readonly float impact_time;
    public readonly keypoint[] keypoints;

    public combat_anim_clip(melee_fight.ATTACK_TYPE attack_type, bool use_left_arm, float impact_time, params keypoint[] keypoints)
    {
        this.attack_type = attack_type;
        this.use_left_arm = use_left_arm;
        this.impact_time = impact_time;
        this.keypoints = keypoints;
    }

    /// <summary> Smoothly samples the clip at normalized phase [0..1] using a non-uniform
    /// C1 Catmull-Rom (cubic Hermite) spline so swings flow continuously through KP 1 -> 2 -> 3
    /// without braking to zero velocity at impact, while easing smoothly out of and into guard. </summary>
    public sampled_pose sample(float phase)
    {
        phase = Mathf.Clamp01(phase);
        int n = keypoints.Length;
        if (n == 0) return default;
        if (n == 1)
        {
            return new sampled_pose
            {
                hand_offset = keypoints[0].hand_offset,
                wrist_rot = Quaternion.Euler(keypoints[0].wrist_euler),
                offhand_offset = keypoints[0].offhand_offset,
                torso_twist = keypoints[0].torso_twist,
                elbow_out = keypoints[0].elbow_out
            };
        }

        int i = n - 2;
        for (int k = 0; k < n - 1; ++k)
        {
            if (phase >= keypoints[k].time && phase <= keypoints[k + 1].time)
            {
                i = k;
                break;
            }
        }

        keypoint k1 = keypoints[i];
        keypoint k2 = keypoints[i + 1];
        float dt = Mathf.Max(k2.time - k1.time, 1e-4f);
        float u = Mathf.Clamp01((phase - k1.time) / dt);

        // Cubic Hermite basis functions
        float u2 = u * u;
        float u3 = u2 * u;
        float h00 = 2f * u3 - 3f * u2 + 1f;
        float h10 = u3 - 2f * u2 + u;
        float h01 = -2f * u3 + 3f * u2;
        float h11 = u3 - u2;

        bool has_prev = i > 0;
        bool has_next = (i + 2) < n;
        keypoint k0 = has_prev ? keypoints[i - 1] : k1;
        keypoint k3 = has_next ? keypoints[i + 2] : k2;

        // Non-uniform time-based Catmull-Rom tangents (zero velocity at guard endpoints 0 and n-1)
        float span1 = has_prev ? Mathf.Max(k2.time - k0.time, 1e-4f) : 1f;
        float span2 = has_next ? Mathf.Max(k3.time - k1.time, 1e-4f) : 1f;

        Vector3 m1_hand = has_prev ? (k2.hand_offset - k0.hand_offset) / span1 : Vector3.zero;
        Vector3 m2_hand = has_next ? (k3.hand_offset - k1.hand_offset) / span2 : Vector3.zero;

        Vector3 m1_off = has_prev ? (k2.offhand_offset - k0.offhand_offset) / span1 : Vector3.zero;
        Vector3 m2_off = has_next ? (k3.offhand_offset - k1.offhand_offset) / span2 : Vector3.zero;

        float m1_twist = has_prev ? (k2.torso_twist - k0.torso_twist) / span1 : 0f;
        float m2_twist = has_next ? (k3.torso_twist - k1.torso_twist) / span2 : 0f;

        float m1_elbow = has_prev ? (k2.elbow_out - k0.elbow_out) / span1 : 0f;
        float m2_elbow = has_next ? (k3.elbow_out - k1.elbow_out) / span2 : 0f;

        // Hemisphere-aligned 4D cubic Hermite on wrist quaternions (C1 smooth, gimbal-lock free)
        Quaternion q1 = Quaternion.Euler(k1.wrist_euler);
        Quaternion q2 = Quaternion.Euler(k2.wrist_euler);
        if (Quaternion.Dot(q1, q2) < 0f) q2 = negate_quat(q2);
        Quaternion q0 = has_prev ? Quaternion.Euler(k0.wrist_euler) : q1;
        if (Quaternion.Dot(q0, q1) < 0f) q0 = negate_quat(q0);
        Quaternion q3 = has_next ? Quaternion.Euler(k3.wrist_euler) : q2;
        if (Quaternion.Dot(q2, q3) < 0f) q3 = negate_quat(q3);

        Vector4 v0 = quat_to_vec4(q0);
        Vector4 v1 = quat_to_vec4(q1);
        Vector4 v2 = quat_to_vec4(q2);
        Vector4 v3 = quat_to_vec4(q3);

        Vector4 m1_q = has_prev ? (v2 - v0) / span1 : Vector4.zero;
        Vector4 m2_q = has_next ? (v3 - v1) / span2 : Vector4.zero;
        Vector4 vq = h00 * v1 + h10 * (dt * m1_q) + h01 * v2 + h11 * (dt * m2_q);
        Quaternion wrist = vq.sqrMagnitude > 1e-6f
            ? new Quaternion(vq.x, vq.y, vq.z, vq.w).normalized
            : Quaternion.Slerp(q1, q2, u);

        return new sampled_pose
        {
            hand_offset = h00 * k1.hand_offset + h10 * (dt * m1_hand) + h01 * k2.hand_offset + h11 * (dt * m2_hand),
            wrist_rot = wrist,
            offhand_offset = h00 * k1.offhand_offset + h10 * (dt * m1_off) + h01 * k2.offhand_offset + h11 * (dt * m2_off),
            torso_twist = h00 * k1.torso_twist + h10 * (dt * m1_twist) + h01 * k2.torso_twist + h11 * (dt * m2_twist),
            elbow_out = h00 * k1.elbow_out + h10 * (dt * m1_elbow) + h01 * k2.elbow_out + h11 * (dt * m2_elbow)
        };
    }

    static Quaternion negate_quat(Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, -q.w);
    static Vector4 quat_to_vec4(Quaternion q) => new Vector4(q.x, q.y, q.z, q.w);

    //########################//
    // GUARD & ATTACK LIBRARY //
    //########################//

    public struct stance_pose
    {
        public Vector3 right_hand;
        public Vector3 right_wrist;
        public float right_grip;      // 0 = flat open hand, 1 = full closed circle/grip with thumb
        public float right_elbow_out; // -90 = tucked in, 0 = auto, +90 = flared out
        public Vector3 left_hand;
        public Vector3 left_wrist;
        public float left_grip;
        public float left_elbow_out;
        public float torso_yaw;

        public stance_pose(
            Vector3 right_hand, Vector3 right_wrist, float right_grip,
            Vector3 left_hand, Vector3 left_wrist, float left_grip,
            float torso_yaw,
            float right_elbow_out = 0f, float left_elbow_out = 0f)
        {
            this.right_hand = right_hand;
            this.right_wrist = right_wrist;
            this.right_grip = right_grip;
            this.right_elbow_out = right_elbow_out;
            this.left_hand = left_hand;
            this.left_wrist = left_wrist;
            this.left_grip = left_grip;
            this.left_elbow_out = left_elbow_out;
            this.torso_yaw = torso_yaw;
        }
    }

    // Short-sword guard: user-tuned athletic low-forward sword guard & braced left off-hand
    public static readonly Vector3 SWORD_GUARD_HAND = new Vector3(0.25f, -0.45f, 0.50f);
    public static readonly Vector3 SWORD_GUARD_WRIST = new Vector3(2.8f, 6.2f, -8f);
    public static readonly Vector3 SWORD_GUARD_OFF = new Vector3(0.03f, -0.11f, 0.42f);

    // Axe guard: user-tuned balanced forward axe guard & braced left off-hand
    public static readonly Vector3 AXE_GUARD_HAND = new Vector3(0.03f, -0.07f, 0.60f);
    public static readonly Vector3 AXE_GUARD_WRIST = new Vector3(45.7f, 18.6f, -0.5f);
    public static readonly Vector3 AXE_GUARD_OFF = new Vector3(-0.23f, -0.11f, 0.52f);
    public static readonly Vector3 AXE_GUARD_OFF_WRIST = new Vector3(0f, 2.1f, 6.2f);

    // Fists boxer guard: user-tuned tight high guard
    public static readonly Vector3 FISTS_GUARD_RIGHT = new Vector3(-0.14f, 0.17f, 0.55f);
    public static readonly Vector3 FISTS_GUARD_LEFT = new Vector3(0.22f, 0.14f, 0.53f);
    public const float FISTS_GUARD_RIGHT_ELBOW_OUT = -8.5f;
    public const float FISTS_GUARD_LEFT_ELBOW_OUT = 10.4f;

    static Dictionary<melee_fight.ATTACK_TYPE, combat_anim_clip> _clips;
    static Dictionary<melee_fight.COMBAT_STANCE, stance_pose> _stances;

    static stance_pose default_stance_pose(melee_fight.COMBAT_STANCE stance)
    {
        switch (stance)
        {
            case melee_fight.COMBAT_STANCE.SWORD:
                return new stance_pose(SWORD_GUARD_HAND, SWORD_GUARD_WRIST, 0.91f, SWORD_GUARD_OFF, Vector3.zero, 0.77f, 12f);
            case melee_fight.COMBAT_STANCE.AXE:
                return new stance_pose(AXE_GUARD_HAND, AXE_GUARD_WRIST, 0.90f, AXE_GUARD_OFF, AXE_GUARD_OFF_WRIST, 0.52f, 0f);
            default:
                return new stance_pose(
                    FISTS_GUARD_RIGHT, Vector3.zero, 1.00f,
                    FISTS_GUARD_LEFT, Vector3.zero, 1.00f,
                    10f,
                    FISTS_GUARD_RIGHT_ELBOW_OUT, FISTS_GUARD_LEFT_ELBOW_OUT);
        }
    }

    static void ensure_stances()
    {
        if (_stances != null) return;
        _stances = new Dictionary<melee_fight.COMBAT_STANCE, stance_pose>
        {
            [melee_fight.COMBAT_STANCE.SWORD] = default_stance_pose(melee_fight.COMBAT_STANCE.SWORD),
            [melee_fight.COMBAT_STANCE.AXE] = default_stance_pose(melee_fight.COMBAT_STANCE.AXE),
            [melee_fight.COMBAT_STANCE.FISTS] = default_stance_pose(melee_fight.COMBAT_STANCE.FISTS)
        };
    }

    public static stance_pose get_stance_pose(melee_fight.COMBAT_STANCE stance)
    {
        ensure_stances();
        return _stances[stance];
    }

    /// <summary> Updates a stance's live guard hand positions/wrists/torso yaw and keeps all attack
    /// clips for that stance synced at t=0, t=1, and off-hand guard so attacks flow seamlessly. </summary>
    public static void set_stance_pose(melee_fight.COMBAT_STANCE stance, stance_pose pose)
    {
        ensure_stances();
        _stances[stance] = pose;

        if (_clips == null) init_clips();
        foreach (var atk in melee_fight.attacks_for_stance(stance))
        {
            if (!_clips.TryGetValue(atk, out var clip) || clip.keypoints.Length < 2) continue;

            Vector3 active_guard = clip.use_left_arm ? pose.left_hand : pose.right_hand;
            Vector3 active_wrist = clip.use_left_arm ? pose.left_wrist : pose.right_wrist;
            float active_elbow = clip.use_left_arm ? pose.left_elbow_out : pose.right_elbow_out;
            Vector3 off_guard = clip.use_left_arm ? pose.right_hand : pose.left_hand;

            // Keep start (t=0) and end (t=1) keypoints matched to live guard pose
            var k0 = clip.keypoints[0];
            k0.hand_offset = active_guard;
            k0.wrist_euler = active_wrist;
            k0.offhand_offset = off_guard;
            k0.elbow_out = active_elbow;
            clip.keypoints[0] = k0;

            int last = clip.keypoints.Length - 1;
            var kn = clip.keypoints[last];
            kn.hand_offset = active_guard;
            kn.wrist_euler = active_wrist;
            kn.offhand_offset = off_guard;
            kn.elbow_out = active_elbow;
            clip.keypoints[last] = kn;

            // Keep off-hand steady at the updated off-hand guard position during interior keypoints
            for (int i = 1; i < last; ++i)
            {
                var ki = clip.keypoints[i];
                ki.offhand_offset = off_guard;
                clip.keypoints[i] = ki;
            }
        }
    }

    public static void reset_stance_pose(melee_fight.COMBAT_STANCE stance)
    {
        set_stance_pose(stance, default_stance_pose(stance));
    }

    public static combat_anim_clip get(melee_fight.ATTACK_TYPE atk)
    {
        if (_clips == null) init_clips();
        return _clips[atk];
    }

    public static Quaternion guard_wrist_rot(melee_fight.COMBAT_STANCE stance, bool is_right = true)
    {
        var p = get_stance_pose(stance);
        return Quaternion.Euler(is_right ? p.right_wrist : p.left_wrist);
    }

    static void init_clips()
    {
        _clips = new Dictionary<melee_fight.ATTACK_TYPE, combat_anim_clip>
        {
            // ========= SWORD (3 ATTACKS) — only the sword arm moves; off-hand stays steady in guard =========

            // 1. Diagonal Slash: KP1 Windup -> KP2 Impact -> KP3 Follow-through
            [melee_fight.ATTACK_TYPE.SWORD_DIAGONAL_SLASH] = new combat_anim_clip(
                melee_fight.ATTACK_TYPE.SWORD_DIAGONAL_SLASH, false, 0.50f,
                new keypoint(0.00f, SWORD_GUARD_HAND, SWORD_GUARD_WRIST, SWORD_GUARD_OFF, 0f),
                new keypoint(0.32f, new Vector3(0.54f, 0.58f, -0.18f), new Vector3(28.1f, 103.1f, 7.2f), SWORD_GUARD_OFF, 22f),
                new keypoint(0.50f, new Vector3(0.07f, 0.04f, 0.88f), new Vector3(80.6f, 39.2f, 1.8f), SWORD_GUARD_OFF, -13f),
                new keypoint(0.68f, new Vector3(-0.86f, -0.26f, 0.76f), new Vector3(60.4f, 85.9f, 7f), SWORD_GUARD_OFF, -30.6f),
                new keypoint(1.00f, SWORD_GUARD_HAND, SWORD_GUARD_WRIST, SWORD_GUARD_OFF, 0f)
            ),

            // 2. Horizontal Slash: KP1 Wide Windup -> KP2 Level Impact -> KP3 Follow-through
            [melee_fight.ATTACK_TYPE.SWORD_HORIZONTAL_SLASH] = new combat_anim_clip(
                melee_fight.ATTACK_TYPE.SWORD_HORIZONTAL_SLASH, false, 0.50f,
                new keypoint(0.00f, SWORD_GUARD_HAND, SWORD_GUARD_WRIST, SWORD_GUARD_OFF, 0f),
                new keypoint(0.34f, new Vector3(-0.84f, -0.17f, 0.34f), new Vector3(70f, 76.4f, -1.1f), SWORD_GUARD_OFF, -57.5f),
                new keypoint(0.50f, new Vector3(-0.50f, 0.04f, 1.20f), new Vector3(70f, 82.6f, 3f), SWORD_GUARD_OFF, -19.3f),
                new keypoint(0.68f, new Vector3(0.71f, 0.00f, 0.67f), new Vector3(70f, 95.2f, 0.8f), SWORD_GUARD_OFF, 10.8f),
                new keypoint(1.00f, SWORD_GUARD_HAND, SWORD_GUARD_WRIST, SWORD_GUARD_OFF, 0f)
            ),

            // 3. Stab (Thrust): KP1 Chamber -> KP2 Full Thrust -> KP3 Hold/Recoil
            [melee_fight.ATTACK_TYPE.SWORD_STAB] = new combat_anim_clip(
                melee_fight.ATTACK_TYPE.SWORD_STAB, false, 0.48f,
                new keypoint(0.00f, SWORD_GUARD_HAND, SWORD_GUARD_WRIST, SWORD_GUARD_OFF, 0f),
                new keypoint(0.30f, new Vector3(0.47f, -0.72f, 0.01f), new Vector3(128.3f, -161.4f, 153.1f), SWORD_GUARD_OFF, 21.4f),
                new keypoint(0.48f, new Vector3(-0.22f, -0.36f, 0.68f), new Vector3(80f, 0f, 0f), SWORD_GUARD_OFF, -18f),
                new keypoint(0.66f, new Vector3(-0.19f, -0.04f, 0.99f), new Vector3(80f, 0f, 0f), SWORD_GUARD_OFF, -50f),
                new keypoint(1.00f, SWORD_GUARD_HAND, SWORD_GUARD_WRIST, SWORD_GUARD_OFF, 0f)
            ),

            // ========= AXE (3 ATTACKS) =========

            // 1. Overhead Cleave
            [melee_fight.ATTACK_TYPE.AXE_OVERHEAD_CLEAVE] = new combat_anim_clip(
                melee_fight.ATTACK_TYPE.AXE_OVERHEAD_CLEAVE, false, 0.52f,
                new keypoint(0.00f, AXE_GUARD_HAND, AXE_GUARD_WRIST, AXE_GUARD_OFF, 0f),
                new keypoint(0.40f, new Vector3(0.12f, 0.80f, 0.26f), new Vector3(11.9f, 70.3f, 0f), AXE_GUARD_OFF, 18f),
                new keypoint(0.52f, new Vector3(-0.14f, 0.02f, 1.20f), new Vector3(69.5f, 16.6f, 4.1f), AXE_GUARD_OFF, -27.7f),
                new keypoint(0.70f, new Vector3(-0.06f, -0.46f, 1.20f), new Vector3(82f, 0f, 0f), AXE_GUARD_OFF, -22f),
                new keypoint(1.00f, AXE_GUARD_HAND, AXE_GUARD_WRIST, AXE_GUARD_OFF, 0f)
            ),

            // 2. Right Sweep (AXE_RIGHT_SWEEP)
            [melee_fight.ATTACK_TYPE.AXE_RIGHT_SWEEP] = new combat_anim_clip(
                melee_fight.ATTACK_TYPE.AXE_RIGHT_SWEEP, false, 0.52f,
                new keypoint(0.00f, AXE_GUARD_HAND, AXE_GUARD_WRIST, AXE_GUARD_OFF, 0f),
                new keypoint(0.40f, new Vector3(0.61f, 0.04f, -0.05f), new Vector3(-6.6f, 97.9f, -5.2f), AXE_GUARD_OFF, 32f),
                new keypoint(0.52f, new Vector3(0.39f, 0.04f, 1.04f), new Vector3(80.3f, 113.6f, -1.1f), AXE_GUARD_OFF, -24f),
                new keypoint(0.72f, new Vector3(-0.72f, 0.10f, 1.20f), new Vector3(99f, 14.9f, -86.1f), AXE_GUARD_OFF, -37.4f),
                new keypoint(1.00f, AXE_GUARD_HAND, AXE_GUARD_WRIST, AXE_GUARD_OFF, 0f)
            ),

            // 3. Left Sweep (AXE_LEFT_SWEEP)
            [melee_fight.ATTACK_TYPE.AXE_LEFT_SWEEP] = new combat_anim_clip(
                melee_fight.ATTACK_TYPE.AXE_LEFT_SWEEP, false, 0.46f,
                new keypoint(0.00f, AXE_GUARD_HAND, AXE_GUARD_WRIST, AXE_GUARD_OFF, 0f),
                new keypoint(0.28f, new Vector3(-0.81f, 0.70f, 0.30f), new Vector3(84.3f, -34.7f, -61.6f), AXE_GUARD_OFF, -32f),
                new keypoint(0.46f, new Vector3(-0.47f, 0.34f, 1.20f), new Vector3(95f, -22.1f, -18.8f), AXE_GUARD_OFF, -30.4f),
                new keypoint(0.66f, new Vector3(0.03f, -0.26f, 1.20f), new Vector3(74f, -63.1f, 7.8f), AXE_GUARD_OFF, 5.3f),
                new keypoint(1.00f, AXE_GUARD_HAND, AXE_GUARD_WRIST, AXE_GUARD_OFF, 0f)
            ),

            // ========= FISTS (3 ATTACKS) =========

            [melee_fight.ATTACK_TYPE.FISTS_LEFT_JAB] = new combat_anim_clip(
                melee_fight.ATTACK_TYPE.FISTS_LEFT_JAB, true, 0.42f,
                new keypoint(0.00f, FISTS_GUARD_LEFT, Vector3.zero, FISTS_GUARD_RIGHT, 0f, FISTS_GUARD_LEFT_ELBOW_OUT),
                new keypoint(0.22f, new Vector3(-0.04f, 0.07f, 0.21f), Vector3.zero, FISTS_GUARD_RIGHT, -36.3f, -29.2f),
                new keypoint(0.42f, new Vector3(0.06f, 0.18f, 0.81f), Vector3.zero, FISTS_GUARD_RIGHT, 14f, 0f),
                new keypoint(0.64f, new Vector3(0.06f, 0.18f, 1.20f), Vector3.zero, FISTS_GUARD_RIGHT, 31.2f, 0f),
                new keypoint(1.00f, FISTS_GUARD_LEFT, Vector3.zero, FISTS_GUARD_RIGHT, 0f, FISTS_GUARD_LEFT_ELBOW_OUT)
            ),

            [melee_fight.ATTACK_TYPE.FISTS_RIGHT_CROSS] = new combat_anim_clip(
                melee_fight.ATTACK_TYPE.FISTS_RIGHT_CROSS, false, 0.48f,
                new keypoint(0.00f, FISTS_GUARD_RIGHT, Vector3.zero, FISTS_GUARD_LEFT, 0f, FISTS_GUARD_RIGHT_ELBOW_OUT),
                new keypoint(0.28f, new Vector3(0.13f, -0.04f, 0.41f), new Vector3(0f, 0f, -11.3f), FISTS_GUARD_LEFT, 20f, 27.6f),
                new keypoint(0.48f, new Vector3(-0.04f, 0.16f, 0.98f), new Vector3(7.5f, 3.8f, -15.1f), FISTS_GUARD_LEFT, -22f, 0f),
                new keypoint(0.68f, new Vector3(-0.04f, 0.14f, 1.03f), Vector3.zero, FISTS_GUARD_LEFT, -60f, 0f),
                new keypoint(1.00f, FISTS_GUARD_RIGHT, Vector3.zero, FISTS_GUARD_LEFT, 0f, FISTS_GUARD_RIGHT_ELBOW_OUT)
            ),

            [melee_fight.ATTACK_TYPE.FISTS_RIGHT_HOOK] = new combat_anim_clip(
                melee_fight.ATTACK_TYPE.FISTS_RIGHT_HOOK, false, 0.50f,
                new keypoint(0.00f, FISTS_GUARD_RIGHT, Vector3.zero, FISTS_GUARD_LEFT, 0f, FISTS_GUARD_RIGHT_ELBOW_OUT),
                new keypoint(0.32f, new Vector3(0.47f, 0.23f, -0.05f), Vector3.zero, FISTS_GUARD_LEFT, 26f, 65.8f),
                new keypoint(0.50f, new Vector3(0.40f, 0.17f, 0.72f), Vector3.zero, FISTS_GUARD_LEFT, -28f, 54.7f),
                new keypoint(0.68f, new Vector3(-0.38f, 0.11f, 0.81f), new Vector3(-32f, -9.4f, 0f), FISTS_GUARD_LEFT, -60f, 71.6f),
                new keypoint(1.00f, FISTS_GUARD_RIGHT, Vector3.zero, FISTS_GUARD_LEFT, 0f, FISTS_GUARD_RIGHT_ELBOW_OUT)
            )
        };
    }
}
