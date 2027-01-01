using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

public static class combat_sandbox_menu
{
    [MenuItem("Tools/Open Sandbox Editor")]
    public static void open_combat_sandbox()
    {
        var scene = EditorSceneManager.OpenScene("Assets/scenes/default.unity", OpenSceneMode.Single);

        // Add HDRP Global Volume using the exact global_volume profile from main.unity
        var vol_go = new GameObject("Global Volume");
        var vol = vol_go.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.sharedProfile = Resources.Load<VolumeProfile>("pipeline/global_volume");

        // Match main.unity's exact sun intensity (Mathf.PI Lux)
        var sun_go = new GameObject("Sun Light");
        sun_go.transform.rotation = Quaternion.Euler(45f, -35f, 0f);
        var sun = sun_go.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.97f, 0.92f);
        var hd_light = sun_go.AddComponent<HDAdditionalLightData>();
        hd_light.SetIntensity(Mathf.PI, LightUnit.Lux);

        // Compact 8m x 8m grass-colored ground plane
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.position = Vector3.zero;
        ground.transform.localScale = new Vector3(0.8f, 1f, 0.8f);
        var mat = Resources.Load<Material>("materials/standard_shader/moss");
        if (mat != null) ground.GetComponent<Renderer>().sharedMaterial = mat;

        // Add Main Camera with HDRP camera data and a clear sky-blue background
        var cam_go = new GameObject("Main Camera");
        cam_go.tag = "MainCamera";
        var cam = cam_go.AddComponent<Camera>();
        var hd_cam = cam_go.AddComponent<HDAdditionalCameraData>();
        hd_cam.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
        hd_cam.backgroundColorHDR = new Color(0.55f, 0.78f, 0.95f, 1f);
        cam_go.transform.position = new Vector3(0f, 1.7f, -3.5f);
        cam_go.transform.LookAt(new Vector3(0f, 1.0f, 0f));

        // Add the Combat Sandbox runner and select it in the Inspector
        var runner = new GameObject("CombatSandbox").AddComponent<combat_sandbox>();
        Selection.activeGameObject = runner.gameObject;

        EditorSceneManager.SaveScene(scene, "Assets/scenes/combat_sandbox.unity");
        Debug.Log("Combat Sandbox ready! Press Play to preview NPC combat animations.");
    }
}
