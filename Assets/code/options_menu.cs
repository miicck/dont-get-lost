using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary> An option that can be changed from the options menu. </summary>
public abstract class options_menu_option : MonoBehaviour
{
    public int increase_graphics_priority = 0;
    public virtual bool reduce_graphics() { return false; }
    public virtual bool increase_graphics() { return false; }

    public abstract void load_default();
    public abstract void load_optimized();
    public abstract void initialize_option();
}

/// <summary> The options menu (essentially just a collection of 
/// options_menu_option children). </summary>
public class options_menu : MonoBehaviour
{
    public UnityEngine.UI.ScrollRect scroll_rect;
    public RectTransform main_menu;
    public UnityEngine.UI.Text render_range_text;

    readonly Stack<RectTransform> nav_history = new Stack<RectTransform>();
    RectTransform current_content;
    RectTransform nav_back_button;
    RectTransform nav_close_button;

    /// <summary> Change the currenly open sub-menu. </summary>
    public void change_content(RectTransform content)
    {
        if (current_content != null && current_content != content)
            nav_history.Push(current_content);
        show_content(content);
    }

    void show_content(RectTransform content)
    {
        // Disable all content
        foreach (Transform t in scroll_rect.viewport.transform)
            t.gameObject.SetActive(false);

        // Enable the chosen content
        content.gameObject.SetActive(true);
        scroll_rect.content = content;
        UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        scroll_rect.verticalNormalizedPosition = 1f;
        current_content = content;

        update_nav_buttons();
    }

    void update_nav_buttons()
    {
        bool show_back = nav_history.Count > 0;
        if (nav_back_button != null)
        {
            nav_back_button.gameObject.SetActive(show_back);
            nav_back_button.anchoredPosition = new Vector2(-100f, -8f);
        }
        if (nav_close_button != null)
            nav_close_button.anchoredPosition = new Vector2(show_back ? 100f : 0f, -8f);
    }

    void navigate_back()
    {
        if (nav_history.Count > 0)
            show_content(nav_history.Pop());
    }

    void close_menu()
    {
        if (player.current != null)
            player.current.force_interaction(null);
        else
            open = false;
    }

    /// <summary> Set all the options to their default value. </summary>
    public void restore_default_options()
    {
        foreach (var o in GetComponentsInChildren<options_menu_option>(true))
            o.load_default();
    }

    /// <summary> Set all the options to their optimized value. </summary>
    public void restore_optimized_options()
    {
        foreach (var o in GetComponentsInChildren<options_menu_option>(true))
            o.load_optimized();
    }

    public void max_graphics()
    {
        foreach (var o in GetComponentsInChildren<options_menu_option>())
            while (o.increase_graphics()) { }
    }

    public void increase_graphics()
    {
        var options = new List<options_menu_option>(GetComponentsInChildren<options_menu_option>());
        options.Sort((a, b) => a.increase_graphics_priority.CompareTo(b.increase_graphics_priority));
        foreach (var o in options)
            if (o.increase_graphics())
                return;
    }

    public void reduce_graphics()
    {
        var options = new List<options_menu_option>(GetComponentsInChildren<options_menu_option>());
        options.Sort((a, b) => b.increase_graphics_priority.CompareTo(a.increase_graphics_priority));
        foreach (var o in options)
            if (o.reduce_graphics())
                return;
    }

    public void increase_render_range()
    {
        game.render_range_target += 10f;
    }

    public void decrease_render_range()
    {
        game.render_range_target -= 10f;
    }

    public void open_help()
    {
        help_book.opened_from_options = true;
        player.current?.force_interaction(new player.help_book_interaction());
    }

    private void Update()
    {
        render_range_text.text = "Render range (" + Mathf.RoundToInt(game.render_range_target) + ")";
    }

    //##############//
    // STATIC STUFF //
    //##############//

    /// <summary> This is a useful thing to have access to here, 
    /// as many graphics settings are controlled by this. </summary>
    public static UnityEngine.Rendering.Volume global_volume
    {
        get
        {
            if (_global_volume == null)
                _global_volume = FindObjectOfType<UnityEngine.Rendering.Volume>();
            return _global_volume;
        }
    }
    static UnityEngine.Rendering.Volume _global_volume;

    /// <summary> Called when the player clicks on "save and quit" (or "Back" from the world menu). </summary>
    public void save_and_quit()
    {
        if (player.current == null)
        {
            open = false;
            return;
        }
        game.save_and_quit();
    }

    private void OnDestroy()
    {
        if (_menu == this) _menu = null;
        _global_volume = null;
    }

    /// <summary> Called to initialize the options from their saved values.
    /// Note that this might be called before the menu is open, so 
    /// <see cref="options_menu_option.initialize_option"/> should
    /// not depend on the UI being loaded. </summary>
    public static void initialize()
    {
        var om = Resources.Load<options_menu>("ui/options_menu");
        foreach (var o in om.GetComponentsInChildren<options_menu_option>(true))
            o.initialize_option();
    }

    /// <summary> Set a floating point option. </summary>
    public static void set_float(string name, float val)
    {
        UnityEngine.Rendering.HighDefinition.ColorAdjustments color_adjust = null;
        if (global_volume != null && global_volume.profile != null)
            global_volume.profile.TryGet(out color_adjust);

        switch (name)
        {
            case "contrast":
                if (color_adjust != null)
                {
                    color_adjust.contrast.overrideState = true;
                    color_adjust.contrast.value = Mathf.Clamp(val, -100f, 100f);
                }
                break;

            case "saturation":
                if (color_adjust != null)
                {
                    color_adjust.saturation.overrideState = true;
                    color_adjust.saturation.value = Mathf.Clamp(val, -100f, 100f);
                }
                break;

            case "brightness":
                if (color_adjust != null)
                {
                    color_adjust.postExposure.overrideState = true;
                    color_adjust.postExposure.value = Mathf.Clamp(val, -5f, 5f);
                }
                break;

            case "master_volume":
                AudioListener.volume = val;
                break;

            case "music_volume":
                foreach (var mg in FindObjectsOfType<music_generator>())
                    mg.volume = val;
                break;

            case "field_of_view":
                player.call_when_current_player_available(() =>
                {
                    foreach (var c in player.current.camera.GetComponentsInChildren<Camera>())
                        c.fieldOfView = val;
                });
                break;

            case "mouse_look_sensitivity":
                controls.mouse_look_sensitivity = val;
                break;

            default:
                Debug.LogError("Unkown float option: " + name);
                return;
        }

        PlayerPrefs.SetFloat(name, val);
    }

    public static float get_float(string name)
    {
        return PlayerPrefs.GetFloat(name);
    }

    /// <summary> Set a boolean option. </summary>
    public static void set_bool(string name, bool value)
    {
        UnityEngine.Rendering.HighDefinition.Exposure exposure = null;
        UnityEngine.Rendering.HighDefinition.Fog fog = null;
#if UNITY_2022_2_OR_NEWER
        UnityEngine.Rendering.HighDefinition.ScreenSpaceAmbientOcclusion ao = null;
#else
        UnityEngine.Rendering.HighDefinition.AmbientOcclusion ao = null;
#endif
        if (global_volume != null && global_volume.profile != null)
        {
            global_volume.profile.TryGet(out exposure);
            global_volume.profile.TryGet(out fog);
            global_volume.profile.TryGet(out ao);
        }

        switch (name)
        {
            case "vsync":
                QualitySettings.vSyncCount = value ? 1 : 0;
                Application.targetFrameRate = value ? -1 : game.MAX_FRAMERATE;
                break;

            case "water_reflections":
                water_reflections.reflections_enabled = value;
                break;

            case "auto_exposure":
                if (exposure != null)
                {
                    if (value)
                        exposure.mode.value = UnityEngine.Rendering.HighDefinition.ExposureMode.Automatic;
                    else
                        exposure.mode.value = UnityEngine.Rendering.HighDefinition.ExposureMode.Fixed;
                }
                break;

            case "fog":
                if (fog != null)
                    fog.enabled.value = value;
                break;

            case "volumetric_fog":
                if (fog != null)
                {
                    fog.enableVolumetricFog.value = value;

                    // Attempt to match the apparent thickness of 
                    // volumetric and non-volumetric fog
                    fog.maximumHeight.value = value ? 80 : 50;
                }
                break;

            case "moving_sun":
                break;

            case "physical_sky":
                if (sky.instance != null)
                    sky.instance.gameObject.SetActive(value);
                break;

            case "clip_out_of_range":
                chunk.on_clip_setting_change(value);
                break;

            case "ambient_occlusion":
                if (ao != null)
                    ao.active = value;
                break;

            case "shadows":
                var light = FindObjectOfType<lighting>();
                if (light != null && light.sun != null)
                {
                    var light_data = light.sun.GetComponent<
                        UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                    light_data.EnableShadows(value);
                }
                break;

            case "key_rotation":
                controls.key_based_building = value;
                break;

            case "invert_mouse_y":
                controls.invert_mouse_y = value;
                break;

            case "unlimited_map_zoom":
                controls.unlimted_map_zoom = value;
                break;

            case "arachnophobia_mode":
                break;

            case "motion_sickness_mode":
                break;

            default:
                Debug.LogError("Unkown bool option: " + name);
                return;
        }

        PlayerPrefs.SetInt(name, value ? 1 : 0);
    }

    public static bool get_bool(string name) => PlayerPrefs.GetInt(name) > 0;

    /// <summary> Is the options menu currently open? </summary>
    public static bool open
    {
        get => _menu != null;
        set
        {
            if (_menu == null && value)
            {
                Transform parent = game.canvas != null ? game.canvas.transform : FindObjectOfType<Canvas>()?.transform;
                if (parent == null) return;

                _menu = Resources.Load<options_menu>("ui/options_menu").inst(parent);
                _menu.GetComponent<RectTransform>().anchoredPosition = Vector2.zero;
                _menu.transform.SetAsLastSibling();
                _menu.setup_nav_buttons();

                // From the world menu (no active player), open straight to Settings;
                // in-game, open to main_menu with Back/Close navigation across all sub-pages
                RectTransform initial_panel = _menu.main_menu;
                if (player.current == null && _menu.scroll_rect != null && _menu.scroll_rect.viewport != null)
                {
                    foreach (Transform t in _menu.scroll_rect.viewport.transform)
                    {
                        if (t.name == "settings" && t is RectTransform rt)
                        {
                            initial_panel = rt;
                            break;
                        }
                    }
                }

                _menu.nav_history.Clear();
                _menu.current_content = null;
                _menu.show_content(initial_panel);
            }
            else if (_menu != null && !value)
            {
                Destroy(_menu.gameObject);
                _menu = null;
            }
        }
    }

    void setup_nav_buttons()
    {
        if (main_menu == null) return;
        var template_btn = main_menu.find_child_recursive("save_quit")?.GetComponentInChildren<UnityEngine.UI.Button>();
        if (template_btn == null) return;

        // Persistent "Close" button below the panel (works in both world menu and in-game)
        var close_go = Instantiate(template_btn.gameObject, transform);
        close_go.name = "options_nav_close";
        var close_rt = close_go.GetComponent<RectTransform>();
        close_rt.anchorMin = new Vector2(0.5f, 0f);
        close_rt.anchorMax = new Vector2(0.5f, 0f);
        close_rt.pivot = new Vector2(0.5f, 1f);
        close_rt.anchoredPosition = new Vector2(0f, -8f);
        close_rt.sizeDelta = new Vector2(180f, 32f);
        var close_txt = close_go.GetComponentInChildren<UnityEngine.UI.Text>();
        if (close_txt != null) close_txt.text = "Close";
        var close_btn = close_go.GetComponent<UnityEngine.UI.Button>();
        if (close_btn != null)
        {
            close_btn.onClick = new UnityEngine.UI.Button.ButtonClickedEvent();
            close_btn.onClick.AddListener(close_menu);
        }
        nav_close_button = close_rt;

        // "Back" button shown alongside Close whenever inside a sub-page (Settings, Keybinds, Credits)
        var back_go = Instantiate(template_btn.gameObject, transform);
        back_go.name = "options_nav_back";
        var back_rt = back_go.GetComponent<RectTransform>();
        back_rt.anchorMin = new Vector2(0.5f, 0f);
        back_rt.anchorMax = new Vector2(0.5f, 0f);
        back_rt.pivot = new Vector2(0.5f, 1f);
        back_rt.anchoredPosition = new Vector2(-100f, -8f);
        back_rt.sizeDelta = new Vector2(180f, 32f);
        var back_txt = back_go.GetComponentInChildren<UnityEngine.UI.Text>();
        if (back_txt != null) back_txt.text = "Back";
        var back_btn = back_go.GetComponent<UnityEngine.UI.Button>();
        if (back_btn != null)
        {
            back_btn.onClick = new UnityEngine.UI.Button.ButtonClickedEvent();
            back_btn.onClick.AddListener(navigate_back);
        }
        back_go.SetActive(false);
        nav_back_button = back_rt;
    }
    static options_menu _menu; // The actual menu object
}
