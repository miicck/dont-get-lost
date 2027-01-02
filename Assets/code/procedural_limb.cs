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

        // 13 streamlined anatomical rings: compact shoulder ball -> sculpted bicep/tricep peaks
        // -> tight crisp 3-ring elbow hinge -> brachioradialis forearm -> oval wrist!
        float dr = r * deltoid_m;
        float ell_r = dr * Mathf.Clamp(procedural_body.tuning.r1_mult, 0.50f, 2.00f);
        float ell_h = ell_r * 0.96f;
        float bicep_peak  = r * (0.02f + m * 0.44f);
        float tricep_peak = r * (0.02f + m * 0.36f);
        var rings = new List<ring_spec>(13)
        {
            make_ring(p0 + s_up * (ell_h * 0.68f),   s_right, s_fwd, 0.66f * ell_r,         0.68f * ell_r,         0f,                  0f,                  0, 1.00f, 0, 0.00f),
            make_ring(p0 + s_up * (ell_h * 0.14f),   s_right, s_fwd, 1.01f * ell_r,         1.04f * ell_r,         0f,                  0f,                  0, 1.00f, 0, 0.00f),
            make_ring(Vector3.Lerp(p0, p1, 0.22f),   s_right, s_fwd, 0.97f * r * bicep_m,   1.01f * r * bicep_m,   tricep_peak * 0.25f, -bicep_peak * 0.10f, 0, 1.00f, 0, 0.00f),
            make_ring(Vector3.Lerp(p0, p1, 0.40f),   s_right, s_fwd, 1.03f * r * bicep_m,   1.09f * r * bicep_m,   tricep_peak * 0.95f, -bicep_peak * 0.60f, 0, 1.00f, 0, 0.00f),
            make_ring(Vector3.Lerp(p0, p1, 0.58f),   s_right, s_fwd, 1.04f * r * bicep_m,   1.10f * r * bicep_m,   tricep_peak * 0.55f, -bicep_peak * 0.95f, 0, 1.00f, 0, 0.00f),
            make_ring(Vector3.Lerp(p0, p1, 0.86f),   s_right, s_fwd, 0.91f * r * elbow_m,   0.94f * r * elbow_m,   0.03f * r,           0f,                  0, 1.00f, 0, 0.00f),

            // Tight, crisp elbow hinge (sharp inner crease + defined bony back-of-elbow tip)
            make_ring(Vector3.Lerp(p0, p1, 0.95f),   Vector3.Slerp(s_right, j_right, 0.35f), Vector3.Slerp(s_fwd, j_fwd, 0.35f), 0.91f * r * elbow_m, 0.93f * r * elbow_m, 0.10f * r, 0.06f * r, 0, 0.70f, 1, 0.30f),
            make_ring(p1,                            j_right, j_fwd, 0.91f * r * elbow_m, 0.93f * r * elbow_m, 0.24f * r, 0.15f * r, 1, 1.00f, 1, 0.00f),
            make_ring(Vector3.Lerp(p1, p2, 0.06f),   Vector3.Slerp(j_right, e_right, 0.65f), Vector3.Slerp(j_fwd, e_fwd, 0.65f), 0.93f * r * elbow_m, 0.97f * r * elbow_m, 0.10f * r, 0.06f * r, 1, 0.30f, 2, 0.70f),

            // Rigid straight forearm shaft tapering crisply into oval wrist
            make_ring(Vector3.Lerp(p1, p2, 0.20f),   e_right, e_fwd, 1.01f * r * fore_hi_m, 1.08f * r * fore_hi_m, 0.02f * r, -bicep_peak * 0.26f, 2, 1.00f, 2, 0.00f),
            make_ring(Vector3.Lerp(p1, p2, 0.55f),   e_right, e_fwd, 0.80f * r * fore_lo_m, 0.89f * r * fore_lo_m, 0f,        0f,        2, 1.00f, 2, 0.00f),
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
            var dst = (color_ell && ri < 2) ? tris_ell : tris_arm;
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

        // 10 streamlined bare-skin leg rings: upper thigh -> crisp 3-ring knee -> sculpted calf -> smooth ankle -> foot
        var rings = new List<ring_spec>(10)
        {
            make_ring(Vector3.Lerp(p0, p1, 0.14f),   h_right, h_fwd, 0.84f * r * thigh_m, 0.86f * r * thigh_m, 0f,        0f,        0, 1.00f, 0, 0.00f),
            make_ring(Vector3.Lerp(p0, p1, 0.34f),   h_right, h_fwd, 0.97f * r * thigh_m, 1.01f * r * thigh_m, 0f,        0f,        0, 1.00f, 0, 0.00f),
            make_ring(Vector3.Lerp(p0, p1, 0.84f),   h_right, h_fwd, 0.88f * r * knee_m,  0.90f * r * knee_m,  0f,        0f,        0, 1.00f, 0, 0.00f),

            // Tight, crisp knee hinge (kneecap on +forward, crease on -forward)
            make_ring(Vector3.Lerp(p0, p1, 0.94f),   Vector3.Slerp(h_right, j_right, 0.35f), Vector3.Slerp(h_fwd, j_fwd, 0.35f), 0.86f * r * knee_m, 0.88f * r * knee_m, 0.08f * r, 0.05f * r, 0, 0.70f, 1, 0.30f),
            make_ring(p1,                            j_right, j_fwd, 0.85f * r * knee_m, 0.88f * r * knee_m, 0.17f * r, 0.13f * r, 1, 1.00f, 1, 0.00f),
            make_ring(Vector3.Lerp(p1, p2, 0.07f),   Vector3.Slerp(j_right, k_right, 0.65f), Vector3.Slerp(j_fwd, k_fwd, 0.65f), 0.84f * r * knee_m, 0.88f * r * knee_m, 0.06f * r, 0.05f * r, 1, 0.30f, 2, 0.70f),

            // Rigid shin shaft: sculpted calf bulge tapering crisply down to smooth ankle
            make_ring(Vector3.Lerp(p1, p2, 0.28f),   k_right, k_fwd, 0.83f * r * calf_m,  0.88f * r * calf_m,  -calf_bulge,        0f, 2, 1.00f, 2, 0.00f),
            make_ring(Vector3.Lerp(p1, p2, 0.76f),   k_right, k_fwd, 0.62f * r * ankle_m, 0.68f * r * ankle_m, 0f,                 0f, 2, 1.00f, 2, 0.00f),
            // Smooth ankle hinge blending knee (bone 2) -> ankle (bone 3)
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

        // Shorts are built as one continuous welded overlay in procedural_body
        shorts_smr = null;
        shorts_mesh = null;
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
        const int SIDES = 6;
        float sole_y = sole_local.y;
        float foot_h = Mathf.Max(ankle_local.y - sole_y, ankle_r * 1.15f);

        // 5 longitudinal slices along +Z (grounded heel -> ankle bridge -> full instep -> sturdy toe box -> tip)
        float[] z_offs   = { -0.66f * ankle_r, -0.05f * ankle_r, 0.85f * ankle_r, 1.85f * ankle_r, 2.30f * ankle_r };
        float[] half_w   = {  0.64f * ankle_r,  0.76f * ankle_r, 0.80f * ankle_r, 0.74f * ankle_r, 0.48f * ankle_r };
        float[] top_h    = {  1.06f * foot_h,   1.22f * foot_h,  0.90f * foot_h,  0.68f * foot_h,  0.46f * foot_h  };
        float[] bot_lift = {  0.00f,            0.00f,           0.00f,           0.00f,           0.02f * foot_h  };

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

                // Sturdy grounded D-profile (fuller vertical side walls, rounded instep arch, flat sole)
                float lx = Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), 0.68f) * rx;
                float ly = sa >= 0f
                    ? (y_mid + Mathf.Pow(sa, 0.82f) * ry)
                    : (y_mid - Mathf.Pow(-sa, 0.42f) * ry);

                verts.Add(new Vector3(ankle_local.x + lx, ly, z));
                uvs.Add(new Vector2(uc, vc));
                weights.Add(bw);
            }
        }

        // Back heel cap (tucked cleanly under ankle) & sturdy front toe cap
        int back_cap = verts.Count;
        verts.Add(new Vector3(ankle_local.x, sole_y + foot_h * 0.50f, ankle_local.z - 0.72f * ankle_r));
        uvs.Add(new Vector2(0.5f, 0f));
        weights.Add(bw);

        int front_cap = verts.Count;
        verts.Add(new Vector3(ankle_local.x, sole_y + foot_h * 0.22f, ankle_local.z + 2.44f * ankle_r));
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

    //####################################//
    // Procedural Articulated Smooth Hand //
    //####################################//

    public class smooth_hand_mesh
    {
        public Mesh mesh;
        public Vector3[] work_verts;
        public float palm_sign;
        public bool is_right;
        public float last_grip = -999f;
    }

    // Main hand ring cross-sections: (half_thickness_x, half_width_z, superellipse_exp)
    static readonly float[] HAND_RING_RX  = { 0.017f, 0.018f, 0.016f, 0.014f, 0.012f, 0.010f, 0.005f };
    static readonly float[] HAND_RING_RZ  = { 0.020f, 0.024f, 0.031f, 0.032f, 0.030f, 0.024f, 0.014f };
    static readonly float[] HAND_RING_EXP = { 1.00f,  0.92f,  0.78f,  0.74f,  0.74f,  0.80f,  0.92f  };
    static readonly float[] HAND_SEG_LEN  = { 0.020f, 0.026f, 0.026f, 0.028f, 0.024f, 0.014f }; // r0->r1 .. r5->r6
    // Target cumulative bend angles (deg) at grip=1.0 (weapon cup: hollow O-hole in line with forearm)
    static readonly float[] HAND_SEG_ANG1 = { 0f, -36f, -24f, 44f, 118f, 168f };
    // Target cumulative bend angles (deg) at grip=2.0 (fully clenched fist: flat palm, fingers folded tight against palm)
    static readonly float[] HAND_SEG_ANG2 = { 0f, -4f, 12f, 98f, 182f, 248f };

    // 2-segment thumb ring cross-sections & segment lengths
    static readonly float[] THUMB_RING_RX = { 0.012f, 0.011f, 0.010f, 0.008f, 0.005f };
    static readonly float[] THUMB_RING_RZ = { 0.014f, 0.013f, 0.011f, 0.009f, 0.006f };
    static readonly float[] THUMB_SEG_LEN = { 0.018f, 0.018f, 0.015f, 0.009f }; // T0->T1 .. T3->T4

    /// <summary> Builds ONE continuous smooth low-poly lofted hand mesh (wrist -> palm -> fingers -> rounded tip
    /// + 2-segment articulated thumb) with a kinematic spine so cupping bows the palm slightly outward,
    /// keeps the cup hole centered in line with the forearm, and bends the thumb oppositely parallel to the index side. </summary>
    public static smooth_hand_mesh build_smooth_hand_mesh(float palm_sign, bool is_right, float initial_grip = 0.22f)
    {
        const int SIDES = 8;
        const int MAIN_RINGS = 7;
        const int THUMB_RINGS = 5;
        // Main: 7*8 + wrist_cap + tip = 58 verts; Thumb: 5*8 + base_cap + tip = 42 verts -> 100 verts total
        int total_verts = MAIN_RINGS * SIDES + 2 + THUMB_RINGS * SIDES + 2;
        var tris = new List<int>(440);

        void stitch_rings(int r0, int r1)
        {
            for (int k = 0; k < SIDES; ++k)
            {
                int kn = (k + 1) % SIDES;
                int v00 = r0 + k;
                int v01 = r0 + kn;
                int v10 = r1 + k;
                int v11 = r1 + kn;
                tris.Add(v00); tris.Add(v01); tris.Add(v11);
                tris.Add(v00); tris.Add(v11); tris.Add(v10);
            }
        }

        // Main hand triangles
        int r_base = 0;
        for (int r = 0; r < MAIN_RINGS - 1; ++r)
            stitch_rings(r_base + r * SIDES, r_base + (r + 1) * SIDES);

        int wrist_cap_idx = MAIN_RINGS * SIDES;
        for (int k = 0; k < SIDES; ++k)
        {
            int kn = (k + 1) % SIDES;
            tris.Add(r_base + kn); tris.Add(r_base + k); tris.Add(wrist_cap_idx);
        }

        int tip_idx = wrist_cap_idx + 1;
        int last_ring = (MAIN_RINGS - 1) * SIDES;
        for (int k = 0; k < SIDES; ++k)
        {
            int kn = (k + 1) % SIDES;
            tris.Add(last_ring + k); tris.Add(last_ring + kn); tris.Add(tip_idx);
        }

        // 2-segment thumb triangles
        int thumb_start = tip_idx + 1;
        for (int r = 0; r < THUMB_RINGS - 1; ++r)
            stitch_rings(thumb_start + r * SIDES, thumb_start + (r + 1) * SIDES);

        int t_base_cap_idx = thumb_start + THUMB_RINGS * SIDES;
        for (int k = 0; k < SIDES; ++k)
        {
            int kn = (k + 1) % SIDES;
            tris.Add(thumb_start + kn); tris.Add(thumb_start + k); tris.Add(t_base_cap_idx);
        }

        int t_tip_idx = t_base_cap_idx + 1;
        int t_last = thumb_start + (THUMB_RINGS - 1) * SIDES;
        for (int k = 0; k < SIDES; ++k)
        {
            int kn = (k + 1) % SIDES;
            tris.Add(t_last + k); tris.Add(t_last + kn); tris.Add(t_tip_idx);
        }

        float g0 = Mathf.Clamp(initial_grip, 0f, 2f);
        var sh = new smooth_hand_mesh
        {
            mesh = new Mesh { name = "smooth_lowpoly_hand" },
            work_verts = new Vector3[total_verts],
            palm_sign = palm_sign,
            is_right = is_right
        };
        sh.mesh.MarkDynamic();
        write_hand_verts_for_grip(sh, g0);
        sh.mesh.SetVertices(sh.work_verts);
        sh.mesh.SetTriangles(tris, 0);
        sh.mesh.RecalculateNormals();
        sh.mesh.RecalculateBounds();
        sh.last_grip = g0;
        return sh;
    }

    static void write_hand_verts_for_grip(smooth_hand_mesh sh, float g)
    {
        const int SIDES = 8;
        const int MAIN_RINGS = 7;
        const int THUMB_RINGS = 5;
        float s = sh.palm_sign;
        Vector3[] verts = sh.work_verts;

        // --- 1. Main hand kinematic spine (0..1 = open -> weapon cup; 1..2 = weapon cup -> clenched fist) ---
        Vector3[] m_pos = new Vector3[MAIN_RINGS];
        float[] m_ang = new float[MAIN_RINGS];
        m_pos[0] = new Vector3(0f, +0.024f, 0f);
        m_ang[0] = 0f;

        float fist_t = Mathf.Clamp01(g - 1f);
        float cup_t = Mathf.Clamp01(g);

        float eval_seg_deg(int i) =>
            (g <= 1f) ? (HAND_SEG_ANG1[i] * cup_t) : Mathf.Lerp(HAND_SEG_ANG1[i], HAND_SEG_ANG2[i], fist_t);

        for (int i = 0; i < MAIN_RINGS - 1; ++i)
        {
            float seg_deg = eval_seg_deg(i);
            float rad = seg_deg * Mathf.Deg2Rad;
            Vector3 step = new Vector3(s * Mathf.Sin(rad), -Mathf.Cos(rad), 0f) * HAND_SEG_LEN[i];
            m_pos[i + 1] = m_pos[i] + step;
            // Smooth ring normal tilt as average of incoming and outgoing segment angles
            float next_deg = (i + 1 < HAND_SEG_ANG1.Length) ? eval_seg_deg(i + 1) : seg_deg;
            m_ang[i + 1] = (i == MAIN_RINGS - 2) ? seg_deg : 0.5f * (seg_deg + next_deg);
        }

        int idx = 0;
        for (int r = 0; r < MAIN_RINGS; ++r)
        {
            Quaternion rot = Quaternion.Euler(0f, 0f, s * m_ang[r]);
            float rx = HAND_RING_RX[r];
            float rz = HAND_RING_RZ[r];
            float exp = HAND_RING_EXP[r];
            for (int k = 0; k < SIDES; ++k)
            {
                float a = (k / (float)SIDES) * Mathf.PI * 2f;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                Vector3 local_pt = new Vector3(
                    Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), exp) * rx,
                    0f,
                    Mathf.Sign(sa) * Mathf.Pow(Mathf.Abs(sa), exp) * rz);
                verts[idx++] = m_pos[r] + rot * local_pt;
            }
        }

        // Wrist cap
        verts[idx++] = new Vector3(0f, +0.027f, 0f);
        // Fingertip vertex
        float tip_deg = (g <= 1f) ? (188f * cup_t) : Mathf.Lerp(188f, 260f, fist_t);
        float tip_rad = tip_deg * Mathf.Deg2Rad;
        verts[idx++] = m_pos[MAIN_RINGS - 1] + new Vector3(s * Mathf.Sin(tip_rad), -Mathf.Cos(tip_rad), 0f) * 0.006f;

        // --- 2. 2-Segment Thumb kinematic spine (0..1 = cup around handle; 1..2 = lock across curled fingers for clenched fist) ---
        Vector3 t_open_dir = new Vector3(s * 0.16f, -0.74f, 0.65f).normalized;
        Vector3[] t_cup_dirs =
        {
            new Vector3(s * 0.72f, -0.10f,  0.68f).normalized, // T0->T1: emerge to +Z index edge & forward
            new Vector3(s * 0.96f, -0.22f,  0.16f).normalized, // T1->T2: arch over top of X=0 cup hole (parallel to index side)
            new Vector3(-s * 0.08f, -0.99f, -0.10f).normalized, // T2->T3: bend DOWN opposite to fingers
            new Vector3(-s * 0.35f, -0.92f, -0.16f).normalized  // T3->T4: curl slightly inward to meet fingertips
        };
        Vector3[] t_fist_dirs =
        {
            new Vector3(s * 0.62f, -0.42f,  0.66f).normalized, // T0->T1: emerge at palm side
            new Vector3(s * 0.78f, -0.58f, -0.22f).normalized, // T1->T2: angle across the index knuckle
            new Vector3(s * 0.25f, -0.42f, -0.87f).normalized, // T2->T3: lock horizontally across curled fingers (-Z)
            new Vector3(-s * 0.15f, -0.18f, -0.97f).normalized // T3->T4: thumb tip rests snugly against middle finger
        };

        Vector3[] t_pos = new Vector3[THUMB_RINGS];
        Vector3[] t_seg_dir = new Vector3[THUMB_RINGS - 1];
        // Root follows the palm so the thumb never detaches
        t_pos[0] = Vector3.Lerp(m_pos[1], m_pos[2], 0.45f) + new Vector3(0f, 0f, 0.015f);

        for (int i = 0; i < THUMB_RINGS - 1; ++i)
        {
            t_seg_dir[i] = (g <= 1f)
                ? Vector3.Slerp(t_open_dir, t_cup_dirs[i], cup_t).normalized
                : Vector3.Slerp(t_cup_dirs[i], t_fist_dirs[i], fist_t).normalized;
            t_pos[i + 1] = t_pos[i] + t_seg_dir[i] * THUMB_SEG_LEN[i];
        }

        for (int r = 0; r < THUMB_RINGS; ++r)
        {
            Vector3 tan = (r == 0) ? t_seg_dir[0]
                        : (r == THUMB_RINGS - 1) ? t_seg_dir[THUMB_RINGS - 2]
                        : (t_seg_dir[r - 1] + t_seg_dir[r]).normalized;
            Quaternion rot = Quaternion.FromToRotation(Vector3.down, tan);
            float rx = THUMB_RING_RX[r];
            float rz = THUMB_RING_RZ[r];
            for (int k = 0; k < SIDES; ++k)
            {
                float a = (k / (float)SIDES) * Mathf.PI * 2f;
                Vector3 local_pt = new Vector3(Mathf.Cos(a) * rx, 0f, Mathf.Sin(a) * rz);
                verts[idx++] = t_pos[r] + rot * local_pt;
            }
        }

        // Thumb base cap & tip cap
        verts[idx++] = t_pos[0] - t_seg_dir[0] * 0.003f;
        verts[idx++] = t_pos[THUMB_RINGS - 1] + t_seg_dir[THUMB_RINGS - 2] * 0.004f;
    }

    /// <summary> Builds and parents a procedural articulated hand under the arm's hand transform,
    /// compensating for Blender FBX parent scale while preserving character height scaling. </summary>
    public static smooth_hand_mesh attach_procedural_hand(
        Transform hand,
        float palm_sign,
        bool is_right,
        float character_world_scale,
        Material skin_mat,
        Color? skin_tint = null,
        float initial_grip = 0.22f)
    {
        if (hand == null) return null;
        var sh = build_smooth_hand_mesh(palm_sign, is_right, initial_grip);

        var hand_go = new GameObject("hand_smooth_lowpoly");
        hand_go.layer = hand.gameObject.layer;
        hand_go.transform.position = hand.position;
        hand_go.transform.rotation = hand.rotation;
        hand_go.transform.localScale = Vector3.one * Mathf.Max(character_world_scale, 1e-3f);
        hand_go.AddComponent<MeshFilter>().sharedMesh = sh.mesh;
        var mr = hand_go.AddComponent<MeshRenderer>();
        if (skin_mat != null) mr.sharedMaterial = skin_mat;
        var sk = hand_go.AddComponent<skin>();
        if (skin_tint.HasValue) sk.color = skin_tint.Value;
        hand_go.transform.SetParent(hand, worldPositionStays: true);
        return sh;
    }

    /// <summary> Smoothly updates a hand mesh's finger/thumb grip (0 = open flat, 1 = weapon cup, 2 = clenched fist). </summary>
    public static void update_hand_grip(smooth_hand_mesh sh, float grip)
    {
        if (sh == null || sh.mesh == null) return;
        float g = Mathf.Clamp(grip, 0f, 2f);
        if (Mathf.Abs(sh.last_grip - g) < 0.002f) return;
        sh.last_grip = g;

        write_hand_verts_for_grip(sh, g);
        sh.mesh.SetVertices(sh.work_verts);
        sh.mesh.RecalculateNormals();
        sh.mesh.RecalculateBounds();
    }
}
