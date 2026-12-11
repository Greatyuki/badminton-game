using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// One-time wiring for the downloaded KayKit characters: keep only the idle clip
// (build size), remap URP materials with the atlas textures, and create idle
// AnimatorControllers the runtime can load from Resources.
public static class OpponentCharacterSetup
{
    private static readonly string[] Characters = { "Knight", "RogueHooded" };
    private static readonly Dictionary<string, string> Textures = new Dictionary<string, string> {
        { "Knight", "knight_texture" }, { "RogueHooded", "rogue_texture" }
    };

    [MenuItem("Build/配置对手角色资源")]
    public static void Run()
    {
        foreach (string name in Characters)
        {
            string fbxPath = "Assets/Resources/Characters/" + name + ".fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(fbxPath);
            if (importer == null) { Debug.LogError("缺少模型 " + fbxPath); continue; }
            importer.animationType = ModelImporterAnimationType.Generic;

            ModelImporterClipAnimation idle = null;
            foreach (ModelImporterClipAnimation clip in importer.defaultClipAnimations)
                if (clip.name == "Idle") { idle = clip; break; }
            if (idle == null)
                foreach (ModelImporterClipAnimation clip in importer.defaultClipAnimations)
                    if (clip.name.ToLowerInvariant().Contains("idle")) { idle = clip; break; }
            if (idle != null)
            {
                idle.loopTime = true;
                importer.clipAnimations = new[] { idle };
            }

            string materialPath = "Assets/Resources/Characters/M_" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, materialPath);
            }
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Assets/Resources/Characters/" + Textures[name] + ".png"));
            material.SetFloat("_Smoothness", 0.2f);
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
                if (asset is Material imported)
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(imported), material);
            importer.SaveAndReimport();

            AnimationClip idleClip = AssetDatabase.LoadAllAssetsAtPath(fbxPath)
                .OfType<AnimationClip>().FirstOrDefault(c => idle != null ? c.name == idle.name : c.name.ToLowerInvariant().Contains("idle"));
            if (idleClip == null) { Debug.LogError(name + " 没有待机动作"); continue; }
            string controllerPath = "Assets/Resources/Characters/" + name + ".controller";
            AssetDatabase.DeleteAsset(controllerPath);
            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            AnimatorState state = controller.layers[0].stateMachine.AddState("Idle");
            state.motion = idleClip;
            controller.layers[0].stateMachine.defaultState = state;
            Debug.Log("OPPONENT CHARACTER READY " + name + " clip=" + idleClip.name);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("OPPONENT CHARACTERS READY");
    }
}
