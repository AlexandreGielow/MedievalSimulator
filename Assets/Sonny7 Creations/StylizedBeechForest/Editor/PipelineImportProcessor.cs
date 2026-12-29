
#if UNITY_EDITOR

using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Sonny7Creations
{
    public class PipelineImportProcessor : AssetPostprocessor
    {
        // Change this if your published package uses another root folder.
        private const string PackageRoot =
            "Assets/Sonny7 Creations";

        private static readonly HashSet<string> PendingScenes =
            new HashSet<string>();

        private static bool processingScheduled;

        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
#if SONNY7CREATIONS_DEVELOPMENT
            // Never modify scenes in the development project.
            return;
#else
            if (!IsBuiltInPipeline())
                return;

            foreach (string path in importedAssets)
            {
                if (path.EndsWith(".unity") &&
                    path.StartsWith(PackageRoot))
                {
                    PendingScenes.Add(path);
                }
            }

            ScheduleProcessing();
#endif
        }

        private static bool IsBuiltInPipeline()
        {
            return GraphicsSettings.currentRenderPipeline == null;
        }

        private static void ScheduleProcessing()
        {
            if (processingScheduled || PendingScenes.Count == 0)
                return;

            processingScheduled = true;
            EditorApplication.delayCall += ProcessPendingScenes;
        }

        private static void ProcessPendingScenes()
        {
            processingScheduled = false;

            if (!IsBuiltInPipeline())
            {
                PendingScenes.Clear();
                return;
            }

            string[] paths = new string[PendingScenes.Count];
            PendingScenes.CopyTo(paths);
            PendingScenes.Clear();

            foreach (string path in paths)
            {
                RemoveMissingUrpCameraData(path);
            }
        }

        private static void RemoveMissingUrpCameraData(string path)
        {
            // Do not interfere with a scene currently being edited.
            Scene existingScene = SceneManager.GetSceneByPath(path);

            if (existingScene.IsValid() && existingScene.isLoaded)
            {
                Debug.LogWarning(
                    "[Sonny7 Creations] Skipped pipeline cleanup for an " +
                    "already-open scene: " + path);
                return;
            }

            Scene scene = default;

            try
            {
                scene = EditorSceneManager.OpenScene(
                    path, OpenSceneMode.Additive);

                bool sceneChanged = false;

                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    Camera[] cameras =
                        root.GetComponentsInChildren<Camera>(true);

                    foreach (Camera camera in cameras)
                    {
                        int missingCount =
                            GameObjectUtility
                                .GetMonoBehavioursWithMissingScriptCount(
                                    camera.gameObject);

                        if (missingCount == 0)
                            continue;

                        if (missingCount == 1)
                        {
                            GameObjectUtility
                                .RemoveMonoBehavioursWithMissingScript(
                                    camera.gameObject);

                            sceneChanged = true;
                        }
                        else
                        {
                            Debug.LogWarning(
                                "[Sonny7 Creations] Skipped camera '" +
                                camera.name + "' in scene '" + path +
                                "': it has " + missingCount +
                                " missing scripts. No scripts were removed.");
                        }
                    }
                }

                if (sceneChanged)
                {
                    EditorSceneManager.MarkSceneDirty(scene);

                    EditorSceneManager.SaveScene(scene);

                    Debug.Log(
                        "[Sonny7 Creations] Removed missing URP camera " +
                        "component(s) from: " + path);
                }
            }
            catch (System.Exception exception)
            {
                Debug.LogError(
                    "[Sonny7 Creations] Pipeline cleanup failed for " +
                    path + "\n" + exception);
            }
            finally
            {
                if (scene.IsValid() && scene.isLoaded)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        [MenuItem(
            "Tools/Sonny7 Creations/Refresh Pipeline Compatibility")]
        public static void RefreshPipelineCompatibility()
        {
#if SONNY7CREATIONS_DEVELOPMENT
            Debug.Log(
                "[Sonny7 Creations] Pipeline cleanup is disabled " +
                "in the development project.");
            return;
#else
            if (!IsBuiltInPipeline())
            {
                Debug.Log(
                    "[Sonny7 Creations] URP is active. " +
                    "No Built-in cleanup is necessary.");
                return;
            }

            string[] guids = AssetDatabase.FindAssets(
                "t:Scene", new[] { PackageRoot });

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                RemoveMissingUrpCameraData(path);
            }

            Debug.Log(
                "[Sonny7 Creations] Pipeline compatibility refresh finished.");
#endif
        }
    }
}

#endif

