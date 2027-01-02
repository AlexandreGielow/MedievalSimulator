#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Integrates all 7 new Meshy unit models into Villager.prefab (and standalone scene villagers)
/// via UnitRoleVisualSwitcher:
/// - Civilian Variants (3): Villager1 (Armorer), Villager2 (Royal Man), Villager3 (Warrior)
/// - Bowman / Crossbowman: Bowman (Medieval Wanderer)
/// - Swordsman / Spearman (Tier 1..3): WarriorLv1 (Guard), WarriorLv2 (Knight), WarriorLv3 (Knight)
/// All normalized to our -20% human height (1.08m), grounded at Y=0, URP/Lit + GPU Instancing.
/// </summary>
public static class UnitRoleModelsSetupTool
{
    private const string VillagerPrefabPath = "Assets/Prefabs/Villagers/Villager.prefab";
    private const string RaiderPrefabPath = "Assets/Prefabs/Enemies/EnemyRaider.prefab";
    private const string UnitsMatDir = "Assets/Materials/Units";
    private const string WalkControllerPath = "Assets/Animations/VillagerMixamoController.controller";
    private const float TargetHumanHeight = 1.75f;

    private const string ClipStandFbxPath       = "Assets/Animations/MixamoClips/Idle/Meshy_AI_Medieval_Armorer_20261231_animated_mixamo_Idle_3/Meshy_AI_Medieval_Armorer_20261231_animated_mixamo_Idle_3.fbx";
    private const string ClipRunFbxPath         = "Assets/Animations/MixamoClips/Run/Meshy_AI_Medieval_Armorer_20261231_animated_mixamo_Run_02/Meshy_AI_Medieval_Armorer_20261231_animated_mixamo_Run_02.fbx";
    private const string ClipDeathFbxPath       = "Assets/Animations/MixamoClips/Death/Meshy_AI_Medieval_Armorer_20261231_animated_mixamo_Dead/Meshy_AI_Medieval_Armorer_20261231_animated_mixamo_Dead.fbx";
    private const string ClipSwordSlashFbxPath  = "Assets/Animations/MixamoClips/SwordSlash/Meshy_AI_Medieval_Armorer_20261231_animated_mixamo_Right_Hand_Sword_Slash/Meshy_AI_Medieval_Armorer_20261231_animated_mixamo_Right_Hand_Sword_Slash.fbx";
    private const string ClipArcheryShotFbxPath = "Assets/Animations/MixamoClips/ArcheryShot/Meshy_AI_Medieval_Armorer_20261231_animated_mixamo_Archery_Shot_1/Meshy_AI_Medieval_Armorer_20261231_animated_mixamo_Archery_Shot_1.fbx";

    private struct UnitModelSpec
    {
        public string key;
        public string dir;
        public string baseName;
        public float smoothness;
        public float metallic;
    }

    private static readonly UnitModelSpec[] Specs =
    {
        new UnitModelSpec { key = "Villager1",  dir = "Assets/Models/Units/Villager1_Animated/Meshy_AI_Medieval_Armorer_20261231_animated_mixamo_Walking", baseName = "Meshy_AI_Medieval_Armorer_20261231_animated_mixamo_Walking", smoothness = 0.16f, metallic = 0.05f },
        new UnitModelSpec { key = "Villager2",  dir = "Assets/Models/Units/Villager2/Meshy_AI_Medieval_Royal_Man_20250522_texture_fbx",     baseName = "Meshy_AI_Medieval_Royal_Man_20250522_texture",     smoothness = 0.16f, metallic = 0.05f },
        new UnitModelSpec { key = "Villager3",  dir = "Assets/Models/Units/Villager3/Meshy_AI_Medieval_Warrior_20250516_texture_fbx",       baseName = "Meshy_AI_Medieval_Warrior_20250516_texture",       smoothness = 0.18f, metallic = 0.10f },
        new UnitModelSpec { key = "Bowman",     dir = "Assets/Models/Units/Bowman/Meshy_AI_Medieval_Wanderer_20250830_texture_fbx",         baseName = "Meshy_AI_Medieval_Wanderer_20250830_texture",      smoothness = 0.16f, metallic = 0.05f },
        new UnitModelSpec { key = "WarriorLv1", dir = "Assets/Models/Units/WarriorLv1/Meshy_AI_Medieval_Guard_20250516_texture_fbx",        baseName = "Meshy_AI_Medieval_Guard_20250516_texture",         smoothness = 0.20f, metallic = 0.22f },
        new UnitModelSpec { key = "WarriorLv2", dir = "Assets/Models/Units/WarriorLv2_Animated/Meshy_AI_Knight_in_Armor_20261231_animated_mixamo_Walking", baseName = "Meshy_AI_Knight_in_Armor_20261231_animated_mixamo_Walking", smoothness = 0.26f, metallic = 0.42f },
        new UnitModelSpec { key = "WarriorLv3", dir = "Assets/Models/Units/WarriorLv3/Meshy_AI_Knight_in_Armor_20250608_texture_fbx",       baseName = "Meshy_AI_Knight_in_Armor_20250608_texture",        smoothness = 0.28f, metallic = 0.48f },
    };

    [MenuItem("Tools/Units/Apply Meshy Villager & Warrior Models")]
    public static void ApplyAllUnitModels()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[UnitRoleModelsSetupTool] Exit Play Mode before applying unit models!");
            return;
        }

        EnsureFolder("Assets/Materials");
        EnsureFolder(UnitsMatDir);
        EnsureFolder("Assets/Animations");

        GameObject[] fbxAssets = new GameObject[Specs.Length];
        Material[] mats = new Material[Specs.Length];
        AnimationClip firstWalkClip = null;
        Avatar masterAvatar = null;

        for (int i = 0; i < Specs.Length; i++)
        {
            UnitModelSpec spec = Specs[i];
            string fbxPath = $"{spec.dir}/{spec.baseName}.fbx";
            ConfigureAnimatedFbxImporter(fbxPath, shouldLoop: true, sourceAvatar: null);

            fbxAssets[i] = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbxAssets[i] == null)
            {
                Debug.LogError($"[UnitRoleModelsSetupTool] Missing FBX at {fbxPath}");
                return;
            }
            mats[i] = BuildUnitMaterial(spec);

            int triCount = CountModelTriangles(fbxAssets[i]);
            bool hasSkinnedRig = fbxAssets[i].GetComponentsInChildren<SkinnedMeshRenderer>(true).Length > 0;
            Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            int clipCount = 0;
            for (int s = 0; s < subAssets.Length; s++)
            {
                if (subAssets[s] is Avatar av && masterAvatar == null && i == 0)
                {
                    masterAvatar = av;
                }
                if (subAssets[s] is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                {
                    clipCount++;
                    if (firstWalkClip == null) firstWalkClip = clip;
                }
            }
            Debug.Log($"[UnitRoleModelsSetupTool] {spec.key}: {triCount:N0} tris | rigged(SkinnedMesh)={hasSkinnedRig} | animationClips={clipCount}");
        }

        RuntimeAnimatorController walkController = firstWalkClip != null
            ? EnsureFullHumanoidAnimatorController(firstWalkClip, masterAvatar)
            : null;

        int updatedPrefabs = 0;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(VillagerPrefabPath) != null)
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(VillagerPrefabPath);
            try
            {
                ApplyModelsToVillagerRoot(prefabRoot, fbxAssets, mats, walkController);
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, VillagerPrefabPath);
                updatedPrefabs++;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        // Also ensure EnemyRaider.prefab has a visible, grounded, rigged Meshy Knight model at ~1.78m with Animator linked.
        if (AssetDatabase.LoadAssetAtPath<GameObject>(RaiderPrefabPath) != null && fbxAssets.Length > 5 && fbxAssets[5] != null)
        {
            GameObject raiderRoot = PrefabUtility.LoadPrefabContents(RaiderPrefabPath);
            try
            {
                ApplyModelToRaiderRoot(raiderRoot, fbxAssets[5], mats[5], walkController);
                PrefabUtility.SaveAsPrefabAsset(raiderRoot, RaiderPrefabPath);
                updatedPrefabs++;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(raiderRoot);
            }
        }

        int updatedScene = 0;
        RTSVillager[] sceneVillagers = Object.FindObjectsByType<RTSVillager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < sceneVillagers.Length; i++)
        {
            if (sceneVillagers[i] == null) continue;
            string srcPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(sceneVillagers[i].gameObject);
            if (srcPath == VillagerPrefabPath) continue; // Inherits directly from Villager.prefab!

            Undo.RegisterCompleteObjectUndo(sceneVillagers[i].gameObject, "Apply Meshy Unit Role Models");
            ApplyModelsToVillagerRoot(sceneVillagers[i].gameObject, fbxAssets, mats, walkController);
            EditorUtility.SetDirty(sceneVillagers[i].gameObject);
            updatedScene++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();

        Debug.Log($"[UnitRoleModelsSetupTool] Applied 7 Meshy unit models (3 Villagers, 1 Bowman/Crossbow, 3 Warrior Tiers) to {updatedPrefabs} prefab(s) and {updatedScene} standalone scene villager(s), and saved SampleScene.unity.");
    }

    private static void ApplyModelsToVillagerRoot(GameObject root, GameObject[] fbxAssets, Material[] mats, RuntimeAnimatorController walkController)
    {
        // Disable placeholder root capsule MeshRenderer so only the Meshy 3D character renders.
        MeshRenderer rootMr = root.GetComponent<MeshRenderer>();
        if (rootMr != null) rootMr.enabled = false;

        Transform charVis = root.transform.Find("CharacterVisual");
        if (charVis == null)
        {
            GameObject cv = new GameObject("CharacterVisual");
            cv.transform.SetParent(root.transform, false);
            charVis = cv.transform;
        }
        charVis.gameObject.SetActive(true);
        SetLayerRecursively(charVis.gameObject, 0);

        // Determine exact ground Y in villager root local space (matches SelectionRing / NavMeshAgent baseOffset).
        float bootTargetLocalY = -0.96f;
        Transform ring = root.transform.Find("SelectionRing");
        if (ring != null) bootTargetLocalY = ring.localPosition.y;

        // Reset CharacterVisual transform so all 7 fitted children sit cleanly grounded at bootTargetLocalY.
        charVis.localPosition = Vector3.zero;
        charVis.localRotation = Quaternion.identity;
        charVis.localScale = Vector3.one;

        // Remove all legacy character mesh children inside CharacterVisual.
        for (int c = charVis.childCount - 1; c >= 0; c--)
        {
            Object.DestroyImmediate(charVis.GetChild(c).gameObject);
        }

        GameObject[] created = new GameObject[Specs.Length];
        for (int i = 0; i < Specs.Length; i++)
        {
            created[i] = InstantiateFittedUnit(charVis, Specs[i].key, fbxAssets[i], mats[i], bootTargetLocalY, walkController);
            created[i].SetActive(i == 0); // Only Villager1 active by default in prefab
        }

        UnitRoleVisualSwitcher switcher = root.GetComponent<UnitRoleVisualSwitcher>();
        if (switcher == null) switcher = root.AddComponent<UnitRoleVisualSwitcher>();
        // Use rigged & animated Villager1 for all civilians until Villager2/Villager3 are uploaded with Mixamo rigs.
        switcher.civilianVariants = new[] { created[0] };
        switcher.bowmanVisual = created[3];
        switcher.warriorTierVisuals = new[] { created[4], created[5], created[6] };
        EditorUtility.SetDirty(switcher);

        VillagerProceduralRig rig = root.GetComponent<VillagerProceduralRig>();
        if (rig != null)
        {
            rig.characterVisualRoot = charVis;
            EditorUtility.SetDirty(rig);
        }

        VillagerAppearance appearance = root.GetComponent<VillagerAppearance>();
        if (appearance != null)
        {
            appearance.characterVisualRoot = charVis;
            EditorUtility.SetDirty(appearance);
        }
    }

    private static GameObject InstantiateFittedUnit(Transform parent, string name, GameObject fbx, Material mat, float bootTargetLocalY, RuntimeAnimatorController walkController)
    {
        GameObject holder = new GameObject($"Role_{name}");
        holder.transform.SetParent(parent, false);
        holder.transform.localPosition = Vector3.zero;
        holder.transform.localRotation = Quaternion.identity;
        holder.transform.localScale = Vector3.one;

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, holder.transform);
        if (inst == null) inst = Object.Instantiate(fbx, holder.transform);
        inst.name = fbx.name;
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = fbx.transform.localRotation;
        inst.transform.localScale = fbx.transform.localScale;

        foreach (Collider col in inst.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);

        Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
        for (int r = 0; r < rends.Length; r++)
        {
            rends[r].enabled = true;
            if (mat != null) rends[r].sharedMaterial = mat;
            if (rends[r] is SkinnedMeshRenderer smr)
            {
                // Prevent Mixamo/Meshy skinned meshes from vanishing due to offset root-bone bounds.
                smr.updateWhenOffscreen = true;
            }
        }

        SetLayerRecursively(holder, 0);

        // Wire Mixamo Humanoid Walk AnimatorController onto rigged models!
        bool isRigged = inst.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length > 0;
        if (isRigged && walkController != null)
        {
            Animator anim = inst.GetComponent<Animator>();
            if (anim == null) anim = inst.AddComponent<Animator>();
            anim.enabled = true;
            anim.runtimeAnimatorController = walkController;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        }

        if (TryComputeLocalBounds(holder.transform, out Bounds rawBounds) && rawBounds.size.y > 0.0001f)
        {
            float s = TargetHumanHeight / rawBounds.size.y;
            holder.transform.localScale = Vector3.one * s;
            holder.transform.localPosition = new Vector3(
                -rawBounds.center.x * s,
                bootTargetLocalY - rawBounds.min.y * s,
                -rawBounds.center.z * s);
        }

        return holder;
    }

    private static void ApplyModelToRaiderRoot(GameObject root, GameObject knightFbx, Material baseMat, RuntimeAnimatorController walkController)
    {
        MeshRenderer rootMr = root.GetComponent<MeshRenderer>();
        if (rootMr != null) rootMr.enabled = false;

        Transform charVis = root.transform.Find("CharacterVisual");
        if (charVis == null)
        {
            GameObject cv = new GameObject("CharacterVisual");
            cv.transform.SetParent(root.transform, false);
            charVis = cv.transform;
        }
        charVis.gameObject.SetActive(true);
        charVis.localPosition = Vector3.zero;
        charVis.localRotation = Quaternion.identity;
        charVis.localScale = Vector3.one;

        for (int c = charVis.childCount - 1; c >= 0; c--)
        {
            Object.DestroyImmediate(charVis.GetChild(c).gameObject);
        }

        float bootTargetLocalY = -1.0f;
        CapsuleCollider cap = root.GetComponent<CapsuleCollider>();
        if (cap != null) bootTargetLocalY = cap.center.y - cap.height * 0.5f;

        GameObject holder = InstantiateFittedUnit(charVis, "EnemyRaiderKnight", knightFbx, baseMat, bootTargetLocalY, walkController);
        holder.SetActive(true);
        SetLayerRecursively(charVis.gameObject, 0);

        VillagerProceduralRig rig = root.GetComponent<VillagerProceduralRig>();
        if (rig != null)
        {
            rig.characterVisualRoot = charVis;
            EditorUtility.SetDirty(rig);
        }
    }

    private static void SetLayerRecursively(GameObject go, int layer)
    {
        if (go == null) return;
        go.layer = layer;
        Transform t = go.transform;
        for (int i = 0; i < t.childCount; i++)
        {
            SetLayerRecursively(t.GetChild(i).gameObject, layer);
        }
    }

    private static bool TryComputeLocalBounds(Transform root, out Bounds localBounds)
    {
        localBounds = default;
        bool hasAny = false;
        Matrix4x4 rootWorldToLocal = root.worldToLocalMatrix;

        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            EncapsulateTransformedBounds(mf.sharedMesh.bounds, rootWorldToLocal * mf.transform.localToWorldMatrix, ref localBounds, ref hasAny);
        }
        foreach (SkinnedMeshRenderer smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr == null || smr.sharedMesh == null) continue;
            EncapsulateTransformedBounds(smr.sharedMesh.bounds, rootWorldToLocal * smr.transform.localToWorldMatrix, ref localBounds, ref hasAny);
        }
        return hasAny;
    }

    private static void EncapsulateTransformedBounds(Bounds b, Matrix4x4 m, ref Bounds target, ref bool hasAny)
    {
        Vector3 min = b.min;
        Vector3 max = b.max;
        for (int ix = 0; ix < 2; ix++)
        for (int iy = 0; iy < 2; iy++)
        for (int iz = 0; iz < 2; iz++)
        {
            Vector3 corner = new Vector3(ix == 0 ? min.x : max.x, iy == 0 ? min.y : max.y, iz == 0 ? min.z : max.z);
            Vector3 pt = m.MultiplyPoint3x4(corner);
            if (!hasAny) { target = new Bounds(pt, Vector3.zero); hasAny = true; }
            else target.Encapsulate(pt);
        }
    }

    private static Material BuildUnitMaterial(UnitModelSpec spec)
    {
        string matPath = $"{UnitsMatDir}/M_Unit_{spec.key}.mat";
        string baseTexPath = $"{spec.dir}/{spec.baseName}.png";
        string normalTexPath = $"{spec.dir}/{spec.baseName}_normal.png";

        ConfigureTexture(baseTexPath, isNormal: false);
        if (File.Exists(normalTexPath)) ConfigureTexture(normalTexPath, isNormal: true);

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(lit);
            AssetDatabase.CreateAsset(mat, matPath);
        }

        Texture2D baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(baseTexPath);
        Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalTexPath);
        if (baseTex != null)
        {
            mat.SetTexture("_BaseMap", baseTex);
            mat.SetTexture("_MainTex", baseTex);
        }
        if (normalTex != null)
        {
            mat.SetTexture("_BumpMap", normalTex);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_BumpScale", 0.85f);
        }

        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", spec.smoothness);
        mat.SetFloat("_Metallic", spec.metallic);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void ConfigureTexture(string path, bool isNormal)
    {
        TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null) return;
        bool dirty = false;
        if (imp.maxTextureSize > 1024) { imp.maxTextureSize = 1024; dirty = true; }
        if (isNormal && imp.textureType != TextureImporterType.NormalMap)
        {
            imp.textureType = TextureImporterType.NormalMap;
            dirty = true;
        }
        if (dirty) imp.SaveAndReimport();
    }

    private static int CountModelTriangles(GameObject asset)
    {
        int total = 0;
        foreach (MeshFilter mf in asset.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh != null) total += mf.sharedMesh.triangles.Length / 3;
        }
        foreach (SkinnedMeshRenderer smr in asset.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr.sharedMesh != null) total += smr.sharedMesh.triangles.Length / 3;
        }
        return total;
    }

    private static void ConfigureAnimatedFbxImporter(string fbxPath, bool shouldLoop = true, Avatar sourceAvatar = null)
    {
        ModelImporter imp = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (imp == null) return;

        bool hasClips = imp.defaultClipAnimations != null && imp.defaultClipAnimations.Length > 0;
        if (!hasClips) return;

        bool dirty = false;
        // Use Generic rig (direct 1:1 Mixamo bone hierarchy) instead of Humanoid retargeting
        // so Meshy Mixamo shoulder/arm bone rolls NEVER twist or cross!
        if (imp.animationType != ModelImporterAnimationType.Generic)
        {
            imp.animationType = ModelImporterAnimationType.Generic;
            dirty = true;
        }

        ModelImporterAvatarSetup targetSetup = sourceAvatar != null
            ? ModelImporterAvatarSetup.CopyFromOther
            : ModelImporterAvatarSetup.CreateFromThisModel;
        if (imp.avatarSetup != targetSetup || (sourceAvatar != null && imp.sourceAvatar != sourceAvatar))
        {
            imp.avatarSetup = targetSetup;
            if (sourceAvatar != null) imp.sourceAvatar = sourceAvatar;
            dirty = true;
        }

        ModelImporterClipAnimation[] clips = imp.clipAnimations != null && imp.clipAnimations.Length > 0
            ? imp.clipAnimations
            : imp.defaultClipAnimations;

        for (int i = 0; i < clips.Length; i++)
        {
            if (clips[i].loopTime != shouldLoop || !clips[i].lockRootPositionXZ || !clips[i].lockRootHeightY || !clips[i].lockRootRotation)
            {
                clips[i].loopTime = shouldLoop;
                clips[i].lockRootRotation = true;
                clips[i].lockRootHeightY = true;
                clips[i].lockRootPositionXZ = true;
                clips[i].keepOriginalOrientation = true;
                clips[i].keepOriginalPositionY = true;
                clips[i].keepOriginalPositionXZ = true;
                dirty = true;
            }
        }

        if (dirty)
        {
            imp.clipAnimations = clips;
            imp.SaveAndReimport();
        }
    }

    private static AnimationClip LoadFirstClip(string fbxPath, bool shouldLoop, Avatar masterAvatar)
    {
        ConfigureAnimatedFbxImporter(fbxPath, shouldLoop, masterAvatar);
        Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
        if (subAssets == null) return null;
        for (int i = 0; i < subAssets.Length; i++)
        {
            if (subAssets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__"))
            {
                return clip;
            }
        }
        return null;
    }

    private static RuntimeAnimatorController EnsureFullHumanoidAnimatorController(AnimationClip walkClip, Avatar masterAvatar)
    {
        AnimationClip standClip       = LoadFirstClip(ClipStandFbxPath,       shouldLoop: true,  masterAvatar);
        AnimationClip runClip         = LoadFirstClip(ClipRunFbxPath,         shouldLoop: true,  masterAvatar);
        AnimationClip deathClip       = LoadFirstClip(ClipDeathFbxPath,       shouldLoop: false, masterAvatar);
        AnimationClip swordSlashClip  = LoadFirstClip(ClipSwordSlashFbxPath,  shouldLoop: false, masterAvatar);
        AnimationClip archeryShotClip = LoadFirstClip(ClipArcheryShotFbxPath, shouldLoop: false, masterAvatar);

        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(WalkControllerPath) != null)
        {
            AssetDatabase.DeleteAsset(WalkControllerPath);
        }

        AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(WalkControllerPath);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("IsDead", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("SwordSlash", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("ArcheryShot", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine sm = ctrl.layers[0].stateMachine;

        AnimatorState idleState = sm.AddState("Idle", new Vector3(240f, 0f, 0f));
        idleState.motion = standClip != null ? standClip : walkClip;
        sm.defaultState = idleState;

        AnimatorState walkState = sm.AddState("Walk", new Vector3(240f, 90f, 0f));
        walkState.motion = walkClip;

        AnimatorState runState = sm.AddState("Run", new Vector3(240f, 180f, 0f));
        runState.motion = runClip != null ? runClip : walkClip;

        // Idle <-> Walk <-> Run transitions
        var idleToWalk = idleState.AddTransition(walkState);
        idleToWalk.hasExitTime = false;
        idleToWalk.duration = 0.14f;
        idleToWalk.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

        var walkToIdle = walkState.AddTransition(idleState);
        walkToIdle.hasExitTime = false;
        walkToIdle.duration = 0.16f;
        walkToIdle.AddCondition(AnimatorConditionMode.Less, 0.12f, "Speed");

        var walkToRun = walkState.AddTransition(runState);
        walkToRun.hasExitTime = false;
        walkToRun.duration = 0.15f;
        walkToRun.AddCondition(AnimatorConditionMode.Greater, 3.2f, "Speed");

        var runToWalk = runState.AddTransition(walkState);
        runToWalk.hasExitTime = false;
        runToWalk.duration = 0.15f;
        runToWalk.AddCondition(AnimatorConditionMode.Less, 2.8f, "Speed");

        var runToIdle = runState.AddTransition(idleState);
        runToIdle.hasExitTime = false;
        runToIdle.duration = 0.18f;
        runToIdle.AddCondition(AnimatorConditionMode.Less, 0.12f, "Speed");

        // Sword Slash (Warriors)
        if (swordSlashClip != null)
        {
            AnimatorState slashState = sm.AddState("SwordSlash", new Vector3(520f, 40f, 0f));
            slashState.motion = swordSlashClip;

            var anyToSlash = sm.AddAnyStateTransition(slashState);
            anyToSlash.hasExitTime = false;
            anyToSlash.duration = 0.08f;
            anyToSlash.canTransitionToSelf = true;
            anyToSlash.AddCondition(AnimatorConditionMode.If, 0f, "SwordSlash");
            anyToSlash.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

            var slashToIdle = slashState.AddTransition(idleState);
            slashToIdle.hasExitTime = true;
            slashToIdle.exitTime = 0.88f;
            slashToIdle.duration = 0.12f;
        }

        // Archery Shot (Archers & Crossbowmen)
        if (archeryShotClip != null)
        {
            AnimatorState shotState = sm.AddState("ArcheryShot", new Vector3(520f, 120f, 0f));
            shotState.motion = archeryShotClip;

            var anyToShot = sm.AddAnyStateTransition(shotState);
            anyToShot.hasExitTime = false;
            anyToShot.duration = 0.08f;
            anyToShot.canTransitionToSelf = true;
            anyToShot.AddCondition(AnimatorConditionMode.If, 0f, "ArcheryShot");
            anyToShot.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

            var shotToIdle = shotState.AddTransition(idleState);
            shotToIdle.hasExitTime = true;
            shotToIdle.exitTime = 0.88f;
            shotToIdle.duration = 0.12f;
        }

        // Death (All players)
        if (deathClip != null)
        {
            AnimatorState deathState = sm.AddState("Death", new Vector3(520f, 200f, 0f));
            deathState.motion = deathClip;

            var anyToDeath = sm.AddAnyStateTransition(deathState);
            anyToDeath.hasExitTime = false;
            anyToDeath.duration = 0.10f;
            anyToDeath.canTransitionToSelf = false;
            anyToDeath.AddCondition(AnimatorConditionMode.If, 0f, "IsDead");
        }

        EditorUtility.SetDirty(ctrl);
        Debug.Log($"[UnitRoleModelsSetupTool] Built VillagerMixamoController: Stand={standClip != null}, Walk={walkClip != null}, Run={runClip != null}, SwordSlash={swordSlashClip != null}, ArcheryShot={archeryShotClip != null}, Death={deathClip != null}");
        return ctrl;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path)?.Replace("\\", "/");
        string name = Path.GetFileName(path);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }
}
#endif
