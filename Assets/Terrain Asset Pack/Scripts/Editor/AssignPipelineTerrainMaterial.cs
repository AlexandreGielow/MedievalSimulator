using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TerrainAssetPack.Editor
{
    // The demo scene ships with no terrain material so it stays render-pipeline neutral.
    // Built-in renders that with its default terrain shader; URP and HDRP need their own default terrain
    // material, which they only expose in the Editor, so assign it when the demo scene is opened.
    [InitializeOnLoad]
    public static class AssignPipelineTerrainMaterial
    {
        const string DemoTerrainDataPrefix = "TerrainAssetPackDemo";

        static AssignPipelineTerrainMaterial()
        {
            EditorSceneManager.sceneOpened += (scene, mode) => Apply(scene);
            EditorApplication.delayCall += () =>
            {
                for (int i = 0; i < SceneManager.sceneCount; i++) Apply(SceneManager.GetSceneAt(i));
            };
        }

        public static void Apply(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return;
            var pipeline = GraphicsSettings.currentRenderPipeline;
            if (pipeline == null) return; // Built-in: a null material already uses the built-in terrain shader
            var material = pipeline.defaultTerrainMaterial;
            if (material == null) return;

            foreach (var root in scene.GetRootGameObjects())
            foreach (var terrain in root.GetComponentsInChildren<Terrain>(true))
            {
                if (terrain.materialTemplate != null || terrain.terrainData == null) continue;
                if (!terrain.terrainData.name.StartsWith(DemoTerrainDataPrefix)) continue;
                terrain.materialTemplate = material;
            }
        }
    }
}
