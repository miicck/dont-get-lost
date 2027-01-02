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

    /// <summary> Live-tunable geometry parameters for the optional Shoulder & Head Tuner window. </summary>
    public struct shoulder_tuning
    {
        public float socket_out;      // Base arm socket horizontal offset (m, scales torso + arms)
        public float arm_in_out;      // Independent arm horizontal offset (m, moves ONLY arms closer/further from torso)
        public float socket_up;       // Base arm socket vertical offset (m)
        public float trap_rx_mult;    // Trapezius ring width (* sh_half_w)
        public float trap_side_y;     // Trapezius outer slope height (0..1 toward collar)
        public float armpit_drop;     // Armpit drop below shoulder (* max_arm_r)
        public float armpit_rx_mult;  // Armpit torso width (* sh_half_w)
        public float r0_mult;         // Shoulder trapezoid width multiplier
        public float r1_mult;         // Arm deltoid ellipsoid radius multiplier
        public float deltoid_lift;    // Shoulder trapezoid top lift (* arm_r)
        public float lower_red_drop;  // Lower shoulder trapezoid diagonal fullness
        public float head_drop;       // Head vertical offset (m)
        public float head_width;      // Base head X scale
        public float head_height;     // Base head Y scale
        public float head_depth;      // Base head Z front-to-back scale
        public float neck_r_mult;     // Torso neck collar radius (* sh_half_w)
        public float collar_y_off;    // Collar height offset (* torso_h)
        public float neck_base_width; // Base FBX neck diameter scale (applies on Lean & all builds)
        public float neck_muscle_extra; // Extra neck thickening with muscle
        public float head_jaw_taper;    // Smooth V-taper from temples down to chin
        public float head_chin_proj;    // Smooth chin projection
        public float head_chin_height;  // Vertical height of under-chin shelf (0.20..0.34)
        public float head_brow_curve;   // Smooth forehead & upper-brow dome curvature
        public float head_occiput;      // Back-of-head / occiput fullness
        public float head_neck_fwd;     // Neck forward(+)/backward(-) offset under skull
        public float waist_rx_mult;   // Waist width multiplier
        public float waist_rz_mult;   // Waist depth multiplier
        public float shirt_sh_rx_add; // Shirt shoulder outer reach (* avg_arm_r beyond sh_half_w)
        public float shirt_sh_top_y;  // Shirt shoulder top height (* avg_arm_r above sh_mid.y)
        public float shirt_sh_rz;     // Shirt shoulder front/back depth (* avg_arm_r)
        public float shirt_sh_muscle; // Extra shirt shoulder scaling with Muscle
        public float shirt_cloth_s;   // Overall shirt radial clearance over bare body
        public float shirt_hem_mult;  // Shirt hem width/depth over shorts waistband
        public float shirt_top_cut;   // Upper outer shoulder ring scale
        public float shirt_mid_cut;   // Mid outer shoulder ring scale
        public float shirt_low_cut;   // Lower outer shoulder taper
        public float shorts_waist_w;  // Shorts pelvis/waistband width clearance (* hips_outer_rx)
        public float shorts_waist_d;  // Shorts pelvis/waistband depth clearance (* hips_rz)
        public float shorts_waist_d_muscle; // Extra shorts waist depth/width clearance scaling with Muscle
        public float shorts_leg_r;    // Shorts thigh leg radius clearance (* shorts_local_r)
        public float shorts_waist_y;  // Shorts waistband height offset (* torso_h)

        public static shoulder_tuning defaults => new shoulder_tuning
        {
            socket_out = -0.016f,
            arm_in_out = -0.007f,
            socket_up = -0.003f,
            trap_rx_mult = 0.83f,
            trap_side_y = 0.29f,
            armpit_drop = 2.45f,
            armpit_rx_mult = 0.75f,
            r0_mult = 0.75f,
            r1_mult = 1.24f,
            deltoid_lift = 0.49f,
            lower_red_drop = 0.52f,
            head_drop = -0.021f,
            head_width = 1.00f,
            head_height = 1.00f,
            head_depth = 1.16f,
            neck_r_mult = 0.18f,
            collar_y_off = 0.098f,
            neck_base_width = 1.00f,
            neck_muscle_extra = 0.28f,
            head_jaw_taper = 1.02f,
            head_chin_proj = 1.00f,
            head_chin_height = 0.29f,
            head_brow_curve = 1.00f,
            head_occiput = 1.00f,
            head_neck_fwd = 0.03f,
            waist_rx_mult = 0.92f,
            waist_rz_mult = 0.98f,
            shirt_sh_rx_add = 0.76f,
            shirt_sh_top_y = 0.86f,
            shirt_sh_rz = 1.28f,
            shirt_sh_muscle = 0.14f,
            shirt_cloth_s = 1.055f,
            shirt_hem_mult = 1.14f,
            shirt_top_cut = 0.89f,
            shirt_mid_cut = 0.86f,
            shirt_low_cut = 0.45f,
            shorts_waist_w = 1.10f,
            shorts_waist_d = 1.24f,
            shorts_waist_d_muscle = 0.24f,
            shorts_leg_r = 0.95f,
            shorts_waist_y = 0.000f
        };

        public string format_copy()
        {
            return string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "Body & Shirt Tuning:\n" +
                "SocketOut={0:0.000} | ArmInOut={1:0.000} | SocketUp={2:0.000}\n" +
                "TrapRX={3:0.00} | TrapSideY={4:0.00} | ArmpitDrop={5:0.00} | ArmpitRX={6:0.00} | LowRed={7:0.00}\n" +
                "R0={8:0.00} | R1={9:0.00} | DeltLift={10:0.00} | Waist=({11:0.00}, {12:0.00})\n" +
                "HeadDrop={13:0.000} | HeadScale=({14:0.00}, {15:0.00}, {16:0.00}) | NeckR={17:0.00} | CollarY={18:0.000} | NeckWidth={19:0.00} | NeckMuscle={20:0.00}\n" +
                "HeadShape=(JawTaper:{30:0.00}, ChinProj:{31:0.00}, ChinY:{32:0.00}, Brow:{33:0.00}, Occiput:{34:0.00}, NeckFwd:{35:0.00})\n" +
                "Shirt=(ShW:{21:0.00}, ShTopY:{22:0.00}, ShDepth:{23:0.00}, ShMusc:{24:0.00}, Clear:{25:0.000}, Hem:{26:0.00}, Cut:({27:0.00}, {28:0.00}, {29:0.00}))\n" +
                "Shorts=(WaistW:{36:0.00}, WaistD:{37:0.00}, WaistDM:{38:0.00}, LegR:{39:0.00}, WaistY:{40:0.000})",
                socket_out, arm_in_out, socket_up,
                trap_rx_mult, trap_side_y, armpit_drop, armpit_rx_mult, lower_red_drop,
                r0_mult, r1_mult, deltoid_lift, waist_rx_mult, waist_rz_mult,
                head_drop, head_width, head_height, head_depth, neck_r_mult, collar_y_off, neck_base_width, neck_muscle_extra,
                shirt_sh_rx_add, shirt_sh_top_y, shirt_sh_rz, shirt_sh_muscle, shirt_cloth_s, shirt_hem_mult,
                shirt_top_cut, shirt_mid_cut, shirt_low_cut,
                head_jaw_taper, head_chin_proj, head_chin_height, head_brow_curve, head_occiput, head_neck_fwd,
                shorts_waist_w, shorts_waist_d, shorts_waist_d_muscle, shorts_leg_r, shorts_waist_y);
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
        public GameObject torso_go;
        public GameObject shorts_go;
        public List<Mesh> meshes;
        public SkinnedMeshRenderer nude_body_renderer;
        public Renderer torso_renderer;
        public SkinnedMeshRenderer shorts_renderer;

        public static body_result create() => new body_result
        {
            meshes = new List<Mesh>(3)
        };
    }

    /// <summary> Generates:
    /// 1) ONE continuous GPU-skinned bare-skin base body (neck -> shoulders -> chest -> waist -> pelvis -> upper thighs)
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

        // ============================================================
        // 1. SINGLE CONTINUOUS NUDE BASE BODY (Neck -> Trapezius -> Shoulders -> Torso -> Pelvis -> Upper Thighs)
        // ============================================================
        arm left_arm = null, right_arm = null;
        if (arms != null)
        {
            for (int i = 0; i < arms.Length; ++i)
            {
                if (arms[i] == null || arms[i].shoulder == null) continue;
                Vector3 sp = body_root.InverseTransformPoint(arms[i].shoulder.position);
                if (sp.x >= center_x) right_arm = arms[i];
                else left_arm = arms[i];
            }
        }

        Mesh base_body_mesh = build_nude_base_body(
            body_root, left_leg.hip, right_leg.hip,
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
        // 2. SINGLE-CREATION SHORTS OVERLAY (Wider clearance over nude pelvis & bare thighs -> zero Crouch/shirtless poke-through!)
        // ============================================================
        float shorts_wy = waist_y + torso_h * tuning.shorts_waist_y;
        float sw_w = tuning.shorts_waist_w + m * tuning.shorts_waist_d_muscle * 0.45f;
        float sw_d = tuning.shorts_waist_d + m * tuning.shorts_waist_d_muscle;
        Mesh shorts_mesh = build_welded_shorts(
            body_root, left_leg.hip, right_leg.hip,
            lh, lk, rh, rk,
            center_x, center_z, hip_mid.y, shorts_wy, torso_h,
            hips_outer_rx * sw_w, hips_rz * sw_d, waist_rz * sw_d, shorts_local_r * tuning.shorts_leg_r,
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
            "procedural_shirt_overlay", shirt_rings, 12,
            new Vector3(center_x, hem_y - torso_h * 0.012f, center_z),
            new Vector3(center_x, collar_y + torso_h * 0.010f, center_z),
            include_caps: true);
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

            // 4..7: Curved-top Trapezoidal Shoulder Yoke (Red â€” fills full shoulder & lower armpit/lat wedge!)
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
        float[] ring_rx = { hips_outer_rx * 1.00f, hips_outer_rx * 1.01f, hips_outer_rx * 1.01f, hips_outer_rx * 1.00f };
        // Smooth consistent side profile from waistband -> hip (eliminates shirtless belly poke-through & side dip!)
        float[] ring_rz = { hips_rz * 1.01f,       hips_rz * 1.02f,       hips_rz * 1.03f,       hips_rz * 1.03f };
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

    static Mesh build_lofted_mesh(string mesh_name, List<torso_ring> rings, int sides, Vector3 bot_cap_pos, Vector3 top_cap_pos, bool include_caps = true)
    {
        int ring_count = rings.Count;
        int total_verts = ring_count * sides + (include_caps ? 2 : 0);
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

        int bot_cap = -1, top_cap = -1;
        if (include_caps)
        {
            bot_cap = idx++;
            verts[bot_cap] = bot_cap_pos;
            uvs[bot_cap] = new Vector2(0.5f, 0f);

            top_cap = idx++;
            verts[top_cap] = top_cap_pos;
            uvs[top_cap] = new Vector2(0.5f, 1f);
        }

        var tris = new List<int>((ring_count - 1) * sides * 6 + (include_caps ? sides * 6 : 0));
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

        if (include_caps)
        {
            int top_ring = (ring_count - 1) * sides;
            for (int k = 0; k < sides; ++k)
            {
                int kn = (k + 1) % sides;
                tris.Add(bot_cap); tris.Add(k); tris.Add(kn);
                tris.Add(top_cap); tris.Add(top_ring + kn); tris.Add(top_ring + k);
            }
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
