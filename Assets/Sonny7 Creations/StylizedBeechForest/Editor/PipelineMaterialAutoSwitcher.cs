#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonny7Creations.Editor
{
    public class PipelineMaterialAutoSwitcher : AssetPostprocessor
    {
        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            bool hasRelevantAssets = false;

            foreach (string path in importedAssets)
            {
                if (path.EndsWith(".mat") && path.Contains("StylizedBeechForest"))
                {
                    hasRelevantAssets = true;
                    break;
                }
            }

            if (hasRelevantAssets)
            {
                ProcessMaterials();
            }
        }

        [MenuItem("Tools/Sonny7 Creations/Refresh Pipeline Shaders")]
        public static void ProcessMaterials()
        {
            bool isURP = GraphicsSettings.currentRenderPipeline != null;

            bool isUnity6OrNewer = false;
#if UNITY_6000_0_OR_NEWER
            isUnity6OrNewer = true;
#endif

            string[] guids = AssetDatabase.FindAssets("t:Material", new[] { "Assets/Sonny7 Creations/StylizedBeechForest" });
            int updatedCount = 0;

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null || mat.shader == null) continue;

                string shaderName = mat.shader.name;
                Shader targetShader = null;

                if (isURP)
                {
                    if (shaderName.Contains("BuiltIn") || shaderName.Contains("Universal"))
                    {
                        string basePath = shaderName.Replace("_BuiltIn", "").Replace("_Universal_U6", "").Replace("_Universal", "");

                        if (isUnity6OrNewer)
                        {
                            targetShader = Shader.Find(basePath + "_Universal_U6");
                            if (targetShader == null) targetShader = Shader.Find(basePath + "_Universal");
                        }
                        else
                        {
                            targetShader = Shader.Find(basePath + "_Universal");
                        }
                    }
                }
                else
                {
                    if (shaderName.Contains("Universal") || shaderName.Contains("URP"))
                    {
                        string basePath = shaderName.Replace("_BuiltIn", "").Replace("_Universal_U6", "").Replace("_Universal", "");
                        targetShader = Shader.Find(basePath + "_BuiltIn");
                    }
                }

                if (targetShader != null && targetShader != mat.shader)
                {
                    mat.shader = targetShader;
                    EditorUtility.SetDirty(mat);
                    updatedCount++;
                }
            }

            if (updatedCount > 0)
            {
                AssetDatabase.SaveAssets();
                Debug.Log($"<color=cyan>[Sonny7 Creations]</color> Auto-swapped shaders for {updatedCount} materials to match {(isURP ? (isUnity6OrNewer ? "URP (Unity 6+)" : "URP (Legacy/2022)") : "Built-in")} Render Pipeline.");
            }
        }
    }
}
#endif 