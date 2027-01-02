using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary> Launches the reusable procedural Prop Viewer in a clean temporary scene (no scene files modified). </summary>
public static class prop_viewer_menu
{
    [MenuItem("Tools/Prop Viewer")]
    public static void open_prop_viewer()
    {
        if (EditorApplication.isPlaying)
        {
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += launch_clean_scene;
            return;
        }
        launch_clean_scene();
    }

    static void launch_clean_scene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("prop_viewer");
        go.AddComponent<prop_viewer>();
        EditorApplication.isPlaying = true;
    }
}
