using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary> Procedural HDRP-compatible weapon swing trail ribbon.
/// Tracks the weapon's blade base and tip in world space during active strike frames,
/// subdividing smoothly with Catmull-Rom interpolation so fast swings form clean arcs. </summary>
public class weapon_trail : MonoBehaviour
{
    struct sample_point
    {
        public Vector3 base_pos;
        public Vector3 tip_pos;
        public float time;
    }

    const int SUBSTEPS = 3;
    const int MAX_RAW_SAMPLES = 48;

    public Vector3 local_base = Vector3.zero;
    public Vector3 local_tip = Vector3.up * 0.6f;
    public float trail_lifetime = 0.095f;
    public Color trail_color = new Color(0.95f, 0.98f, 1.0f, 0.44f);
    public bool emitting = false;
    public bool is_fist_trail = false;
    public bool is_left_hand = false;

    static Texture2D _trail_tex;
    static Material _base_trail_mat;

    readonly List<sample_point> samples = new List<sample_point>(MAX_RAW_SAMPLES);
    readonly List<Vector3> verts = new List<Vector3>(256);
    readonly List<Vector2> uvs = new List<Vector2>(256);
    readonly List<int> tris = new List<int>(768);

    GameObject mesh_go;
    Mesh mesh;
    MeshRenderer mesh_renderer;
    Material trail_mat;
    float impact_boost = 0f;
    bool was_emitting = false;

    static Texture2D get_trail_texture()
    {
        if (_trail_tex != null) return _trail_tex;

        const int W = 64; // u: 0 = fresh leading blade edge, 1 = fading tail
        const int H = 32; // v: 0 = blade hilt/root, 1 = blade tip outer edge
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        for (int y = 0; y < H; ++y)
        {
            float v = (float)y / (H - 1);
            // Sleek razor-thin highlight near the blade tip (v ~ 0.85), fading rapidly inward
            float edge_profile = Mathf.Pow(Mathf.Clamp01(v / 0.90f), 2.2f) * Mathf.Clamp01((1f - v) / 0.10f);
            float core_highlight = Mathf.Exp(-Mathf.Pow((v - 0.86f) / 0.11f, 2f));

            for (int x = 0; x < W; ++x)
            {
                float u = (float)x / (W - 1);
                // Crisp fade-in right behind the blade, smooth quadratic fade-out to tail
                float lead = Mathf.Clamp01(u / 0.06f);
                float tail = Mathf.Pow(1f - u, 2.1f);
                float alpha = lead * tail * Mathf.Clamp01(edge_profile * 0.72f + core_highlight * 0.30f);
                float rgb = Mathf.Lerp(0.84f, 1.0f, core_highlight);
                tex.SetPixel(x, y, new Color(rgb, rgb, rgb, alpha));
            }
        }
        tex.Apply();
        _trail_tex = tex;
        return _trail_tex;
    }

    static Material create_trail_material(Color color)
    {
        if (_base_trail_mat == null)
        {
            _base_trail_mat = Resources.Load<Material>("materials/portal_trail")
                           ?? Resources.Load<Material>("materials/blue_translucent");
        }

        Material m = _base_trail_mat != null
            ? new Material(_base_trail_mat)
            : new Material(Shader.Find("Sprites/Default"));

        Texture2D tex = get_trail_texture();
        if (m.HasProperty("_UnlitColorMap")) m.SetTexture("_UnlitColorMap", tex);
        if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", tex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
        if (m.HasProperty("_TransparentZWrite")) m.SetFloat("_TransparentZWrite", 0f);
        set_mat_color(m, color);
        return m;
    }

    static void set_mat_color(Material m, Color c)
    {
        if (m == null) return;
        m.color = c;
        if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", new Color(c.r, c.g, c.b, 1f) * 0.35f);
    }

    /// <summary> Attaches a weapon_trail to a held weapon hierarchy, auto-detecting blade root and tip. </summary>
    public static weapon_trail attach_to_weapon(Transform weapon_root, melee_fight.COMBAT_STANCE stance)
    {
        if (weapon_root == null) return null;

        var wt = weapon_root.GetComponent<weapon_trail>();
        if (wt == null) wt = weapon_root.gameObject.AddComponent<weapon_trail>();

        // Measure weapon meshes in weapon_root local space to find the exact blade tip
        Bounds b = new Bounds(Vector3.zero, Vector3.zero);
        bool has_b = false;
        foreach (var mf in weapon_root.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            // Skip sandbox debug orientation marker spheres
            if (mf.transform.parent != null && mf.transform.parent.name == "weapon_orient_markers") continue;

            Bounds mb = mf.sharedMesh.bounds;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 lv = mb.center + Vector3.Scale(mb.extents, new Vector3(sx, sy, sz));
                        Vector3 rv = weapon_root.InverseTransformPoint(mf.transform.TransformPoint(lv));
                        if (!has_b) { b = new Bounds(rv, Vector3.zero); has_b = true; }
                        else b.Encapsulate(rv);
                    }
        }

        if (has_b)
        {
            Vector3 tip = new Vector3(0f, Mathf.Abs(b.max.y) >= Mathf.Abs(b.min.y) ? b.max.y : b.min.y, 0f);
            if (b.size.z > b.size.y && b.size.z >= b.size.x)
                tip = new Vector3(0f, 0f, Mathf.Abs(b.max.z) >= Mathf.Abs(b.min.z) ? b.max.z : b.min.z);
            else if (b.size.x > b.size.y && b.size.x > b.size.z)
                tip = new Vector3(Mathf.Abs(b.max.x) >= Mathf.Abs(b.min.x) ? b.max.x : b.min.x, 0f, 0f);

            wt.local_tip = tip;
            // Keep the ribbon sleek & narrow along the outer third of the blade/head
            wt.local_base = tip * (stance == melee_fight.COMBAT_STANCE.AXE ? 0.70f : 0.62f);
        }

        if (stance == melee_fight.COMBAT_STANCE.AXE)
        {
            wt.trail_color = new Color(1.0f, 0.90f, 0.72f, 0.48f);
            wt.trail_lifetime = 0.115f;
        }
        else
        {
            wt.trail_color = new Color(0.95f, 0.98f, 1.0f, 0.44f);
            wt.trail_lifetime = 0.095f;
        }

        if (wt.trail_mat != null)
            set_mat_color(wt.trail_mat, wt.trail_color);

        return wt;
    }

    /// <summary> Ensures subtle, very light air-whoosh trails are attached to both hands for unarmed punches. </summary>
    public static void ensure_fist_trails(character c)
    {
        if (c == null) return;
        foreach (var a in c.GetComponentsInChildren<arm>())
        {
            if (a.hand == null) continue;
            var wt = a.hand.GetComponent<weapon_trail>();
            if (wt != null) continue;

            bool is_left = Vector3.Dot(a.transform.position - c.transform.position, c.transform.right) < 0f;
            wt = a.hand.gameObject.AddComponent<weapon_trail>();
            wt.is_fist_trail = true;
            wt.is_left_hand = is_left;
            wt.local_base = new Vector3(0f, -0.02f, -0.045f);
            wt.local_tip = new Vector3(0f, -0.105f, 0.045f);
            wt.trail_color = new Color(0.95f, 0.97f, 1.0f, 0.22f);
            wt.trail_lifetime = 0.075f;
        }
    }

    public static void set_emitting_on(character c, bool active, bool unarmed = false, bool use_left_arm = false)
    {
        if (c == null) return;
        if (active && unarmed) ensure_fist_trails(c);
        foreach (var wt in c.GetComponentsInChildren<weapon_trail>())
        {
            if (wt.is_fist_trail)
                wt.emitting = active && unarmed && (wt.is_left_hand == use_left_arm);
            else
                wt.emitting = active && !unarmed;
        }
    }

    public static void clear_on(character c)
    {
        if (c == null) return;
        foreach (var wt in c.GetComponentsInChildren<weapon_trail>())
            wt.clear();
    }

    public static void pulse_impact_on(character c)
    {
        if (c == null) return;
        foreach (var wt in c.GetComponentsInChildren<weapon_trail>())
            wt.pulse_impact();
    }

    public void pulse_impact()
    {
        impact_boost = 1f;
    }

    public void clear()
    {
        emitting = false;
        was_emitting = false;
        samples.Clear();
        if (mesh != null) mesh.Clear();
    }

    void ensure_mesh_object()
    {
        if (mesh_go != null) return;
        mesh_go = new GameObject("weapon_trail_ribbon");
        mesh = new Mesh { name = "weapon_trail_mesh" };
        mesh.MarkDynamic();
        mesh_go.AddComponent<MeshFilter>().sharedMesh = mesh;
        mesh_renderer = mesh_go.AddComponent<MeshRenderer>();
        trail_mat = create_trail_material(trail_color);
        mesh_renderer.sharedMaterial = trail_mat;
        mesh_renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mesh_renderer.receiveShadows = false;
    }

    void LateUpdate()
    {
        ensure_mesh_object();

        float now = Time.time;

        // If we just started a new swing, clear stale samples so we don't bridge across idle time
        if (emitting && !was_emitting)
            samples.Clear();
        was_emitting = emitting;

        if (emitting)
        {
            Vector3 cur_base = transform.TransformPoint(local_base);
            Vector3 cur_tip = transform.TransformPoint(local_tip);

            bool should_add = samples.Count == 0
                || (cur_tip - samples[samples.Count - 1].tip_pos).sqrMagnitude > 0.00015f
                || (now - samples[samples.Count - 1].time) > 0.015f;

            if (should_add)
            {
                samples.Add(new sample_point { base_pos = cur_base, tip_pos = cur_tip, time = now });
                if (samples.Count > MAX_RAW_SAMPLES)
                    samples.RemoveAt(0);
            }
        }

        // Expire samples older than trail_lifetime
        while (samples.Count > 0 && (now - samples[0].time) > trail_lifetime)
            samples.RemoveAt(0);

        // Decay brief contact brightness pulse
        if (impact_boost > 0f)
        {
            impact_boost = Mathf.Max(0f, impact_boost - Time.deltaTime * 8f);
            float alpha_boost = is_fist_trail ? 0.10f : 0.25f;
            Color boosted = Color.Lerp(trail_color, new Color(1f, 0.96f, 0.82f, Mathf.Min(1f, trail_color.a + alpha_boost)), impact_boost);
            set_mat_color(trail_mat, boosted);
        }

        if (samples.Count < 2)
        {
            mesh.Clear();
            return;
        }

        rebuild_ribbon(now);
    }

    static Vector3 catmull_rom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        return 0.5f * (
            (2f * p1) +
            (-p0 + p2) * t +
            (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
            (-p0 + 3f * p1 - 3f * p2 + p3) * t3
        );
    }

    void rebuild_ribbon(float now)
    {
        verts.Clear();
        uvs.Clear();
        tris.Clear();

        int n = samples.Count;
        float inv_life = 1f / Mathf.Max(trail_lifetime, 0.01f);

        // Walk newest -> oldest so u = 0 is right at the blade and u -> 1 is the fading tail
        for (int i = n - 1; i >= 1; --i)
        {
            sample_point s1 = samples[i];
            sample_point s2 = samples[i - 1];
            sample_point s0 = (i + 1 < n) ? samples[i + 1] : s1;
            sample_point s3 = (i - 2 >= 0) ? samples[i - 2] : s2;

            int steps = (i == 1) ? SUBSTEPS : SUBSTEPS - 1;
            for (int st = 0; st <= steps; ++st)
            {
                if (i < n - 1 && st == 0) continue; // Avoid duplicate slice at joint
                float t = (float)st / SUBSTEPS;

                Vector3 bp = catmull_rom(s0.base_pos, s1.base_pos, s2.base_pos, s3.base_pos, t);
                Vector3 tp = catmull_rom(s0.tip_pos, s1.tip_pos, s2.tip_pos, s3.tip_pos, t);
                float sample_t = Mathf.Lerp(s1.time, s2.time, t);
                float age_u = Mathf.Clamp01((now - sample_t) * inv_life);

                verts.Add(bp);
                verts.Add(tp);
                uvs.Add(new Vector2(age_u, 0f));
                uvs.Add(new Vector2(age_u, 1f));
            }
        }

        int slice_count = verts.Count / 2;
        if (slice_count < 2)
        {
            mesh.Clear();
            return;
        }

        // Emit double-sided triangles so HDRP culling never hides the arc from either side
        for (int s = 0; s < slice_count - 1; ++s)
        {
            int i0 = s * 2;
            int i1 = i0 + 1;
            int i2 = i0 + 2;
            int i3 = i0 + 3;

            // Front face
            tris.Add(i0); tris.Add(i1); tris.Add(i2);
            tris.Add(i2); tris.Add(i1); tris.Add(i3);

            // Back face
            tris.Add(i0); tris.Add(i2); tris.Add(i1);
            tris.Add(i2); tris.Add(i3); tris.Add(i1);
        }

        mesh.Clear();
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
    }

    void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
        if (trail_mat != null) Destroy(trail_mat);
        if (mesh_go != null) Destroy(mesh_go);
    }
}
