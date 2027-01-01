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
    Vector3 init_head_local_pos;
    Quaternion init_head_rel_rot = Quaternion.identity;
    bool has_init_head_rot = false;
    float lean = 0;

    // Combat stance adjustments (driven smoothly by melee_fight / combat_sandbox)
    public float stance_crouch_y = 0f;
    public float stance_yaw_deg = 0f;
    public float stance_lean_override = 0f;
    public bool in_combat_stance = false;
    float current_crouch_y = 0f;
    float current_stance_yaw = 0f;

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
        init_local_pos = transform.localPosition;
        init_local_rot = transform.localRotation;
        if (head != null && character != null)
        {
            init_head_local_pos = head.localPosition;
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
                head.transform.rotation = Quaternion.Lerp(
                    saved_head_rotation, head.transform.rotation, head_lean_inherit_amt);

                // Subtle head bob dampening only during normal walking (never accumulates drift)
                Vector3 bob_counter = head.parent != null
                    ? head.parent.InverseTransformVector(Vector3.down * (bob_amt() * bob_amplitude * (1f - head_bob_amt)))
                    : Vector3.zero;
                head.localPosition = init_head_local_pos + bob_counter;
            }
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawLine(
            base.transform.position,
            base.transform.position + Vector3.up * bob_amplitude);
    }
}
