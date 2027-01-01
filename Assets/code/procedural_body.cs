using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary> Procedural torso, welded bifurcated GPU-skinned shorts (pelvis + both thighs in ONE continuous mesh),
/// and smooth rounded corrective shoulder sleeves. Supports live Muscle (0..1) and Fat (0..1) modifiers. </summary>
public static class procedural_body
{
    public struct build_params
    {
        public float muscle; // 0 = slender Original-matched lean build, 1 = strong athletic build

        public static build_params standard => new build_params { muscle = 0.25f };
    }

    /// <summary> Live-tunable shoulder geometry parameters for the temporary Shoulder Tuner window. </summary>
    public struct shoulder_tuning
    {
        public float bind_angle_deg;  // 0 = Idle, 45 = A-Pose, 90 = T-Pose
        public float socket_out;      // Base arm socket horizontal offset (m, scales torso + arms)
        public float arm_in_out;      // Independent arm horizontal offset (m, moves ONLY arms closer/further from torso!)
        public float socket_up;       // Base arm socket vertical offset (m)
        public float trap_rx_mult;    // Trapezius ring width (* sh_half_w)
        public float trap_side_y;     // Trapezius outer slope height (0..1 toward collar)
        public float trap_fb_y;       // Trapezius front/back chest-top height (0..1 toward collar)
        public float armpit_drop;     // Armpit drop below shoulder (* max_arm_r)
        public float armpit_rx_mult;  // Armpit torso width (* sh_half_w)
        public float u0;              // 1st shoulder ring pos along bicep
        public float u1;              // 2nd deltoid ring pos along bicep
        public float r0_mult;         // 1st shoulder ring radius mult
        public float r1_mult;         // 2nd deltoid ring radius mult
        public float deltoid_lift;    // Extra top-of-shoulder curve lift (* arm_r)
        public float armpit_tuck;     // Lift/tuck on bottom armpit vertex (* arm_r)
        public float underarm_in;     // Pull inner underarm edge inward toward torso (* arm_r)
        public float lower_red_drop;  // Extra downward fill on bottom of Red shoulder wedge (* arm_r)
        public float w0_body;         // Ring 0 body weight (rest -> sleeve_joint)
        public float w1_body;         // Ring 1 body weight (rest -> sleeve_joint)
        public float head_drop;       // Head vertical offset (m)
        public float head_width;      // Base head X scale
        public float head_height;     // Base head Y scale
        public float head_depth;      // Base head Z front-to-back scale
        public float neck_r_mult;     // Torso neck collar radius (* sh_half_w)
        public float collar_y_off;    // Collar height offset (* torso_h)
        public float neck_base_width; // Base FBX neck diameter scale (applies on Lean & all builds)
        public float neck_muscle_extra; // Extra neck thickening with muscle
        public float waist_rx_mult;   // Waist width multiplier
        public float waist_rz_mult;   // Waist depth multiplier
        public float bridge_r_mult;   // Deltoid bridge radius multiplier
        public float bridge_h_mult;   // Deltoid bridge elongation/height multiplier
        public float bridge_up_shift; // Deltoid bridge shift along shoulder axis (* r)
        public float shirt_sh_rx_add; // Shirt shoulder outer reach (* avg_arm_r beyond sh_half_w)
        public float shirt_sh_top_y;  // Shirt shoulder top height (* avg_arm_r above sh_mid.y)
        public float shirt_sh_rz;     // Shirt shoulder front/back depth (* avg_arm_r)
        public float shirt_sh_muscle; // Extra shirt shoulder scaling with Muscle
        public float shirt_cloth_s;   // Overall shirt radial clearance over bare body
        public float shirt_hem_mult;  // Shirt hem width/depth over shorts waistband
        public float shirt_top_cut;   // Upper outer shoulder ring scale (top of red cut line)
        public float shirt_mid_cut;   // Mid outer shoulder ring scale (middle corner of red cut line)
        public float shirt_low_cut;   // Lower outer shoulder taper (bottom of red cut line)

        public static shoulder_tuning defaults => new shoulder_tuning
        {
            bind_angle_deg = 53.4f,
            socket_out = -0.016f,
            arm_in_out = -0.007f,
            socket_up = -0.003f,
            trap_rx_mult = 0.83f,
            trap_side_y = 0.29f,
            trap_fb_y = 0.41f,
            armpit_drop = 2.45f,
            armpit_rx_mult = 0.75f,
            u0 = -0.06f,
            u1 = 0.09f,
            r0_mult = 0.75f,
            r1_mult = 1.24f,
            deltoid_lift = 0.49f,
            armpit_tuck = 0.00f,
            underarm_in = -0.97f,
            lower_red_drop = 0.52f,
            w0_body = 0.68f,
            w1_body = 0.30f,
            head_drop = -0.021f,
            head_width = 1.00f,
            head_height = 1.00f,
            head_depth = 1.16f,
            neck_r_mult = 0.10f,
            collar_y_off = 0.102f,
            neck_base_width = 1.00f,
            neck_muscle_extra = 0.28f,
            waist_rx_mult = 0.92f,
            waist_rz_mult = 0.98f,
            bridge_r_mult = 1.03f,
            bridge_h_mult = 1.24f,
            bridge_up_shift = 0.00f,
            shirt_sh_rx_add = 0.76f,
            shirt_sh_top_y = 0.86f,
            shirt_sh_rz = 1.28f,
            shirt_sh_muscle = 0.14f,
            shirt_cloth_s = 1.055f,
            shirt_hem_mult = 1.14f,
            shirt_top_cut = 0.89f,
            shirt_mid_cut = 0.86f,
            shirt_low_cut = 0.45f
        };

        public string format_copy()
        {
            return string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "Shoulder & Head Tuning:\n" +
                "BindAngle={0:0.0} | SocketOut={1:0.000} | ArmInOut={31:0.000} | SocketUp={2:0.000}\n" +
                "TrapRX={3:0.00} | TrapSideY={4:0.00} | TrapFBY={5:0.00}\n" +
                "ArmpitDrop={6:0.00} | ArmpitRX={7:0.00} | ArmpitTuck={8:0.00} | UnderarmIn={23:0.00} | LowRed={25:0.00}\n" +
                "U0={9:0.00} | U1={10:0.00} | R0={11:0.00} | R1={12:0.00} | DeltLift={13:0.00}\n" +
                "W0Body={14:0.00} | W1Body={15:0.00}\n" +
                "HeadDrop={16:0.000} | HeadScale=({17:0.00}, {18:0.00}, {19:0.00})\n" +
                "NeckR={20:0.00} | CollarY={21:0.000} | NeckWidth={24:0.00} | NeckMuscle={22:0.00}\n" +
                "Waist=({26:0.00}, {27:0.00}) | Bridge=(R:{28:0.00}, H:{29:0.00}, Shift:{30:0.00})\n" +
                "Shirt=(ShW:{32:0.00}, ShTopY:{33:0.00}, ShDepth:{34:0.00}, ShMusc:{35:0.00}, Clear:{36:0.000}, Hem:{37:0.00}, Cut:({38:0.00}, {39:0.00}, {40:0.00}))",
                bind_angle_deg, socket_out, socket_up,
                trap_rx_mult, trap_side_y, trap_fb_y,
                armpit_drop, armpit_rx_mult, armpit_tuck,
                u0, u1, r0_mult, r1_mult, deltoid_lift,
                w0_body, w1_body,
                head_drop, head_width, head_height, head_depth,
                neck_r_mult, collar_y_off, neck_muscle_extra, underarm_in, neck_base_width, lower_red_drop,
                waist_rx_mult, waist_rz_mult, bridge_r_mult, bridge_h_mult, bridge_up_shift, arm_in_out,
                shirt_sh_rx_add, shirt_sh_top_y, shirt_sh_rz, shirt_sh_muscle, shirt_cloth_s, shirt_hem_mult,
                shirt_top_cut, shirt_mid_cut, shirt_low_cut);
        }
    }

    public static shoulder_tuning tuning = shoulder_tuning.defaults;
    public static bool debug_color_sections = false;
    static Material[] debug_section_mats;

    public static Material get_debug_section_material(int index, Material template_mat)
    {
        var mats = get_debug_section_materials(template_mat);
        return mats[Mathf.Clamp(index, 0, mats.Length - 1)];
    }

    static Material[] get_debug_section_materials(Material template_mat)
    {
        if (debug_section_mats != null && debug_section_mats.Length == 8 && debug_section_mats[0] != null)
            return debug_section_mats;

        Color[] cols =
        {
            new Color(0.95f, 0.88f, 0.22f), // 0: Neck / Collar (Yellow)
            new Color(0.20f, 0.85f, 0.92f), // 1: Trapezius N->T (Cyan)
            new Color(0.28f, 0.72f, 0.34f), // 2: Chest / Torso (Green)
            new Color(0.24f, 0.48f, 0.86f), // 3: Pelvis & Thighs (Blue)
            new Color(0.92f, 0.24f, 0.24f), // 4: Armhole -> Ring 0 (Red)
            new Color(0.96f, 0.56f, 0.16f), // 5: Ring 0 -> Ring 1 (Orange)
            new Color(0.92f, 0.26f, 0.78f), // 6: Ring 1 -> Ring 2 (Magenta)
            new Color(0.56f, 0.28f, 0.88f)  // 7: Ring 2 -> Bicep Cap (Purple)
        };
        debug_section_mats = new Material[cols.Length];
        for (int i = 0; i < cols.Length; ++i)
        {
            var m_inst = template_mat != null ? new Material(template_mat) : new Material(Shader.Find("HDRP/Lit"));
            utils.set_color(m_inst, cols[i]);
            debug_section_mats[i] = m_inst;
        }
        return debug_section_mats;
    }

    struct torso_ring
    {
        public Vector3 center;
        public float rx;
        public float rz;
        public float exp;
        public float back_mod;
        public float front_mod;
    }

    public struct body_result
    {
        public GameObject nude_body_go;
        public List<GameObject> deltoid_bridge_gos;
        public GameObject torso_go;
        public GameObject shorts_go;
        public List<GameObject> sleeve_gos;
        public List<Mesh> meshes;
        public SkinnedMeshRenderer nude_body_renderer;
        public Renderer torso_renderer;
        public SkinnedMeshRenderer shorts_renderer;
        public List<Renderer> sleeve_renderers;

        public static body_result create() => new body_result
        {
            deltoid_bridge_gos = new List<GameObject>(2),
            sleeve_gos = new List<GameObject>(2),
            meshes = new List<Mesh>(7),
            sleeve_renderers = new List<Renderer>(2)
        };
    }

    /// <summary> Generates:
    /// 1) ONE continuous GPU-skinned bare-skin base body (neck -> shoulder dome -> chest -> waist -> pelvis -> upper thighs, ZERO seams!)
    /// 2) Single-creation Shirt overlay mesh (goes cleanly over the nude torso, toggleable ON/OFF)
    /// 3) Single-creation Shorts overlay mesh (goes cleanly over the nude pelvis & thighs, toggleable ON/OFF). </summary>
    public static body_result build_body(
        Transform body_root,
        leg left_leg,
        leg right_leg,
        Vector3 left_shoulder_world,
        Vector3 right_shoulder_world,
        Vector3 head_world,
        arm[] arms,
        Transform[] sleeve_joints,
        float shorts_world_radius,
        build_params bp,
        Material skin_mat,
        Material shirt_mat,
        Material pants_mat)
    {
        var res = body_result.create();

        Vector3 lh = body_root.InverseTransformPoint(left_leg.hip.position);
        Vector3 rh = body_root.InverseTransformPoint(right_leg.hip.position);
        Vector3 lk = body_root.InverseTransformPoint(left_leg.knee.position);
        Vector3 rk = body_root.InverseTransformPoint(right_leg.knee.position);
        Vector3 ls = body_root.InverseTransformPoint(left_shoulder_world);
        Vector3 rs = body_root.InverseTransformPoint(right_shoulder_world);
        Vector3 hp = body_root.InverseTransformPoint(head_world);

        Vector3 hip_mid = (lh + rh) * 0.5f;
        Vector3 sh_mid = (ls + rs) * 0.5f;

        float world_sh_span = Vector3.Distance(left_shoulder_world, right_shoulder_world);
        float local_sh_span = Vector3.Distance(ls, rs);
        float world_to_local = local_sh_span / Mathf.Max(world_sh_span, 1e-5f);

        float hip_half_w = Mathf.Max(Mathf.Abs(rh.x - lh.x) * 0.5f, 0.04f);
        // Subtract arm_in_out so the Arm In/Out slider slides ONLY the arms closer/further from the body without changing torso width!
        float sh_half_w = Mathf.Max(Mathf.Abs(rs.x - ls.x) * 0.5f - tuning.arm_in_out * world_to_local, hip_half_w * 1.15f);
        float torso_h = Mathf.Max(sh_mid.y - hip_mid.y, sh_half_w * 1.8f);
        float center_x = (hip_mid.x + sh_mid.x) * 0.5f;
        float center_z = (hip_mid.z + sh_mid.z) * 0.5f;

        // Scale 0..1 muscle so 1.0 matches the balanced "Strong" build
        float m = Mathf.Clamp01(bp.muscle) * 0.66f;

        // Bare thigh radius (skin) matches normal leg thickness; shorts overlay sits slightly larger OVER skin!
        float shorts_local_r = shorts_world_radius > 1e-4f
            ? (shorts_world_radius * world_to_local)
            : (hip_half_w * 0.86f);
        float bare_thigh_r = shorts_local_r * 0.94f;
        float hips_outer_rx = hip_half_w + bare_thigh_r * 0.94f;
        float hips_rz = bare_thigh_r * 1.00f;

        float base_depth = Mathf.Max(sh_half_w * 0.42f, hips_rz * 0.96f);
        float waist_y = Mathf.Lerp(hip_mid.y, sh_mid.y, 0.22f);
        float body_exp = Mathf.Lerp(0.88f, 0.80f, m);

        // Match waist & ribs closer to chest width (live-tunable via Waist Width / Depth)
        float armpit_rx = Mathf.Max(hips_outer_rx * (1.04f + m * 0.14f), sh_half_w * (tuning.armpit_rx_mult + m * 0.12f));
        float waist_rx = Mathf.Lerp(hips_outer_rx * (0.98f + m * 0.06f), armpit_rx * (0.92f - m * 0.04f), 0.55f) * tuning.waist_rx_mult;
        float waist_rz = Mathf.Max(hips_rz * 0.96f, base_depth * (0.82f + m * 0.18f)) * tuning.waist_rz_mult;

        float rib_rx = Mathf.Lerp(waist_rx, armpit_rx, 0.55f);
        float rib_rz = base_depth * (0.85f + m * 0.24f);
        float chest_rz = base_depth * (0.88f + m * 0.28f);

        float pec_bulge = base_depth * (0.02f + m * 0.20f);
        float upper_back_bulge = base_depth * (0.02f + m * 0.16f);

        float avg_arm_r = 0f;
        int arm_cnt = 0;
        if (arms != null)
            foreach (var a in arms)
                if (a != null) { avg_arm_r += a.current_deltoid_world_radius * world_to_local; arm_cnt++; }
        avg_arm_r = arm_cnt > 0 ? (avg_arm_r / arm_cnt) : (sh_half_w * 0.24f);

        float hem_y = hip_mid.y + torso_h * 0.13f;
        float collar_y = hp.y + torso_h * tuning.collar_y_off;
        float neck_r = sh_half_w * (tuning.neck_r_mult + m * 0.07f);
        // Curved-top trapezoidal shoulder yoke spanning cleanly to the outer edge of the arms (just like pelvis -> thighs!)
        float dome_rx = sh_half_w + avg_arm_r * 0.96f;
        float dome_rz = Mathf.Max(chest_rz, avg_arm_r * 1.24f);
        float sh_top_y = Mathf.Min(sh_mid.y + avg_arm_r * 0.72f, Mathf.Lerp(sh_mid.y, collar_y, 0.50f));

        // ============================================================
        // 1. SINGLE CONTINUOUS NUDE BASE BODY (T-Pose Bind Welded Shoulders + Welded Pelvis!)
        //    Neck -> trapezius -> BOTH welded upper arms (T-Pose bind, +-45 deg corrective joints)
        //    -> chest -> seamless waist -> pelvis -> BOTH welded upper thighs (ZERO seams anywhere!)
        // ============================================================
        arm left_arm = null, right_arm = null;
        Transform left_sj = null, right_sj = null;
        if (arms != null && sleeve_joints != null)
        {
            for (int i = 0; i < arms.Length && i < sleeve_joints.Length; ++i)
            {
                if (arms[i] == null || arms[i].shoulder == null) continue;
                Vector3 sp = body_root.InverseTransformPoint(arms[i].shoulder.position);
                if (sp.x >= center_x) { right_arm = arms[i]; right_sj = sleeve_joints[i]; }
                else { left_arm = arms[i]; left_sj = sleeve_joints[i]; }
            }
        }

        Mesh base_body_mesh = build_nude_base_body(
            body_root, left_leg.hip, right_leg.hip,
            left_sj, left_arm != null ? left_arm.shoulder : null, left_arm != null ? left_arm.elbow : null,
            right_sj, right_arm != null ? right_arm.shoulder : null, right_arm != null ? right_arm.elbow : null,
            lh, lk, rh, rk,
            center_x, center_z, hip_mid.y, waist_y, sh_mid.y, collar_y, torso_h,
            sh_half_w, hips_outer_rx, hips_rz, waist_rx, waist_rz, rib_rx, rib_rz,
            armpit_rx, chest_rz, neck_r, bare_thigh_r,
            left_arm != null ? left_arm.current_deltoid_world_radius * world_to_local : avg_arm_r,
            right_arm != null ? right_arm.current_deltoid_world_radius * world_to_local : avg_arm_r,
            body_exp, pec_bulge, upper_back_bulge, m, skin_mat,
            out SkinnedMeshRenderer base_body_smr);
        if (base_body_mesh != null && base_body_smr != null)
        {
            res.meshes.Add(base_body_mesh);
            res.nude_body_go = base_body_smr.gameObject;
            res.nude_body_renderer = base_body_smr;
        }

        // ============================================================
        // 2. SINGLE-CREATION SHORTS OVERLAY (Wider clearance over nude pelvis & bare thighs -> zero Crouch poke-through!)
        // ============================================================
        Mesh shorts_mesh = build_welded_shorts(
            body_root, left_leg.hip, right_leg.hip,
            lh, lk, rh, rk,
            center_x, center_z, hip_mid.y, waist_y, torso_h,
            hips_outer_rx * 1.08f, hips_rz * 1.12f, waist_rz * 1.08f, shorts_local_r * 1.13f,
            body_exp, m, pants_mat,
            out SkinnedMeshRenderer shorts_smr);
        if (shorts_mesh != null && shorts_smr != null)
        {
            res.meshes.Add(shorts_mesh);
            res.shorts_go = shorts_smr.gameObject;
            res.shorts_renderer = shorts_smr;
        }

        // ============================================================
        // 3. SINGLE-CREATION SHIRT OVERLAY (ONE smooth continuous mesh draped cleanly OVER the bare body!)
        // ============================================================
        float cloth_s = tuning.shirt_cloth_s;
        float sh_outer_rx = (sh_half_w + avg_arm_r * 0.85f) * Mathf.Clamp(tuning.r0_mult, 0.50f, 2.40f);
        // Live-tunable shirt shoulder drape scaling smoothly with Muscle
        float sh_shirt_rx = Mathf.Max(sh_outer_rx * 1.04f, sh_half_w + avg_arm_r * (tuning.shirt_sh_rx_add + m * tuning.shirt_sh_muscle));
        float sh_outer_rz = Mathf.Max(chest_rz, avg_arm_r * (tuning.shirt_sh_rz + m * tuning.shirt_sh_muscle * 0.7f));
        float sh_top_y_shirt = Mathf.Clamp(sh_mid.y + avg_arm_r * (tuning.shirt_sh_top_y + m * tuning.shirt_sh_muscle), sh_mid.y + avg_arm_r * 0.20f, Mathf.Lerp(sh_mid.y, collar_y, 0.86f));
        float trap_y_shirt = Mathf.Lerp(sh_top_y_shirt, collar_y, Mathf.Clamp01(tuning.trap_side_y));
        float trap_rx_shirt = Mathf.Lerp(neck_r * 1.15f, sh_shirt_rx, Mathf.Clamp(tuning.trap_rx_mult, 0.35f, 1.15f));
        float armpit_bot_y_shirt = Mathf.Clamp(sh_mid.y - avg_arm_r * tuning.armpit_drop, Mathf.Lerp(hip_mid.y, sh_mid.y, 0.50f), sh_mid.y - avg_arm_r * 0.45f);
        float armpit_mid_y_shirt = Mathf.Lerp(sh_mid.y, armpit_bot_y_shirt, 0.50f);
        float red_bot_rx_shirt = Mathf.Lerp(rib_rx, sh_shirt_rx, Mathf.Clamp(tuning.lower_red_drop * 0.45f + 0.35f, 0.10f, 0.95f));

        // Make shirt hem clearly wider/deeper than the shorts waistband so the shirt drapes cleanly OVER shorts (zero poke-through!)
        float shirt_hem_rx = Mathf.Max(waist_rx * (tuning.shirt_hem_mult - 0.02f), hips_outer_rx * tuning.shirt_hem_mult);
        float shirt_hem_rz = Mathf.Max(waist_rz * (tuning.shirt_hem_mult - 0.02f), hips_rz * (tuning.shirt_hem_mult + 0.02f));

        var shirt_rings = new List<torso_ring>(14)
        {
            // Tucked inner hem (prevents dark bottom-cap normal line)
            new torso_ring { center = new Vector3(center_x, hem_y - torso_h * 0.010f, center_z),                      rx = shirt_hem_rx * 0.88f,          rz = shirt_hem_rz * 0.88f,          exp = body_exp, back_mod = 0f, front_mod = 0f },
            new torso_ring { center = new Vector3(center_x, hem_y, center_z),                                         rx = shirt_hem_rx,                  rz = shirt_hem_rz,                  exp = body_exp, back_mod = 0f, front_mod = 0f },
            new torso_ring { center = new Vector3(center_x, waist_y, center_z),                                       rx = shirt_hem_rx * 0.99f,          rz = shirt_hem_rz * 0.99f,          exp = body_exp, back_mod = 0f, front_mod = 0f },

            new torso_ring { center = new Vector3(center_x, Mathf.Lerp(waist_y, armpit_bot_y_shirt, 0.32f), center_z), rx = Mathf.Lerp(shirt_hem_rx, rib_rx * cloth_s, 0.45f), rz = Mathf.Lerp(shirt_hem_rz, rib_rz * cloth_s, 0.45f), exp = body_exp, back_mod = 0f, front_mod = pec_bulge * 0.10f },
            new torso_ring { center = new Vector3(center_x, Mathf.Lerp(waist_y, armpit_bot_y_shirt, 0.65f), center_z), rx = rib_rx * cloth_s,             rz = rib_rz * cloth_s,              exp = body_exp, back_mod = upper_back_bulge * 0.32f, front_mod = pec_bulge * 0.32f },

            // Smooth curved shoulder drape with direct Top / Mid / Low outer cut sliders
            new torso_ring { center = new Vector3(center_x, armpit_bot_y_shirt, center_z),                            rx = armpit_rx * cloth_s,           rz = Mathf.Lerp(rib_rz, sh_outer_rz, 0.65f) * cloth_s, exp = body_exp, back_mod = upper_back_bulge * 0.68f, front_mod = pec_bulge * 0.72f },
            new torso_ring { center = new Vector3(center_x, armpit_mid_y_shirt, center_z),                            rx = Mathf.Lerp(armpit_rx, sh_shirt_rx, Mathf.Clamp01(tuning.shirt_low_cut)) * cloth_s, rz = sh_outer_rz * 0.95f * cloth_s, exp = 0.87f, back_mod = upper_back_bulge * 0.92f, front_mod = pec_bulge * 0.94f },
            new torso_ring { center = new Vector3(center_x, sh_mid.y + avg_arm_r * 0.16f, center_z),                  rx = sh_shirt_rx * tuning.shirt_mid_cut * cloth_s, rz = sh_outer_rz * 1.00f * cloth_s, exp = 0.89f, back_mod = upper_back_bulge * 1.00f, front_mod = pec_bulge * 0.98f },
            new torso_ring { center = new Vector3(center_x, sh_top_y_shirt, center_z),                                rx = sh_shirt_rx * tuning.shirt_top_cut * cloth_s, rz = sh_outer_rz * 0.91f * cloth_s, exp = 0.93f, back_mod = upper_back_bulge * 0.74f, front_mod = pec_bulge * 0.64f },
            // Gentle convex shoulder bend curving from the neck trapezius down into the outer shoulder (matching Original!)
            new torso_ring { center = new Vector3(center_x, trap_y_shirt + torso_h * 0.012f, center_z),               rx = trap_rx_shirt * 0.96f * cloth_s, rz = sh_outer_rz * 0.80f * cloth_s, exp = 0.95f, back_mod = upper_back_bulge * 0.36f, front_mod = pec_bulge * 0.26f },
            new torso_ring { center = new Vector3(center_x, Mathf.Lerp(trap_y_shirt, collar_y, 0.56f) + torso_h * 0.008f, center_z), rx = Mathf.Lerp(trap_rx_shirt, neck_r * 1.12f, 0.46f) * cloth_s, rz = Mathf.Lerp(sh_outer_rz * 0.74f, neck_r * 1.10f, 0.50f) * cloth_s, exp = 0.97f, back_mod = 0f, front_mod = 0f },

            new torso_ring { center = new Vector3(center_x, collar_y + torso_h * 0.010f, center_z),                   rx = neck_r * 1.12f,                rz = neck_r * 1.12f,                exp = 0.99f, back_mod = 0f, front_mod = 0f },
            new torso_ring { center = new Vector3(center_x, collar_y + torso_h * 0.018f, center_z),                   rx = neck_r * 0.94f,                rz = neck_r * 0.94f,                exp = 0.99f, back_mod = 0f, front_mod = 0f }
        };

        Mesh shirt_mesh = build_lofted_mesh(
            "procedural_shirt_overlay", shirt_rings, 16,
            new Vector3(center_x, hem_y - torso_h * 0.012f, center_z),
            new Vector3(center_x, collar_y + torso_h * 0.016f, center_z));
        res.meshes.Add(shirt_mesh);

        res.torso_go = new GameObject("procedural_shirt_overlay");
        res.torso_go.transform.SetParent(body_root, false);
        res.torso_go.layer = body_root.gameObject.layer;
        res.torso_go.AddComponent<MeshFilter>().sharedMesh = shirt_mesh;
        var torso_mr = res.torso_go.AddComponent<MeshRenderer>();
        if (shirt_mat != null) torso_mr.sharedMaterial = shirt_mat;
        res.torso_renderer = torso_mr;

        return res;
    }

    /// <summary> Builds ONE continuous, watertight, GPU-skinned bare-skin mannequin body:
    /// neck (Yellow) -> sloped trapezius (Cyan) -> solid curved-top trapezoidal shoulder yoke (Red, 100% body_root
    /// so it NEVER tears upward in Arms Up!) -> slim torso (Green) -> seamless waist -> pelvis & upper thighs (Blue). </summary>
    static Mesh build_nude_base_body(
        Transform body_root,
        Transform left_hip,
        Transform right_hip,
        Transform left_sj, Transform left_sh, Transform left_el,
        Transform right_sj, Transform right_sh, Transform right_el,
        Vector3 lh, Vector3 lk,
        Vector3 rh, Vector3 rk,
        float center_x, float center_z,
        float hip_y, float waist_y, float sh_y, float collar_y, float torso_h,
        float sh_half_w,
        float hips_outer_rx, float hips_rz,
        float waist_rx, float waist_rz,
        float rib_rx, float rib_rz,
        float armpit_rx, float chest_rz,
        float neck_r, float bare_thigh_r,
        float left_arm_r, float right_arm_r,
        float body_exp, float pec_bulge, float upper_back_bulge,
        float m, Material skin_mat,
        out SkinnedMeshRenderer smr)
    {
        const int W_SIDES = 12;
        const int L_SIDES = 8;

        var verts = new List<Vector3>(260);
        var uvs = new List<Vector2>(260);
        var weights = new List<BoneWeight>(260);
        var sec_tris = new List<int>[8];
        for (int s = 0; s < 8; ++s) sec_tris[s] = new List<int>(128);
        var tris_neck = sec_tris[0];
        var tris_trap = sec_tris[1];
        var tris_torso = sec_tris[2];
        var tris_pelvis = sec_tris[3];
        var tris_red = sec_tris[4];

        float glute = hips_rz * (0.07f + m * 0.08f);
        float max_arm_r = Mathf.Max(left_arm_r, right_arm_r);

        // Live-tunable curved-top trapezoidal shoulder yoke (matches the exact red/blue outline in Arms Up & Idle!):
        // - Red Width (r0_mult) scales how wide the trapezoid reaches out over/around the Orange arm ellipsoid
        // - Armpit Drop controls how low the diagonal underside of the Red trapezoid goes down the ribcage
        // - Trap Width / Trap Side Y control the Cyan slope from neck into the top of the Red shoulder
        float sh_outer_rx = (sh_half_w + max_arm_r * 0.85f) * Mathf.Clamp(tuning.r0_mult, 0.50f, 2.40f);
        float sh_outer_rz = Mathf.Max(chest_rz, max_arm_r * 1.24f);
        float sh_top_y = Mathf.Clamp(sh_y + max_arm_r * (0.65f + tuning.deltoid_lift * 0.45f), sh_y + max_arm_r * 0.15f, Mathf.Lerp(sh_y, collar_y, 0.72f));
        float trap_y = Mathf.Lerp(sh_top_y, collar_y, Mathf.Clamp01(tuning.trap_side_y));
        float trap_rx = Mathf.Lerp(neck_r * 1.15f, sh_outer_rx, Mathf.Clamp(tuning.trap_rx_mult, 0.35f, 1.15f));
        float armpit_bot_y = Mathf.Clamp(sh_y - max_arm_r * tuning.armpit_drop, Mathf.Lerp(hip_y, sh_y, 0.50f), sh_y - max_arm_r * 0.45f);
        float armpit_mid_y = Mathf.Lerp(sh_y, armpit_bot_y, 0.50f);
        float red_bot_rx = Mathf.Lerp(rib_rx, sh_outer_rx, Mathf.Clamp(tuning.lower_red_drop * 0.45f + 0.35f, 0.10f, 0.95f));

        // 15 continuous 12-sided rings from TOP (Neck) -> Cyan Trapezius -> Red Trapezoidal Shoulder Yoke
        // -> Green Slim Torso -> Blue Pelvis & Bifurcated Upper Thighs
        var body_rings = new torso_ring[]
        {
            // 0..1: Neck (Yellow)
            new torso_ring { center = new Vector3(center_x, collar_y + torso_h * 0.016f, center_z),       rx = neck_r * 0.90f,  rz = neck_r * 0.90f,  exp = 0.99f, back_mod = 0f, front_mod = 0f },
            new torso_ring { center = new Vector3(center_x, collar_y + torso_h * 0.006f, center_z),       rx = neck_r * 1.06f,  rz = neck_r * 1.06f,  exp = 0.98f, back_mod = 0f, front_mod = 0f },

            // 2..3: Trapezius slope (Cyan) with gentle convex shoulder bend matching the Shirt Overlay
            new torso_ring { center = new Vector3(center_x, Mathf.Lerp(trap_y, collar_y, 0.56f) + torso_h * 0.008f, center_z), rx = Mathf.Lerp(trap_rx, neck_r * 1.12f, 0.46f), rz = Mathf.Lerp(sh_outer_rz * 0.74f, neck_r * 1.10f, 0.50f), exp = 0.97f, back_mod = 0f, front_mod = 0f },
            new torso_ring { center = new Vector3(center_x, trap_y + torso_h * 0.012f, center_z),                            rx = trap_rx * 0.96f,         rz = sh_outer_rz * 0.80f, exp = 0.95f, back_mod = upper_back_bulge * 0.35f, front_mod = pec_bulge * 0.25f },

            // 4..7: Curved-top Trapezoidal Shoulder Yoke (Red — fills full shoulder & lower armpit/lat wedge!)
            new torso_ring { center = new Vector3(center_x, sh_top_y, center_z),                          rx = sh_outer_rx * 0.93f, rz = sh_outer_rz * 0.90f, exp = 0.92f, back_mod = upper_back_bulge * 0.70f, front_mod = pec_bulge * 0.60f },
            new torso_ring { center = new Vector3(center_x, sh_y + max_arm_r * 0.12f, center_z),          rx = sh_outer_rx * 1.00f, rz = sh_outer_rz * 0.98f, exp = 0.88f, back_mod = upper_back_bulge * 0.96f, front_mod = pec_bulge * 0.94f },
            new torso_ring { center = new Vector3(center_x, armpit_mid_y, center_z),                      rx = Mathf.Lerp(red_bot_rx, sh_outer_rx, 0.68f), rz = sh_outer_rz * 0.94f, exp = 0.87f, back_mod = upper_back_bulge * 0.88f, front_mod = pec_bulge * 0.90f },
            new torso_ring { center = new Vector3(center_x, armpit_bot_y, center_z),                      rx = armpit_rx,       rz = Mathf.Lerp(rib_rz, sh_outer_rz, 0.65f), exp = body_exp, back_mod = upper_back_bulge * 0.65f, front_mod = pec_bulge * 0.68f },

            // 8..10: Slim linear Torso (Green)
            new torso_ring { center = new Vector3(center_x, Mathf.Lerp(waist_y, armpit_bot_y, 0.62f), center_z), rx = rib_rx,   rz = rib_rz,          exp = body_exp, back_mod = upper_back_bulge * 0.30f, front_mod = pec_bulge * 0.30f },
            new torso_ring { center = new Vector3(center_x, Mathf.Lerp(waist_y, armpit_bot_y, 0.28f), center_z), rx = Mathf.Lerp(waist_rx, rib_rx, 0.40f), rz = Mathf.Lerp(waist_rz, rib_rz, 0.40f), exp = body_exp, back_mod = 0f, front_mod = pec_bulge * 0.08f },
            new torso_ring { center = new Vector3(center_x, waist_y, center_z),                           rx = waist_rx,        rz = waist_rz,        exp = body_exp, back_mod = 0f, front_mod = 0f },

            // 11..12: Pelvis & Hip Split Ring H (Blue)
            new torso_ring { center = new Vector3(center_x, hip_y + torso_h * 0.07f, center_z),           rx = hips_outer_rx * 0.99f, rz = hips_rz * 1.00f, exp = body_exp, back_mod = glute * 0.65f, front_mod = 0f },
            new torso_ring { center = new Vector3(center_x, hip_y - torso_h * 0.01f, center_z),           rx = hips_outer_rx * 0.98f, rz = hips_rz * 1.00f, exp = body_exp, back_mod = glute * 0.95f, front_mod = 0f }
        };

        int[] ring_start = new int[body_rings.Length];
        int last_ri = body_rings.Length - 1;
        for (int ri = 0; ri < body_rings.Length; ++ri)
        {
            var r = body_rings[ri];
            ring_start[ri] = verts.Count;
            float vc = (float)ri / last_ri * 0.78f;
            float pinch = ri == last_ri ? 0.10f : (ri == last_ri - 1 ? 0.03f : 0f);

            for (int k = 0; k < W_SIDES; ++k)
            {
                float uc = k / (float)W_SIDES;
                float ang = uc * Mathf.PI * 2f;
                float ca = Mathf.Cos(ang);
                float sa = Mathf.Sin(ang);

                float sx = Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), r.exp) * r.rx;
                float sz = Mathf.Sign(sa) * Mathf.Pow(Mathf.Abs(sa), r.exp) * r.rz;
                if (sa > 0f && r.front_mod > 0f) sz += Mathf.Pow(sa, 1.5f) * r.front_mod;
                if (sa < 0f && r.back_mod > 0f) sz -= Mathf.Pow(-sa, 1.5f) * r.back_mod;
                if (pinch > 0f) sz *= (1f - pinch * sa * sa);

                verts.Add(r.center + new Vector3(sx, 0f, sz));
                uvs.Add(new Vector2(uc, vc));

                BoneWeight bw;
                if (ri == last_ri)
                {
                    if (k == 3 || k == 9)
                        bw = new BoneWeight { boneIndex0 = 0, weight0 = 1f };
                    else if (k < 3 || k > 9)
                    {
                        float w_leg = (k == 0 || k == 1 || k == 11) ? 0.45f : 0.28f;
                        bw = new BoneWeight { boneIndex0 = 0, weight0 = 1f - w_leg, boneIndex1 = 2, weight1 = w_leg };
                    }
                    else
                    {
                        float w_leg = (k == 5 || k == 6 || k == 7) ? 0.45f : 0.28f;
                        bw = new BoneWeight { boneIndex0 = 0, weight0 = 1f - w_leg, boneIndex1 = 1, weight1 = w_leg };
                    }
                }
                else
                {
                    bw = new BoneWeight { boneIndex0 = 0, weight0 = 1f };
                }
                weights.Add(bw);
            }
        }

        // Connect all body rings (TOP -> BOTTOM) with clear section colors
        for (int ri = 0; ri < last_ri; ++ri)
        {
            List<int> dst;
            if (ri == 0) dst = tris_neck;
            else if (ri <= 2) dst = tris_trap;
            else if (ri <= 6) dst = tris_red;
            else if (ri <= 9) dst = tris_torso;
            else dst = tris_pelvis;

            int r0 = ring_start[ri];
            int r1 = ring_start[ri + 1];
            for (int k = 0; k < W_SIDES; ++k)
            {
                int kn = (k + 1) % W_SIDES;
                int v0 = r0 + k, v1 = r0 + kn, v2 = r1 + k, v3 = r1 + kn;
                dst.Add(v0); dst.Add(v1); dst.Add(v2);
                dst.Add(v1); dst.Add(v3); dst.Add(v2);
            }
        }

        // Top neck cap (outward normal = +Y)
        int top_cap = verts.Count;
        verts.Add(new Vector3(center_x, collar_y + torso_h * 0.014f, center_z));
        uvs.Add(new Vector2(0.5f, 0f));
        weights.Add(new BoneWeight { boneIndex0 = 0, weight0 = 1f });
        for (int k = 0; k < W_SIDES; ++k)
        {
            int kn = (k + 1) % W_SIDES;
            tris_neck.Add(top_cap); tris_neck.Add(ring_start[0] + kn); tris_neck.Add(ring_start[0] + k);
        }

        // Smooth rounded U-arch crotch bridge splitting into both bare upper thighs
        int crotch_mid = verts.Count;
        float crotch_y = hip_y - torso_h * 0.085f;
        verts.Add(new Vector3(center_x, crotch_y, center_z));
        uvs.Add(new Vector2(0.5f, 0.84f));
        weights.Add(new BoneWeight { boneIndex0 = 0, weight0 = 1f });

        int h0 = ring_start[last_ri];
        int[] right_top_loop = { h0 + 0, h0 + 1, h0 + 2, h0 + 3, crotch_mid, h0 + 9, h0 + 10, h0 + 11 };
        int[] left_top_loop  = { crotch_mid, h0 + 3, h0 + 4, h0 + 5, h0 + 6, h0 + 7, h0 + 8, h0 + 9 };

        extrude_bare_upper_thigh(verts, uvs, weights, tris_pelvis, right_top_loop, rh, rk, right_hip, body_root, bare_thigh_r, 2, L_SIDES, is_right: true);
        extrude_bare_upper_thigh(verts, uvs, weights, tris_pelvis, left_top_loop,  lh, lk, left_hip,  body_root, bare_thigh_r, 1, L_SIDES, is_right: false);

        Mesh mesh = new Mesh { name = "procedural_nude_base_body" };
        mesh.vertices = verts.ToArray();
        mesh.uv = uvs.ToArray();
        if (debug_color_sections)
        {
            mesh.subMeshCount = 8;
            for (int s = 0; s < 8; ++s)
                mesh.SetTriangles(sec_tris[s], s);
        }
        else
        {
            var all_tris = new List<int>(820);
            for (int s = 0; s < 8; ++s) all_tris.AddRange(sec_tris[s]);
            mesh.triangles = all_tris.ToArray();
        }
        mesh.boneWeights = weights.ToArray();
        mesh.RecalculateNormals();

        Matrix4x4 root_l2w = body_root.localToWorldMatrix;
        Transform[] bones = new Transform[] { body_root, left_hip, right_hip };
        var bindposes = new Matrix4x4[bones.Length];
        for (int bi = 0; bi < bones.Length; ++bi)
            bindposes[bi] = bones[bi].worldToLocalMatrix * root_l2w;
        mesh.bindposes = bindposes;
        mesh.RecalculateBounds();

        var go = new GameObject("procedural_nude_base_body");
        go.transform.SetParent(body_root, false);
        go.layer = body_root.gameObject.layer;

        smr = go.AddComponent<SkinnedMeshRenderer>();
        smr.sharedMesh = mesh;
        smr.bones = bones;
        smr.rootBone = body_root;
        smr.quality = SkinQuality.Bone2;
        smr.updateWhenOffscreen = false;
        smr.localBounds = new Bounds(new Vector3(center_x, (hip_y + collar_y) * 0.5f, center_z), Vector3.one * (torso_h * 2.8f));
        if (debug_color_sections)
        {
            smr.sharedMaterials = get_debug_section_materials(skin_mat);
        }
        else
        {
            if (skin_mat != null) smr.sharedMaterial = skin_mat;
            go.AddComponent<skin>();
        }

        return mesh;
    }

    /// <summary> Builds a 3-bone GPU-skinned deltoid bridge (body_root -> half-angle sleeve_joint -> arm_shoulder)
    /// that meshes smoothly into BOTH the torso and the upper arm and bends cleanly in Idle, T-Pose, Flex, and Arms Up. </summary>
    static Mesh build_deltoid_bridge(
        Transform body_root,
        Transform sleeve_joint,
        Transform arm_shoulder,
        Transform arm_elbow,
        float torso_center_x,
        float bare_arm_r,
        Material skin_mat,
        out GameObject go)
    {
        const int SIDES = 12;

        Vector3 p_sh = body_root.InverseTransformPoint(arm_shoulder.position);
        Vector3 p_el = body_root.InverseTransformPoint(arm_elbow.position);
        Vector3 arm_axis = p_el - p_sh;
        float bicep_len = arm_axis.magnitude;
        if (bicep_len < 1e-4f)
        {
            go = null;
            return null;
        }
        arm_axis /= bicep_len;

        float side = p_sh.x >= torso_center_x ? 1f : -1f;
        float r = bare_arm_r * Mathf.Clamp(tuning.r1_mult, 0.50f, 2.00f) * Mathf.Clamp(tuning.bridge_r_mult, 0.40f, 2.00f);
        float h = r * Mathf.Clamp(tuning.bridge_h_mult, 0.50f, 2.20f);
        float shift = r * tuning.bridge_up_shift;

        // Smooth quadratic Bezier from inside the Red torso (P0) -> over the deltoid joint (P1) -> into the Orange upper arm (P2)
        Vector3 p0 = p_sh + new Vector3(-side * r * 0.90f, r * 0.25f + shift, 0f);
        Vector3 p1 = p_sh + new Vector3(0f, r * 0.10f + shift, 0f);
        Vector3 p2 = p_sh + arm_axis * (h * 1.15f);

        Vector3 s_fwd = body_root.InverseTransformDirection(arm_shoulder.forward).normalized;
        Vector3 v_ref = side > 0f ? s_fwd : -s_fwd;

        float[] ts = { 0.00f, 0.18f, 0.36f, 0.52f, 0.68f, 0.84f, 1.00f };
        float[] r_mults = { 0.82f, 1.05f, 1.09f, 1.06f, 1.01f, 0.94f, 0.76f };
        int[] b0 = { 0, 0, 0, 1, 1, 1, 2 };
        float[] w0 = { 1.00f, 0.75f, 0.30f, 1.00f, 0.55f, 0.15f, 1.00f };
        int[] b1 = { 0, 1, 1, 1, 2, 2, 2 };
        float[] w1 = { 0.00f, 0.25f, 0.70f, 0.00f, 0.45f, 0.85f, 0.00f };

        int ring_count = ts.Length;
        int total_verts = ring_count * SIDES + 2;
        var verts = new Vector3[total_verts];
        var uvs = new Vector2[total_verts];
        var weights = new BoneWeight[total_verts];

        int idx = 0;
        for (int ri = 0; ri < ring_count; ++ri)
        {
            float t = ts[ri];
            float omt = 1f - t;
            Vector3 c = omt * omt * p0 + 2f * omt * t * p1 + t * t * p2;
            Vector3 tang = (2f * omt * (p1 - p0) + 2f * t * (p2 - p1)).normalized;
            Vector3 v_axis = (v_ref - Vector3.Dot(v_ref, tang) * tang).normalized;
            Vector3 u_axis = Vector3.Cross(v_axis, tang).normalized;

            float rad = r * r_mults[ri];
            var bw = new BoneWeight { boneIndex0 = b0[ri], weight0 = w0[ri], boneIndex1 = b1[ri], weight1 = w1[ri] };
            for (int k = 0; k < SIDES; ++k)
            {
                float uc = k / (float)SIDES;
                float ang = uc * Mathf.PI * 2f;
                verts[idx] = c + u_axis * (Mathf.Cos(ang) * rad) + v_axis * (Mathf.Sin(ang) * rad * 1.04f);
                uvs[idx] = new Vector2(uc, t);
                weights[idx] = bw;
                idx++;
            }
        }

        int top_pole = idx++;
        verts[top_pole] = p0 - (p1 - p0).normalized * (r * 0.12f);
        uvs[top_pole] = new Vector2(0.5f, 0f);
        weights[top_pole] = new BoneWeight { boneIndex0 = 0, weight0 = 1f };

        int bot_pole = idx++;
        verts[bot_pole] = p2 + arm_axis * (r * 0.12f);
        uvs[bot_pole] = new Vector2(0.5f, 1f);
        weights[bot_pole] = new BoneWeight { boneIndex0 = 2, weight0 = 1f };

        var tris = new List<int>((ring_count - 1) * SIDES * 6 + SIDES * 6);
        for (int ri = 0; ri < ring_count - 1; ++ri)
        {
            int r0 = ri * SIDES;
            int r1 = (ri + 1) * SIDES;
            for (int k = 0; k < SIDES; ++k)
            {
                int kn = (k + 1) % SIDES;
                int v0 = r0 + k, v1 = r0 + kn, v2 = r1 + k, v3 = r1 + kn;
                tris.Add(v0); tris.Add(v1); tris.Add(v2);
                tris.Add(v1); tris.Add(v3); tris.Add(v2);
            }
        }
        int last_ring = (ring_count - 1) * SIDES;
        for (int k = 0; k < SIDES; ++k)
        {
            int kn = (k + 1) % SIDES;
            tris.Add(top_pole); tris.Add(kn); tris.Add(k);
            tris.Add(bot_pole); tris.Add(last_ring + k); tris.Add(last_ring + kn);
        }

        Mesh mesh = new Mesh { name = side > 0 ? "procedural_deltoid_bridge_R" : "procedural_deltoid_bridge_L" };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris.ToArray();
        mesh.boneWeights = weights;
        mesh.RecalculateNormals();

        Matrix4x4 root_l2w = body_root.localToWorldMatrix;
        mesh.bindposes = new Matrix4x4[]
        {
            body_root.worldToLocalMatrix * root_l2w,
            sleeve_joint.worldToLocalMatrix * root_l2w,
            arm_shoulder.worldToLocalMatrix * root_l2w
        };
        mesh.RecalculateBounds();

        go = new GameObject(side > 0 ? "procedural_deltoid_bridge_R" : "procedural_deltoid_bridge_L");
        go.transform.SetParent(body_root, false);
        go.layer = body_root.gameObject.layer;

        var smr = go.AddComponent<SkinnedMeshRenderer>();
        smr.sharedMesh = mesh;
        smr.bones = new Transform[] { body_root, sleeve_joint, arm_shoulder };
        smr.rootBone = body_root;
        smr.quality = SkinQuality.Bone2;
        smr.updateWhenOffscreen = false;
        smr.localBounds = new Bounds(p_sh, Vector3.one * (bicep_len * 2.4f));
        if (debug_color_sections)
        {
            smr.sharedMaterial = get_debug_section_material(6, skin_mat); // Magenta
        }
        else
        {
            if (skin_mat != null) smr.sharedMaterial = skin_mat;
            go.AddComponent<skin>();
        }
        return mesh;
    }

    static void extrude_bare_upper_arm(
        List<Vector3> verts, List<Vector2> uvs, List<BoneWeight> weights, List<int>[] sec_tris,
        int[] armhole_loop,
        Transform body_root,
        Transform arm_shoulder,
        Transform arm_elbow,
        float bare_arm_r,
        float m,
        int sleeve_joint_bone,
        int shoulder_bone,
        bool is_right)
    {
        const int SIDES = 8;
        Vector3 p_sh = body_root.InverseTransformPoint(arm_shoulder.position);
        Vector3 p_el = body_root.InverseTransformPoint(arm_elbow.position);
        Vector3 arm_axis = p_el - p_sh;
        float bicep_len = arm_axis.magnitude;
        if (bicep_len < 1e-4f) return;
        arm_axis /= bicep_len;

        Vector3 s_fwd = body_root.InverseTransformDirection(arm_shoulder.forward).normalized;
        Vector3 v_ref = is_right ? s_fwd : -s_fwd;
        Vector3 v_axis = (v_ref - Vector3.Dot(v_ref, arm_axis) * arm_axis).normalized;
        Vector3 u_axis = Vector3.Cross(v_axis, arm_axis).normalized;

        // Single welded shoulder collar ring (Red) + tucked inner close ring:
        // Orange/Magenta/Purple overlapping rings are replaced by a single smooth ellipsoid deltoid on the arm!
        float u0 = tuning.u0;
        float[] u_fracs = { u0, u0 + 0.035f };
        float[] r_mults = { tuning.r0_mult + m * 0.10f, (tuning.r0_mult + m * 0.10f) * 0.76f };
        int[] b0 = { 0, 0 };
        float w0b = Mathf.Clamp01(tuning.w0_body);
        float w1b = Mathf.Clamp01(tuning.w1_body);
        float[] w0 = { w0b, w1b };
        int[] b1 = { sleeve_joint_bone, sleeve_joint_bone };
        float[] w1 = { 1f - w0b, 1f - w1b };

        int[] prev_loop = armhole_loop;
        for (int ri = 0; ri < u_fracs.Length; ++ri)
        {
            Vector3 c = p_sh + arm_axis * (bicep_len * u_fracs[ri]);
            float ru = bare_arm_r * r_mults[ri];
            float rv = bare_arm_r * r_mults[ri] * 1.04f;
            var bw = new BoneWeight { boneIndex0 = b0[ri], weight0 = w0[ri], boneIndex1 = b1[ri], weight1 = w1[ri] };

            int[] cur_loop = new int[SIDES];
            float vc = 0.20f + ri * 0.035f;
            for (int k = 0; k < SIDES; ++k)
            {
                float uc = k / (float)SIDES;
                float ang = uc * Mathf.PI * 2f;
                float ca = Mathf.Cos(ang);
                float sa = Mathf.Sin(ang);
                Vector3 pt = c + u_axis * (ca * ru) + v_axis * (sa * rv);

                // Optional top-of-shoulder curve lift (ca > 0), armpit tuck, inner-underarm pull, & lower Red wedge fill (ca < 0)
                float ring_w = ri == 0 ? 1.0f : 0.6f;
                if (ca > 0f && Mathf.Abs(tuning.deltoid_lift) > 1e-4f)
                    pt += u_axis * (ca * bare_arm_r * tuning.deltoid_lift * ring_w);
                if (ca < 0f && Mathf.Abs(tuning.armpit_tuck) > 1e-4f)
                    pt += u_axis * (-ca * bare_arm_r * tuning.armpit_tuck * ring_w);
                if (ca < 0f && Mathf.Abs(tuning.underarm_in) > 1e-4f)
                    pt -= u_axis * (-ca * bare_arm_r * tuning.underarm_in * ring_w);
                if (ca < 0f && Mathf.Abs(tuning.lower_red_drop) > 1e-4f)
                    pt += Vector3.down * (-ca * bare_arm_r * tuning.lower_red_drop * ring_w);

                cur_loop[k] = verts.Count;
                verts.Add(pt);
                uvs.Add(new Vector2(uc, vc));
                weights.Add(bw);
            }

            var ring_tris = sec_tris[4]; // Red: welded shoulder socket
            for (int k = 0; k < SIDES; ++k)
            {
                int kn = (k + 1) % SIDES;
                int v0 = prev_loop[k], v1 = prev_loop[kn], v2 = cur_loop[k], v3 = cur_loop[kn];
                ring_tris.Add(v0); ring_tris.Add(v1); ring_tris.Add(v2);
                ring_tris.Add(v1); ring_tris.Add(v3); ring_tris.Add(v2);
            }
            prev_loop = cur_loop;
        }

        int cap = verts.Count;
        verts.Add(p_sh + arm_axis * (bicep_len * (u0 + 0.035f)));
        uvs.Add(new Vector2(0.5f, 0.28f));
        weights.Add(new BoneWeight { boneIndex0 = sleeve_joint_bone, weight0 = 1f });
        var cap_tris = sec_tris[4];
        for (int k = 0; k < SIDES; ++k)
        {
            int kn = (k + 1) % SIDES;
            cap_tris.Add(cap); cap_tris.Add(prev_loop[k]); cap_tris.Add(prev_loop[kn]);
        }
    }

    static void extrude_bare_upper_thigh(
        List<Vector3> verts, List<Vector2> uvs, List<BoneWeight> weights, List<int> tris,
        int[] top_loop,
        Vector3 hip_local, Vector3 knee_local,
        Transform hip_bone, Transform body_root,
        float bare_r, int leg_bone_idx, int sides, bool is_right)
    {
        Vector3 h_right = body_root.InverseTransformDirection(hip_bone.right).normalized;
        Vector3 h_fwd = body_root.InverseTransformDirection(hip_bone.forward).normalized;
        Vector3 h_up = (hip_local - knee_local).normalized;
        float thigh_len = Vector3.Distance(hip_local, knee_local);

        // Smooth transition from pelvis into upper thigh, tucking cleanly inside procedural_skinned_leg (which starts at u=0.14)
        float[] u_fracs = { 0.14f, 0.28f, 0.34f };
        float[] r_mults = { 0.99f, 0.95f, 0.78f };
        float[] w_pelvis = { 0.45f, 0.08f, 0.00f };
        float[] v_coords = { 0.88f, 0.95f, 1.00f };

        int inner_k = is_right ? 4 : 0;
        int[] prev_loop = top_loop;
        for (int ri = 0; ri < u_fracs.Length; ++ri)
        {
            Vector3 c = Vector3.Lerp(hip_local, knee_local, u_fracs[ri]);
            float rx = bare_r * r_mults[ri];
            float rz = bare_r * r_mults[ri] * 1.03f;
            float wp = w_pelvis[ri];
            BoneWeight bw = wp > 1e-3f
                ? new BoneWeight { boneIndex0 = 0, weight0 = wp, boneIndex1 = leg_bone_idx, weight1 = 1f - wp }
                : new BoneWeight { boneIndex0 = leg_bone_idx, weight0 = 1f };

            int[] cur_loop = new int[sides];
            for (int k = 0; k < sides; ++k)
            {
                float uc = k / (float)sides;
                float ang = uc * Mathf.PI * 2f;
                Vector3 pt = c + h_right * (Mathf.Cos(ang) * rx) + h_fwd * (Mathf.Sin(ang) * rz);
                if (ri == 0 && k == inner_k)
                    pt += h_up * (thigh_len * 0.06f);

                cur_loop[k] = verts.Count;
                verts.Add(pt);
                uvs.Add(new Vector2(uc, v_coords[ri]));
                weights.Add(bw);
            }

            for (int k = 0; k < sides; ++k)
            {
                int kn = (k + 1) % sides;
                int v0 = prev_loop[k], v1 = prev_loop[kn], v2 = cur_loop[k], v3 = cur_loop[kn];
                tris.Add(v0); tris.Add(v1); tris.Add(v2);
                tris.Add(v1); tris.Add(v3); tris.Add(v2);
            }
            prev_loop = cur_loop;
        }

        int bot_cap = verts.Count;
        verts.Add(Vector3.Lerp(hip_local, knee_local, 0.34f));
        uvs.Add(new Vector2(0.5f, 1f));
        weights.Add(new BoneWeight { boneIndex0 = leg_bone_idx, weight0 = 1f });
        for (int k = 0; k < sides; ++k)
        {
            int kn = (k + 1) % sides;
            tris.Add(bot_cap); tris.Add(prev_loop[k]); tris.Add(prev_loop[kn]);
        }
    }

    /// <summary> Builds a fuller ball-and-socket shirt shoulder cap parented directly to arm_shoulder:
    /// spherical dome centered on shoulder.position with a gentle inward flare into the torso dome,
    /// tapering smoothly into a short cap-sleeve cuff covering the upper arm. </summary>
    static Mesh build_ball_shoulder_cap(
        Transform arm_shoulder,
        Transform arm_elbow,
        Transform body_root,
        float torso_center_x,
        float deltoid_world_r,
        float muscle,
        Material shirt_mat,
        out MeshRenderer mr)
    {
        const int SIDES = 12;

        // Convert world deltoid radius into arm_shoulder's local space (handles FBX 100x parent scale cleanly!)
        Vector3 el_local = arm_shoulder.InverseTransformPoint(arm_elbow.position);
        float local_bicep = el_local.magnitude;
        float world_bicep = Vector3.Distance(arm_shoulder.position, arm_elbow.position);
        if (local_bicep < 1e-4f || world_bicep < 1e-4f)
        {
            mr = null;
            return null;
        }
        float w2l = local_bicep / world_bicep;
        float cap_r = Mathf.Max(deltoid_world_r * 1.28f, world_bicep * 0.112f) * w2l;

        // arm_shoulder's local -Y points down along the bicep toward elbow
        Vector3 down = el_local / local_bicep;
        Vector3 up = -down;

        // Direction pointing inward from shoulder toward torso center (for smooth blend into torso dome)
        Vector3 sh_in_body = body_root.InverseTransformPoint(arm_shoulder.position);
        float side = sh_in_body.x >= torso_center_x ? 1f : -1f;
        Vector3 inward_world = body_root.TransformDirection(new Vector3(-side, 0f, 0f));
        Vector3 inward_local = arm_shoulder.InverseTransformDirection(inward_world);
        inward_local = (inward_local - Vector3.Dot(inward_local, up) * up).normalized;
        if (inward_local.sqrMagnitude < 1e-4f) inward_local = Vector3.right;

        // Build orthogonal right/fwd axes in arm_shoulder local space (right = inward toward torso)
        Vector3 right = inward_local;
        Vector3 fwd = Vector3.Cross(right, up).normalized;

        // 9 rings: full spherical dome blended inward into torso -> elongated deltoid teardrop
        // -> longer short-sleeve cuff (0.245 of bicep) -> tucked hem
        Vector3[] centers =
        {
            up * (cap_r * 0.86f) + right * (cap_r * 0.24f),
            up * (cap_r * 0.56f) + right * (cap_r * 0.22f),
            up * (cap_r * 0.22f) + right * (cap_r * 0.14f),
            right * (cap_r * 0.06f),
            down * (local_bicep * 0.07f) + right * (cap_r * 0.02f),
            down * (local_bicep * 0.14f),
            down * (local_bicep * 0.21f),
            down * (local_bicep * 0.245f),
            down * (local_bicep * 0.255f)
        };
        float[] radii =
        {
            cap_r * 0.62f,
            cap_r * 0.90f,
            cap_r * (1.04f + muscle * 0.05f),
            cap_r * (1.04f + muscle * 0.07f),
            cap_r * (0.98f + muscle * 0.06f),
            cap_r * (0.94f + muscle * 0.04f),
            cap_r * 0.90f,
            cap_r * 0.87f,
            cap_r * 0.75f // Tucked inner hem (prevents dark bottom-cap normal line!)
        };
        // Smooth, elongated teardrop deltoid along the upper arm (no pointy horizontal ball!)
        float[] outer_delt = { 0.00f, 0.04f, 0.10f, 0.14f, 0.13f, 0.09f, 0.04f, 0.00f, 0.00f };

        int ring_count = centers.Length;
        int total_verts = ring_count * SIDES + 2;
        var verts = new Vector3[total_verts];
        var uvs = new Vector2[total_verts];

        int idx = 0;
        for (int ri = 0; ri < ring_count; ++ri)
        {
            float vc = (float)ri / (ring_count - 1);
            float delt_push = outer_delt[ri] * muscle * cap_r;
            float fb_scale = 1.06f + outer_delt[ri] * muscle * 0.22f;
            for (int k = 0; k < SIDES; ++k)
            {
                float uc = k / (float)SIDES;
                float ang = uc * Mathf.PI * 2f;
                float ca = Mathf.Cos(ang);
                float sa = Mathf.Sin(ang);
                float extra_out = (ca < 0f && delt_push > 1e-5f) ? (Mathf.Pow(-ca, 1.4f) * delt_push) : 0f;
                Vector3 off = right * (ca * radii[ri] - extra_out) + fwd * (sa * radii[ri] * fb_scale);
                verts[idx] = centers[ri] + off;
                uvs[idx] = new Vector2(uc, vc);
                idx++;
            }
        }

        int top_cap = idx++;
        verts[top_cap] = up * (cap_r * 1.02f) + right * (cap_r * 0.24f);
        uvs[top_cap] = new Vector2(0.5f, 0f);

        int bot_cap = idx++;
        verts[bot_cap] = centers[ring_count - 1];
        uvs[bot_cap] = new Vector2(0.5f, 1f);

        var tris = new List<int>((ring_count - 1) * SIDES * 6 + SIDES * 6);
        for (int ri = 0; ri < ring_count - 1; ++ri)
        {
            int r0 = ri * SIDES;
            int r1 = (ri + 1) * SIDES;
            for (int k = 0; k < SIDES; ++k)
            {
                int kn = (k + 1) % SIDES;
                int v0 = r0 + k, v1 = r0 + kn, v2 = r1 + k, v3 = r1 + kn;
                tris.Add(v0); tris.Add(v1); tris.Add(v2);
                tris.Add(v1); tris.Add(v3); tris.Add(v2);
            }
        }
        int last_ring = (ring_count - 1) * SIDES;
        for (int k = 0; k < SIDES; ++k)
        {
            int kn = (k + 1) % SIDES;
            tris.Add(top_cap); tris.Add(kn); tris.Add(k);
            tris.Add(bot_cap); tris.Add(last_ring + k); tris.Add(last_ring + kn);
        }

        Mesh mesh = new Mesh { name = "procedural_shoulder_cap" };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        var go = new GameObject("procedural_shoulder_cap");
        go.transform.SetParent(arm_shoulder, false);
        go.layer = arm_shoulder.gameObject.layer;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = shirt_mat;

        return mesh;
    }

    /// <summary> Builds ONE continuous, watertight, GPU-skinned shorts mesh combining the pelvis
    /// (12-sided waist/hips) bifurcated cleanly into both 8-sided shorts legs (left_hip & right_hip). </summary>
    static Mesh build_welded_shorts(
        Transform body_root,
        Transform left_hip,
        Transform right_hip,
        Vector3 lh, Vector3 lk,
        Vector3 rh, Vector3 rk,
        float center_x, float center_z,
        float hip_y, float waist_y, float torso_h,
        float hips_outer_rx, float hips_rz, float waist_rz,
        float shorts_local_r, float body_exp, float m,
        Material pants_mat,
        out SkinnedMeshRenderer smr)
    {
        const int W_SIDES = 12;
        const int L_SIDES = 8;

        var verts = new List<Vector3>(120);
        var uvs = new List<Vector2>(120);
        var weights = new List<BoneWeight>(120);
        var tris = new List<int>(360);

        float glute = hips_rz * (0.06f + m * 0.08f);
        float exp = Mathf.Lerp(0.84f, 0.78f, m);

        // --- 1. Four 12-vertex upper rings (TOP -> BOTTOM: tucked waist -> waistband -> upper hip -> hip split ring H) ---
        float[] ring_y =
        {
            waist_y + torso_h * 0.05f,
            waist_y,
            hip_y + torso_h * 0.08f,
            hip_y - torso_h * 0.01f
        };
        float[] ring_rx = { hips_outer_rx * 0.96f, hips_outer_rx * 1.00f, hips_outer_rx * 1.01f, hips_outer_rx * 1.00f };
        // Smooth consistent side profile from waistband -> hip (eliminates the side dip right under the shirt hem!)
        float[] ring_rz = { hips_rz * 0.98f,       hips_rz * 1.01f,       hips_rz * 1.03f,       hips_rz * 1.03f };
        float[] ring_glute = { 0f, 0f, glute * 0.65f, glute * 0.95f };
        float[] ring_pinch = { 0f, 0f, 0f, 0.04f };
        float[] ring_v = { 0.00f, 0.12f, 0.26f, 0.42f };

        int[] upper_ring_start = new int[4];
        for (int ri = 0; ri < 4; ++ri)
        {
            upper_ring_start[ri] = verts.Count;
            for (int k = 0; k < W_SIDES; ++k)
            {
                float uc = k / (float)W_SIDES;
                float ang = uc * Mathf.PI * 2f;
                float ca = Mathf.Cos(ang);
                float sa = Mathf.Sin(ang);

                float sx = Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), exp) * ring_rx[ri];
                float sz = Mathf.Sign(sa) * Mathf.Pow(Mathf.Abs(sa), exp) * ring_rz[ri];
                if (sa < 0f) sz -= Mathf.Pow(-sa, 1.5f) * ring_glute[ri];
                if (ring_pinch[ri] > 0f) sz *= (1f - ring_pinch[ri] * sa * sa);

                verts.Add(new Vector3(center_x + sx, ring_y[ri], center_z + sz));
                uvs.Add(new Vector2(uc, ring_v[ri]));

                // Smoothly blend hip-split ring H into left (bone 1) / right (bone 2) hips so leg lifts never crease harshly
                BoneWeight bw;
                if (ri == 3)
                {
                    if (k == 3 || k == 9)
                        bw = new BoneWeight { boneIndex0 = 0, weight0 = 1f };
                    else if (k < 3 || k > 9) // Right hip side -> bone 2
                    {
                        float w_leg = (k == 0 || k == 1 || k == 11) ? 0.45f : 0.28f;
                        bw = new BoneWeight { boneIndex0 = 0, weight0 = 1f - w_leg, boneIndex1 = 2, weight1 = w_leg };
                    }
                    else // Left hip side -> bone 1
                    {
                        float w_leg = (k == 5 || k == 6 || k == 7) ? 0.45f : 0.28f;
                        bw = new BoneWeight { boneIndex0 = 0, weight0 = 1f - w_leg, boneIndex1 = 1, weight1 = w_leg };
                    }
                }
                else
                {
                    bw = new BoneWeight { boneIndex0 = 0, weight0 = 1f };
                }
                weights.Add(bw);
            }
        }

        // Connect the 4 upper rings (TOP -> BOTTOM)
        for (int ri = 0; ri < 3; ++ri)
        {
            int r0 = upper_ring_start[ri];
            int r1 = upper_ring_start[ri + 1];
            for (int k = 0; k < W_SIDES; ++k)
            {
                int kn = (k + 1) % W_SIDES;
                int v0 = r0 + k, v1 = r0 + kn, v2 = r1 + k, v3 = r1 + kn;
                tris.Add(v0); tris.Add(v1); tris.Add(v2);
                tris.Add(v1); tris.Add(v3); tris.Add(v2);
            }
        }

        // Top waist cap (outward normal = +Y)
        int waist_cap = verts.Count;
        verts.Add(new Vector3(center_x, ring_y[0] + torso_h * 0.01f, center_z));
        uvs.Add(new Vector2(0.5f, 0f));
        weights.Add(new BoneWeight { boneIndex0 = 0, weight0 = 1f });
        for (int k = 0; k < W_SIDES; ++k)
        {
            int kn = (k + 1) % W_SIDES;
            tris.Add(waist_cap); tris.Add(upper_ring_start[0] + kn); tris.Add(upper_ring_start[0] + k);
        }

        // --- 2. Shared Crotch Bridge Vertex (higher & softly rounded U-arch instead of a sharp ^ peak!) ---
        int crotch_mid = verts.Count;
        float crotch_y = hip_y - torso_h * 0.085f;
        verts.Add(new Vector3(center_x, crotch_y, center_z));
        uvs.Add(new Vector2(0.5f, 0.50f));
        weights.Add(new BoneWeight { boneIndex0 = 0, weight0 = 1f });

        int h0 = upper_ring_start[3];
        // Verified compass-aligned 8-vert loops around each leg (CCW viewed from above, k=0 is +X):
        int[] right_top_loop = { h0 + 0, h0 + 1, h0 + 2, h0 + 3, crotch_mid, h0 + 9, h0 + 10, h0 + 11 };
        int[] left_top_loop  = { crotch_mid, h0 + 3, h0 + 4, h0 + 5, h0 + 6, h0 + 7, h0 + 8, h0 + 9 };

        // --- 3. Extrude Right Shorts Leg (bone 2) & Left Shorts Leg (bone 1) seamlessly from those loops ---
        extrude_shorts_leg(verts, uvs, weights, tris, right_top_loop, rh, rk, right_hip, body_root, shorts_local_r, 2, L_SIDES, is_right: true);
        extrude_shorts_leg(verts, uvs, weights, tris, left_top_loop,  lh, lk, left_hip,  body_root, shorts_local_r, 1, L_SIDES, is_right: false);

        Mesh mesh = new Mesh { name = "procedural_welded_shorts" };
        mesh.vertices = verts.ToArray();
        mesh.uv = uvs.ToArray();
        mesh.triangles = tris.ToArray();
        mesh.boneWeights = weights.ToArray();
        mesh.RecalculateNormals();

        Matrix4x4 root_l2w = body_root.localToWorldMatrix;
        mesh.bindposes = new Matrix4x4[]
        {
            body_root.worldToLocalMatrix * root_l2w,
            left_hip.worldToLocalMatrix * root_l2w,
            right_hip.worldToLocalMatrix * root_l2w
        };
        mesh.RecalculateBounds();

        var go = new GameObject("procedural_welded_shorts_mesh");
        go.transform.SetParent(body_root, false);
        go.layer = body_root.gameObject.layer;

        smr = go.AddComponent<SkinnedMeshRenderer>();
        smr.sharedMesh = mesh;
        smr.bones = new Transform[] { body_root, left_hip, right_hip };
        smr.rootBone = body_root;
        smr.quality = SkinQuality.Bone2;
        smr.updateWhenOffscreen = false;
        smr.localBounds = new Bounds(new Vector3(center_x, hip_y - torso_h * 0.25f, center_z), Vector3.one * (torso_h * 2.4f));
        if (pants_mat != null) smr.sharedMaterial = pants_mat;

        return mesh;
    }

    static void extrude_shorts_leg(
        List<Vector3> verts, List<Vector2> uvs, List<BoneWeight> weights, List<int> tris,
        int[] top_loop,
        Vector3 hip_local, Vector3 knee_local,
        Transform hip_bone, Transform body_root,
        float shorts_r, int leg_bone_idx, int sides, bool is_right)
    {
        Vector3 h_right = body_root.InverseTransformDirection(hip_bone.right).normalized;
        Vector3 h_fwd = body_root.InverseTransformDirection(hip_bone.forward).normalized;
        Vector3 h_up = (hip_local - knee_local).normalized;
        float thigh_len = Vector3.Distance(hip_local, knee_local);

        // 4 rings down the shorts leg: rounded inner-arch transition -> upper thigh -> outer cuff -> tucked hem
        // High leg-bone weight at u=0.14 (88% leg) + generous clearance -> ZERO Crouch hip-crease poke-through!
        float[] u_fracs = { 0.14f, 0.34f, 0.72f, 0.75f };
        float[] r_mults = { 1.08f, 1.04f, 0.97f, 0.84f };
        float[] w_pelvis = { 0.12f, 0.00f, 0.00f, 0.00f };
        float[] v_coords = { 0.54f, 0.68f, 0.94f, 1.00f };

        int inner_k = is_right ? 4 : 0; // Inner thigh vertex facing the crotch gap
        int[] prev_loop = top_loop;
        for (int ri = 0; ri < u_fracs.Length; ++ri)
        {
            Vector3 c = Vector3.Lerp(hip_local, knee_local, u_fracs[ri]);
            float rx = shorts_r * r_mults[ri];
            float rz = shorts_r * r_mults[ri] * 1.03f;
            float wp = w_pelvis[ri];
            BoneWeight bw = wp > 1e-3f
                ? new BoneWeight { boneIndex0 = 0, weight0 = wp, boneIndex1 = leg_bone_idx, weight1 = 1f - wp }
                : new BoneWeight { boneIndex0 = leg_bone_idx, weight0 = 1f };

            int[] cur_loop = new int[sides];
            for (int k = 0; k < sides; ++k)
            {
                float uc = k / (float)sides;
                float ang = uc * Mathf.PI * 2f;
                Vector3 pt = c + h_right * (Mathf.Cos(ang) * rx) + h_fwd * (Mathf.Sin(ang) * rz);

                // Gently lift the inner crotch-facing vertex on the first ring to form a smooth rounded U-arch
                if (ri == 0 && k == inner_k)
                    pt += h_up * (thigh_len * 0.06f);

                cur_loop[k] = verts.Count;
                verts.Add(pt);
                uvs.Add(new Vector2(uc, v_coords[ri]));
                weights.Add(bw);
            }

            for (int k = 0; k < sides; ++k)
            {
                int kn = (k + 1) % sides;
                int v0 = prev_loop[k], v1 = prev_loop[kn], v2 = cur_loop[k], v3 = cur_loop[kn];
                tris.Add(v0); tris.Add(v1); tris.Add(v2);
                tris.Add(v1); tris.Add(v3); tris.Add(v2);
            }
            prev_loop = cur_loop;
        }

        // Bottom hem cap (hidden inside thigh skin, closes mesh cleanly)
        int bot_cap = verts.Count;
        verts.Add(Vector3.Lerp(hip_local, knee_local, 0.74f));
        uvs.Add(new Vector2(0.5f, 1f));
        weights.Add(new BoneWeight { boneIndex0 = leg_bone_idx, weight0 = 1f });
        for (int k = 0; k < sides; ++k)
        {
            int kn = (k + 1) % sides;
            tris.Add(bot_cap); tris.Add(prev_loop[k]); tris.Add(prev_loop[kn]);
        }
    }

    /// <summary> Builds ONE continuous, watertight, all-quad, GPU-skinned shirt mesh combining
    /// the torso (12-sided hem -> armpit), gentle sloped trapezius/collar (8-sided), and BOTH
    /// sloped shoulder-to-bicep sleeves (8-sided) with shared smooth normals and ZERO seam line. </summary>
    static Mesh build_welded_shirt(
        Transform body_root,
        Transform left_sj, Transform left_sh, Transform left_el,
        Transform right_sj, Transform right_sh, Transform right_el,
        float center_x, float center_z,
        float hip_y, float sh_y, float head_y,
        float sh_half_w, float torso_h,
        float hips_outer_rx, float waist_rx, float waist_rz,
        float rib_rx, float rib_rz, float armpit_rx, float chest_rz,
        float body_exp, float pec_bulge, float upper_back_bulge,
        float left_deltoid_r, float right_deltoid_r,
        float m, Material shirt_mat,
        out SkinnedMeshRenderer smr)
    {
        const int T_SIDES = 12;
        const int N_SIDES = 8;

        var verts = new List<Vector3>(180);
        var uvs = new List<Vector2>(180);
        var weights = new List<BoneWeight>(180);
        var tris = new List<int>(600);

        float hem_y = hip_y + torso_h * 0.13f;
        float collar_y = head_y + torso_h * 0.035f;
        float armpit_y = Mathf.Lerp(hip_y, sh_y, 0.78f);
        float neck_r = sh_half_w * (0.19f + m * 0.07f);

        // --- 1. Lower-to-Armpit Torso (5 x 12-vertex rings, BOTTOM -> TOP) ---
        var lower_rings = new torso_ring[]
        {
            new torso_ring { center = new Vector3(center_x, hem_y, center_z),                              rx = hips_outer_rx * 1.01f, rz = waist_rz * 0.99f, exp = body_exp, back_mod = 0f, front_mod = 0f },
            new torso_ring { center = new Vector3(center_x, hem_y + torso_h * 0.05f, center_z),            rx = waist_rx * 1.01f,      rz = waist_rz * 1.01f, exp = body_exp, back_mod = 0f, front_mod = 0f },
            new torso_ring { center = new Vector3(center_x, Mathf.Lerp(hip_y, sh_y, 0.38f), center_z),     rx = Mathf.Lerp(waist_rx, rib_rx, 0.45f), rz = Mathf.Lerp(waist_rz, rib_rz, 0.45f), exp = body_exp, back_mod = 0f, front_mod = pec_bulge * 0.15f },
            new torso_ring { center = new Vector3(center_x, Mathf.Lerp(hip_y, sh_y, 0.60f), center_z),     rx = rib_rx,                rz = rib_rz,          exp = body_exp, back_mod = upper_back_bulge * 0.45f, front_mod = pec_bulge * 0.50f },
            new torso_ring { center = new Vector3(center_x, armpit_y, center_z),                           rx = armpit_rx,             rz = Mathf.Lerp(rib_rz, chest_rz, 0.85f), exp = body_exp, back_mod = upper_back_bulge * 0.85f, front_mod = pec_bulge * 0.90f }
        };

        int[] ring_start = new int[lower_rings.Length];
        for (int ri = 0; ri < lower_rings.Length; ++ri)
        {
            var r = lower_rings[ri];
            ring_start[ri] = verts.Count;
            float vc = ri * 0.15f;
            for (int k = 0; k < T_SIDES; ++k)
            {
                float uc = k / (float)T_SIDES;
                float ang = uc * Mathf.PI * 2f;
                float ca = Mathf.Cos(ang);
                float sa = Mathf.Sin(ang);

                float sx = Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), r.exp) * r.rx;
                float sz = Mathf.Sign(sa) * Mathf.Pow(Mathf.Abs(sa), r.exp) * r.rz;
                if (sa > 0f && r.front_mod > 0f) sz += Mathf.Pow(sa, 1.5f) * r.front_mod;
                if (sa < 0f && r.back_mod > 0f) sz -= Mathf.Pow(-sa, 1.5f) * r.back_mod;

                // Subtle armpit lift on the upper chest front/back corners (A[2],A[4],A[8],A[10]) so the armhole rounds smoothly
                float y_off = 0f;
                if (ri == lower_rings.Length - 1)
                {
                    if (k == 2 || k == 3 || k == 4 || k == 8 || k == 9 || k == 10)
                        y_off = torso_h * 0.045f;
                    else if (k == 1 || k == 5 || k == 7 || k == 11)
                        y_off = torso_h * 0.015f;
                }

                verts.Add(r.center + new Vector3(sx, y_off, sz));
                uvs.Add(new Vector2(uc, vc));
                weights.Add(new BoneWeight { boneIndex0 = 0, weight0 = 1f });
            }
        }

        // Connect lower torso rings (BOTTOM -> TOP, outward normal)
        for (int ri = 0; ri < lower_rings.Length - 1; ++ri)
        {
            int r0 = ring_start[ri];
            int r1 = ring_start[ri + 1];
            for (int k = 0; k < T_SIDES; ++k)
            {
                int kn = (k + 1) % T_SIDES;
                int v0 = r0 + k, v1 = r0 + kn, v2 = r1 + k, v3 = r1 + kn;
                tris.Add(v0); tris.Add(v2); tris.Add(v1);
                tris.Add(v1); tris.Add(v2); tris.Add(v3);
            }
        }

        // Bottom hem cap (outward normal = -Y)
        int bot_cap = verts.Count;
        verts.Add(new Vector3(center_x, hem_y, center_z));
        uvs.Add(new Vector2(0.5f, 0f));
        weights.Add(new BoneWeight { boneIndex0 = 0, weight0 = 1f });
        for (int k = 0; k < T_SIDES; ++k)
        {
            int kn = (k + 1) % T_SIDES;
            tris.Add(bot_cap); tris.Add(ring_start[0] + k); tris.Add(ring_start[0] + kn);
        }

        // --- 2. Gentle Sloped Trapezius / Clavicle Ring T (8 verts, sloping smoothly into the neck line!) ---
        // k=0:+X (right trap), k=1:+X+Z, k=2:+Z (sternum), k=3:-X+Z, k=4:-X (left trap), k=5:-X-Z, k=6:-Z, k=7:+X-Z
        float trap_rx = sh_half_w * (0.76f + m * 0.08f);
        float trap_rz = chest_rz * 0.86f;
        float trap_side_y = Mathf.Lerp(collar_y, sh_y + torso_h * 0.03f, 0.48f); // Slightly fuller, smooth slope from neck!
        float trap_fb_y = Mathf.Lerp(collar_y, sh_y + torso_h * 0.03f, 0.44f);

        int t0 = verts.Count;
        for (int k = 0; k < N_SIDES; ++k)
        {
            float uc = k / (float)N_SIDES;
            float ang = uc * Mathf.PI * 2f;
            float ca = Mathf.Cos(ang);
            float sa = Mathf.Sin(ang);

            float sx = ca * trap_rx;
            float sz = sa * trap_rz;
            if (sa > 0f) sz += sa * pec_bulge * 0.40f;
            else sz += sa * upper_back_bulge * 0.45f;

            float ty = Mathf.Lerp(trap_fb_y, trap_side_y, ca * ca);
            verts.Add(new Vector3(center_x + sx, ty, center_z + sz));
            uvs.Add(new Vector2(uc, 0.78f));
            weights.Add(new BoneWeight { boneIndex0 = 0, weight0 = 1f });
        }

        // --- 3. Smooth Neck Collar Rings (Outer collar + tucked inner collar + top cap) ---
        int n0 = verts.Count;
        for (int k = 0; k < N_SIDES; ++k)
        {
            float uc = k / (float)N_SIDES;
            float ang = uc * Mathf.PI * 2f;
            verts.Add(new Vector3(center_x + Mathf.Cos(ang) * (neck_r * 1.15f), collar_y, center_z + Mathf.Sin(ang) * (neck_r * 1.12f)));
            uvs.Add(new Vector2(uc, 0.94f));
            weights.Add(new BoneWeight { boneIndex0 = 0, weight0 = 1f });
        }
        int ni0 = verts.Count;
        for (int k = 0; k < N_SIDES; ++k)
        {
            float uc = k / (float)N_SIDES;
            float ang = uc * Mathf.PI * 2f;
            verts.Add(new Vector3(center_x + Mathf.Cos(ang) * (neck_r * 0.82f), collar_y - torso_h * 0.025f, center_z + Mathf.Sin(ang) * (neck_r * 0.82f)));
            uvs.Add(new Vector2(uc, 1.00f));
            weights.Add(new BoneWeight { boneIndex0 = 0, weight0 = 1f });
        }

        // Connect T -> Outer Neck -> Inner Neck
        for (int k = 0; k < N_SIDES; ++k)
        {
            int kn = (k + 1) % N_SIDES;
            tris.Add(t0 + k); tris.Add(n0 + k); tris.Add(t0 + kn);
            tris.Add(t0 + kn); tris.Add(n0 + k); tris.Add(n0 + kn);

            tris.Add(n0 + k); tris.Add(ni0 + k); tris.Add(n0 + kn);
            tris.Add(n0 + kn); tris.Add(ni0 + k); tris.Add(ni0 + kn);
        }
        int top_cap = verts.Count;
        verts.Add(new Vector3(center_x, collar_y - torso_h * 0.03f, center_z));
        uvs.Add(new Vector2(0.5f, 1f));
        weights.Add(new BoneWeight { boneIndex0 = 0, weight0 = 1f });
        for (int k = 0; k < N_SIDES; ++k)
        {
            int kn = (k + 1) % N_SIDES;
            tris.Add(top_cap); tris.Add(ni0 + kn); tris.Add(ni0 + k);
        }

        // --- 4. Front & Back Upper-Chest Bridges (Armpit Ring A -> Trapezius Ring T) ---
        int a0 = ring_start[lower_rings.Length - 1];
        // Front Chest: A[2]..A[4] -> T[1]..T[3]
        tris.Add(a0 + 2); tris.Add(t0 + 1); tris.Add(a0 + 3);
        tris.Add(a0 + 3); tris.Add(t0 + 1); tris.Add(t0 + 2);
        tris.Add(a0 + 3); tris.Add(t0 + 2); tris.Add(a0 + 4);
        tris.Add(a0 + 4); tris.Add(t0 + 2); tris.Add(t0 + 3);

        // Back Chest: A[8]..A[10] -> T[5]..T[7]
        tris.Add(a0 + 8); tris.Add(t0 + 5); tris.Add(a0 + 9);
        tris.Add(a0 + 9); tris.Add(t0 + 5); tris.Add(t0 + 6);
        tris.Add(a0 + 9); tris.Add(t0 + 6); tris.Add(a0 + 10);
        tris.Add(a0 + 10); tris.Add(t0 + 6); tris.Add(t0 + 7);

        // --- 5. Extrude BOTH Sloped Shoulder-to-Bicep Sleeves directly from the welded 8-vert armholes! ---
        // Right Armhole (CCW viewed along outward arm axis: TOP -> FRONT -> BOTTOM -> BACK)
        int[] right_armhole = { t0 + 0, t0 + 1, a0 + 2, a0 + 1, a0 + 0, a0 + 11, a0 + 10, t0 + 7 };
        // Left Armhole  (CCW viewed along outward arm axis: TOP -> BACK -> BOTTOM -> FRONT)
        int[] left_armhole  = { t0 + 4, t0 + 5, a0 + 8, a0 + 7, a0 + 6, a0 + 5, a0 + 4, t0 + 3 };

        extrude_welded_sleeve(verts, uvs, weights, tris, right_armhole, body_root, right_sh, right_el, right_deltoid_r, m, 3, 4, is_right: true);
        extrude_welded_sleeve(verts, uvs, weights, tris, left_armhole,  body_root, left_sh,  left_el,  left_deltoid_r,  m, 1, 2, is_right: false);

        Mesh mesh = new Mesh { name = "procedural_welded_shirt" };
        mesh.vertices = verts.ToArray();
        mesh.uv = uvs.ToArray();
        mesh.triangles = tris.ToArray();
        mesh.boneWeights = weights.ToArray();
        mesh.RecalculateNormals();

        Matrix4x4 root_l2w = body_root.localToWorldMatrix;
        mesh.bindposes = new Matrix4x4[]
        {
            body_root.worldToLocalMatrix * root_l2w,
            left_sj.worldToLocalMatrix * root_l2w,
            left_sh.worldToLocalMatrix * root_l2w,
            right_sj.worldToLocalMatrix * root_l2w,
            right_sh.worldToLocalMatrix * root_l2w
        };
        mesh.RecalculateBounds();

        var go = new GameObject("procedural_welded_shirt_mesh");
        go.transform.SetParent(body_root, false);
        go.layer = body_root.gameObject.layer;

        smr = go.AddComponent<SkinnedMeshRenderer>();
        smr.sharedMesh = mesh;
        smr.bones = new Transform[] { body_root, left_sj, left_sh, right_sj, right_sh };
        smr.rootBone = body_root;
        smr.quality = SkinQuality.Bone2;
        smr.updateWhenOffscreen = false;
        smr.localBounds = new Bounds(new Vector3(center_x, (hip_y + collar_y) * 0.5f, center_z), Vector3.one * (torso_h * 2.6f));
        if (shirt_mat != null) smr.sharedMaterial = shirt_mat;

        return mesh;
    }

    static void extrude_welded_sleeve(
        List<Vector3> verts, List<Vector2> uvs, List<BoneWeight> weights, List<int> tris,
        int[] armhole_loop,
        Transform body_root,
        Transform arm_shoulder,
        Transform arm_elbow,
        float deltoid_r,
        float m,
        int sleeve_joint_bone,
        int shoulder_bone,
        bool is_right)
    {
        const int SIDES = 8;
        Vector3 p_sh = body_root.InverseTransformPoint(arm_shoulder.position);
        Vector3 p_el = body_root.InverseTransformPoint(arm_elbow.position);
        Vector3 arm_down = p_el - p_sh;
        float bicep_len = arm_down.magnitude;
        if (bicep_len < 1e-4f) return;
        arm_down /= bicep_len;

        Vector3 s_fwd = body_root.InverseTransformDirection(arm_shoulder.forward).normalized;
        float sleeve_r = Mathf.Max(deltoid_r * (1.20f + m * 0.06f), bicep_len * 0.104f);

        // Compute the armhole centroid so the shoulder curves smoothly with ZERO sharp corner
        Vector3 hole_c = Vector3.zero;
        for (int k = 0; k < SIDES; ++k) hole_c += verts[armhole_loop[k]];
        hole_c /= SIDES;

        // 5 rings: upper shoulder slope -> rounded deltoid apex -> lower deltoid -> short sleeve cuff -> tucked hem
        Vector3 sh_top = p_sh - arm_down * (sleeve_r * 0.18f);
        Vector3[] centers =
        {
            Vector3.Lerp(hole_c, sh_top, 0.48f),
            Vector3.Lerp(hole_c, p_sh + arm_down * (bicep_len * 0.02f), 0.86f),
            p_sh + arm_down * (bicep_len * 0.09f),
            p_sh + arm_down * (bicep_len * 0.18f),
            p_sh + arm_down * (bicep_len * 0.195f)
        };
        float[] ru_vals = { sleeve_r * 1.24f, sleeve_r * 1.15f, sleeve_r * 1.07f, sleeve_r * 1.00f, sleeve_r * 0.85f };
        float[] rv_vals = { sleeve_r * 1.20f, sleeve_r * 1.14f, sleeve_r * 1.08f, sleeve_r * 1.03f, sleeve_r * 0.87f };
        int[] b0 = { 0, 0, sleeve_joint_bone, shoulder_bone, shoulder_bone };
        float[] w0 = { 0.65f, 0.30f, 0.40f, 1.00f, 1.00f };
        int[] b1 = { sleeve_joint_bone, sleeve_joint_bone, shoulder_bone, shoulder_bone, shoulder_bone };
        float[] w1 = { 0.35f, 0.70f, 0.60f, 0.00f, 0.00f };

        int[] prev_loop = armhole_loop;
        for (int ri = 0; ri < centers.Length; ++ri)
        {
            Vector3 prev_c = ri == 0 ? hole_c : centers[ri - 1];
            Vector3 next_c = ri + 1 < centers.Length ? centers[ri + 1] : (centers[ri] + arm_down * 0.05f);
            Vector3 tang = (ri >= 3) ? arm_down : (next_c - prev_c).normalized;

            Vector3 v_ref = is_right ? s_fwd : -s_fwd;
            Vector3 v_axis = (v_ref - Vector3.Dot(v_ref, tang) * tang).normalized;
            Vector3 u_axis = Vector3.Cross(v_axis, tang).normalized;

            var bw = new BoneWeight { boneIndex0 = b0[ri], weight0 = w0[ri], boneIndex1 = b1[ri], weight1 = w1[ri] };
            int[] cur_loop = new int[SIDES];
            float vc = 0.82f + ri * 0.06f;

            for (int k = 0; k < SIDES; ++k)
            {
                float uc = k / (float)SIDES;
                float ang = uc * Mathf.PI * 2f;
                Vector3 pt = centers[ri] + u_axis * (Mathf.Cos(ang) * ru_vals[ri]) + v_axis * (Mathf.Sin(ang) * rv_vals[ri]);

                cur_loop[k] = verts.Count;
                verts.Add(pt);
                uvs.Add(new Vector2(uc, vc));
                weights.Add(bw);
            }

            for (int k = 0; k < SIDES; ++k)
            {
                int kn = (k + 1) % SIDES;
                int v0 = prev_loop[k], v1 = prev_loop[kn], v2 = cur_loop[k], v3 = cur_loop[kn];
                tris.Add(v0); tris.Add(v1); tris.Add(v2);
                tris.Add(v1); tris.Add(v3); tris.Add(v2);
            }
            prev_loop = cur_loop;
        }

        // Close sleeve hem cleanly inside upper bicep skin
        int cuff_cap = verts.Count;
        verts.Add(centers[centers.Length - 1]);
        uvs.Add(new Vector2(0.5f, 1f));
        weights.Add(new BoneWeight { boneIndex0 = shoulder_bone, weight0 = 1f });
        for (int k = 0; k < SIDES; ++k)
        {
            int kn = (k + 1) % SIDES;
            tris.Add(cuff_cap); tris.Add(prev_loop[k]); tris.Add(prev_loop[kn]);
        }
    }

    static Mesh build_lofted_mesh(string mesh_name, List<torso_ring> rings, int sides, Vector3 bot_cap_pos, Vector3 top_cap_pos)
    {
        int ring_count = rings.Count;
        int total_verts = ring_count * sides + 2;
        var verts = new Vector3[total_verts];
        var uvs = new Vector2[total_verts];

        int idx = 0;
        for (int ri = 0; ri < ring_count; ++ri)
        {
            var r = rings[ri];
            float vc = (float)ri / (ring_count - 1);
            for (int k = 0; k < sides; ++k)
            {
                float uc = k / (float)sides;
                float ang = uc * Mathf.PI * 2f;
                float ca = Mathf.Cos(ang);
                float sa = Mathf.Sin(ang);

                float sx = Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), r.exp) * r.rx;
                float sz = Mathf.Sign(sa) * Mathf.Pow(Mathf.Abs(sa), r.exp) * r.rz;
                if (sa > 0f && r.front_mod > 0f) sz += Mathf.Pow(sa, 1.5f) * r.front_mod;
                if (sa < 0f && r.back_mod > 0f) sz -= Mathf.Pow(-sa, 1.5f) * r.back_mod;

                verts[idx] = r.center + new Vector3(sx, 0f, sz);
                uvs[idx] = new Vector2(uc, vc);
                idx++;
            }
        }

        int bot_cap = idx++;
        verts[bot_cap] = bot_cap_pos;
        uvs[bot_cap] = new Vector2(0.5f, 0f);

        int top_cap = idx++;
        verts[top_cap] = top_cap_pos;
        uvs[top_cap] = new Vector2(0.5f, 1f);

        var tris = new List<int>((ring_count - 1) * sides * 6 + sides * 6);
        for (int ri = 0; ri < ring_count - 1; ++ri)
        {
            int r0 = ri * sides;
            int r1 = (ri + 1) * sides;
            for (int k = 0; k < sides; ++k)
            {
                int kn = (k + 1) % sides;
                int v0 = r0 + k, v1 = r0 + kn, v2 = r1 + k, v3 = r1 + kn;
                tris.Add(v0); tris.Add(v2); tris.Add(v1);
                tris.Add(v1); tris.Add(v2); tris.Add(v3);
            }
        }

        int top_ring = (ring_count - 1) * sides;
        for (int k = 0; k < sides; ++k)
        {
            int kn = (k + 1) % sides;
            tris.Add(bot_cap); tris.Add(k); tris.Add(kn);
            tris.Add(top_cap); tris.Add(top_ring + kn); tris.Add(top_ring + k);
        }

        Mesh mesh = new Mesh { name = mesh_name };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
