using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class melee_fight : character_interactable
{
    const float WINDUP_END = 0.35f;
    const float IMPACT_PHASE = 0.50f;

    character fighting => GetComponentInParent<character>();
    public override string task_summary() => "Fighting " + utils.a_or_an(fighting.display_name, true);

    float phase_me = 0f;
    float phase_target = 0f;
    bool swoosh_played_me = false;
    bool swoosh_played_target = false;
    bool hit_landed_me = false;
    bool hit_landed_target = false;
    int swing_index_me = 0;
    int swing_index_target = 0;

    protected override void on_assign(character c)
    {
        phase_me = 0f;
        phase_target = 0.25f; // Offset slightly so both combatants don't swing in lockstep
        swoosh_played_me = false;
        swoosh_played_target = false;
        hit_landed_me = false;
        hit_landed_target = false;
        swing_index_me = 0;
        swing_index_target = 0;

        if (c is settler s)
            s.set_held_combat_weapon(s.equipped_melee_weapon(), drawn: true);
    }

    protected override void on_unassign(character c)
    {
        base.on_unassign(c);
        weapon_trail.clear_on(c);
        set_combat_posture(c, false, COMBAT_STANCE.FISTS);
        if (c != null)
        {
            foreach (var a in c.GetComponentsInChildren<arm>())
                a.set_hand_grip(0.22f);
        }
        if (c is settler s)
            s.set_held_combat_weapon(s.equipped_melee_weapon(), drawn: false);
    }

    static int effective_damage(character attacker, out melee_weapon weapon)
    {
        weapon = attacker.equipped_melee_weapon();
        return weapon != null ? attacker.attack_damage + weapon.damage : attacker.attack_damage;
    }

    static float effective_attack_time(character attacker, melee_weapon weapon)
    {
        var stance = stance_for_weapon(weapon);
        if (stance == COMBAT_STANCE.AXE)
            return Mathf.Clamp((weapon != null ? weapon.swing_time : 0.7f) * 1.85f, 1.05f, 1.45f);
        if (stance == COMBAT_STANCE.SWORD)
            return Mathf.Clamp((weapon != null ? weapon.swing_time : 0.6f) * 1.75f, 0.90f, 1.25f);
        return Mathf.Clamp(attacker.attack_time * 1.2f, 0.85f, 1.35f);
    }

    static float hitstop_duration(int damage, bool has_weapon, bool is_killing_blow)
    {
        if (is_killing_blow) return 0.095f;
        if (has_weapon || damage >= 35) return 0.065f;
        if (damage >= 15) return 0.045f;
        return 0.030f;
    }

    static float impact_weight(int damage, bool has_weapon, bool is_killing_blow)
    {
        if (is_killing_blow) return 1.6f;
        if (has_weapon || damage >= 35) return 1.25f;
        if (damage >= 15) return 0.95f;
        return 0.7f;
    }

    static void apply_impact(character attacker, character defender, int damage, melee_weapon weapon)
    {
        bool has_weapon = weapon != null;
        COMBAT_STANCE stance = stance_for_weapon(weapon);

        defender.take_damage(damage);
        bool killing_blow = defender.is_dead;
        float freeze = hitstop_duration(damage, has_weapon, killing_blow);
        float weight = impact_weight(damage, has_weapon, killing_blow);

        Vector3 hit_dir = defender.transform.position - attacker.transform.position;
        Vector3 contact_point = Vector3.Lerp(attacker.transform.position, defender.transform.position, 0.65f)
            + Vector3.up * (defender.height * 0.65f);

        // Layer 1: Freeze both attacker and defender briefly on exact contact frame
        attacker.apply_hitstop(freeze);
        defender.apply_hitstop(freeze);

        // Layer 2: Attacker impact flash, trail peak pulse, and crisp non-star contact VFX
        combat_feedback.get_or_add(attacker).trigger_flash(new Color(1f, 0.95f, 0.8f, 1f), 0.055f);
        weapon_trail.pulse_impact_on(attacker);
        combat_feedback.spawn_impact_sparks(contact_point, hit_dir, weight);

        // Layer 3: Target damage flash, squash & stretch, and clamped knockback
        combat_feedback.get_or_add(defender).play_hit_reaction(hit_dir, weight);

        // Layer 4: Layered procedural + in-game impact audio
        combat_audio.play_hit(contact_point, stance, weight, defender, killing_blow);
    }

    protected override STAGE_RESULT on_interact(character c, int stage)
    {
        if (fighting == null) return STAGE_RESULT.TASK_COMPLETE;
        if (fighting.is_dead) return STAGE_RESULT.TASK_COMPLETE;

        int dmg_me = effective_damage(c, out melee_weapon weapon_me);
        int dmg_target = effective_damage(fighting, out melee_weapon weapon_target);

        // Keep the settler's visual sword drawn & synced during combat
        if (c is settler s) s.set_held_combat_weapon(weapon_me, drawn: true);

        float time_me = effective_attack_time(c, weapon_me);
        float time_target = effective_attack_time(fighting, weapon_target);

        COMBAT_STANCE stance_me = stance_for_weapon(weapon_me);
        ATTACK_TYPE[] attacks_me = attacks_for_stance(stance_me);
        ATTACK_TYPE atk_me = attacks_me[Mathf.Abs(swing_index_me) % attacks_me.Length];
        var clip_me = combat_anim_clip.get(atk_me);

        // Advance settler/attacker swing only when not frozen in hitstop
        if (!c.in_hitstop)
        {
            phase_me += Time.deltaTime / time_me;
            float release_me = clip_me.keypoints.Length > 1 ? clip_me.keypoints[1].time : WINDUP_END;
            float follow_me = clip_me.keypoints.Length > 3 ? clip_me.keypoints[3].time : 0.72f;

            if (!swoosh_played_me && phase_me >= release_me)
            {
                swoosh_played_me = true;
                combat_audio.play_swing(c.transform.position + Vector3.up * 1.1f, stance_me, atk_me);
            }
            if (!hit_landed_me && phase_me >= clip_me.impact_time)
            {
                hit_landed_me = true;
                apply_impact(c, fighting, dmg_me, weapon_me);
                if (fighting.is_dead)
                {
                    weapon_trail.set_emitting_on(c, false);
                    return STAGE_RESULT.TASK_COMPLETE;
                }
            }
            if (phase_me >= 1f)
            {
                phase_me -= 1f;
                swoosh_played_me = false;
                hit_landed_me = false;
                swing_index_me++;
            }

            bool trail_active_me = phase_me >= release_me - 0.03f && phase_me <= follow_me + 0.06f;
            weapon_trail.set_emitting_on(c, trail_active_me, stance_me == COMBAT_STANCE.FISTS, clip_me.use_left_arm);
            play_fight_animation(c, fighting, phase_me, swing_index_me, weapon_me);
        }

        COMBAT_STANCE stance_target = stance_for_weapon(weapon_target);
        ATTACK_TYPE[] attacks_target = attacks_for_stance(stance_target);
        ATTACK_TYPE atk_target = attacks_target[Mathf.Abs(swing_index_target) % attacks_target.Length];
        var clip_target = combat_anim_clip.get(atk_target);

        // Advance enemy/target swing only when not frozen in hitstop
        if (!fighting.in_hitstop)
        {
            phase_target += Time.deltaTime / time_target;
            float release_t = clip_target.keypoints.Length > 1 ? clip_target.keypoints[1].time : WINDUP_END;

            if (!swoosh_played_target && phase_target >= release_t)
            {
                swoosh_played_target = true;
                combat_audio.play_swing(fighting.transform.position + Vector3.up * 1.0f, stance_target, atk_target);
            }
            if (!hit_landed_target && phase_target >= clip_target.impact_time)
            {
                hit_landed_target = true;
                apply_impact(fighting, c, dmg_target, weapon_target);
                if (c.is_dead) return STAGE_RESULT.TASK_FAILED;
            }
            if (phase_target >= 1f)
            {
                phase_target -= 1f;
                swoosh_played_target = false;
                hit_landed_target = false;
                swing_index_target++;
            }
            play_fight_animation(fighting, c, phase_target, swing_index_target, weapon_target);
        }

        return STAGE_RESULT.STAGE_UNDERWAY;
    }

    //##############//
    // STATIC STUFF //
    //##############//

    public static void start_fight(character to_fight, settler force_assign = null)
    {
        // Character needs to be alive
        if (to_fight == null || to_fight.is_dead) return;

        to_fight.add_register_listener(() =>
        {
            // Get existing melee fight interactable
            var mf = to_fight.GetComponentInChildren<melee_fight>();
            networked nw = mf?.GetComponentInParent<networked>();

            if (mf == null)
            {
                // Create a melee fight interactable
                nw = client.create(to_fight.transform.position, "misc/melee_fight", to_fight);
                mf = nw.GetComponent<melee_fight>();
            }

            if (nw == null || force_assign == null) return;

            nw.add_register_listener(() =>
            {
                character_interactable.force_assign(mf, force_assign);
            });
        });
    }

    public enum COMBAT_STANCE
    {
        FISTS,
        SWORD,
        AXE
    }

    public enum ATTACK_HEIGHT
    {
        LOW,
        MEDIUM,
        HIGH
    }

    public static ATTACK_HEIGHT height_for_target(character target)
    {
        if (target == null) return ATTACK_HEIGHT.MEDIUM;
        if (target.height < 1.0f) return ATTACK_HEIGHT.LOW;
        if (target.height > 2.1f) return ATTACK_HEIGHT.HIGH;
        return ATTACK_HEIGHT.MEDIUM;
    }

    public static float height_y_offset(ATTACK_HEIGHT h)
    {
        switch (h)
        {
            case ATTACK_HEIGHT.LOW: return -0.52f;    // Aim down into Low box (chickens/spiders)
            case ATTACK_HEIGHT.HIGH: return 0.58f;    // Aim up into High box (tall enemies)
            default: return 0f;                       // Human upper-body Medium box
        }
    }

    public enum ATTACK_TYPE
    {
        SWORD_DIAGONAL_SLASH,
        SWORD_HORIZONTAL_SLASH,
        SWORD_STAB,

        AXE_OVERHEAD_CLEAVE,
        AXE_RIGHT_SWEEP,
        AXE_LEFT_SWEEP,

        FISTS_LEFT_JAB,
        FISTS_RIGHT_CROSS,
        FISTS_RIGHT_HOOK
    }

    public static COMBAT_STANCE stance_for_weapon(melee_weapon weapon)
    {
        if (weapon == null) return COMBAT_STANCE.FISTS;
        string n = weapon.name.ToLowerInvariant();
        if (n.Contains("axe") || n.Contains("hammer") || n.Contains("pick"))
            return COMBAT_STANCE.AXE;
        return COMBAT_STANCE.SWORD;
    }

    public static ATTACK_TYPE[] attacks_for_stance(COMBAT_STANCE stance)
    {
        switch (stance)
        {
            case COMBAT_STANCE.SWORD:
                return new ATTACK_TYPE[] { ATTACK_TYPE.SWORD_DIAGONAL_SLASH, ATTACK_TYPE.SWORD_HORIZONTAL_SLASH, ATTACK_TYPE.SWORD_STAB };
            case COMBAT_STANCE.AXE:
                return new ATTACK_TYPE[] { ATTACK_TYPE.AXE_OVERHEAD_CLEAVE, ATTACK_TYPE.AXE_RIGHT_SWEEP, ATTACK_TYPE.AXE_LEFT_SWEEP };
            default:
                return new ATTACK_TYPE[] { ATTACK_TYPE.FISTS_LEFT_JAB, ATTACK_TYPE.FISTS_RIGHT_CROSS, ATTACK_TYPE.FISTS_RIGHT_HOOK };
        }
    }

    public static string attack_display_name(ATTACK_TYPE atk)
    {
        switch (atk)
        {
            case ATTACK_TYPE.SWORD_DIAGONAL_SLASH: return "Diagonal Slash";
            case ATTACK_TYPE.SWORD_HORIZONTAL_SLASH: return "Horizontal Slash";
            case ATTACK_TYPE.SWORD_STAB: return "Stab";
            case ATTACK_TYPE.AXE_OVERHEAD_CLEAVE: return "Overhead Cleave";
            case ATTACK_TYPE.AXE_RIGHT_SWEEP: return "Right Sweep";
            case ATTACK_TYPE.AXE_LEFT_SWEEP: return "Left Sweep";
            case ATTACK_TYPE.FISTS_LEFT_JAB: return "Left Jab";
            case ATTACK_TYPE.FISTS_RIGHT_CROSS: return "Right Cross";
            case ATTACK_TYPE.FISTS_RIGHT_HOOK: return "Right Hook";
            default: return atk.ToString();
        }
    }

    /// <summary> Drives lower-body knee bend, staggered foot stance, and bladed torso angle
    /// for realistic combat vs. upright peace posture. </summary>
    public static void set_combat_posture(character c, bool in_combat, COMBAT_STANCE stance, float extra_yaw_twist = 0f)
    {
        if (c == null) return;

        float crouch_y = 0f;
        float foot_stagger_z = 0f;
        float foot_widen_x = 0f;
        float torso_yaw = 0f;
        float torso_lean = 0f;

        if (in_combat)
        {
            torso_yaw = combat_anim_clip.get_stance_pose(stance).torso_yaw;
            switch (stance)
            {
                case COMBAT_STANCE.SWORD:
                    // Subtle athletic short-sword stance: light knee bend, modest foot stagger & torso angle
                    crouch_y = -0.055f;
                    foot_stagger_z = 0.08f;
                    foot_widen_x = 0.03f;
                    torso_lean = 3f;
                    break;

                case COMBAT_STANCE.AXE:
                    // Grounded but natural axe stance
                    crouch_y = -0.07f;
                    foot_stagger_z = 0.10f;
                    foot_widen_x = 0.05f;
                    torso_lean = 5f;
                    break;

                default: // FISTS
                    // Subtle boxer's stance
                    crouch_y = -0.05f;
                    foot_stagger_z = 0.08f;
                    foot_widen_x = 0.03f;
                    torso_lean = 4f;
                    break;
            }
        }

        // Apply knee bend & staggered footing to legs (in world-meter directions relative to character)
        Vector3 fw = c.transform.forward;
        Vector3 right = c.transform.right;
        foreach (var l in c.GetComponentsInChildren<leg>())
        {
            bool is_right = Vector3.Dot(l.transform.position - c.transform.position, right) > 0f;
            Vector3 foot_offset = in_combat
                ? right * (is_right ? foot_widen_x : -foot_widen_x) + fw * (is_right ? -foot_stagger_z : foot_stagger_z)
                : Vector3.zero;
            l.set_stance_pose(crouch_y, foot_offset);
        }

        // Apply matching drop, bladed yaw, and controlled athletic lean to torso
        var b = c.GetComponentInChildren<body>();
        if (b != null)
        {
            b.in_combat_stance = in_combat;
            b.stance_crouch_y = crouch_y;
            b.stance_yaw_deg = torso_yaw + extra_yaw_twist;
            b.stance_lean_override = torso_lean;
        }
    }

    static Vector3 offset_to_world(arm a, Vector3 offset, Vector3 fw, Vector3 right)
    {
        float L = a.total_length;
        return a.shoulder.position
            + right * (offset.x * L)
            + Vector3.up * (offset.y * L)
            + fw * (offset.z * L);
    }

    static Vector3 guard_hand_position(character c, arm a, bool is_right, Vector3 fw, Vector3 right, COMBAT_STANCE stance)
    {
        var p = combat_anim_clip.get_stance_pose(stance);
        return offset_to_world(a, is_right ? p.right_hand : p.left_hand, fw, right);
    }

    /// <summary> Poses a character in a ready guard stance (FISTS, SWORD, or AXE) with bent knees & wrist angle. </summary>
    public static void play_guard_stance(character c, COMBAT_STANCE stance)
    {
        set_combat_posture(c, true, stance);

        var arms = c.GetComponentsInChildren<arm>();
        if (arms.Length == 0) return;

        Vector3 fw = c.transform.forward;
        Vector3 right = c.transform.right;
        var sp = combat_anim_clip.get_stance_pose(stance);

        for (int i = 0; i < arms.Length; ++i)
        {
            var a = arms[i];
            if (a.shoulder == null) continue;
            bool is_right = Vector3.Dot(a.transform.position - c.transform.position, right) > 0f;
            Vector3 guard = guard_hand_position(c, a, is_right, fw, right, stance);
            float elbow_out = is_right ? sp.right_elbow_out : sp.left_elbow_out;
            a.update_to_grab(a.nearest_in_reach(guard), elbow_out);
            a.set_wrist_rotation(combat_anim_clip.guard_wrist_rot(stance, is_right));
            a.set_hand_grip(is_right ? sp.right_grip : sp.left_grip);
        }
    }

    /// <summary> Smooth reach-across-to-belt draw/sheath animation (progress 0..1). </summary>
    public static void play_draw_transition(character c, COMBAT_STANCE stance, float progress, bool drawing)
    {
        set_combat_posture(c, drawing, stance, drawing ? -10f * (1f - progress) : 0f);

        var arms = c.GetComponentsInChildren<arm>();
        if (arms.Length == 0) return;

        Vector3 fw = c.transform.forward;
        Vector3 right = c.transform.right;
        var b = c.GetComponentInChildren<body>();
        Vector3 belt_pos = (b != null ? b.transform.position : c.transform.position + Vector3.up * 0.9f)
            - right * 0.14f + fw * 0.06f;
        var sp = combat_anim_clip.get_stance_pose(stance);
        Quaternion guard_wrist = combat_anim_clip.guard_wrist_rot(stance);

        for (int i = 0; i < arms.Length; ++i)
        {
            var a = arms[i];
            if (a.shoulder == null) continue;
            bool is_right = Vector3.Dot(a.transform.position - c.transform.position, right) > 0f;
            Vector3 guard = guard_hand_position(c, a, is_right, fw, right, stance);
            Vector3 rest = a.shoulder.position - Vector3.up * (a.total_length * 0.85f);
            float target_grip = is_right ? sp.right_grip : sp.left_grip;
            a.set_hand_grip(drawing ? Mathf.Lerp(0.22f, target_grip, progress) : Mathf.Lerp(target_grip, 0.22f, progress));

            if (!is_right)
            {
                Vector3 target = drawing ? Vector3.Lerp(rest, guard, progress) : Vector3.Lerp(guard, rest, progress);
                a.update_to_grab(a.nearest_in_reach(target));
                a.set_wrist_rotation(Quaternion.identity);
                continue;
            }

            // Right hand: reach across to left belt (0..0.45) -> sweep up/out to combat guard (0.45..1.0)
            Vector3 desired;
            if (drawing)
            {
                if (progress < 0.45f)
                    desired = Vector3.Lerp(rest, belt_pos, progress / 0.45f);
                else
                {
                    float u = (progress - 0.45f) / 0.55f;
                    Vector3 arc_mid = a.shoulder.position + fw * (a.total_length * 0.45f) + Vector3.up * (a.total_length * 0.15f);
                    desired = Vector3.Lerp(Vector3.Lerp(belt_pos, arc_mid, u), guard, u);
                }
                a.set_wrist_rotation(Quaternion.Slerp(Quaternion.identity, guard_wrist, progress));
            }
            else
            {
                if (progress < 0.55f)
                    desired = Vector3.Lerp(guard, belt_pos, progress / 0.55f);
                else
                    desired = Vector3.Lerp(belt_pos, rest, (progress - 0.55f) / 0.45f);
                a.set_wrist_rotation(Quaternion.Slerp(guard_wrist, Quaternion.identity, progress));
            }

            a.update_to_grab(a.nearest_in_reach(desired));
        }
    }

    public static void play_fight_animation(
        character c,
        character fighting,
        float phase = -1f,
        int swing_index = 0,
        melee_weapon weapon = null,
        COMBAT_STANCE? stance_override = null,
        ATTACK_TYPE? attack_override = null,
        ATTACK_HEIGHT? height_override = null)
    {
        // Fallback phase for external callers (e.g. legacy animation-only calls)
        if (phase < 0f)
            phase = (Time.time / Mathf.Max(c.attack_time, 0.35f)) % 1f;

        COMBAT_STANCE stance = stance_override ?? stance_for_weapon(weapon);
        ATTACK_TYPE[] stance_attacks = attacks_for_stance(stance);
        ATTACK_TYPE atk = attack_override ?? stance_attacks[Mathf.Abs(swing_index) % stance_attacks.Length];
        ATTACK_HEIGHT atk_height = height_override ?? height_for_target(fighting);
        float y_shift = height_y_offset(atk_height);

        // Determine facing axis (toward opponent if present, otherwise character's own forward)
        Vector3 fight_axis;
        if (fighting != null)
        {
            Vector3 disp = fighting.transform.position - c.transform.position;
            fight_axis = disp.sqrMagnitude > 1e-4f ? disp.normalized : c.transform.forward;
            Vector3 flat = fight_axis;
            flat.y = 0;
            if (flat.sqrMagnitude > 1e-4f)
                c.transform.forward = flat;
        }
        else
        {
            fight_axis = c.transform.forward;
            fight_axis.y = 0;
            if (fight_axis.sqrMagnitude < 1e-4f) fight_axis = Vector3.right;
            fight_axis.Normalize();
        }

        Vector3 right = Vector3.Cross(Vector3.up, fight_axis).normalized;

        // Sample the keypoint-driven clip for hand offset, wrist/blade angle, offhand, and torso twist
        var clip = combat_anim_clip.get(atk);
        var pose = clip.sample(phase);

        // Weight height shift strongest through windup/impact/follow-through, fading cleanly to 0 at guard (phase 0 & 1)
        float attack_blend = Mathf.Sin(Mathf.Clamp01(phase) * Mathf.PI);
        Vector3 active_offset = pose.hand_offset + new Vector3(0f, y_shift * attack_blend, 0f);
        Quaternion active_wrist = pose.wrist_rot * Quaternion.Euler(-y_shift * 38f * attack_blend, 0f, 0f);

        set_combat_posture(c, true, stance, pose.torso_twist);

        var arms = c.GetComponentsInChildren<arm>();
        if (arms.Length == 0) return;

        bool want_right_arm = !clip.use_left_arm;
        var sp = combat_anim_clip.get_stance_pose(stance);
        for (int i = 0; i < arms.Length; ++i)
        {
            var a = arms[i];
            if (a.shoulder == null) continue;
            bool is_right = Vector3.Dot(a.transform.position - c.transform.position, right) > 0f;
            bool is_active = (is_right == want_right_arm);

            Vector3 target = offset_to_world(a, is_active ? active_offset : pose.offhand_offset, fight_axis, right);
            float elbow_out = is_active ? pose.elbow_out : (is_right ? sp.right_elbow_out : sp.left_elbow_out);
            a.update_to_grab(a.nearest_in_reach(target), elbow_out);
            Quaternion off_wrist = combat_anim_clip.guard_wrist_rot(stance, is_right);
            a.set_wrist_rotation(is_active ? active_wrist : off_wrist);
            a.set_hand_grip(is_right ? sp.right_grip : sp.left_grip);
        }
    }
}
