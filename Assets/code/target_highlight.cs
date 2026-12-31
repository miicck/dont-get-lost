using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary> Draws a wireframe bounding box around the interactable object
/// the player is currently aiming at. Toggled via F5. </summary>
public class target_highlight : MonoBehaviour
{
    const string PREF_KEY = "TARGET_HIGHLIGHT_ENABLED";
    const float LINE_WIDTH = 0.015f;
    const float BOUNDS_PADDING = 0.015f;

    static target_highlight instance;
    static Material _line_material;
    static bool _initialized_pref = false;
    static bool _highlight_enabled = true;

    public static bool highlight_enabled
    {
        get
        {
            if (!_initialized_pref)
            {
                _initialized_pref = true;
                _highlight_enabled = PlayerPrefs.GetInt(PREF_KEY, 1) != 0;
            }
            return _highlight_enabled;
        }
        set
        {
            _initialized_pref = true;
            _highlight_enabled = value;
            PlayerPrefs.SetInt(PREF_KEY, value ? 1 : 0);
        }
    }

    static Material line_material
    {
        get
        {
            if (_line_material == null)
            {
                // Clone the existing unlit material and tint it white so no extra asset is required
                _line_material = new Material(Resources.Load<Material>("materials/green"));
                _line_material.color = Color.white;
                if (_line_material.HasProperty("_BaseColor"))
                    _line_material.SetColor("_BaseColor", Color.white);
                if (_line_material.HasProperty("_UnlitColor"))
                    _line_material.SetColor("_UnlitColor", Color.white);
            }
            return _line_material;
        }
    }

    // 6 LineRenderers: bottom loop (5 pts), top loop (5 pts), 4 vertical edges (2 pts each)
    LineRenderer[] lines;

    // Cache bounds for the currently hovered stationary building so moving sub-parts don't jitter the box
    Transform cached_target;
    Bounds cached_bounds;
    bool cached_is_stationary;

    void ensure_lines()
    {
        if (lines != null) return;

        lines = new LineRenderer[6];
        int[] counts = new int[] { 5, 5, 2, 2, 2, 2 };
        for (int i = 0; i < 6; ++i)
        {
            var go = new GameObject("edge_" + i);
            go.transform.SetParent(transform);
            var lr = go.AddComponent<LineRenderer>();
            lr.positionCount = counts[i];
            lr.useWorldSpace = true;
            lr.widthMultiplier = LINE_WIDTH;
            lr.material = line_material;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.numCornerVertices = 2;
            lines[i] = lr;
        }
    }

    void set_visible(bool visible)
    {
        if (lines == null) return;
        foreach (var lr in lines)
            if (lr != null && lr.enabled != visible)
                lr.enabled = visible;
    }

    void set_box(Transform target, Bounds local_bounds)
    {
        ensure_lines();

        Vector3 min = local_bounds.min - Vector3.one * BOUNDS_PADDING;
        Vector3 max = local_bounds.max + Vector3.one * BOUNDS_PADDING;

        // Transform the 8 local bounding-box corners into world space
        Vector3 b0 = target.TransformPoint(new Vector3(min.x, min.y, min.z));
        Vector3 b1 = target.TransformPoint(new Vector3(max.x, min.y, min.z));
        Vector3 b2 = target.TransformPoint(new Vector3(max.x, min.y, max.z));
        Vector3 b3 = target.TransformPoint(new Vector3(min.x, min.y, max.z));

        Vector3 t0 = target.TransformPoint(new Vector3(min.x, max.y, min.z));
        Vector3 t1 = target.TransformPoint(new Vector3(max.x, max.y, min.z));
        Vector3 t2 = target.TransformPoint(new Vector3(max.x, max.y, max.z));
        Vector3 t3 = target.TransformPoint(new Vector3(min.x, max.y, max.z));

        // Bottom loop
        lines[0].SetPositions(new Vector3[] { b0, b1, b2, b3, b0 });
        // Top loop
        lines[1].SetPositions(new Vector3[] { t0, t1, t2, t3, t0 });
        // Vertical edges
        lines[2].SetPositions(new Vector3[] { b0, t0 });
        lines[3].SetPositions(new Vector3[] { b1, t1 });
        lines[4].SetPositions(new Vector3[] { b2, t2 });
        lines[5].SetPositions(new Vector3[] { b3, t3 });

        set_visible(true);
    }

    static Transform resolve_target(Transform hit_transform)
    {
        if (hit_transform == null) return null;

        // Skip terrain chunks
        if (hit_transform.GetComponent<TerrainCollider>() != null ||
            hit_transform.GetComponent<Terrain>() != null)
            return null;

        // Prefer the logical entity root (building, item, character, or world object)
        var bm = hit_transform.GetComponentInParent<building_material>();
        if (bm != null) return bm.transform;

        var itm = hit_transform.GetComponentInParent<item>();
        if (itm != null) return itm.transform;

        var ch = hit_transform.GetComponentInParent<character>();
        if (ch != null) return ch.transform;

        var wo = hit_transform.GetComponentInParent<world_object>();
        if (wo != null) return wo.transform;

        // Fallback to any non-terrain interactable
        var inter = hit_transform.GetComponentInParent<IPlayerInteractable>() as Component;
        if (inter != null) return inter.transform;

        return null;
    }

    static bool try_get_local_bounds(Transform target, out Bounds local_bounds)
    {
        local_bounds = new Bounds();
        bool has_bounds = false;
        var root_item = target.GetComponent<item>();

        foreach (var col in target.GetComponentsInChildren<Collider>())
        {
            if (col == null || !col.enabled || col.isTrigger) continue;

            // Ignore nested logistics items moving through a building
            if (root_item != null && col.GetComponentInParent<item>() != root_item) continue;

            // For continuously rotating child parts, encapsulate their full rotation sweep
            // so the stationary box frames the whole part regardless of its current angle
            var rot = col.GetComponentInParent<always_rotates>();
            if (rot != null && rot.transform != target)
            {
                Vector3 pivot_local = target.InverseTransformPoint(rot.transform.position);
                Bounds wb = col.bounds;
                float r = (wb.center - rot.transform.position).magnitude + wb.extents.magnitude;
                Vector3 ext = new Vector3(r, r, r);
                if (!has_bounds) { local_bounds = new Bounds(pivot_local, ext * 2f); has_bounds = true; }
                else
                {
                    local_bounds.Encapsulate(pivot_local - ext);
                    local_bounds.Encapsulate(pivot_local + ext);
                }
                continue;
            }

            // Use tight local box extents when available
            if (col is BoxCollider box)
            {
                Vector3 c = box.center;
                Vector3 e = box.size * 0.5f;
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int sy = -1; sy <= 1; sy += 2)
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 world_pt = box.transform.TransformPoint(c + new Vector3(sx * e.x, sy * e.y, sz * e.z));
                            Vector3 local_pt = target.InverseTransformPoint(world_pt);
                            if (!has_bounds) { local_bounds = new Bounds(local_pt, Vector3.zero); has_bounds = true; }
                            else local_bounds.Encapsulate(local_pt);
                        }
            }
            else
            {
                Bounds wb = col.bounds;
                Vector3 c = wb.center;
                Vector3 e = wb.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int sy = -1; sy <= 1; sy += 2)
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 world_pt = c + new Vector3(sx * e.x, sy * e.y, sz * e.z);
                            Vector3 local_pt = target.InverseTransformPoint(world_pt);
                            if (!has_bounds) { local_bounds = new Bounds(local_pt, Vector3.zero); has_bounds = true; }
                            else local_bounds.Encapsulate(local_pt);
                        }
            }
        }

        return has_bounds && local_bounds.size.sqrMagnitude > 1e-6f;
    }

    public static void update_for_player(player p)
    {
        // Handle F5 toggle
        if (controls.triggered(controls.BIND.TOGGLE_TARGET_HIGHLIGHT))
        {
            highlight_enabled = !highlight_enabled;
            popup_message.create("Target highlight: " + (highlight_enabled ? "ON" : "OFF"));
        }

        if (instance == null)
        {
            if (!highlight_enabled) return;
            instance = new GameObject("target_highlight").AddComponent<target_highlight>();
        }

        // Hide when disabled, in menus/fly mode, or during active interactions (e.g. blueprint placement)
        if (!highlight_enabled || p == null || controls.disabled || p.fly_mode || p.interactions.underway_count > 0)
        {
            instance.cached_target = null;
            instance.set_visible(false);
            return;
        }

        var cam_ray = p.camera_ray(player.INTERACTION_RANGE, out float dis);
        if (!Physics.Raycast(cam_ray, out RaycastHit hit, dis) ||
            hit.transform.IsChildOf(p.transform))
        {
            instance.cached_target = null;
            instance.set_visible(false);
            return;
        }

        var target = resolve_target(hit.transform);
        if (target == null)
        {
            instance.cached_target = null;
            instance.set_visible(false);
            return;
        }

        Bounds local_bounds;
        bool is_stationary = target.GetComponent<building_material>() != null &&
                             target.GetComponent<character>() == null;

        if (target == instance.cached_target && instance.cached_is_stationary)
        {
            local_bounds = instance.cached_bounds;
        }
        else
        {
            if (!try_get_local_bounds(target, out local_bounds))
            {
                instance.cached_target = null;
                instance.set_visible(false);
                return;
            }
            instance.cached_target = target;
            instance.cached_bounds = local_bounds;
            instance.cached_is_stationary = is_stationary;
        }

        instance.set_box(target, local_bounds);
    }
}
