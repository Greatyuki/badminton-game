#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class TacticalCourtSetupBatch
{
    [MenuItem("Tools/Tactical Court/Build Tactical View")]
    public static void Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        TacticalCourtSetup setup = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            setup = root.GetComponentInChildren<TacticalCourtSetup>(true);
            if (setup != null) break;
        }

        if (setup == null)
        {
            GameObject host = GameObject.Find("TacticalCourt") ?? GameObject.Find("GameObject");
            if (host == null)
                host = new GameObject("TacticalCourt");
            setup = host.AddComponent<TacticalCourtSetup>();
        }

        setup.EnsureSetup();
        TacticalRallyPreview rally = setup.gameObject.GetComponent<TacticalRallyPreview>();
        if (rally == null)
            rally = setup.gameObject.AddComponent<TacticalRallyPreview>();
        rally.RebuildPreview();
        if (setup.GetComponent<TacticalShotTrainer>() == null)
            Undo.AddComponent<TacticalShotTrainer>(setup.gameObject);
        setup.GetComponent<TacticalShotTrainer>().enabled = true;
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("Tactical view ready. Save your scene, then Play in the Game tab to train.");
    }
}
#endif
