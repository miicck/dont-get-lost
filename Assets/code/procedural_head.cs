using System.Collections.Generic;
using UnityEngine;

/// <summary> Builds a 100% procedural low-poly stylized head + upright neck mesh directly in the head
/// transform's local space, replacing the static FBX head mesh while preserving face/blink quads and
/// helmet/hair locator alignment. </summary>
public static class procedural_head
{
    public struct head_landmarks
    {
        public bool valid;
        public Vector3 local_right;
        public Vector3 local_up;
        public Vector3 local_fwd;
        public float handedness; // +1 if Cross(up, fwd) aligns with right, -1 otherwise

        public float min_u;
        public float max_u;
        public float skull_half_w;
        public float skull_min_f;
        public float skull_max_f;
        public float center_r;
        public float center_f;

        public float neck_rx;
        public float neck_rz;
        public float neck_center_r;
        public float neck_center_f;

        public bool has_face_quad;
        public float face_f;
        public float face_u_min;
        public float face_u_max;
    }

    public struct head_params
    {
        public float muscle;            // 0..1 raw muscle (scaled internally by 0.66x to match body/limbs)
        public float neck_base_width;   // base neck diameter multiplier (default ~1.0)
        public float neck_muscle_extra; // extra neck thickening at max muscle (default ~0.28)
        public float jaw_taper;         // smooth V-taper from temples down to chin
        public float chin_proj;         // smooth chin projection
        public float chin_height;       // vertical height of under-chin shelf (0.20..0.34)
        public float brow_curve;        // smooth forehead & upper-brow dome curvature
        public float occiput;           // back-of-head / occiput fullness
        public float neck_fwd;          // neck forward(+)/backward(-) offset under skull

        public static head_params defaults => new head_params
        {
            muscle = 0.25f,
            neck_base_width = 1.0f,
            neck_muscle_extra = 0.28f,
            jaw_taper = 1.02f,
            chin_proj = 1.00f,
            chin_height = 0.29f,
            brow_curve = 1.00f,
            occiput = 1.00f,
            neck_fwd = 0.03f
        };
    }

    /// <summary> Measures exact local-space proportions and face-quad plane from the head transform
    /// before replacing its static FBX mesh. </summary>
    public static head_landmarks capture_landmarks(MeshFilter head_mf, Transform character)
    {
        var lm = new head_landmarks();
        if (head_mf == null || head_mf.sharedMesh == null || character == null) return lm;

        Transform mt = head_mf.transform;
        Vector3 lr = mt.InverseTransformDirection(character.right);
        Vector3 lu = mt.InverseTransformDirection(character.up);
        Vector3 lf = mt.InverseTransformDirection(character.forward);
        if (lr.sqrMagnitude < 1e-8f || lu.sqrMagnitude < 1e-8f || lf.sqrMagnitude < 1e-8f) return lm;
        lr.Normalize();
        lu.Normalize();
        lf.Normalize();

        lm.local_right = lr;
        lm.local_up = lu;
        lm.local_fwd = lf;
        lm.handedness = Vector3.Dot(Vector3.Cross(lu, lf), lr) >= 0f ? 1f : -1f;

        Vector3[] verts = head_mf.sharedMesh.vertices;
        if (verts == null || verts.Length == 0) return lm;

        float min_u = float.MaxValue, max_u = float.MinValue;
        for (int i = 0; i < verts.Length; ++i)
        {
            float u = Vector3.Dot(verts[i], lu);
            if (u < min_u) min_u = u;
            if (u > max_u) max_u = u;
        }
        float span = Mathf.Max(max_u - min_u, 1e-5f);
        lm.min_u = min_u;
        lm.max_u = max_u;

        // Measure skull bounds (upper 65%) and neck bounds (bottom 16%)
        float sk_min_r = float.MaxValue, sk_max_r = float.MinValue;
        float sk_min_f = float.MaxValue, sk_max_f = float.MinValue;
        float nk_min_r = float.MaxValue, nk_max_r = float.MinValue;
        float nk_min_f = float.MaxValue, nk_max_f = float.MinValue;
        int nk_cnt = 0;

        for (int i = 0; i < verts.Length; ++i)
        {
            Vector3 v = verts[i];
            float th = (Vector3.Dot(v, lu) - min_u) / span;
            float r = Vector3.Dot(v, lr);
            float f = Vector3.Dot(v, lf);

            if (th >= 0.32f)
            {
                if (r < sk_min_r) sk_min_r = r;
                if (r > sk_max_r) sk_max_r = r;
                if (f < sk_min_f) sk_min_f = f;
                if (f > sk_max_f) sk_max_f = f;
            }
            if (th <= 0.16f)
            {
                if (r < nk_min_r) nk_min_r = r;
                if (r > nk_max_r) nk_max_r = r;
                if (f < nk_min_f) nk_min_f = f;
                if (f > nk_max_f) nk_max_f = f;
                nk_cnt++;
            }
        }

        lm.center_r = 0.5f * (sk_min_r + sk_max_r);
        lm.center_f = 0.5f * (sk_min_f + sk_max_f);
        lm.skull_half_w = Mathf.Max(0.5f * (sk_max_r - sk_min_r), span * 0.24f);
        lm.skull_min_f = sk_min_f;
        lm.skull_max_f = sk_max_f;

        if (nk_cnt > 0)
        {
            lm.neck_center_r = 0.5f * (nk_min_r + nk_max_r);
            lm.neck_center_f = 0.5f * (nk_min_f + nk_max_f);
            lm.neck_rx = Mathf.Max(0.5f * (nk_max_r - nk_min_r), lm.skull_half_w * 0.30f);
            lm.neck_rz = Mathf.Max(0.5f * (nk_max_f - nk_min_f), lm.skull_half_w * 0.30f);
        }
        else
        {
            lm.neck_center_r = lm.center_r;
            lm.neck_center_f = lm.center_f - lm.skull_half_w * 0.08f;
            lm.neck_rx = lm.skull_half_w * 0.36f;
            lm.neck_rz = lm.skull_half_w * 0.36f;
        }

        // Locate the child face/blink quad so the procedural front face sits cleanly just behind it
        var face = mt.GetComponentInChildren<facial_expression>();
        if (face != null)
        {
            Vector3 face_local = mt.InverseTransformPoint(face.transform.position);
            lm.has_face_quad = true;
            lm.face_f = Vector3.Dot(face_local, lf);
            float face_u = Vector3.Dot(face_local, lu);
            // Approximate vertical extent of the face quad in head-local up coordinates
            float half_quad_u = 0.5f * mt.InverseTransformVector(face.transform.up * face.transform.lossyScale.y).magnitude;
            if (half_quad_u < span * 0.05f) half_quad_u = span * 0.18f;
            lm.face_u_min = face_u - half_quad_u;
            lm.face_u_max = face_u + half_quad_u;
        }

        lm.valid = true;
        return lm;
    }

    // 11-ring smooth low-poly human head + upright neck profile (~264 tris).
    // Sculpted to match the stylized Original silhouette:
    //   - Upright neck tucked under the skull
    //   - V-tapered cheeks & smooth chin overhang
    //   - Gentle S-curve front profile (chin -> subtle mid-face contour -> curved forehead -> rounded crown)
    //   - Full back-of-head occiput curve
    static readonly float[] RING_W     = { 0.00f, 0.00f, 0.00f, 0.54f, 0.70f, 0.82f, 0.93f, 0.99f, 0.94f, 0.76f, 0.44f }; // 0 => neck width
    static readonly float[] RING_DF    = { 0.00f, 0.00f, 0.00f, 0.82f, 0.95f, 0.91f, 0.93f, 1.00f, 0.94f, 0.75f, 0.43f }; // front S-curve
    static readonly float[] RING_DB    = { 0.00f, 0.00f, 0.00f, 0.58f, 0.76f, 0.90f, 1.00f, 1.00f, 0.94f, 0.76f, 0.44f }; // back occiput curve
    static readonly float[] RING_EXP_F = { 1.00f, 1.00f, 0.98f, 0.94f, 0.92f, 0.92f, 0.92f, 0.94f, 0.96f, 0.98f, 1.00f }; // smooth non-boxy face
    static readonly float[] RING_EXP_B = { 1.00f, 1.00f, 0.98f, 0.96f, 0.96f, 0.96f, 0.96f, 0.96f, 0.97f, 0.98f, 1.00f }; // smooth cranium

    /// <summary> Generates (or updates in-place) a 100% procedural 12-sided low-poly head + neck mesh
    /// (~264 triangles) in the head transform's local space. </summary>
    public static Mesh build_or_update_head_mesh(head_landmarks lm, head_params p, Mesh reuse_mesh = null)
    {
        if (!lm.valid) return reuse_mesh;

        const int SIDES = 12;
        const int ring_count = 11;
        int total_verts = ring_count * SIDES + 2;

        float m = Mathf.Clamp01(p.muscle) * 0.66f;
        float span = Mathf.Max(lm.max_u - lm.min_u, 1e-5f);
        float half_w = lm.skull_half_w;
        float raw_d_f = Mathf.Max(lm.skull_max_f - lm.center_f, half_w * 0.78f);
        float half_d_b = Mathf.Max(lm.center_f - lm.skull_min_f, half_w * 0.78f);
        float skull_depth = raw_d_f + half_d_b;

        // Anchor front depth directly to the face quad plane minus clearance so the front S-curve
        // NEVER gets flattened into a vertical wall by a hard clamp!
        float face_clearance = skull_depth * 0.015f;
        float half_d_f = lm.has_face_quad
            ? Mathf.Clamp(lm.face_f - lm.center_f - face_clearance, half_w * 0.65f, raw_d_f * 1.15f)
            : raw_d_f;
        float max_allowed_face_f = lm.has_face_quad
            ? (lm.face_f - face_clearance * 0.8f)
            : (lm.center_f + half_d_f * 1.25f);

        // Upright neck scaling (base width + muscle thickening) tucked slightly rearward under the skull
        float neck_w_mult = Mathf.Clamp(p.neck_base_width + m * p.neck_muscle_extra, 0.65f, 1.85f);
        float neck_rx = lm.neck_rx * neck_w_mult;
        float neck_rz_f = lm.neck_rz * (1f + (neck_w_mult - 1f) * 0.30f);
        float neck_rz_b = lm.neck_rz * (1f + (neck_w_mult - 1f) * 0.68f);
        float neck_f_pos = lm.center_f + skull_depth * p.neck_fwd;

        // Dynamic ring heights anchored to chin_height (extend neck root -0.08 into torso collar so zero gap ever shows)
        float ch = Mathf.Clamp(p.chin_height, 0.20f, 0.34f);
        float neck_top = Mathf.Max(0.14f, ch - 0.04f);
        float[] ring_th =
        {
            -0.08f,
            neck_top * 0.45f,
            neck_top,
            ch,
            Mathf.Lerp(ch, 0.58f, 0.24f),
            Mathf.Lerp(ch, 0.58f, 0.58f),
            0.58f,
            0.71f,
            0.83f,
            0.92f,
            0.975f
        };

        // Smooth multi-ring shape multipliers (blended across neighboring rings to prevent sharp kinks)
        float jaw_m = Mathf.Clamp(p.jaw_taper, 0.55f, 1.15f) * (1f + m * 0.06f);
        float chin_m = Mathf.Clamp(p.chin_proj, 0.70f, 1.20f);
        float brow_d = Mathf.Clamp(p.brow_curve, 0.85f, 1.20f) - 1.0f;
        float occ_d = Mathf.Clamp(p.occiput, 0.75f, 1.25f) - 1.0f;

        // Smooth per-ring weights for brow/forehead curve and back occiput curve
        float[] brow_w = { 0f, 0f, 0f, 0f, 0f, 0f, 0.20f, 0.85f, 1.00f, 0.65f, 0.25f };
        float[] occ_w  = { 0f, 0f, 0f, 0.20f, 0.55f, 0.85f, 1.00f, 0.95f, 0.75f, 0.45f, 0.15f };

        Vector3[] verts = new Vector3[total_verts];
        Vector2[] uvs = new Vector2[total_verts];

        int idx = 0;
        for (int ri = 0; ri < ring_count; ++ri)
        {
            float th = ring_th[ri];
            float u = lm.min_u + th * span;
            float v_uv = th;

            bool is_neck = (ri <= 2);
            float rx, rz_f, rz_b, c_r, c_f;

            if (is_neck)
            {
                float flare = ri == 0 ? 1.04f : (ri == 1 ? 0.98f : 0.96f);
                rx = neck_rx * flare;
                rz_f = neck_rz_f * flare;
                rz_b = neck_rz_b * flare;
                c_r = lm.neck_center_r;
                c_f = neck_f_pos;
            }
            else
            {
                // Smooth V-taper across chin (ri=3), jaw (ri=4), cheek (ri=5), cheekbone (ri=6)
                float w_mult = 1f;
                if (ri == 3) w_mult = jaw_m * 0.90f;
                else if (ri == 4) w_mult = jaw_m;
                else if (ri == 5) w_mult = Mathf.Lerp(jaw_m, 1f, 0.45f);
                else if (ri == 6) w_mult = Mathf.Lerp(jaw_m, 1f, 0.80f);

                // Smooth chin projection (ri=3,4) + smooth forehead curve (ri=6..10)
                float df_mult = 1f + brow_d * brow_w[ri];
                if (ri == 3) df_mult *= chin_m;
                else if (ri == 4) df_mult *= Mathf.Lerp(chin_m, 1f, 0.25f);
                else if (ri == 5) df_mult *= Mathf.Lerp(chin_m, 1f, 0.75f);

                float db_mult = 1f + occ_d * occ_w[ri];

                rx = Mathf.Max(half_w * RING_W[ri] * w_mult, neck_rx * 0.94f);
                rz_f = half_d_f * RING_DF[ri] * df_mult;
                rz_b = half_d_b * RING_DB[ri] * db_mult;
                c_r = lm.center_r;
                c_f = lm.center_f;
            }

            float exp_f = RING_EXP_F[ri];
            float exp_b = RING_EXP_B[ri];
            // Only guard the exact vertical extent of the face quad from clipping
            bool in_face_band = lm.has_face_quad && u >= lm.face_u_min && u <= lm.face_u_max;

            for (int k = 0; k < SIDES; ++k)
            {
                float u_uv = k / (float)SIDES;
                float ang = u_uv * Mathf.PI * 2f;
                float ca = Mathf.Cos(ang);
                float sa = Mathf.Sin(ang);

                float local_r;
                float local_f;
                if (sa >= 0f)
                {
                    // Front half: crisp planar face & defined chin/jaw corners
                    local_r = Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), exp_f) * rx;
                    local_f = Mathf.Pow(sa, exp_f) * rz_f;
                }
                else
                {
                    // Back half: structured low-poly cranium & occiput (non-egg profile)
                    local_r = Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), exp_b) * rx;
                    local_f = -Mathf.Pow(-sa, exp_b) * rz_b;
                }

                float r_coord = c_r + local_r;
                float f_coord = c_f + local_f;

                // Clamp front face smoothly behind the face quad so eyes/mouth never z-fight or clip
                if (in_face_band && f_coord > max_allowed_face_f)
                    f_coord = max_allowed_face_f;

                verts[idx] = lm.local_right * r_coord + lm.local_up * u + lm.local_fwd * f_coord;
                uvs[idx] = new Vector2(u_uv, v_uv);
                idx++;
            }
        }

        // Bottom neck cap & top crown cap
        int bot_cap = idx++;
        verts[bot_cap] = lm.local_right * lm.neck_center_r + lm.local_up * (lm.min_u - 0.08f * span) + lm.local_fwd * neck_f_pos;
        uvs[bot_cap] = new Vector2(0.5f, 0f);

        int top_cap = idx++;
        float crown_f = lm.center_f - skull_depth * 0.04f;
        verts[top_cap] = lm.local_right * lm.center_r + lm.local_up * lm.max_u + lm.local_fwd * crown_f;
        uvs[top_cap] = new Vector2(0.5f, 1f);

        Mesh mesh = reuse_mesh != null ? reuse_mesh : new Mesh { name = "procedural_head_mesh" };
        bool need_tris = (reuse_mesh == null || reuse_mesh.vertexCount != total_verts);

        if (need_tris)
        {
            mesh.Clear();
            var tris = new List<int>((ring_count - 1) * SIDES * 6 + SIDES * 6);
            bool flip = lm.handedness < 0f;

            void add_tri(int a, int b, int c)
            {
                if (flip) { tris.Add(a); tris.Add(c); tris.Add(b); }
                else      { tris.Add(a); tris.Add(b); tris.Add(c); }
            }

            // Angle k goes +right -> +fwd -> -right -> -fwd (CCW around +up in left-handed Unity when handedness > 0)
            // With v0=(ri,k), v1=(ri,kn), v2=(ri+1,k), v3=(ri+1,kn):
            // Cross(v2-v0, v1-v0) = Cross(+up, +fwd) = +right (outward!) -> (v0, v2, v1) & (v1, v2, v3)
            for (int ri = 0; ri < ring_count - 1; ++ri)
            {
                int r0 = ri * SIDES;
                int r1 = (ri + 1) * SIDES;
                for (int k = 0; k < SIDES; ++k)
                {
                    int kn = (k + 1) % SIDES;
                    int v0 = r0 + k, v1 = r0 + kn, v2 = r1 + k, v3 = r1 + kn;
                    add_tri(v0, v2, v1);
                    add_tri(v1, v2, v3);
                }
            }

            int last_ring = (ring_count - 1) * SIDES;
            for (int k = 0; k < SIDES; ++k)
            {
                int kn = (k + 1) % SIDES;
                // Bottom cap (normal = -up): (bot_cap, k, kn)
                add_tri(bot_cap, k, kn);
                // Top crown cap (normal = +up): (top_cap, kn, k)
                add_tri(top_cap, last_ring + kn, last_ring + k);
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
        }
        else
        {
            mesh.vertices = verts;
        }

        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
