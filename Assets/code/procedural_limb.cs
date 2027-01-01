using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary> Procedural GPU-skinned limb mesh generator.
/// Foundation for migrating character models to fully procedural, seamless skinned meshes
/// with corrective half-angle joint bones (eliminating overlapping cylinders and elbow/knee pinching). </summary>
public static class procedural_limb
{
    struct ring_spec
    {
        public Vector3 center;
        public Vector3 right;
        public Vector3 forward;
        public float rx;
        public float rz;
        public float back_bulge;
        public float front_indent;
        public int bone0;
        public float w0;
        public int bone1;
        public float w1;
    }

    /// <summary> Measures the natural cross-section radius of an existing rigid limb segment mesh
    /// along its bone axis so the procedural replacement matches the character's exact scale. </summary>
    public static float measure_segment_radius(Transform mesh_root, Transform bone_frame, float segment_len, float fallback_radius)
    {
        if (mesh_root == null || bone_frame == null || segment_len < 1e-3f)
            return fallback_radius;

        float r_sum = 0f;
        int count = 0;
        foreach (var mf in mesh_root.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
            if (mf.GetComponentInParent<armour_locator>() != null) continue;

            Vector3[] verts = mf.sharedMesh.vertices;
            if (verts == null) continue;

            for (int i = 0; i < verts.Length; ++i)
            {
                Vector3 wp = mf.transform.TransformPoint(verts[i]);
                Vector3 rel = wp - bone_frame.position;
                float u = -Vector3.Dot(rel, bone_frame.up) / segment_len;
                if (u >= 0.20f && u <= 0.65f)
                {
                    float lx = Vector3.Dot(rel, bone_frame.right);
                    float lz = Vector3.Dot(rel, bone_frame.forward);
                    r_sum += Mathf.Sqrt(lx * lx + lz * lz);
                    count++;
                }
            }
        }

        return count > 0 ? (r_sum / count) : fallback_radius;
    }

    /// <summary> Builds a single continuous, watertight, GPU-skinned arm mesh (shoulder -> bicep ->
    /// smooth corrective elbow -> tapered forearm -> oval wrist) driven by 3 bones:
    /// [0] shoulder, [1] half-angle elbow_joint, [2] elbow, shaped by Muscle (0..1). </summary>
    public static Mesh build_skinned_arm(
        Transform arm_root,
        Transform shoulder,
        Transform elbow_joint,
        Transform elbow,
        Transform hand,
        float base_radius,
        float muscle,
        Material skin_mat,
        out SkinnedMeshRenderer smr)
    {
        const int SIDES = 8;

        // Positions & orientations in arm_root local space (bind pose)
        Vector3 p0 = arm_root.InverseTransformPoint(shoulder.position);
        Vector3 p1 = arm_root.InverseTransformPoint(elbow.position);
        Vector3 p2 = arm_root.InverseTransformPoint(hand.position);

        Vector3 s_up = arm_root.InverseTransformDirection(shoulder.up).normalized;
        Vector3 s_right = arm_root.InverseTransformDirection(shoulder.right).normalized;
        Vector3 s_fwd = arm_root.InverseTransformDirection(shoulder.forward).normalized;

        Vector3 e_right = arm_root.InverseTransformDirection(elbow.right).normalized;
        Vector3 e_fwd = arm_root.InverseTransformDirection(elbow.forward).normalized;

        Vector3 j_right = arm_root.InverseTransformDirection(elbow_joint.right).normalized;
        Vector3 j_fwd = arm_root.InverseTransformDirection(elbow_joint.forward).normalized;

        // Convert world-meter base_radius into arm_root's local unit scale (immune to FBX 100x/0.01x hierarchy scaling!)
        float world_bicep_len = Vector3.Distance(shoulder.position, elbow.position);
        float local_bicep_len = Vector3.Distance(p0, p1);
        float world_to_local = local_bicep_len / Mathf.Max(world_bicep_len, 1e-5f);
        float clamped_world_r = Mathf.Clamp(base_radius, world_bicep_len * 0.06f, world_bicep_len * 0.16f);
        float r = clamped_world_r * world_to_local;

        // Single clean Muscle (0..1) curve: 0 = slender Original-matched arm, 1 = balanced Strong athletic arm
        float m = Mathf.Clamp01(muscle) * 0.66f;
        float deltoid_m = 0.86f + m * 0.38f;
        float bicep_m   = 0.84f + m * 0.44f;
        float elbow_m   = 0.86f + m * 0.26f;
        float fore_hi_m = 0.84f + m * 0.38f;
        float fore_lo_m = 0.88f + m * 0.22f;
        float wrist_m   = 0.93f + m * 0.13f;

        // 18 anatomical rings: single smooth elongated ellipsoid deltoid cap centered on shoulder (p0)
        // -> sculpted bicep/tricep peaks -> tight crisp elbow hinge -> brachioradialis forearm -> oval wrist!
        float dr = r * deltoid_m;
        float ell_r = dr * Mathf.Clamp(procedural_body.tuning.r1_mult, 0.50f, 2.00f);
        float ell_h = ell_r * 0.96f; // Clean compact shoulder ball (never pokes up through the shirt like an egg!)
        float bicep_peak  = r * (0.02f + m * 0.44f); // Forward (+fwd) bicep belly peak around u=0.54
        float tricep_peak = r * (0.02f + m * 0.36f); // Backward (-fwd) tricep horseshoe peak around u=0.38
        var rings = new List<ring_spec>(18)
        {
            // Smooth elongated ellipsoid deltoid (replaces Orange/Magenta/Purple overlapping rings!)
            make_ring(p0 + s_up * (ell_h * 0.76f),   s_right, s_fwd, 0.56f * ell_r,         0.58f * ell_r,         0f,                  0f,                  0, 1.00f, 0, 0.00f),
            make_ring(p0 + s_up * (ell_h * 0.44f),   s_right, s_fwd, 0.88f * ell_r,         0.91f * ell_r,         0f,                  0f,                  0, 1.00f, 0, 0.00f),
            make_ring(p0 + s_up * (ell_h * 0.06f),   s_right, s_fwd, 1.02f * ell_r,         1.05f * ell_r,         0f,                  0f,                  0, 1.00f, 0, 0.00f),
            make_ring(p0 - s_up * (ell_h * 0.38f),   s_right, s_fwd, 0.99f * ell_r,         1.03f * ell_r,         0f,                  0f,                  0, 1.00f, 0, 0.00f),
            make_ring(Vector3.Lerp(p0, p1, 0.24f),   s_right, s_fwd, 0.97f * r * bicep_m,   1.01f * r * bicep_m,   tricep_peak * 0.25f, -bicep_peak * 0.10f, 0, 1.00f, 0, 0.00f),
            make_ring(Vector3.Lerp(p0, p1, 0.38f),   s_right, s_fwd, 1.03f * r * bicep_m,   1.08f * r * bicep_m,   tricep_peak * 0.95f, -bicep_peak * 0.55f, 0, 1.00f, 0, 0.00f),
            make_ring(Vector3.Lerp(p0, p1, 0.54f),   s_right, s_fwd, 1.06f * r * bicep_m,   1.12f * r * bicep_m,   tricep_peak * 0.70f, -bicep_peak * 1.00f, 0, 1.00f, 0, 0.00f),
            make_ring(Vector3.Lerp(p0, p1, 0.72f),   s_right, s_fwd, 0.96f * r * elbow_m,   1.02f * r * elbow_m,   tricep_peak * 0.15f, -bicep_peak * 0.38f, 0, 1.00f, 0, 0.00f),
            make_ring(Vector3.Lerp(p0, p1, 0.88f),   s_right, s_fwd, 0.91f * r * elbow_m,   0.93f * r * elbow_m,   0.03f * r,           0f,                  0, 1.00f, 0, 0.00f),

            // Tight, crisp elbow hinge (sharp inner crease + defined bony back-of-elbow tip, NOT a rubber noodle)
            make_ring(Vector3.Lerp(p0, p1, 0.95f),   Vector3.Slerp(s_right, j_right, 0.35f), Vector3.Slerp(s_fwd, j_fwd, 0.35f), 0.91f * r * elbow_m, 0.93f * r * elbow_m, 0.10f * r, 0.06f * r, 0, 0.70f, 1, 0.30f),
            make_ring(p1,                            j_right, j_fwd, 0.91f * r * elbow_m, 0.93f * r * elbow_m, 0.24f * r, 0.15f * r, 1, 1.00f, 1, 0.00f),
            make_ring(Vector3.Lerp(p1, p2, 0.06f),   Vector3.Slerp(j_right, e_right, 0.65f), Vector3.Slerp(j_fwd, e_fwd, 0.65f), 0.93f * r * elbow_m, 0.97f * r * elbow_m, 0.10f * r, 0.06f * r, 1, 0.30f, 2, 0.70f),

            // Rigid straight forearm shaft: strong upper brachioradialis bulge tapering crisply into oval wrist
            make_ring(Vector3.Lerp(p1, p2, 0.18f),   e_right, e_fwd, 1.02f * r * fore_hi_m, 1.09f * r * fore_hi_m, 0.02f * r, -bicep_peak * 0.26f, 2, 1.00f, 2, 0.00f),
            make_ring(Vector3.Lerp(p1, p2, 0.48f),   e_right, e_fwd, 0.85f * r * fore_lo_m, 0.93f * r * fore_lo_m, 0f,        0f,        2, 1.00f, 2, 0.00f),
            make_ring(Vector3.Lerp(p1, p2, 0.78f),   e_right, e_fwd, 0.67f * r * wrist_m,   0.78f * r * wrist_m,   0f,        0f,        2, 1.00f, 2, 0.00f),
            make_ring(Vector3.LerpUnclamped(p1, p2, 1.02f), e_right, e_fwd, 0.56f * r * wrist_m, 0.69f * r * wrist_m, 0f,     0f,        2, 1.00f, 2, 0.00f)
        };

        int ring_count = rings.Count;
        int total_verts = ring_count * SIDES + 2;
        var verts = new Vector3[total_verts];
        var uvs = new Vector2[total_verts];
        var weights = new BoneWeight[total_verts];

        int idx = 0;
        for (int ri = 0; ri < ring_count; ++ri)
        {
            var rs = rings[ri];
            float v_coord = (float)ri / (ring_count - 1);
            BoneWeight bw = new BoneWeight
            {
                boneIndex0 = rs.bone0,
                weight0 = rs.w0,
                boneIndex1 = rs.bone1,
                weight1 = rs.w1
            };

            for (int k = 0; k < SIDES; ++k)
            {
                float u_coord = k / (float)SIDES;
                float ang = u_coord * Mathf.PI * 2f;
                float ca = Mathf.Cos(ang);
                float sa = Mathf.Sin(ang);

                // Crisp bony elbow tip / tricep on back (-forward) + bicep peak (negative) or inner elbow crease (positive) on front (+forward)
                float back_extra = (sa < 0f && rs.back_bulge > 0f) ? (Mathf.Pow(-sa, 1.6f) * rs.back_bulge) : 0f;
                float front_pull = (sa > 0f && Mathf.Abs(rs.front_indent) > 1e-5f) ? (Mathf.Pow(sa, 1.4f) * rs.front_indent) : 0f;
                Vector3 offset = rs.right * (ca * rs.rx) + rs.forward * (sa * rs.rz - back_extra - front_pull);

                verts[idx] = rs.center + offset;
                uvs[idx] = new Vector2(u_coord, v_coord);
                weights[idx] = bw;
                idx++;
            }
        }

        // Smooth rounded pole of the elongated ellipsoid deltoid
        int top_cap = idx++;
        verts[top_cap] = p0 + s_up * (ell_h * 0.95f);
        uvs[top_cap] = new Vector2(0.5f, 0f);
        weights[top_cap] = new BoneWeight { boneIndex0 = 0, weight0 = 1f };

        // Wrist bottom cap vertex
        int bot_cap = idx++;
        Vector3 e_down = (p2 - p1).normalized;
        verts[bot_cap] = Vector3.LerpUnclamped(p1, p2, 1.04f) + e_down * (0.04f * r);
        uvs[bot_cap] = new Vector2(0.5f, 1f);
        weights[bot_cap] = new BoneWeight { boneIndex0 = 2, weight0 = 1f };

        // Triangles (outward-facing clockwise winding in Unity's left-handed frame)
        var tris_arm = new List<int>((ring_count - 1) * SIDES * 6 + SIDES * 6);
        var tris_ell = new List<int>(4 * SIDES * 6 + SIDES * 3);
        bool color_ell = procedural_body.debug_color_sections;
        for (int ri = 0; ri < ring_count - 1; ++ri)
        {
            var dst = (color_ell && ri < 4) ? tris_ell : tris_arm;
            int r0 = ri * SIDES;
            int r1 = (ri + 1) * SIDES;
            for (int k = 0; k < SIDES; ++k)
            {
                int kn = (k + 1) % SIDES;
                int v0 = r0 + k;
                int v1 = r0 + kn;
                int v2 = r1 + k;
                int v3 = r1 + kn;
                dst.Add(v0); dst.Add(v1); dst.Add(v2);
                dst.Add(v1); dst.Add(v3); dst.Add(v2);
            }
        }

        // Top & bottom caps
        int last_ring = (ring_count - 1) * SIDES;
        var top_dst = color_ell ? tris_ell : tris_arm;
        for (int k = 0; k < SIDES; ++k)
        {
            int kn = (k + 1) % SIDES;
            top_dst.Add(top_cap); top_dst.Add(kn); top_dst.Add(k);
            tris_arm.Add(bot_cap); tris_arm.Add(last_ring + k); tris_arm.Add(last_ring + kn);
        }

        Mesh mesh = new Mesh { name = "procedural_skinned_arm" };
        mesh.vertices = verts;
        mesh.uv = uvs;
        if (color_ell)
        {
            mesh.subMeshCount = 2;
            mesh.SetTriangles(tris_arm, 0);
            mesh.SetTriangles(tris_ell, 1);
        }
        else
        {
            mesh.triangles = tris_arm.ToArray();
        }
        mesh.boneWeights = weights;
        mesh.RecalculateNormals();

        // Bind poses relative to mesh_go (which shares arm_root's transform)
        Matrix4x4 root_l2w = arm_root.localToWorldMatrix;
        mesh.bindposes = new Matrix4x4[]
        {
            shoulder.worldToLocalMatrix * root_l2w,
            elbow_joint.worldToLocalMatrix * root_l2w,
            elbow.worldToLocalMatrix * root_l2w
        };
        mesh.RecalculateBounds();

        // Create the SkinnedMeshRenderer GameObject under arm_root
        var mesh_go = new GameObject("procedural_arm_mesh");
        mesh_go.transform.SetParent(arm_root, false);
        mesh_go.layer = arm_root.gameObject.layer;

        smr = mesh_go.AddComponent<SkinnedMeshRenderer>();
        smr.sharedMesh = mesh;
        smr.bones = new Transform[] { shoulder, elbow_joint, elbow };
        smr.rootBone = shoulder;
        smr.quality = SkinQuality.Bone2;
        smr.updateWhenOffscreen = false;
        float total_len = Vector3.Distance(p0, p1) + Vector3.Distance(p1, p2);
        smr.localBounds = new Bounds(new Vector3(0f, -total_len * 0.5f, 0f), Vector3.one * (total_len * 2.6f));
        if (color_ell && skin_mat != null)
            smr.sharedMaterials = new Material[] { skin_mat, procedural_body.get_debug_section_material(5, skin_mat) };
        else if (skin_mat != null)
            smr.sharedMaterial = skin_mat;

        // Add skin component so settler skin_color.on_change automatically tints the procedural arm
        mesh_go.AddComponent<skin>();

        return mesh;
    }

    /// <summary> Builds a single continuous, watertight, GPU-skinned lower-leg + smooth foot mesh
    /// (starting safely inside the welded shorts cuff -> crisp corrective knee -> athletic calf ->
    /// smooth ankle -> rounded heel & arched foot), driven by 4 bones:
    /// [0] hip, [1] half-angle knee_joint, [2] knee, [3] ankle, shaped by Muscle (0..1). </summary>
    public static Mesh build_skinned_leg(
        Transform leg_root,
        Transform hip,
        Transform knee_joint,
        Transform knee,
        Transform ankle,
        Transform foot_base,
        float base_radius,
        float muscle,
        Material skin_mat,
        Material shorts_mat,
        out SkinnedMeshRenderer leg_smr,
        out SkinnedMeshRenderer shorts_smr,
        out Mesh shorts_mesh)
    {
        const int SIDES = 8;

        // Positions & orientations in leg_root local space (bind pose)
        Vector3 p0 = leg_root.InverseTransformPoint(hip.position);
        Vector3 p1 = leg_root.InverseTransformPoint(knee.position);
        Vector3 p2 = leg_root.InverseTransformPoint(ankle.position);
        Vector3 p_sole = foot_base != null ? leg_root.InverseTransformPoint(foot_base.position) : (p2 - Vector3.up * (Vector3.Distance(p1, p2) * 0.14f));

        Vector3 h_up = leg_root.InverseTransformDirection(hip.up).normalized;
        Vector3 h_right = leg_root.InverseTransformDirection(hip.right).normalized;
        Vector3 h_fwd = leg_root.InverseTransformDirection(hip.forward).normalized;

        Vector3 k_right = leg_root.InverseTransformDirection(knee.right).normalized;
        Vector3 k_fwd = leg_root.InverseTransformDirection(knee.forward).normalized;

        Vector3 j_right = leg_root.InverseTransformDirection(knee_joint.right).normalized;
        Vector3 j_fwd = leg_root.InverseTransformDirection(knee_joint.forward).normalized;

        // Convert world-meter radius into leg_root's local unit scale (immune to FBX 100x/0.01x hierarchy scaling!)
        float world_thigh_len = Vector3.Distance(hip.position, knee.position);
        float local_thigh_len = Vector3.Distance(p0, p1);
        float world_to_local = local_thigh_len / Mathf.Max(world_thigh_len, 1e-5f);
        float clamped_world_r = Mathf.Clamp(base_radius, world_thigh_len * 0.11f, world_thigh_len * 0.24f);
        float r = clamped_world_r * world_to_local;

        // Single clean Muscle (0..1) curve: 0 = Original-matched full legs, 1 = strong athletic legs
        float m = Mathf.Clamp01(muscle) * 0.66f;
        float thigh_m = 0.98f + m * 0.34f;
        float knee_m  = 0.96f + m * 0.22f;
        float calf_m  = 0.95f + m * 0.36f;
        float ankle_m = 0.98f + m * 0.12f;
        float calf_bulge = r * (0.08f + m * 0.17f);

        // Full continuous bare-skin leg starting smoothly inside the nude pelvis/upper thigh (u=0.14)
        // -> sculpted thigh -> crisp corrective knee -> athletic calf -> smooth ankle -> rounded foot!
        var rings = new List<ring_spec>(13)
        {
            make_ring(Vector3.Lerp(p0, p1, 0.14f),   h_right, h_fwd, 0.84f * r * thigh_m, 0.86f * r * thigh_m, 0f,        0f,        0, 1.00f, 0, 0.00f),
            make_ring(Vector3.Lerp(p0, p1, 0.28f),   h_right, h_fwd, 0.98f * r * thigh_m, 1.02f * r * thigh_m, 0f,        0f,        0, 1.00f, 0, 0.00f),
            make_ring(Vector3.Lerp(p0, p1, 0.54f),   h_right, h_fwd, 0.93f * r * thigh_m, 0.97f * r * thigh_m, 0f,        0f,        0, 1.00f, 0, 0.00f),
            make_ring(Vector3.Lerp(p0, p1, 0.74f),   h_right, h_fwd, 0.89f * r * knee_m,  0.93f * r * knee_m,  0f,        0f,        0, 1.00f, 0, 0.00f),
            make_ring(Vector3.Lerp(p0, p1, 0.88f),   h_right, h_fwd, 0.87f * r * knee_m,  0.89f * r * knee_m,  0f,        0f,        0, 1.00f, 0, 0.00f),

            // Tight, crisp knee hinge (kneecap on +forward, crease on -forward)
            make_ring(Vector3.Lerp(p0, p1, 0.94f),   Vector3.Slerp(h_right, j_right, 0.35f), Vector3.Slerp(h_fwd, j_fwd, 0.35f), 0.86f * r * knee_m, 0.88f * r * knee_m, 0.08f * r, 0.05f * r, 0, 0.70f, 1, 0.30f),
            make_ring(p1,                            j_right, j_fwd, 0.85f * r * knee_m, 0.88f * r * knee_m, 0.17f * r, 0.13f * r, 1, 1.00f, 1, 0.00f),
            make_ring(Vector3.Lerp(p1, p2, 0.07f),   Vector3.Slerp(j_right, k_right, 0.65f), Vector3.Slerp(j_fwd, k_fwd, 0.65f), 0.84f * r * knee_m, 0.88f * r * knee_m, 0.06f * r, 0.05f * r, 1, 0.30f, 2, 0.70f),

            // Rigid shin shaft: sculpted calf bulge on back (-forward) tapering crisply down to smooth ankle
            make_ring(Vector3.Lerp(p1, p2, 0.24f),   k_right, k_fwd, 0.84f * r * calf_m,  0.89f * r * calf_m,  -calf_bulge,        0f, 2, 1.00f, 2, 0.00f),
            make_ring(Vector3.Lerp(p1, p2, 0.48f),   k_right, k_fwd, 0.75f * r * calf_m,  0.81f * r * calf_m,  -calf_bulge * 0.5f, 0f, 2, 1.00f, 2, 0.00f),
            make_ring(Vector3.Lerp(p1, p2, 0.78f),   k_right, k_fwd, 0.61f * r * ankle_m, 0.67f * r * ankle_m, 0f,                 0f, 2, 1.00f, 2, 0.00f),
            // Smooth ankle hinge blending knee (bone 2) -> ankle (bone 3) so crouching never exposes a sharp heel block!
            make_ring(p2,                            k_right, k_fwd, 0.57f * r * ankle_m, 0.66f * r * ankle_m, 0f,                 0f, 2, 0.50f, 3, 0.50f),
            make_ring(Vector3.Lerp(p2, p_sole, 0.45f), k_right, k_fwd, 0.56f * r * ankle_m, 0.68f * r * ankle_m, 0f,               0f, 3, 1.00f, 3, 0.00f)
        };

        Mesh leg_mesh = build_tube_mesh_from_rings(
            "procedural_skinned_leg", rings, SIDES,
            Vector3.Lerp(p0, p1, 0.12f), 0,
            Vector3.Lerp(p2, p_sole, 0.55f), 3,
            knee_style_bulge: true);

        // Append smooth low-poly rounded foot (flat sole at p_sole.y, rounded heel, arched instep, rounded toes)
        // directly into the same GPU-skinned mesh (bone 3 = ankle)
        append_smooth_foot(leg_mesh, p2, p_sole, r * ankle_m, bone_idx: 3);

        Matrix4x4 root_l2w = leg_root.localToWorldMatrix;
        Matrix4x4[] bind_poses = new Matrix4x4[]
        {
            hip.worldToLocalMatrix * root_l2w,
            knee_joint.worldToLocalMatrix * root_l2w,
            knee.worldToLocalMatrix * root_l2w,
            ankle.worldToLocalMatrix * root_l2w
        };
        leg_mesh.bindposes = bind_poses;
        leg_mesh.RecalculateBounds();

        var leg_go = new GameObject("procedural_leg_mesh");
        leg_go.transform.SetParent(leg_root, false);
        leg_go.layer = leg_root.gameObject.layer;

        leg_smr = leg_go.AddComponent<SkinnedMeshRenderer>();
        leg_smr.sharedMesh = leg_mesh;
        leg_smr.bones = new Transform[] { hip, knee_joint, knee, ankle };
        leg_smr.rootBone = hip;
        leg_smr.quality = SkinQuality.Bone2;
        leg_smr.updateWhenOffscreen = false;
        float total_len = Vector3.Distance(p0, p1) + Vector3.Distance(p1, p2);
        leg_smr.localBounds = new Bounds(new Vector3(0f, -total_len * 0.5f, 0f), Vector3.one * (total_len * 2.6f));
        if (skin_mat != null) leg_smr.sharedMaterial = skin_mat;
        leg_go.AddComponent<skin>();

        // Separate skinned shorts sleeve sitting cleanly over the upper thigh (hem clearly above the raised knee!)
        shorts_smr = null;
        shorts_mesh = null;
        if (shorts_mat != null)
        {
            var s_rings = new List<ring_spec>(5)
            {
                // Extend slightly higher into the upside-down-triangle pelvis so shorts blend smoothly into hips
                make_ring(p0 + h_up * (0.55f * r),     h_right, h_fwd, 0.82f * r * thigh_m, 0.84f * r * thigh_m, 0f, 0f, 0, 1f, 0, 0f),
                make_ring(p0 + h_up * (0.14f * r),     h_right, h_fwd, 1.15f * r * thigh_m, 1.18f * r * thigh_m, 0f, 0f, 0, 1f, 0, 0f),
                make_ring(Vector3.Lerp(p0, p1, 0.36f), h_right, h_fwd, 1.13f * r * thigh_m, 1.17f * r * thigh_m, 0f, 0f, 0, 1f, 0, 0f),
                make_ring(Vector3.Lerp(p0, p1, 0.72f), h_right, h_fwd, 1.04f * r * knee_m,  1.08f * r * knee_m,  0f, 0f, 0, 1f, 0, 0f),
                // Crisp tucked cloth hem closing cleanly back to thigh skin right above the knee
                make_ring(Vector3.Lerp(p0, p1, 0.75f), h_right, h_fwd, 0.91f * r * knee_m,  0.95f * r * knee_m,  0f, 0f, 0, 1f, 0, 0f)
            };

            shorts_mesh = build_tube_mesh_from_rings(
                "procedural_shorts_sleeve", s_rings, SIDES,
                p0 + h_up * (0.62f * r), 0,
                Vector3.Lerp(p0, p1, 0.74f), 0,
                knee_style_bulge: false);
            shorts_mesh.bindposes = bind_poses;
            shorts_mesh.RecalculateBounds();

            var shorts_go = new GameObject("procedural_shorts_mesh");
            shorts_go.transform.SetParent(leg_root, false);
            shorts_go.layer = leg_root.gameObject.layer;

            shorts_smr = shorts_go.AddComponent<SkinnedMeshRenderer>();
            shorts_smr.sharedMesh = shorts_mesh;
            shorts_smr.bones = new Transform[] { hip, knee_joint, knee };
            shorts_smr.rootBone = hip;
            shorts_smr.quality = SkinQuality.Bone2;
            shorts_smr.updateWhenOffscreen = false;
            shorts_smr.localBounds = leg_smr.localBounds;
            shorts_smr.sharedMaterial = shorts_mat;
        }

        return leg_mesh;
    }

    static Mesh build_tube_mesh_from_rings(
        string mesh_name,
        List<ring_spec> rings,
        int sides,
        Vector3 top_cap_pos, int top_cap_bone,
        Vector3 bot_cap_pos, int bot_cap_bone,
        bool knee_style_bulge)
    {
        int ring_count = rings.Count;
        int total_verts = ring_count * sides + 2;
        var verts = new Vector3[total_verts];
        var uvs = new Vector2[total_verts];
        var weights = new BoneWeight[total_verts];

        int idx = 0;
        for (int ri = 0; ri < ring_count; ++ri)
        {
            var rs = rings[ri];
            float v_coord = (float)ri / (ring_count - 1);
            BoneWeight bw = new BoneWeight
            {
                boneIndex0 = rs.bone0,
                weight0 = rs.w0,
                boneIndex1 = rs.bone1,
                weight1 = rs.w1
            };

            for (int k = 0; k < sides; ++k)
            {
                float u_coord = k / (float)sides;
                float ang = u_coord * Mathf.PI * 2f;
                float ca = Mathf.Cos(ang);
                float sa = Mathf.Sin(ang);

                float fwd_mod = 0f;
                if (knee_style_bulge)
                {
                    // Positive back_bulge -> front kneecap (+forward); negative back_bulge -> back calf bulge (-forward)
                    if (rs.back_bulge > 0f && sa > 0f)
                        fwd_mod += Mathf.Pow(sa, 1.6f) * rs.back_bulge;
                    else if (rs.back_bulge < 0f && sa < 0f)
                        fwd_mod -= Mathf.Pow(-sa, 1.4f) * (-rs.back_bulge);

                    // Back-of-knee crease pulls -forward vertices inward (+forward)
                    if (rs.front_indent > 0f && sa < 0f)
                        fwd_mod += Mathf.Pow(-sa, 1.4f) * rs.front_indent;
                }

                Vector3 offset = rs.right * (ca * rs.rx) + rs.forward * (sa * rs.rz + fwd_mod);
                verts[idx] = rs.center + offset;
                uvs[idx] = new Vector2(u_coord, v_coord);
                weights[idx] = bw;
                idx++;
            }
        }

        int top_cap = idx++;
        verts[top_cap] = top_cap_pos;
        uvs[top_cap] = new Vector2(0.5f, 0f);
        weights[top_cap] = new BoneWeight { boneIndex0 = top_cap_bone, weight0 = 1f };

        int bot_cap = idx++;
        verts[bot_cap] = bot_cap_pos;
        uvs[bot_cap] = new Vector2(0.5f, 1f);
        weights[bot_cap] = new BoneWeight { boneIndex0 = bot_cap_bone, weight0 = 1f };

        var tris = new List<int>((ring_count - 1) * sides * 6 + sides * 6);
        for (int ri = 0; ri < ring_count - 1; ++ri)
        {
            int r0 = ri * sides;
            int r1 = (ri + 1) * sides;
            for (int k = 0; k < sides; ++k)
            {
                int kn = (k + 1) % sides;
                int v0 = r0 + k;
                int v1 = r0 + kn;
                int v2 = r1 + k;
                int v3 = r1 + kn;
                tris.Add(v0); tris.Add(v1); tris.Add(v2);
                tris.Add(v1); tris.Add(v3); tris.Add(v2);
            }
        }

        int last_ring = (ring_count - 1) * sides;
        for (int k = 0; k < sides; ++k)
        {
            int kn = (k + 1) % sides;
            tris.Add(top_cap); tris.Add(kn); tris.Add(k);
            tris.Add(bot_cap); tris.Add(last_ring + k); tris.Add(last_ring + kn);
        }

        Mesh mesh = new Mesh { name = mesh_name };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris.ToArray();
        mesh.boneWeights = weights;
        mesh.RecalculateNormals();
        return mesh;
    }

    /// <summary> Appends a smooth, rounded low-poly foot (rounded heel, flat ground sole,
    /// arched instep, tapered toe box) directly into the skinned leg mesh under the ankle bone. </summary>
    static void append_smooth_foot(Mesh leg_mesh, Vector3 ankle_local, Vector3 sole_local, float ankle_r, int bone_idx)
    {
        const int SIDES = 8;
        float sole_y = sole_local.y;
        float foot_h = Mathf.Max(ankle_local.y - sole_y, ankle_r * 0.85f);

        // 6 longitudinal slices along +Z (from rounded back heel -> ankle -> instep -> ball -> toes -> tip)
        float[] z_offs = { -0.82f * ankle_r, -0.35f * ankle_r, 0.35f * ankle_r, 1.30f * ankle_r, 2.15f * ankle_r, 2.62f * ankle_r };
        float[] half_w = {  0.52f * ankle_r,  0.70f * ankle_r, 0.74f * ankle_r, 0.80f * ankle_r, 0.72f * ankle_r, 0.42f * ankle_r };
        float[] top_h  = {  0.68f * foot_h,   1.08f * foot_h,  1.06f * foot_h,  0.74f * foot_h,  0.56f * foot_h,  0.34f * foot_h  };
        float[] bot_lift = { 0.14f * foot_h,  0.00f,           0.00f,           0.00f,           0.02f * foot_h,  0.08f * foot_h  };

        var verts = new List<Vector3>(leg_mesh.vertices);
        var uvs = new List<Vector2>(leg_mesh.uv);
        var weights = new List<BoneWeight>(leg_mesh.boneWeights);
        var tris = new List<int>(leg_mesh.triangles);

        BoneWeight bw = new BoneWeight { boneIndex0 = bone_idx, weight0 = 1f };
        int base_v = verts.Count;
        int ring_count = z_offs.Length;

        for (int ri = 0; ri < ring_count; ++ri)
        {
            float vc = (float)ri / (ring_count - 1);
            float y_bot = sole_y + bot_lift[ri];
            float y_top = sole_y + top_h[ri];
            float y_mid = (y_bot + y_top) * 0.5f;
            float ry = Mathf.Max((y_top - y_bot) * 0.5f, 1e-4f);
            float rx = half_w[ri];
            float z = ankle_local.z + z_offs[ri];

            for (int k = 0; k < SIDES; ++k)
            {
                float uc = k / (float)SIDES;
                float ang = uc * Mathf.PI * 2f;
                float ca = Mathf.Cos(ang);
                float sa = Mathf.Sin(ang);

                // Flat-bottomed D-profile (rounded top arch, softly flattened sole resting cleanly on ground)
                float lx = Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), 0.85f) * rx;
                float ly = sa >= 0f
                    ? (y_mid + Mathf.Pow(sa, 0.90f) * ry)
                    : (y_mid - Mathf.Pow(-sa, 0.55f) * ry);

                verts.Add(new Vector3(ankle_local.x + lx, ly, z));
                uvs.Add(new Vector2(uc, vc));
                weights.Add(bw);
            }
        }

        // Back heel cap & front toe cap
        int back_cap = verts.Count;
        verts.Add(new Vector3(ankle_local.x, sole_y + foot_h * 0.42f, ankle_local.z - 0.96f * ankle_r));
        uvs.Add(new Vector2(0.5f, 0f));
        weights.Add(bw);

        int front_cap = verts.Count;
        verts.Add(new Vector3(ankle_local.x, sole_y + foot_h * 0.24f, ankle_local.z + 2.78f * ankle_r));
        uvs.Add(new Vector2(0.5f, 1f));
        weights.Add(bw);

        // Winding along +Z: k goes +X -> +Y -> -X -> -Y (CCW viewed from -Z, CW viewed from +Z)
        // Cross(v2-v0, v1-v0) = Cross((0,0,+1), (0,+1,0)) = (-1,0,0) inward -> so (v0, v1, v2) is OUTWARD (+1,0,0)!
        for (int ri = 0; ri < ring_count - 1; ++ri)
        {
            int r0 = base_v + ri * SIDES;
            int r1 = base_v + (ri + 1) * SIDES;
            for (int k = 0; k < SIDES; ++k)
            {
                int kn = (k + 1) % SIDES;
                int v0 = r0 + k, v1 = r0 + kn, v2 = r1 + k, v3 = r1 + kn;
                tris.Add(v0); tris.Add(v1); tris.Add(v2);
                tris.Add(v1); tris.Add(v3); tris.Add(v2);
            }
        }

        int last_ring = base_v + (ring_count - 1) * SIDES;
        for (int k = 0; k < SIDES; ++k)
        {
            int kn = (k + 1) % SIDES;
            // Back cap (normal = -Z): Cross(v1-cap, v0-cap) -> (back_cap, kn, k)
            tris.Add(back_cap); tris.Add(base_v + kn); tris.Add(base_v + k);
            // Front cap (normal = +Z): (front_cap, k, kn)
            tris.Add(front_cap); tris.Add(last_ring + k); tris.Add(last_ring + kn);
        }

        leg_mesh.vertices = verts.ToArray();
        leg_mesh.uv = uvs.ToArray();
        leg_mesh.boneWeights = weights.ToArray();
        leg_mesh.triangles = tris.ToArray();
        leg_mesh.RecalculateNormals();
    }

    static ring_spec make_ring(
        Vector3 center, Vector3 right, Vector3 forward,
        float rx, float rz, float back_bulge, float front_indent,
        int bone0, float w0, int bone1, float w1)
    {
        return new ring_spec
        {
            center = center,
            right = right.normalized,
            forward = forward.normalized,
            rx = rx,
            rz = rz,
            back_bulge = back_bulge,
            front_indent = front_indent,
            bone0 = bone0,
            w0 = w0,
            bone1 = bone1,
            w1 = w1
        };
    }
}
