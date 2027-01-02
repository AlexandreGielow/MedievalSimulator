#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// One-click idempotent animation setup tool ([MenuItem("Tools/Animations/Setup Humanoid & Horse Animations")]):
/// 1. Configures all Humanoid FBXs in Assets/Characters/SharedAnimations/ (and Assets/Animations/MixamoClips/):
///    AnimationType = Humanoid, Loop Time ON for locomotion/work/carry loops & OFF for combat/death one-shots,
///    and Bake Into Pose on Root Transform Rotation + Position (Y) to prevent NavMesh root-motion drift.
/// 2. Configures all Horse FBXs in Assets/Characters/Horse/Animations/:
///    AnimationType = Generic, Loop Time ON for locomotion loops, Bake Into Pose on Root Rotation/Y.
/// 3. Creates/updates Assets/Animations/AC_BaseHumanoid.controller (Speed BlendTree Idle->Walk->Run,
///    combat triggers, work bools, and UpperBody AvatarMask layer) and Assets/Animations/AC_Horse.controller
///    (Speed BlendTree Idle->Walk->Sprint).
/// </summary>
public static class HumanoidAndHorseAnimationSetupTool
{
    private const string SharedHumanoidDir = "Assets/Characters/SharedAnimations";
    private const string LegacyMixamoDir = "Assets/Animations/MixamoClips";
    private const string HorseAnimDir = "Assets/Characters/Horse/Animations";
    private const string AnimationsOutDir = "Assets/Animations";

    private const string HumanoidControllerPath = AnimationsOutDir + "/AC_BaseHumanoid.controller";
    private const string UpperBodyMaskPath = AnimationsOutDir + "/UpperBodyMask.mask";
    private const string HorseControllerPath = AnimationsOutDir + "/AC_Horse.controller";
    private const string HorseMatPath = "Assets/Materials/M_WarHorse_URP.mat";
    private const string HorsePrefabPath = "Assets/Resources/WarHorseMount.prefab";
    private const string HorseIdleDir = HorseAnimDir + "/Idle/Meshy_AI_A_realistic_medieval_working_horse_for_a_20270101_animated_horse_Idle";
    private const string HorseIdleFbxPath = HorseIdleDir + "/Meshy_AI_A_realistic_medieval_working_horse_for_a_20270101_animated_horse_Idle.fbx";
    private const string HorseModelDir = "Assets/Characters/Horse/Model/Meshy_AI_A_realistic_medieval_working_horse_for_a_20270101_texture_fbx";
    private const string HorseAlbedoPath = HorseModelDir + "/Meshy_AI_A_realistic_medieval_working_horse_for_a_20270101_texture.png";
    private const string HorseNormalPath = HorseModelDir + "/Meshy_AI_A_realistic_medieval_working_horse_for_a_20270101_texture_normal.png";

    private static readonly string[] OneShotKeywords =
    {
        "attack", "archery_shot", "archeryshot", "sword_slash", "swordslash",
        "axe_spin", "triple_combo", "spartan_kick", "hit_react", "hitreact",
        "death", "dead", "die"
    };

    [MenuItem("Tools/Animations/Setup Humanoid & Horse Animations")]
    public static void SetupAllAnimations()
    {
        EnsureFolder(AnimationsOutDir);

        // 1. Configure Humanoid animation FBXs
        var humanoidClips = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);
        int humanoidConfigured = 0;

        string[] humanoidSearchDirs = { SharedHumanoidDir, LegacyMixamoDir, "Assets/Models/Units" };
        for (int d = 0; d < humanoidSearchDirs.Length; d++)
        {
            if (!AssetDatabase.IsValidFolder(humanoidSearchDirs[d])) continue;
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { humanoidSearchDirs[d] });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) continue;
                if (humanoidSearchDirs[d] == "Assets/Models/Units" &&
                    path.IndexOf("animated", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                bool isOneShot = IsOneShotClipName(Path.GetFileNameWithoutExtension(path));
                if (ConfigureFbxRigAndClips(path, ModelImporterAnimationType.Human, loopTime: !isOneShot))
                {
                    humanoidConfigured++;
                }

                CollectClipsFromFbx(path, humanoidClips);
            }
        }

        // 2. Configure Horse animation FBXs
        var horseClips = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);
        int horseConfigured = 0;

        if (AssetDatabase.IsValidFolder(HorseAnimDir))
        {
            string[] horseGuids = AssetDatabase.FindAssets("t:Model", new[] { HorseAnimDir });
            for (int i = 0; i < horseGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(horseGuids[i]);
                if (!path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) continue;

                bool isOneShot = IsOneShotClipName(Path.GetFileNameWithoutExtension(path));
                if (ConfigureFbxRigAndClips(path, ModelImporterAnimationType.Generic, loopTime: !isOneShot))
                {
                    horseConfigured++;
                }

                CollectClipsFromFbx(path, horseClips);
            }
        }

        // 3. Build UpperBody AvatarMask + AC_BaseHumanoid.controller
        AvatarMask upperBodyMask = CreateOrUpdateUpperBodyMask();
        BuildHumanoidController(humanoidClips, upperBodyMask);

        // 4. Build AC_Horse.controller
        BuildHorseController(horseClips);

        // 5. Build Assets/Resources/WarHorseMount.prefab with matte URP/Lit material & AC_Horse.controller
        bool builtHorsePrefab = BuildWarHorseMountPrefab();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[HumanoidAndHorseAnimationSetupTool] Configured {humanoidConfigured} Humanoid FBX(s) ({humanoidClips.Count} clips) and {horseConfigured} Horse FBX(s) ({horseClips.Count} clips). Built AC_BaseHumanoid.controller, UpperBodyMask.mask, AC_Horse.controller, and WarHorseMount.prefab={builtHorsePrefab}.");
    }

    private static bool BuildWarHorseMountPrefab()
    {
        GameObject horseFbx = AssetDatabase.LoadAssetAtPath<GameObject>(HorseIdleFbxPath);
        if (horseFbx == null)
        {
            Debug.LogWarning($"[HumanoidAndHorseAnimationSetupTool] Horse FBX not found at {HorseIdleFbxPath}; skipping WarHorseMount.prefab.");
            return false;
        }

        EnsureFolder("Assets/Materials");
        EnsureFolder("Assets/Resources");

        ConfigureTexture(HorseAlbedoPath, isNormal: false);
        ConfigureTexture(HorseNormalPath, isNormal: true);

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(HorseMatPath);
        if (mat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(lit);
            AssetDatabase.CreateAsset(mat, HorseMatPath);
        }

        Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(HorseAlbedoPath);
        Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(HorseNormalPath);
        if (albedo != null)
        {
            mat.SetTexture("_BaseMap", albedo);
            mat.SetTexture("_MainTex", albedo);
        }
        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_BumpScale", 0.85f);
        }
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Metallic", 0.02f);
        mat.SetFloat("_Smoothness", 0.20f);
        mat.DisableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", Color.black);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);

        GameObject root = new GameObject("WarHorseMount");
        GameObject meshInst = (GameObject)PrefabUtility.InstantiatePrefab(horseFbx, root.transform);
        if (meshInst == null) meshInst = UnityEngine.Object.Instantiate(horseFbx, root.transform);
        meshInst.name = "HorseModel";

        foreach (Collider c in meshInst.GetComponentsInChildren<Collider>(true))
        {
            UnityEngine.Object.DestroyImmediate(c);
        }

        Renderer[] rends = meshInst.GetComponentsInChildren<Renderer>(true);
        Bounds rawBounds = new Bounds(Vector3.zero, Vector3.zero);
        bool hasBounds = false;
        for (int i = 0; i < rends.Length; i++)
        {
            rends[i].sharedMaterial = mat;
            if (rends[i] is SkinnedMeshRenderer smr)
            {
                smr.updateWhenOffscreen = true;
            }
            if (!hasBounds) { rawBounds = rends[i].bounds; hasBounds = true; }
            else rawBounds.Encapsulate(rends[i].bounds);
        }

        // Normalize to realistic medieval warhorse height (~1.62m to head/ears, grounded hooves at Y=0).
        const float targetHeight = 1.62f;
        if (hasBounds && rawBounds.size.y > 0.01f)
        {
            float scale = targetHeight / rawBounds.size.y;
            meshInst.transform.localScale = Vector3.one * scale;

            Bounds fitted = new Bounds(Vector3.zero, Vector3.zero);
            bool hasFitted = false;
            for (int i = 0; i < rends.Length; i++)
            {
                if (!hasFitted) { fitted = rends[i].bounds; hasFitted = true; }
                else fitted.Encapsulate(rends[i].bounds);
            }
            if (hasFitted)
            {
                meshInst.transform.localPosition -= new Vector3(fitted.center.x, fitted.min.y, fitted.center.z);
            }
        }

        RuntimeAnimatorController horseCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(HorseControllerPath);
        Animator anim = meshInst.GetComponentInChildren<Animator>(true);
        if (anim == null) anim = meshInst.AddComponent<Animator>();
        anim.runtimeAnimatorController = horseCtrl;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        PrefabUtility.SaveAsPrefabAsset(root, HorsePrefabPath);
        UnityEngine.Object.DestroyImmediate(root);
        return true;
    }

    private static void ConfigureTexture(string assetPath, bool isNormal)
    {
        if (!File.Exists(assetPath)) return;
        TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (ti == null) return;

        bool dirty = false;
        TextureImporterType targetType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (ti.textureType != targetType) { ti.textureType = targetType; dirty = true; }
        if (ti.sRGBTexture != !isNormal) { ti.sRGBTexture = !isNormal; dirty = true; }
        if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
        if (dirty) ti.SaveAndReimport();
    }

    private static bool IsOneShotClipName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        string lower = name.ToLowerInvariant();
        for (int i = 0; i < OneShotKeywords.Length; i++)
        {
            if (lower.Contains(OneShotKeywords[i])) return true;
        }
        return false;
    }

    private static bool ConfigureFbxRigAndClips(string assetPath, ModelImporterAnimationType animType, bool loopTime)
    {
        ModelImporter importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
        if (importer == null) return false;

        bool dirty = false;
        if (importer.animationType != animType)
        {
            importer.animationType = animType;
            dirty = true;
        }

        if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
        {
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            dirty = true;
        }

        ModelImporterClipAnimation[] clips = importer.clipAnimations;
        if (clips == null || clips.Length == 0)
        {
            clips = importer.defaultClipAnimations;
        }

        if (clips != null && clips.Length > 0)
        {
            for (int i = 0; i < clips.Length; i++)
            {
                bool clipOneShot = IsOneShotClipName(clips[i].name) || !loopTime;
                clips[i].loopTime = !clipOneShot;
                clips[i].loopPose = !clipOneShot;

                // Bake Into Pose on Root Transform Rotation and Position (Y) so NavMesh drives unit movement cleanly.
                clips[i].lockRootRotation = true;
                clips[i].keepOriginalOrientation = true;
                clips[i].lockRootHeightY = true;
                clips[i].keepOriginalPositionY = true;
                clips[i].lockRootPositionXZ = false;
            }
            importer.clipAnimations = clips;
            dirty = true;
        }

        if (dirty)
        {
            importer.SaveAndReimport();
        }
        return true;
    }

    private static void CollectClipsFromFbx(string assetPath, Dictionary<string, AnimationClip> target)
    {
        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
        string fileHint = Path.GetFileNameWithoutExtension(assetPath);
        for (int i = 0; i < subAssets.Length; i++)
        {
            if (subAssets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__"))
            {
                if (!target.ContainsKey(fileHint)) target[fileHint] = clip;
                if (!target.ContainsKey(clip.name)) target[clip.name] = clip;
            }
        }
    }

    private static AnimationClip FindBestClip(Dictionary<string, AnimationClip> clips, params string[] keywords)
    {
        for (int k = 0; k < keywords.Length; k++)
        {
            string kw = keywords[k].ToLowerInvariant();
            foreach (var kv in clips)
            {
                if (kv.Key.ToLowerInvariant().Contains(kw))
                {
                    return kv.Value;
                }
            }
        }
        return null;
    }

    private static AvatarMask CreateOrUpdateUpperBodyMask()
    {
        AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(UpperBodyMaskPath);
        if (mask == null)
        {
            mask = new AvatarMask();
            AssetDatabase.CreateAsset(mask, UpperBodyMaskPath);
        }

        // Enable upper body (torso, head, left/right arms & hands); disable root & legs for clean locomotion blending.
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Root, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFootIK, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFootIK, false);

        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftHandIK, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightHandIK, true);

        EditorUtility.SetDirty(mask);
        return mask;
    }

    private static void BuildHumanoidController(Dictionary<string, AnimationClip> clips, AvatarMask upperBodyMask)
    {
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(HumanoidControllerPath) != null)
        {
            AssetDatabase.DeleteAsset(HumanoidControllerPath);
        }

        AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(HumanoidControllerPath);

        // Parameters
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("IsDead", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Attack_Archery", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Attack_Spear", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("HitReact", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Die", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Work_Chop", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Work_Craft", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Work_Mine", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Work_Farm", AnimatorControllerParameterType.Bool);
        // Backwards-compatible trigger aliases
        ctrl.AddParameter("SwordSlash", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("ArcheryShot", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine sm = ctrl.layers[0].stateMachine;

        // 1. Locomotion 1D Blend Tree (Idle -> Walk -> Run)
        AnimationClip idleClip = FindBestClip(clips, "idle", "stand");
        AnimationClip walkClip = FindBestClip(clips, "walk");
        AnimationClip runClip  = FindBestClip(clips, "run");

        AnimatorState locoState = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree locoTree, 0);
        locoTree.blendType = BlendTreeType.Simple1D;
        locoTree.blendParameter = "Speed";
        locoTree.useAutomaticThresholds = false;
        if (idleClip != null) locoTree.AddChild(idleClip, 0.0f);
        if (walkClip != null) locoTree.AddChild(walkClip, 1.6f);
        if (runClip  != null) locoTree.AddChild(runClip, 3.8f);
        sm.defaultState = locoState;

        // 2. Combat one-shot states returning cleanly to Locomotion
        AddOneShotTriggerState(sm, locoState, "Attack", FindBestClip(clips, "sword_slash", "attack", "axe_spin"), "Attack", "SwordSlash");
        AddOneShotTriggerState(sm, locoState, "Attack_Archery", FindBestClip(clips, "archery_shot", "archery"), "Attack_Archery", "ArcheryShot");
        AddOneShotTriggerState(sm, locoState, "Attack_Spear", FindBestClip(clips, "spear", "sword_slash", "attack"), "Attack_Spear");
        AddOneShotTriggerState(sm, locoState, "HitReact", FindBestClip(clips, "hit_react", "hitreact"), "HitReact");

        // 3. Death state (non-looping)
        AnimatorState dieState = sm.AddState("Death");
        dieState.motion = FindBestClip(clips, "death", "dead");
        var dieTriggerTrans = sm.AddAnyStateTransition(dieState);
        dieTriggerTrans.AddCondition(AnimatorConditionMode.If, 0f, "Die");
        dieTriggerTrans.canTransitionToSelf = false;
        dieTriggerTrans.duration = 0.12f;

        var isDeadTrans = sm.AddAnyStateTransition(dieState);
        isDeadTrans.AddCondition(AnimatorConditionMode.If, 0f, "IsDead");
        isDeadTrans.canTransitionToSelf = false;
        isDeadTrans.duration = 0.12f;

        // 4. Work loop states toggled by bools
        AddWorkLoopState(sm, locoState, "Work_Chop",  FindBestClip(clips, "work_chop", "chop", "axe"), "Work_Chop");
        AddWorkLoopState(sm, locoState, "Work_Craft", FindBestClip(clips, "work_craft", "craft", "hammer"), "Work_Craft");
        AddWorkLoopState(sm, locoState, "Work_Mine",  FindBestClip(clips, "work_mine", "mine", "pickaxe"), "Work_Mine");
        AddWorkLoopState(sm, locoState, "Work_Farm",  FindBestClip(clips, "work_farm", "farm", "gather"), "Work_Farm");

        // 5. Optional UpperBody AvatarMask Layer (weight 0 by default, ready for carrying / mounted attacks)
        AnimatorControllerLayer upperLayer = new AnimatorControllerLayer
        {
            name = "UpperBody",
            avatarMask = upperBodyMask,
            blendingMode = AnimatorLayerBlendingMode.Override,
            defaultWeight = 0f,
            stateMachine = new AnimatorStateMachine { name = "UpperBody", hideFlags = HideFlags.HideInHierarchy }
        };
        AssetDatabase.AddObjectToAsset(upperLayer.stateMachine, ctrl);
        AnimatorState emptyUpper = upperLayer.stateMachine.AddState("Empty");
        upperLayer.stateMachine.defaultState = emptyUpper;
        ctrl.AddLayer(upperLayer);

        EditorUtility.SetDirty(ctrl);
    }

    private static void AddOneShotTriggerState(AnimatorStateMachine sm, AnimatorState returnState, string stateName, AnimationClip clip, params string[] triggers)
    {
        AnimatorState state = sm.AddState(stateName);
        state.motion = clip;

        for (int i = 0; i < triggers.Length; i++)
        {
            var t = sm.AddAnyStateTransition(state);
            t.AddCondition(AnimatorConditionMode.If, 0f, triggers[i]);
            t.canTransitionToSelf = false;
            t.duration = 0.10f;
        }

        var back = state.AddTransition(returnState);
        back.hasExitTime = true;
        back.exitTime = 0.90f;
        back.duration = 0.14f;
    }

    private static void AddWorkLoopState(AnimatorStateMachine sm, AnimatorState locoState, string stateName, AnimationClip clip, string boolParam)
    {
        AnimatorState state = sm.AddState(stateName);
        state.motion = clip;

        var enter = locoState.AddTransition(state);
        enter.AddCondition(AnimatorConditionMode.If, 0f, boolParam);
        enter.hasExitTime = false;
        enter.duration = 0.15f;

        var exit = state.AddTransition(locoState);
        exit.AddCondition(AnimatorConditionMode.IfNot, 0f, boolParam);
        exit.hasExitTime = false;
        exit.duration = 0.15f;
    }

    private static void BuildHorseController(Dictionary<string, AnimationClip> clips)
    {
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(HorseControllerPath) != null)
        {
            AssetDatabase.DeleteAsset(HorseControllerPath);
        }

        AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(HorseControllerPath);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);

        AnimationClip idleClip   = FindBestClip(clips, "idle", "stand");
        AnimationClip walkClip   = FindBestClip(clips, "walk", "trot");
        AnimationClip sprintClip = FindBestClip(clips, "sprint", "gallop", "run");

        AnimatorState locoState = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree locoTree, 0);
        locoTree.blendType = BlendTreeType.Simple1D;
        locoTree.blendParameter = "Speed";
        locoTree.useAutomaticThresholds = false;
        if (idleClip   != null) locoTree.AddChild(idleClip, 0.0f);
        if (walkClip   != null) locoTree.AddChild(walkClip, 2.0f);
        if (sprintClip != null) locoTree.AddChild(sprintClip, 5.0f);
        ctrl.layers[0].stateMachine.defaultState = locoState;

        EditorUtility.SetDirty(ctrl);
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace("\\", "/");
        string leaf = Path.GetFileName(path);
        AssetDatabase.CreateFolder(parent, leaf);
    }
}
#endif
