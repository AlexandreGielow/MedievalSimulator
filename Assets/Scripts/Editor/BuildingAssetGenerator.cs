using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Generates the 6 starter medieval building prefabs (Assets/Prefabs/Buildings/)
/// and their matching BuildingDefinition ScriptableObjects (Assets/Data/Buildings/),
/// then wires BuildingPlacer and BuildBarHUD onto GameManager.
/// </summary>
public static class BuildingAssetGenerator
{
    private const string MaterialFolder = "Assets/Materials/Buildings";
    private const string PrefabFolder = "Assets/Prefabs/Buildings";
    private const string ToolPrefabFolder = "Assets/Prefabs/Tools";
    private const string VillagerPrefabFolder = "Assets/Prefabs/Villagers";
    private const string DataFolder = "Assets/Data/Buildings";

    [MenuItem("Tools/MedievalSimulator/Generate Starter Buildings")]
    public static void GenerateAllStarterBuildings()
    {
        EnsureFolder("Assets/Materials", "Buildings");
        EnsureFolder("Assets/Prefabs", "Buildings");
        EnsureFolder("Assets/Prefabs", "Tools");
        EnsureFolder("Assets/Prefabs", "Villagers");
        EnsureFolder("Assets/Data", "Buildings");

        // Load existing core materials and create distinct building materials.
        Material woodMat = LoadOrCreateUrpMat("Assets/Materials/M_Wood.mat", new Color(0.42f, 0.27f, 0.16f), 0.10f);
        Material stoneMat = LoadOrCreateUrpMat("Assets/Materials/M_Stone.mat", new Color(0.38f, 0.38f, 0.40f), 0.15f);
        Material stoneDarkMat = LoadOrCreateUrpMat("Assets/Materials/M_StoneDark.mat", new Color(0.22f, 0.23f, 0.26f), 0.15f);
        Material toolWoodMat = LoadOrCreateUrpMatMetallic("Assets/Materials/M_ToolWood.mat", new Color(0.44f, 0.28f, 0.14f), 0.0f, 0.2f);
        Material toolIronMat = LoadOrCreateUrpMatMetallic("Assets/Materials/M_ToolIron.mat", new Color(0.38f, 0.41f, 0.45f), 0.85f, 0.45f);

        Material darkTimberMat = LoadOrCreateUrpMat($"{MaterialFolder}/M_DarkTimber.mat", new Color(0.24f, 0.15f, 0.09f), 0.12f);
        Material thatchRoofMat = LoadOrCreateUrpMat($"{MaterialFolder}/M_ThatchRoof.mat", new Color(0.70f, 0.56f, 0.28f), 0.08f);
        Material slateRoofMat = LoadOrCreateUrpMat($"{MaterialFolder}/M_SlateRoof.mat", new Color(0.24f, 0.29f, 0.36f), 0.18f);
        Material canvasTentMat = LoadOrCreateUrpMat($"{MaterialFolder}/M_CanvasTent.mat", new Color(0.82f, 0.77f, 0.65f), 0.08f);
        Material plasterWallMat = LoadOrCreateUrpMat($"{MaterialFolder}/M_PlasterWall.mat", new Color(0.84f, 0.79f, 0.69f), 0.08f);
        Material windowGlowMat = LoadOrCreateUrpMat($"{MaterialFolder}/M_WindowWarm.mat", new Color(0.95f, 0.78f, 0.42f), 0.20f);
        Material bannerRedMat = LoadOrCreateUrpMat($"{MaterialFolder}/M_BannerRed.mat", new Color(0.68f, 0.16f, 0.15f), 0.10f);
        Material targetWhiteMat = LoadOrCreateUrpMat($"{MaterialFolder}/M_TargetWhite.mat", new Color(0.92f, 0.90f, 0.84f), 0.10f);
        Material targetRedMat = LoadOrCreateUrpMat($"{MaterialFolder}/M_TargetRed.mat", new Color(0.78f, 0.18f, 0.16f), 0.10f);

        List<BuildingDefinition> definitions = new List<BuildingDefinition>();

        // 0. House (Housing, 4 Wood, 0 Stone — cozy medieval cottage with HouseBuilding)
        Vector3 houseFootprint = new Vector3(3.6f, 3.4f, 3.4f);
        GameObject housePrefab = SaveBuildingPrefab(
            "House", houseFootprint, false, 0, 3,
            StorageRole.Deposit, null, true, root =>
        {
            // Stone foundation + wattle-and-daub plaster cottage walls
            AddPart(root, "Foundation", PrimitiveType.Cube, new Vector3(0f, 0.18f, 0f), Vector3.zero, new Vector3(3.2f, 0.36f, 2.9f), stoneMat);
            AddPart(root, "CottageBody", PrimitiveType.Cube, new Vector3(0f, 1.15f, 0f), Vector3.zero, new Vector3(2.95f, 1.65f, 2.65f), plasterWallMat);
            // Timber corner framing
            AddPart(root, "BeamFL", PrimitiveType.Cube, new Vector3(-1.46f, 1.15f, 1.31f), Vector3.zero, new Vector3(0.18f, 1.68f, 0.18f), darkTimberMat);
            AddPart(root, "BeamFR", PrimitiveType.Cube, new Vector3(1.46f, 1.15f, 1.31f), Vector3.zero, new Vector3(0.18f, 1.68f, 0.18f), darkTimberMat);
            AddPart(root, "BeamBL", PrimitiveType.Cube, new Vector3(-1.46f, 1.15f, -1.31f), Vector3.zero, new Vector3(0.18f, 1.68f, 0.18f), darkTimberMat);
            AddPart(root, "BeamBR", PrimitiveType.Cube, new Vector3(1.46f, 1.15f, -1.31f), Vector3.zero, new Vector3(0.18f, 1.68f, 0.18f), darkTimberMat);
            // Door + cozy front window
            AddPart(root, "Door", PrimitiveType.Cube, new Vector3(-0.45f, 0.85f, 1.34f), Vector3.zero, new Vector3(0.68f, 1.2f, 0.1f), woodMat);
            AddPart(root, "Window", PrimitiveType.Cube, new Vector3(0.62f, 1.15f, 1.34f), Vector3.zero, new Vector3(0.55f, 0.55f, 0.08f), windowGlowMat);
            // Pitched thatch roof
            AddPart(root, "RoofFront", PrimitiveType.Cube, new Vector3(0f, 2.42f, 0.72f), new Vector3(32f, 0f, 0f), new Vector3(3.4f, 0.18f, 1.95f), thatchRoofMat);
            AddPart(root, "RoofBack", PrimitiveType.Cube, new Vector3(0f, 2.42f, -0.72f), new Vector3(-32f, 0f, 0f), new Vector3(3.4f, 0.18f, 1.95f), thatchRoofMat);
            // Small stone chimney
            AddPart(root, "Chimney", PrimitiveType.Cube, new Vector3(1.05f, 2.65f, -0.55f), Vector3.zero, new Vector3(0.48f, 1.35f, 0.48f), stoneDarkMat);
        });
        definitions.Add(CreateOrUpdateDefinition("House", "House", BuildingCategory.Housing, 4, 0, houseFootprint, housePrefab, false, 0, 3));

        // 1. Woodcutter (Economy, 4 Wood, 0 Stone, has Inventory - ProducerBuffer for Wood)
        Vector3 woodcutterFootprint = new Vector3(3.4f, 2.6f, 3.0f);
        GameObject woodcutterPrefab = SaveBuildingPrefab(
            "Woodcutter", woodcutterFootprint, true, 25, 3,
            StorageRole.ProducerBuffer, new ResourceType[] { ResourceType.Wood }, false, root =>
        {
            // Small timber shed
            AddPart(root, "ShedFloor", PrimitiveType.Cube, new Vector3(-0.35f, 0.1f, 0f), Vector3.zero, new Vector3(2.2f, 0.2f, 2.4f), darkTimberMat);
            AddPart(root, "BackWall", PrimitiveType.Cube, new Vector3(-1.35f, 1.0f, 0f), Vector3.zero, new Vector3(0.18f, 1.8f, 2.2f), woodMat);
            AddPart(root, "PostFL", PrimitiveType.Cube, new Vector3(0.65f, 1.0f, -1.0f), Vector3.zero, new Vector3(0.16f, 1.8f, 0.16f), darkTimberMat);
            AddPart(root, "PostFR", PrimitiveType.Cube, new Vector3(0.65f, 1.0f, 1.0f), Vector3.zero, new Vector3(0.16f, 1.8f, 0.16f), darkTimberMat);
            AddPart(root, "SlantedRoof", PrimitiveType.Cube, new Vector3(-0.35f, 2.05f, 0f), new Vector3(0f, 0f, -12f), new Vector3(2.6f, 0.18f, 2.65f), thatchRoofMat);

            // Chopping block + stacked mini-logs outside shed
            AddPart(root, "ChoppingBlock", PrimitiveType.Cylinder, new Vector3(1.15f, 0.35f, 0.55f), Vector3.zero, new Vector3(0.55f, 0.35f, 0.55f), woodMat);
            AddPart(root, "LogStackA", PrimitiveType.Cylinder, new Vector3(1.1f, 0.18f, -0.55f), new Vector3(90f, 0f, 0f), new Vector3(0.24f, 0.55f, 0.24f), darkTimberMat);
            AddPart(root, "LogStackB", PrimitiveType.Cylinder, new Vector3(1.36f, 0.18f, -0.55f), new Vector3(90f, 0f, 0f), new Vector3(0.24f, 0.55f, 0.24f), darkTimberMat);
            AddPart(root, "LogStackTop", PrimitiveType.Cylinder, new Vector3(1.23f, 0.38f, -0.55f), new Vector3(90f, 0f, 0f), new Vector3(0.24f, 0.55f, 0.24f), woodMat);
        });
        definitions.Add(CreateOrUpdateDefinition("Woodcutter", "Woodcutter", BuildingCategory.Economy, 4, 0, woodcutterFootprint, woodcutterPrefab, true, 25, 3));

        // 2. Stone Camp (Economy, 5 Wood, 0 Stone, has Inventory - ProducerBuffer for Stone)
        Vector3 stoneCampFootprint = new Vector3(3.6f, 2.4f, 3.2f);
        GameObject stoneCampPrefab = SaveBuildingPrefab(
            "StoneCamp", stoneCampFootprint, true, 25, 3,
            StorageRole.ProducerBuffer, new ResourceType[] { ResourceType.Stone }, false, root =>
        {
            // Low stone retaining walls
            AddPart(root, "StoneWallBack", PrimitiveType.Cube, new Vector3(0f, 0.45f, -1.25f), Vector3.zero, new Vector3(3.2f, 0.9f, 0.35f), stoneMat);
            AddPart(root, "StoneWallLeft", PrimitiveType.Cube, new Vector3(-1.45f, 0.4f, -0.1f), Vector3.zero, new Vector3(0.35f, 0.8f, 2.1f), stoneMat);
            // Sloped canvas tent canopy
            AddPart(root, "TentPoleL", PrimitiveType.Cylinder, new Vector3(-1.1f, 1.0f, 0.85f), Vector3.zero, new Vector3(0.12f, 1.0f, 0.12f), darkTimberMat);
            AddPart(root, "TentPoleR", PrimitiveType.Cylinder, new Vector3(0.55f, 1.0f, 0.85f), Vector3.zero, new Vector3(0.12f, 1.0f, 0.12f), darkTimberMat);
            AddPart(root, "TentCanopy", PrimitiveType.Cube, new Vector3(-0.3f, 1.75f, -0.15f), new Vector3(14f, 0f, 0f), new Vector3(2.3f, 0.12f, 2.3f), canvasTentMat);
            // Quarry rock pile
            AddPart(root, "Rock1", PrimitiveType.Sphere, new Vector3(1.1f, 0.35f, 0.35f), Vector3.zero, new Vector3(0.95f, 0.65f, 0.85f), stoneDarkMat);
            AddPart(root, "Rock2", PrimitiveType.Cube, new Vector3(0.8f, 0.28f, -0.45f), new Vector3(8f, 25f, 5f), new Vector3(0.75f, 0.55f, 0.7f), stoneMat);
            AddPart(root, "Rock3", PrimitiveType.Sphere, new Vector3(1.25f, 0.68f, 0.1f), Vector3.zero, new Vector3(0.6f, 0.48f, 0.58f), stoneMat);
        });
        definitions.Add(CreateOrUpdateDefinition("StoneCamp", "Stone Camp", BuildingCategory.Economy, 5, 0, stoneCampFootprint, stoneCampPrefab, true, 25, 3));

        // 3. Granary (Storage, 6 Wood, 0 Stone, has Inventory - Deposit for Food)
        Vector3 granaryFootprint = new Vector3(3.4f, 4.2f, 3.4f);
        GameObject granaryPrefab = SaveBuildingPrefab(
            "Granary", granaryFootprint, true, 40, 3,
            StorageRole.Deposit, new ResourceType[] { ResourceType.Food }, false, root =>
        {
            // Raised timber stilts & deck
            AddPart(root, "StiltFL", PrimitiveType.Cube, new Vector3(-1.05f, 0.4f, -1.05f), Vector3.zero, new Vector3(0.24f, 0.8f, 0.24f), darkTimberMat);
            AddPart(root, "StiltFR", PrimitiveType.Cube, new Vector3(1.05f, 0.4f, -1.05f), Vector3.zero, new Vector3(0.24f, 0.8f, 0.24f), darkTimberMat);
            AddPart(root, "StiltBL", PrimitiveType.Cube, new Vector3(-1.05f, 0.4f, 1.05f), Vector3.zero, new Vector3(0.24f, 0.8f, 0.24f), darkTimberMat);
            AddPart(root, "StiltBR", PrimitiveType.Cube, new Vector3(1.05f, 0.4f, 1.05f), Vector3.zero, new Vector3(0.24f, 0.8f, 0.24f), darkTimberMat);
            AddPart(root, "Deck", PrimitiveType.Cube, new Vector3(0f, 0.85f, 0f), Vector3.zero, new Vector3(2.8f, 0.18f, 2.8f), darkTimberMat);
            // Tall wooden barn/silo body
            AddPart(root, "SiloBody", PrimitiveType.Cube, new Vector3(0f, 2.05f, 0f), Vector3.zero, new Vector3(2.35f, 2.25f, 2.35f), woodMat);
            AddPart(root, "TimberBand", PrimitiveType.Cube, new Vector3(0f, 2.05f, 0f), Vector3.zero, new Vector3(2.44f, 0.18f, 2.44f), darkTimberMat);
            // Peaked thatch roof (two pitched panels + ridge)
            AddPart(root, "RoofL", PrimitiveType.Cube, new Vector3(-0.68f, 3.55f, 0f), new Vector3(0f, 0f, 34f), new Vector3(1.85f, 0.18f, 2.75f), thatchRoofMat);
            AddPart(root, "RoofR", PrimitiveType.Cube, new Vector3(0.68f, 3.55f, 0f), new Vector3(0f, 0f, -34f), new Vector3(1.85f, 0.18f, 2.75f), thatchRoofMat);
        });
        definitions.Add(CreateOrUpdateDefinition("Granary", "Granary", BuildingCategory.Storage, 6, 0, granaryFootprint, granaryPrefab, true, 40, 3));

        // 4. Stable (Military, 8 Wood, 0 Stone)
        Vector3 stableFootprint = new Vector3(5.0f, 2.8f, 3.8f);
        GameObject stablePrefab = SaveBuildingPrefab(
            "Stable", stableFootprint, false, 0, 3,
            StorageRole.Deposit, null, false, root =>
        {
            // Open-sided wooden shelter along the back half
            AddPart(root, "ShelterBackWall", PrimitiveType.Cube, new Vector3(0f, 1.05f, -1.55f), Vector3.zero, new Vector3(4.5f, 2.1f, 0.2f), woodMat);
            AddPart(root, "ShelterPostL", PrimitiveType.Cube, new Vector3(-2.15f, 1.05f, 0.1f), Vector3.zero, new Vector3(0.2f, 2.1f, 0.2f), darkTimberMat);
            AddPart(root, "ShelterPostM", PrimitiveType.Cube, new Vector3(0f, 1.05f, 0.1f), Vector3.zero, new Vector3(0.2f, 2.1f, 0.2f), darkTimberMat);
            AddPart(root, "ShelterPostR", PrimitiveType.Cube, new Vector3(2.15f, 1.05f, 0.1f), Vector3.zero, new Vector3(0.2f, 2.1f, 0.2f), darkTimberMat);
            AddPart(root, "ShelterRoof", PrimitiveType.Cube, new Vector3(0f, 2.25f, -0.72f), new Vector3(10f, 0f, 0f), new Vector3(4.85f, 0.2f, 2.25f), thatchRoofMat);

            // Fenced paddock posts & rails in front
            AddPart(root, "FencePostFL", PrimitiveType.Cube, new Vector3(-2.2f, 0.55f, 1.65f), Vector3.zero, new Vector3(0.16f, 1.1f, 0.16f), darkTimberMat);
            AddPart(root, "FencePostFR", PrimitiveType.Cube, new Vector3(2.2f, 0.55f, 1.65f), Vector3.zero, new Vector3(0.16f, 1.1f, 0.16f), darkTimberMat);
            AddPart(root, "FenceRailL", PrimitiveType.Cube, new Vector3(-2.2f, 0.72f, 0.85f), Vector3.zero, new Vector3(0.1f, 0.14f, 1.6f), woodMat);
            AddPart(root, "FenceRailR", PrimitiveType.Cube, new Vector3(2.2f, 0.72f, 0.85f), Vector3.zero, new Vector3(0.1f, 0.14f, 1.6f), woodMat);
            AddPart(root, "FenceRailFrontL", PrimitiveType.Cube, new Vector3(-1.25f, 0.72f, 1.65f), Vector3.zero, new Vector3(1.9f, 0.14f, 0.1f), woodMat);
            AddPart(root, "FenceRailFrontR", PrimitiveType.Cube, new Vector3(1.25f, 0.72f, 1.65f), Vector3.zero, new Vector3(1.9f, 0.14f, 0.1f), woodMat);

            AttachMilitaryTraining(root, SkillType.Riding, ToolType.None, new Vector3[]
            {
                new Vector3(-1.5f, 0f, 2.55f),
                new Vector3(0.0f, 0f, 2.55f),
                new Vector3(1.5f, 0f, 2.55f),
                new Vector3(-1.5f, 0f, 3.45f),
                new Vector3(0.0f, 0f, 3.45f),
                new Vector3(1.5f, 0f, 3.45f)
            }, Vector3.back);
        });
        definitions.Add(CreateOrUpdateDefinition("Stable", "Stable", BuildingCategory.Military, 8, 0, stableFootprint, stablePrefab, false, 0, 3));

        // 5. Barracks (Military, 10 Wood, 0 Stone)
        Vector3 barracksFootprint = new Vector3(5.2f, 3.8f, 3.8f);
        GameObject barracksPrefab = SaveBuildingPrefab(
            "Barracks", barracksFootprint, false, 0, 3,
            StorageRole.Deposit, null, false, root =>
        {
            // Sturdy stone foundation + dark-wood hall
            AddPart(root, "Foundation", PrimitiveType.Cube, new Vector3(0f, 0.2f, 0f), Vector3.zero, new Vector3(4.8f, 0.4f, 3.3f), stoneMat);
            AddPart(root, "HallBody", PrimitiveType.Cube, new Vector3(0f, 1.35f, 0f), Vector3.zero, new Vector3(4.5f, 1.95f, 3.0f), darkTimberMat);
            AddPart(root, "DoorFrame", PrimitiveType.Cube, new Vector3(0f, 0.95f, 1.52f), Vector3.zero, new Vector3(1.05f, 1.5f, 0.14f), woodMat);
            // Pitched slate roof
            AddPart(root, "RoofFront", PrimitiveType.Cube, new Vector3(0f, 2.85f, 0.85f), new Vector3(32f, 0f, 0f), new Vector3(4.9f, 0.2f, 2.2f), slateRoofMat);
            AddPart(root, "RoofBack", PrimitiveType.Cube, new Vector3(0f, 2.85f, -0.85f), new Vector3(-32f, 0f, 0f), new Vector3(4.9f, 0.2f, 2.2f), slateRoofMat);
            // Banner pole & crimson banner
            AddPart(root, "BannerPole", PrimitiveType.Cylinder, new Vector3(2.25f, 2.15f, 1.45f), Vector3.zero, new Vector3(0.1f, 2.15f, 0.1f), woodMat);
            AddPart(root, "BannerFlag", PrimitiveType.Cube, new Vector3(2.25f, 3.45f, 1.85f), Vector3.zero, new Vector3(0.06f, 1.1f, 0.72f), bannerRedMat);

            AttachMilitaryTraining(root, SkillType.Combat, ToolType.Sword, new Vector3[]
            {
                new Vector3(-1.4f, 0f, 2.65f),
                new Vector3(1.4f, 0f, 2.65f),
                new Vector3(0.0f, 0f, 2.85f),
                new Vector3(-1.4f, 0f, 3.65f),
                new Vector3(1.4f, 0f, 3.65f),
                new Vector3(0.0f, 0f, 3.85f)
            }, Vector3.back);
        });
        definitions.Add(CreateOrUpdateDefinition("Barracks", "Barracks", BuildingCategory.Military, 10, 0, barracksFootprint, barracksPrefab, false, 0, 3));

        // 6. Archery Range (Military, 7 Wood, 0 Stone)
        Vector3 archeryFootprint = new Vector3(4.8f, 2.8f, 4.2f);
        GameObject archeryPrefab = SaveBuildingPrefab(
            "ArcheryRange", archeryFootprint, false, 0, 3,
            StorageRole.Deposit, null, false, root =>
        {
            // Wooden shooting awning at Z = -1.3
            AddPart(root, "AwningPostL", PrimitiveType.Cube, new Vector3(-1.85f, 1.05f, -1.6f), Vector3.zero, new Vector3(0.18f, 2.1f, 0.18f), darkTimberMat);
            AddPart(root, "AwningPostR", PrimitiveType.Cube, new Vector3(1.85f, 1.05f, -1.6f), Vector3.zero, new Vector3(0.18f, 2.1f, 0.18f), darkTimberMat);
            AddPart(root, "AwningPostFL", PrimitiveType.Cube, new Vector3(-1.85f, 0.95f, -0.45f), Vector3.zero, new Vector3(0.16f, 1.9f, 0.16f), darkTimberMat);
            AddPart(root, "AwningPostFR", PrimitiveType.Cube, new Vector3(1.85f, 0.95f, -0.45f), Vector3.zero, new Vector3(0.16f, 1.9f, 0.16f), darkTimberMat);
            AddPart(root, "AwningRoof", PrimitiveType.Cube, new Vector3(0f, 2.1f, -1.05f), new Vector3(-10f, 0f, 0f), new Vector3(4.2f, 0.16f, 1.65f), canvasTentMat);
            AddPart(root, "ShootingBench", PrimitiveType.Cube, new Vector3(0f, 0.45f, -0.55f), Vector3.zero, new Vector3(3.6f, 0.14f, 0.36f), woodMat);

            // Two circular target stands at Z = +1.55
            BuildTargetStand(root, "TargetA", new Vector3(-1.05f, 0f, 1.55f), woodMat, targetWhiteMat, targetRedMat);
            BuildTargetStand(root, "TargetB", new Vector3(1.05f, 0f, 1.55f), woodMat, targetWhiteMat, targetRedMat);

            AttachMilitaryTraining(root, SkillType.Archery, ToolType.Bow, new Vector3[]
            {
                new Vector3(-1.1f, 0f, -2.75f),
                new Vector3(1.1f, 0f, -2.75f),
                new Vector3(0.0f, 0f, -2.75f),
                new Vector3(-1.1f, 0f, -3.65f),
                new Vector3(1.1f, 0f, -3.65f),
                new Vector3(0.0f, 0f, -3.65f)
            }, Vector3.forward);
        });
        definitions.Add(CreateOrUpdateDefinition("ArcheryRange", "Archery Range", BuildingCategory.Military, 7, 0, archeryFootprint, archeryPrefab, false, 0, 3));

        // 7. Palisade Wall (Defense, 2 Wood, 0 Stone)
        Vector3 palisadeFootprint = new Vector3(4.0f, 2.5f, 0.8f);
        GameObject palisadePrefab = SaveBuildingPrefab(
            "PalisadeWall", palisadeFootprint, false, 0, 3,
            StorageRole.Deposit, null, false, root =>
        {
            // Row of 6 sharpened vertical timber logs
            float[] logXs = { -1.65f, -0.99f, -0.33f, 0.33f, 0.99f, 1.65f };
            float[] logHeights = { 2.25f, 2.40f, 2.30f, 2.42f, 2.28f, 2.36f };
            for (int i = 0; i < logXs.Length; i++)
            {
                float h = logHeights[i];
                AddPart(root, $"Log_{i + 1}", PrimitiveType.Cylinder, new Vector3(logXs[i], h * 0.45f, 0f), Vector3.zero, new Vector3(0.44f, h * 0.45f, 0.44f), toolWoodMat);
                // Tapered sharpened stake tip
                AddPart(root, $"Tip_{i + 1}", PrimitiveType.Cylinder, new Vector3(logXs[i], h * 0.94f, 0f), Vector3.zero, new Vector3(0.22f, 0.16f, 0.22f), woodMat);
                AddPart(root, $"Point_{i + 1}", PrimitiveType.Cube, new Vector3(logXs[i], h * 1.03f, 0f), new Vector3(0f, 45f, 45f), new Vector3(0.14f, 0.14f, 0.14f), woodMat);
            }

            // Sturdy horizontal cross-beams binding the logs
            AddPart(root, "CrossBeamLower", PrimitiveType.Cube, new Vector3(0f, 0.65f, 0.22f), Vector3.zero, new Vector3(3.95f, 0.22f, 0.16f), darkTimberMat);
            AddPart(root, "CrossBeamUpper", PrimitiveType.Cube, new Vector3(0f, 1.55f, 0.22f), Vector3.zero, new Vector3(3.95f, 0.22f, 0.16f), darkTimberMat);
            AddPart(root, "CrossBeamBack", PrimitiveType.Cube, new Vector3(0f, 1.10f, -0.22f), Vector3.zero, new Vector3(3.95f, 0.20f, 0.14f), darkTimberMat);

            AttachDefenseComponent(root, DefenseType.Wall, 0, null, null, null);
        });
        definitions.Add(CreateOrUpdateDefinition("PalisadeWall", "Palisade", BuildingCategory.Defense, 2, 0, palisadeFootprint, palisadePrefab, false, 0, 3));

        // 8. Wooden Gate (Defense, 4 Wood, 0 Stone — hinged double doors + NavMesh carving toggle)
        Vector3 gateFootprint = new Vector3(4.0f, 3.0f, 1.0f);
        GameObject gatePrefab = SaveBuildingPrefab(
            "WoodenGate", gateFootprint, false, 0, 3,
            StorageRole.Deposit, null, false, root =>
        {
            // Flanking stone plinths & sturdy timber gateposts (with permanent carving obstacles on posts)
            AddPart(root, "PlinthL", PrimitiveType.Cube, new Vector3(-1.65f, 0.22f, 0f), Vector3.zero, new Vector3(0.75f, 0.44f, 0.92f), stoneMat);
            AddPart(root, "PlinthR", PrimitiveType.Cube, new Vector3(1.65f, 0.22f, 0f), Vector3.zero, new Vector3(0.75f, 0.44f, 0.92f), stoneMat);

            GameObject postL = AddPartAndReturn(root, "PostLeft", PrimitiveType.Cube, new Vector3(-1.65f, 1.50f, 0f), Vector3.zero, new Vector3(0.55f, 2.85f, 0.72f), darkTimberMat);
            NavMeshObstacle postLObs = postL.AddComponent<NavMeshObstacle>();
            postLObs.shape = NavMeshObstacleShape.Box;
            postLObs.size = Vector3.one;
            postLObs.carving = true;

            GameObject postR = AddPartAndReturn(root, "PostRight", PrimitiveType.Cube, new Vector3(1.65f, 1.50f, 0f), Vector3.zero, new Vector3(0.55f, 2.85f, 0.72f), darkTimberMat);
            NavMeshObstacle postRObs = postR.AddComponent<NavMeshObstacle>();
            postRObs.shape = NavMeshObstacleShape.Box;
            postRObs.size = Vector3.one;
            postRObs.carving = true;

            // Top overhead walkway beam & crenelated timber parapet
            AddPart(root, "WalkwayBeam", PrimitiveType.Cube, new Vector3(0f, 2.68f, 0f), Vector3.zero, new Vector3(4.15f, 0.28f, 0.95f), darkTimberMat);
            AddPart(root, "ParapetFront", PrimitiveType.Cube, new Vector3(0f, 3.02f, 0.40f), Vector3.zero, new Vector3(4.05f, 0.42f, 0.12f), woodMat);
            AddPart(root, "ParapetBack", PrimitiveType.Cube, new Vector3(0f, 2.98f, -0.40f), Vector3.zero, new Vector3(4.05f, 0.34f, 0.12f), woodMat);

            // Hinged GateLeft pivot at left inner edge (-1.34, 0, 0)
            GameObject gateLeftPivot = new GameObject("GateLeft");
            gateLeftPivot.transform.SetParent(root.transform, false);
            gateLeftPivot.transform.localPosition = new Vector3(-1.34f, 0f, 0f);
            AddPart(gateLeftPivot, "DoorPanelL", PrimitiveType.Cube, new Vector3(0.65f, 1.18f, 0f), Vector3.zero, new Vector3(1.30f, 2.30f, 0.16f), toolWoodMat);
            AddPart(gateLeftPivot, "BraceTopL", PrimitiveType.Cube, new Vector3(0.65f, 1.75f, 0.09f), Vector3.zero, new Vector3(1.24f, 0.16f, 0.06f), darkTimberMat);
            AddPart(gateLeftPivot, "BraceBotL", PrimitiveType.Cube, new Vector3(0.65f, 0.58f, 0.09f), Vector3.zero, new Vector3(1.24f, 0.16f, 0.06f), darkTimberMat);
            AddPart(gateLeftPivot, "IronHingeL", PrimitiveType.Cube, new Vector3(0.28f, 1.75f, 0.12f), Vector3.zero, new Vector3(0.55f, 0.09f, 0.04f), toolIronMat);
            AddPart(gateLeftPivot, "IronHingeLowL", PrimitiveType.Cube, new Vector3(0.28f, 0.58f, 0.12f), Vector3.zero, new Vector3(0.55f, 0.09f, 0.04f), toolIronMat);

            // Hinged GateRight pivot at right inner edge (+1.34, 0, 0)
            GameObject gateRightPivot = new GameObject("GateRight");
            gateRightPivot.transform.SetParent(root.transform, false);
            gateRightPivot.transform.localPosition = new Vector3(1.34f, 0f, 0f);
            AddPart(gateRightPivot, "DoorPanelR", PrimitiveType.Cube, new Vector3(-0.65f, 1.18f, 0f), Vector3.zero, new Vector3(1.30f, 2.30f, 0.16f), toolWoodMat);
            AddPart(gateRightPivot, "BraceTopR", PrimitiveType.Cube, new Vector3(-0.65f, 1.75f, 0.09f), Vector3.zero, new Vector3(1.24f, 0.16f, 0.06f), darkTimberMat);
            AddPart(gateRightPivot, "BraceBotR", PrimitiveType.Cube, new Vector3(-0.65f, 0.58f, 0.09f), Vector3.zero, new Vector3(1.24f, 0.16f, 0.06f), darkTimberMat);
            AddPart(gateRightPivot, "IronHingeR", PrimitiveType.Cube, new Vector3(-0.28f, 1.75f, 0.12f), Vector3.zero, new Vector3(0.55f, 0.09f, 0.04f), toolIronMat);
            AddPart(gateRightPivot, "IronHingeLowR", PrimitiveType.Cube, new Vector3(-0.28f, 0.58f, 0.12f), Vector3.zero, new Vector3(0.55f, 0.09f, 0.04f), toolIronMat);

            AttachDefenseComponent(root, DefenseType.Gate, 0, gateLeftPivot.transform, gateRightPivot.transform, null);
        });
        definitions.Add(CreateOrUpdateDefinition("WoodenGate", "Gate", BuildingCategory.Defense, 4, 0, gateFootprint, gatePrefab, false, 0, 3));

        // 9. Watchtower (Defense, 6 Wood, 2 Stone — raised platform, roof, railings, GarrisonAnchor)
        Vector3 towerFootprint = new Vector3(3.2f, 5.8f, 3.2f);
        GameObject towerPrefab = SaveBuildingPrefab(
            "Watchtower", towerFootprint, false, 0, 3,
            StorageRole.Deposit, null, false, root =>
        {
            // Stone plinth foundation
            AddPart(root, "StoneBase", PrimitiveType.Cube, new Vector3(0f, 0.25f, 0f), Vector3.zero, new Vector3(2.85f, 0.50f, 2.85f), stoneMat);

            // 4 sturdy timber legs up to platform height
            float legOff = 1.05f;
            AddPart(root, "LegFL", PrimitiveType.Cube, new Vector3(-legOff, 1.75f, legOff), Vector3.zero, new Vector3(0.28f, 3.1f, 0.28f), darkTimberMat);
            AddPart(root, "LegFR", PrimitiveType.Cube, new Vector3(legOff, 1.75f, legOff), Vector3.zero, new Vector3(0.28f, 3.1f, 0.28f), darkTimberMat);
            AddPart(root, "LegBL", PrimitiveType.Cube, new Vector3(-legOff, 1.75f, -legOff), Vector3.zero, new Vector3(0.28f, 3.1f, 0.28f), darkTimberMat);
            AddPart(root, "LegBR", PrimitiveType.Cube, new Vector3(legOff, 1.75f, -legOff), Vector3.zero, new Vector3(0.28f, 3.1f, 0.28f), darkTimberMat);

            // Cross-bracing mid beams
            AddPart(root, "CrossF", PrimitiveType.Cube, new Vector3(0f, 1.65f, legOff), new Vector3(0f, 0f, 26f), new Vector3(2.25f, 0.14f, 0.14f), woodMat);
            AddPart(root, "CrossB", PrimitiveType.Cube, new Vector3(0f, 1.65f, -legOff), new Vector3(0f, 0f, -26f), new Vector3(2.25f, 0.14f, 0.14f), woodMat);
            AddPart(root, "CrossL", PrimitiveType.Cube, new Vector3(-legOff, 1.65f, 0f), new Vector3(26f, 0f, 0f), new Vector3(0.14f, 0.14f, 2.25f), woodMat);
            AddPart(root, "CrossR", PrimitiveType.Cube, new Vector3(legOff, 1.65f, 0f), new Vector3(-26f, 0f, 0f), new Vector3(0.14f, 0.14f, 2.25f), woodMat);

            // Raised wooden watch platform
            AddPart(root, "PlatformDeck", PrimitiveType.Cube, new Vector3(0f, 3.25f, 0f), Vector3.zero, new Vector3(2.95f, 0.24f, 2.95f), toolWoodMat);

            // Perimeter wooden railings (battlements)
            AddPart(root, "RailFront", PrimitiveType.Cube, new Vector3(0f, 3.72f, 1.38f), Vector3.zero, new Vector3(2.95f, 0.72f, 0.14f), woodMat);
            AddPart(root, "RailBack", PrimitiveType.Cube, new Vector3(0f, 3.72f, -1.38f), Vector3.zero, new Vector3(2.95f, 0.72f, 0.14f), woodMat);
            AddPart(root, "RailLeft", PrimitiveType.Cube, new Vector3(-1.38f, 3.72f, 0f), Vector3.zero, new Vector3(0.14f, 0.72f, 2.95f), woodMat);
            AddPart(root, "RailRight", PrimitiveType.Cube, new Vector3(1.38f, 3.72f, 0f), Vector3.zero, new Vector3(0.14f, 0.72f, 2.95f), woodMat);

            // 4 roof corner posts + pitched roof
            AddPart(root, "RoofPostFL", PrimitiveType.Cube, new Vector3(-1.22f, 4.25f, 1.22f), Vector3.zero, new Vector3(0.16f, 1.8f, 0.16f), darkTimberMat);
            AddPart(root, "RoofPostFR", PrimitiveType.Cube, new Vector3(1.22f, 4.25f, 1.22f), Vector3.zero, new Vector3(0.16f, 1.8f, 0.16f), darkTimberMat);
            AddPart(root, "RoofPostBL", PrimitiveType.Cube, new Vector3(-1.22f, 4.25f, -1.22f), Vector3.zero, new Vector3(0.16f, 1.8f, 0.16f), darkTimberMat);
            AddPart(root, "RoofPostBR", PrimitiveType.Cube, new Vector3(1.22f, 4.25f, -1.22f), Vector3.zero, new Vector3(0.16f, 1.8f, 0.16f), darkTimberMat);

            AddPart(root, "RoofFront", PrimitiveType.Cube, new Vector3(0f, 5.42f, 0.76f), new Vector3(32f, 0f, 0f), new Vector3(3.35f, 0.18f, 1.98f), slateRoofMat);
            AddPart(root, "RoofBack", PrimitiveType.Cube, new Vector3(0f, 5.42f, -0.76f), new Vector3(-32f, 0f, 0f), new Vector3(3.35f, 0.18f, 1.98f), slateRoofMat);

            // Simple wooden ladder along front side
            AddPart(root, "LadderRailL", PrimitiveType.Cube, new Vector3(-0.24f, 1.72f, 1.48f), new Vector3(-6f, 0f, 0f), new Vector3(0.08f, 3.25f, 0.08f), darkTimberMat);
            AddPart(root, "LadderRailR", PrimitiveType.Cube, new Vector3(0.24f, 1.72f, 1.48f), new Vector3(-6f, 0f, 0f), new Vector3(0.08f, 3.25f, 0.08f), darkTimberMat);
            for (int r = 0; r < 6; r++)
            {
                AddPart(root, $"LadderRung_{r + 1}", PrimitiveType.Cube, new Vector3(0f, 0.65f + r * 0.45f, 1.48f), Vector3.zero, new Vector3(0.52f, 0.06f, 0.06f), woodMat);
            }

            // GarrisonAnchor on top of the platform for future garrisoned archers/guards
            GameObject garrisonAnchor = new GameObject("GarrisonAnchor");
            garrisonAnchor.transform.SetParent(root.transform, false);
            garrisonAnchor.transform.localPosition = new Vector3(0f, 3.38f, 0f);

            AttachDefenseComponent(root, DefenseType.Tower, 2, null, null, garrisonAnchor.transform);
        });
        definitions.Add(CreateOrUpdateDefinition("Watchtower", "Watchtower", BuildingCategory.Defense, 6, 2, towerFootprint, towerPrefab, false, 0, 3));

        // Generate modular tool & weapon prefabs, reusable Villager.prefab, and wire scene villagers.
        GenerateToolPrefabs(out GameObject axePrefab, out GameObject pickaxePrefab, out GameObject swordPrefab, out GameObject bowPrefab);
        GameObject villagerPrefab = SaveVillagerPrefab(axePrefab, pickaxePrefab, swordPrefab, bowPrefab);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // Wire BuildingPlacer, BuildBarHUD, SaveGameManager, TimeManager, ImmigrationManager, and scene villager tools.
        WireGameManagerBuildTools(definitions, villagerPrefab);
        WireSceneVillagerTools(axePrefab, pickaxePrefab, swordPrefab, bowPrefab);

        Debug.Log($"[MedievalSimulator] Generated {definitions.Count} buildings (with MilitaryTrainingBuilding on Barracks/ArcheryRange/Stable), 4 tool/weapon prefabs, Villager.prefab, and wired VillagerToolController on all villagers.");
    }

    private static void BuildTargetStand(GameObject root, string prefix, Vector3 pos, Material woodMat, Material whiteMat, Material redMat)
    {
        AddPart(root, $"{prefix}_Stand", PrimitiveType.Cube, pos + new Vector3(0f, 0.65f, 0.1f), new Vector3(-12f, 0f, 0f), new Vector3(0.14f, 1.35f, 0.14f), woodMat);
        AddPart(root, $"{prefix}_Outer", PrimitiveType.Cylinder, pos + new Vector3(0f, 1.1f, 0f), new Vector3(90f, 0f, 0f), new Vector3(1.05f, 0.08f, 1.05f), whiteMat);
        AddPart(root, $"{prefix}_Ring", PrimitiveType.Cylinder, pos + new Vector3(0f, 1.1f, -0.02f), new Vector3(90f, 0f, 0f), new Vector3(0.62f, 0.085f, 0.62f), redMat);
        AddPart(root, $"{prefix}_Bullseye", PrimitiveType.Cylinder, pos + new Vector3(0f, 1.1f, -0.04f), new Vector3(90f, 0f, 0f), new Vector3(0.24f, 0.09f, 0.24f), whiteMat);
    }

    private static GameObject SaveBuildingPrefab(
        string assetName,
        Vector3 footprintSize,
        bool hasInventory,
        int baseStorageCapacity,
        int maxLevel,
        StorageRole storageRole,
        ResourceType[] acceptedResources,
        bool isHouse,
        System.Action<GameObject> buildVisuals)
    {
        GameObject root = new GameObject(assetName);
        try
        {
            buildVisuals(root);

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, footprintSize.y * 0.5f, 0f);
            col.size = footprintSize;

            NavMeshObstacle obs = root.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Box;
            obs.center = new Vector3(0f, footprintSize.y * 0.5f, 0f);
            obs.size = footprintSize;
            obs.carving = true;

            EntityLevel lvl = root.GetComponent<EntityLevel>();
            if (lvl == null)
            {
                lvl = root.AddComponent<EntityLevel>();
            }
            lvl.level = 1;
            lvl.maxLevel = maxLevel;

            MilitaryTrainingBuilding training = root.GetComponent<MilitaryTrainingBuilding>();
            if (training != null)
            {
                training.entityLevel = lvl;
            }

            DefensiveStructure defense = root.GetComponent<DefensiveStructure>();
            if (defense != null)
            {
                defense.entityLevel = lvl;
                if (defense.defenseType == DefenseType.Gate)
                {
                    // Narrow the toggleable root obstacle to just the doorway between the two permanent gateposts.
                    obs.size = new Vector3(2.58f, footprintSize.y, footprintSize.z);
                    defense.gateObstacle = obs;
                }
            }

            Inventory inv = null;
            if (hasInventory)
            {
                inv = root.AddComponent<Inventory>();
                inv.maxCapacity = baseStorageCapacity;

                StorageNode node = root.AddComponent<StorageNode>();
                node.role = storageRole;
                node.acceptedResources = acceptedResources != null
                    ? acceptedResources
                    : new ResourceType[] { ResourceType.Wood };
                node.inventory = inv;
            }

            if (isHouse)
            {
                HouseBuilding house = root.AddComponent<HouseBuilding>();
                house.entityLevel = lvl;
                house.maxResidents = 1;

                // Subtle warm doorway/window Point Light that turns on automatically at night.
                GameObject lightGo = new GameObject("HouseWindowLight");
                lightGo.transform.SetParent(root.transform, false);
                lightGo.transform.localPosition = new Vector3(0.45f, 1.25f, 1.85f);

                Light winLight = lightGo.AddComponent<Light>();
                winLight.type = LightType.Point;
                winLight.color = new Color(1.0f, 0.70f, 0.34f, 1f);
                winLight.intensity = 0f;
                winLight.range = 6.5f;
                winLight.shadows = LightShadows.None;
                winLight.enabled = false;

                NightLightController nlc = root.AddComponent<NightLightController>();
                nlc.targetLight = winLight;
                nlc.dayIntensity = 0f;
                nlc.nightIntensity = 3.2f;
                nlc.dayRange = 0f;
                nlc.nightRange = 6.5f;
                nlc.flickerAmplitude = 0.06f;
                nlc.flickerSpeed = 3.8f;
            }

            SaveableEntity saveable = root.AddComponent<SaveableEntity>();
            saveable.EnsureId();

            LandmarkInfo landmark = root.AddComponent<LandmarkInfo>();
            landmark.displayName = assetName;
            landmark.entityLevel = lvl;
            landmark.landmarkInventory = inv;
            if (hasInventory)
            {
                landmark.storageCapacityPerLevel = new int[]
                {
                    baseStorageCapacity,
                    baseStorageCapacity * 2,
                    baseStorageCapacity * 3
                };
            }

            string prefabPath = $"{PrefabFolder}/{assetName}.prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            return prefab;
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static GameObject AddPartAndReturn(
        GameObject parent,
        string name,
        PrimitiveType primitive,
        Vector3 localPos,
        Vector3 localEuler,
        Vector3 localScale,
        Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(primitive);
        part.name = name;
        part.transform.SetParent(parent.transform, false);
        part.transform.localPosition = localPos;
        part.transform.localEulerAngles = localEuler;
        part.transform.localScale = localScale;

        // Remove child primitive collider so the root BoxCollider is the single clean collider.
        Collider col = part.GetComponent<Collider>();
        if (col != null)
        {
            Object.DestroyImmediate(col);
        }

        Renderer rend = part.GetComponent<Renderer>();
        if (rend != null && mat != null)
        {
            rend.sharedMaterial = mat;
        }

        return part;
    }

    private static void AddPart(
        GameObject parent,
        string name,
        PrimitiveType primitive,
        Vector3 localPos,
        Vector3 localEuler,
        Vector3 localScale,
        Material mat)
    {
        AddPartAndReturn(parent, name, primitive, localPos, localEuler, localScale, mat);
    }

    private static void AttachDefenseComponent(
        GameObject root,
        DefenseType defenseType,
        int baseMaxGarrison,
        Transform gateLeft,
        Transform gateRight,
        Transform garrisonAnchor)
    {
        EntityLevel lvl = root.GetComponent<EntityLevel>();
        if (lvl == null)
        {
            lvl = root.AddComponent<EntityLevel>();
        }

        DefensiveStructure defense = root.AddComponent<DefensiveStructure>();
        defense.entityLevel = lvl;
        defense.defenseType = defenseType;
        defense.healthPerLevel = new int[] { 100, 200, 350 };
        defense.maxHealth = 100;
        defense.currentHealth = 100;
        defense.maxGarrison = baseMaxGarrison;
        defense.towerGarrisonPerLevel = new int[] { 2, 3, 4 };
        defense.gateLeft = gateLeft;
        defense.gateRight = gateRight;
        defense.garrisonAnchor = garrisonAnchor;
        defense.isOpen = false;
    }

    private static BuildingDefinition CreateOrUpdateDefinition(
        string fileName,
        string buildingName,
        BuildingCategory category,
        int woodCost,
        int stoneCost,
        Vector3 footprintSize,
        GameObject prefab,
        bool hasInventory,
        int baseStorageCapacity,
        int maxLevel)
    {
        string path = $"{DataFolder}/{fileName}.asset";
        BuildingDefinition def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(path);
        if (def == null)
        {
            def = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(def, path);
        }

        def.buildingName = buildingName;
        def.category = category;
        def.woodCost = woodCost;
        def.stoneCost = stoneCost;
        def.footprintSize = footprintSize;
        def.prefab = prefab;
        def.hasInventory = hasInventory;
        def.baseStorageCapacity = baseStorageCapacity;
        def.maxLevel = maxLevel;

        EditorUtility.SetDirty(def);
        return def;
    }

    private static void AttachMilitaryTraining(
        GameObject root,
        SkillType trainedSkill,
        ToolType trainingTool,
        Vector3[] localPositions,
        Vector3 localForward)
    {
        EntityLevel lvl = root.GetComponent<EntityLevel>();
        if (lvl == null)
        {
            lvl = root.AddComponent<EntityLevel>();
        }

        MilitaryTrainingBuilding training = root.AddComponent<MilitaryTrainingBuilding>();
        training.entityLevel = lvl;
        training.trainedSkill = trainedSkill;
        training.trainingTool = trainingTool;
        training.maxTrainees = 2;
        training.xpPerCycle = 15f;
        training.cycleDuration = 4f;

        Transform[] spots = new Transform[localPositions.Length];
        Quaternion facing = localForward.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(localForward.normalized, Vector3.up)
            : Quaternion.identity;

        for (int i = 0; i < localPositions.Length; i++)
        {
            GameObject spotGo = new GameObject($"TrainingSpot_{i + 1}");
            spotGo.transform.SetParent(root.transform, false);
            spotGo.transform.localPosition = localPositions[i];
            spotGo.transform.localRotation = facing;
            spots[i] = spotGo.transform;
        }

        training.trainingSpots = spots;
    }

    private static void GenerateToolPrefabs(
        out GameObject axePrefab,
        out GameObject pickaxePrefab,
        out GameObject swordPrefab,
        out GameObject bowPrefab)
    {
        Material toolWoodMat = LoadOrCreateUrpMatMetallic("Assets/Materials/M_ToolWood.mat", new Color(0.44f, 0.28f, 0.14f), 0.0f, 0.2f);
        Material toolIronMat = LoadOrCreateUrpMatMetallic("Assets/Materials/M_ToolIron.mat", new Color(0.38f, 0.41f, 0.45f), 0.85f, 0.45f);
        Material bowstringMat = LoadOrCreateUrpMat($"{MaterialFolder}/M_CanvasTent.mat", new Color(0.82f, 0.77f, 0.65f), 0.08f);

        // 1. Tool_Axe.prefab (pivot at bottom grip y = 0, blade facing +Z)
        GameObject axeRoot = new GameObject("Tool_Axe");
        try
        {
            AddPart(axeRoot, "Handle", PrimitiveType.Cylinder, new Vector3(0f, 0.42f, 0f), Vector3.zero, new Vector3(0.065f, 0.42f, 0.065f), toolWoodMat);
            AddPart(axeRoot, "HeadCollar", PrimitiveType.Cube, new Vector3(0f, 0.72f, 0f), Vector3.zero, new Vector3(0.09f, 0.14f, 0.12f), toolIronMat);
            AddPart(axeRoot, "HeadBlade", PrimitiveType.Cube, new Vector3(0f, 0.72f, 0.15f), Vector3.zero, new Vector3(0.045f, 0.26f, 0.26f), toolIronMat);
            axePrefab = PrefabUtility.SaveAsPrefabAsset(axeRoot, $"{ToolPrefabFolder}/Tool_Axe.prefab");
        }
        finally
        {
            Object.DestroyImmediate(axeRoot);
        }

        // 2. Tool_Pickaxe.prefab (pivot at bottom grip y = 0, subtle curved iron pick head along Z)
        GameObject pickRoot = new GameObject("Tool_Pickaxe");
        try
        {
            AddPart(pickRoot, "Handle", PrimitiveType.Cylinder, new Vector3(0f, 0.44f, 0f), Vector3.zero, new Vector3(0.065f, 0.44f, 0.065f), toolWoodMat);
            AddPart(pickRoot, "HeadCenter", PrimitiveType.Cube, new Vector3(0f, 0.78f, 0f), Vector3.zero, new Vector3(0.09f, 0.11f, 0.14f), toolIronMat);
            AddPart(pickRoot, "HeadFront", PrimitiveType.Cube, new Vector3(0f, 0.74f, 0.18f), new Vector3(18f, 0f, 0f), new Vector3(0.055f, 0.075f, 0.30f), toolIronMat);
            AddPart(pickRoot, "HeadBack", PrimitiveType.Cube, new Vector3(0f, 0.74f, -0.18f), new Vector3(-18f, 0f, 0f), new Vector3(0.055f, 0.075f, 0.30f), toolIronMat);
            pickaxePrefab = PrefabUtility.SaveAsPrefabAsset(pickRoot, $"{ToolPrefabFolder}/Tool_Pickaxe.prefab");
        }
        finally
        {
            Object.DestroyImmediate(pickRoot);
        }

        // 3. Tool_Sword.prefab (wooden grip + iron pommel/crossguard + flat iron blade, pivot at grip y = 0)
        GameObject swordRoot = new GameObject("Tool_Sword");
        try
        {
            AddPart(swordRoot, "Pommel", PrimitiveType.Sphere, new Vector3(0f, -0.04f, 0f), Vector3.zero, new Vector3(0.085f, 0.085f, 0.085f), toolIronMat);
            AddPart(swordRoot, "Grip", PrimitiveType.Cylinder, new Vector3(0f, 0.09f, 0f), Vector3.zero, new Vector3(0.055f, 0.11f, 0.055f), toolWoodMat);
            AddPart(swordRoot, "Crossguard", PrimitiveType.Cube, new Vector3(0f, 0.21f, 0f), Vector3.zero, new Vector3(0.28f, 0.045f, 0.065f), toolIronMat);
            AddPart(swordRoot, "Blade", PrimitiveType.Cube, new Vector3(0f, 0.62f, 0f), Vector3.zero, new Vector3(0.075f, 0.78f, 0.025f), toolIronMat);
            AddPart(swordRoot, "BladeTip", PrimitiveType.Cube, new Vector3(0f, 1.04f, 0f), new Vector3(0f, 0f, 45f), new Vector3(0.052f, 0.052f, 0.024f), toolIronMat);
            swordPrefab = PrefabUtility.SaveAsPrefabAsset(swordRoot, $"{ToolPrefabFolder}/Tool_Sword.prefab");
        }
        finally
        {
            Object.DestroyImmediate(swordRoot);
        }

        // 4. Tool_Bow.prefab (curved 3-piece brown wood stave + bowstring, pivot at grip)
        GameObject bowRoot = new GameObject("Tool_Bow");
        try
        {
            AddPart(bowRoot, "Grip", PrimitiveType.Cylinder, new Vector3(0f, 0.18f, 0.14f), Vector3.zero, new Vector3(0.05f, 0.16f, 0.05f), toolWoodMat);
            AddPart(bowRoot, "UpperLimb", PrimitiveType.Cylinder, new Vector3(0f, 0.50f, 0.03f), new Vector3(-28f, 0f, 0f), new Vector3(0.042f, 0.24f, 0.042f), toolWoodMat);
            AddPart(bowRoot, "LowerLimb", PrimitiveType.Cylinder, new Vector3(0f, -0.14f, 0.03f), new Vector3(28f, 0f, 0f), new Vector3(0.042f, 0.24f, 0.042f), toolWoodMat);
            AddPart(bowRoot, "Bowstring", PrimitiveType.Cylinder, new Vector3(0f, 0.18f, -0.09f), Vector3.zero, new Vector3(0.012f, 0.52f, 0.012f), bowstringMat);
            bowPrefab = PrefabUtility.SaveAsPrefabAsset(bowRoot, $"{ToolPrefabFolder}/Tool_Bow.prefab");
        }
        finally
        {
            Object.DestroyImmediate(bowRoot);
        }
    }

    private static void WireSceneVillagerTools(GameObject axePrefab, GameObject pickaxePrefab, GameObject swordPrefab, GameObject bowPrefab)
    {
        RTSVillager[] villagers = Object.FindObjectsByType<RTSVillager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < villagers.Length; i++)
        {
            RTSVillager v = villagers[i];
            AttachAndWireToolsOnVillager(v.gameObject, v, axePrefab, pickaxePrefab, swordPrefab, bowPrefab);
            EditorUtility.SetDirty(v.gameObject);
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
    }

    private static void AttachAndWireToolsOnVillager(
        GameObject villagerGo,
        RTSVillager rtsVillager,
        GameObject axePrefab,
        GameObject pickaxePrefab,
        GameObject swordPrefab,
        GameObject bowPrefab)
    {
        Transform anchor = villagerGo.transform.Find("ToolAnchor");
        if (anchor == null)
        {
            GameObject anchorGo = new GameObject("ToolAnchor");
            anchorGo.transform.SetParent(villagerGo.transform, false);
            anchorGo.transform.localPosition = new Vector3(0.48f, 0.05f, 0.32f);
            anchorGo.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
            anchor = anchorGo.transform;
        }

        VillagerToolController toolCtrl = villagerGo.GetComponent<VillagerToolController>();
        if (toolCtrl == null)
        {
            toolCtrl = villagerGo.AddComponent<VillagerToolController>();
        }

        SerializedObject tso = new SerializedObject(toolCtrl);
        tso.FindProperty("toolAnchor").objectReferenceValue = anchor;
        tso.FindProperty("axePrefab").objectReferenceValue = axePrefab;
        tso.FindProperty("pickaxePrefab").objectReferenceValue = pickaxePrefab;
        tso.FindProperty("swordPrefab").objectReferenceValue = swordPrefab;
        tso.FindProperty("bowPrefab").objectReferenceValue = bowPrefab;
        tso.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(toolCtrl);

        if (rtsVillager != null)
        {
            SerializedObject vso = new SerializedObject(rtsVillager);
            vso.FindProperty("toolController").objectReferenceValue = toolCtrl;
            vso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rtsVillager);
        }
    }

    private static Material LoadOrCreateUrpMatMetallic(string path, Color color, float metallic, float smoothness)
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
        {
            return existing;
        }

        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(shader);
        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private static GameObject SaveVillagerPrefab(GameObject axePrefab, GameObject pickaxePrefab, GameObject swordPrefab, GameObject bowPrefab)
    {
        Material navyMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_TunicNavy.mat");
        Material ringMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_SelectionRing.mat");
        Material woodMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_Wood.mat");
        Material stoneMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_StoneNode.mat");
        Material ironMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_IronOre.mat");
        Material foodMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_FoodCrate.mat");

        GameObject root = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        root.name = "Villager";
        try
        {
            Renderer rootRenderer = root.GetComponent<Renderer>();
            if (rootRenderer != null && navyMat != null)
            {
                rootRenderer.sharedMaterial = navyMat;
            }

            NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
            agent.speed = 3.2f;
            agent.angularSpeed = 360f;
            agent.acceleration = 8f;
            agent.stoppingDistance = 0.6f;
            agent.radius = 0.5f;
            agent.height = 2.0f;

            Inventory inv = root.AddComponent<Inventory>();
            inv.maxCapacity = 1;

            VillagerSkills skills = root.AddComponent<VillagerSkills>();
            skills.defaultMaxLevel = 5;
            skills.baseXpToNextLevel = 30;
            skills.xpStepPerLevel = 15;

            RTSVillager rtsVillager = root.AddComponent<RTSVillager>();
            rtsVillager.villagerInventory = inv;
            rtsVillager.villagerSkills = skills;
            rtsVillager.stoneCarriedMaterial = stoneMat;
            rtsVillager.ironCarriedMaterial = ironMat;
            rtsVillager.foodCarriedMaterial = foodMat;

            root.AddComponent<SaveableEntity>();

            // SelectionRing child (inactive by default, no collider).
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "SelectionRing";
            ring.transform.SetParent(root.transform, false);
            ring.transform.localPosition = new Vector3(0f, -0.96f, 0f);
            ring.transform.localScale = new Vector3(1.5f, 0.02f, 1.5f);
            Object.DestroyImmediate(ring.GetComponent<Collider>());
            if (ringMat != null) ring.GetComponent<Renderer>().sharedMaterial = ringMat;
            ring.SetActive(false);

            // CarriedLog child (inactive by default, no collider).
            GameObject log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            log.name = "CarriedLog";
            log.transform.SetParent(root.transform, false);
            log.transform.localPosition = new Vector3(0f, 0.5f, 0.62f);
            log.transform.localEulerAngles = new Vector3(0f, 0f, 90f);
            log.transform.localScale = new Vector3(0.22f, 0.45f, 0.22f);
            Object.DestroyImmediate(log.GetComponent<Collider>());
            if (woodMat != null) log.GetComponent<Renderer>().sharedMaterial = woodMat;
            log.SetActive(false);

            // CarriedOre child (inactive by default, no collider).
            GameObject ore = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ore.name = "CarriedOre";
            ore.transform.SetParent(root.transform, false);
            ore.transform.localPosition = new Vector3(0f, 0.5f, 0.62f);
            ore.transform.localEulerAngles = new Vector3(12f, 28f, 8f);
            ore.transform.localScale = new Vector3(0.36f, 0.36f, 0.36f);
            Object.DestroyImmediate(ore.GetComponent<Collider>());
            if (stoneMat != null) ore.GetComponent<Renderer>().sharedMaterial = stoneMat;
            ore.SetActive(false);

            rtsVillager.selectionRing = ring;
            rtsVillager.carriedLog = log;
            rtsVillager.carriedOre = ore;

            AttachAndWireToolsOnVillager(root, rtsVillager, axePrefab, pickaxePrefab, swordPrefab, bowPrefab);

            string prefabPath = $"{VillagerPrefabFolder}/Villager.prefab";
            return PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void WireGameManagerBuildTools(List<BuildingDefinition> definitions, GameObject villagerPrefab)
    {
        GameObject gm = GameObject.Find("GameManager");
        if (gm == null)
        {
            gm = new GameObject("GameManager");
        }

        GameObject wp = GameObject.Find("Woodpile");
        Inventory stockpile = wp != null ? wp.GetComponent<Inventory>() : null;

        BuildingPlacer placer = gm.GetComponent<BuildingPlacer>();
        if (placer == null)
        {
            placer = gm.AddComponent<BuildingPlacer>();
        }

        SerializedObject pso = new SerializedObject(placer);
        if (stockpile != null)
        {
            pso.FindProperty("stockpileInventory").objectReferenceValue = stockpile;
        }

        if (Camera.main != null)
        {
            pso.FindProperty("targetCamera").objectReferenceValue = Camera.main;
        }

        pso.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(placer);

        BuildBarHUD buildBar = gm.GetComponent<BuildBarHUD>();
        if (buildBar == null)
        {
            buildBar = gm.AddComponent<BuildBarHUD>();
        }

        SerializedObject bso = new SerializedObject(buildBar);
        bso.FindProperty("buildingPlacer").objectReferenceValue = placer;
        if (stockpile != null)
        {
            bso.FindProperty("stockpileInventory").objectReferenceValue = stockpile;
        }

        SerializedProperty listProp = bso.FindProperty("buildings");
        listProp.ClearArray();
        for (int i = 0; i < definitions.Count; i++)
        {
            listProp.InsertArrayElementAtIndex(i);
            listProp.GetArrayElementAtIndex(i).objectReferenceValue = definitions[i];
        }

        bso.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(buildBar);

        // Keep SaveGameManager's buildingDefinitions registry synced with all blueprints (including House).
        SaveGameManager saveMgr = gm.GetComponent<SaveGameManager>();
        if (saveMgr != null)
        {
            SerializedObject sso = new SerializedObject(saveMgr);
            SerializedProperty defsProp = sso.FindProperty("buildingDefinitions");
            defsProp.ClearArray();
            for (int i = 0; i < definitions.Count; i++)
            {
                defsProp.InsertArrayElementAtIndex(i);
                defsProp.GetArrayElementAtIndex(i).objectReferenceValue = definitions[i];
            }

            sso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(saveMgr);
        }

        // Attach TimeManager to GameManager.
        TimeManager tm = gm.GetComponent<TimeManager>();
        if (tm == null)
        {
            tm = gm.AddComponent<TimeManager>();
        }

        tm.currentDay = 1;
        tm.currentMonth = 1;
        tm.timeOfDay = 0.45f;
        tm.secondsPerDay = 240f;
        tm.daysPerMonth = 10;
        tm.speedMultiplier = 1f;
        EditorUtility.SetDirty(tm);

        // Attach DayNightController to GameManager and wire Directional Light + TimeManager.
        DayNightController dnc = gm.GetComponent<DayNightController>();
        if (dnc == null)
        {
            dnc = gm.AddComponent<DayNightController>();
        }

        Light directionalSun = null;
        Light[] sceneLights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
        for (int i = 0; i < sceneLights.Length; i++)
        {
            if (sceneLights[i].type == LightType.Directional)
            {
                directionalSun = sceneLights[i];
                break;
            }
        }

        dnc.sunLight = directionalSun;
        dnc.timeManager = tm;
        dnc.sunYawOffset = -35f;
        EditorUtility.SetDirty(dnc);

        // Attach NightLightController to Campfire so the flames ramp up & flicker at dusk/night.
        GameObject cfObj = GameObject.Find("Campfire");
        if (cfObj != null)
        {
            NightLightController cfLightCtrl = cfObj.GetComponent<NightLightController>();
            if (cfLightCtrl == null)
            {
                cfLightCtrl = cfObj.AddComponent<NightLightController>();
            }

            cfLightCtrl.targetLight = cfObj.GetComponentInChildren<Light>();
            cfLightCtrl.dayIntensity = 4.5f;
            cfLightCtrl.nightIntensity = 11.5f;
            cfLightCtrl.dayRange = 8.5f;
            cfLightCtrl.nightRange = 14.5f;
            cfLightCtrl.enableFlicker = true;
            cfLightCtrl.flickerAmplitude = 0.11f;
            cfLightCtrl.flickerSpeed = 6.0f;
            EditorUtility.SetDirty(cfLightCtrl);
        }

        // Attach ImmigrationManager to GameManager & wire Villager prefab + 5 muted tunic colors.
        Material tunicNavy = LoadOrCreateUrpMat("Assets/Materials/M_TunicNavy.mat", new Color(0.20f, 0.29f, 0.45f), 0.15f);
        Material tunicTerra = LoadOrCreateUrpMat("Assets/Materials/M_TunicTerracotta.mat", new Color(0.68f, 0.34f, 0.24f), 0.15f);
        Material tunicOchre = LoadOrCreateUrpMat("Assets/Materials/M_TunicOchre.mat", new Color(0.74f, 0.57f, 0.23f), 0.15f);
        Material tunicForest = LoadOrCreateUrpMat("Assets/Materials/M_TunicForest.mat", new Color(0.22f, 0.38f, 0.25f), 0.15f);
        Material tunicBurgundy = LoadOrCreateUrpMat("Assets/Materials/M_TunicBurgundy.mat", new Color(0.48f, 0.19f, 0.23f), 0.15f);

        ImmigrationManager imm = gm.GetComponent<ImmigrationManager>();
        if (imm == null)
        {
            imm = gm.AddComponent<ImmigrationManager>();
        }

        GameObject cf = GameObject.Find("Campfire");
        GameObject vParent = GameObject.Find("Villagers");

        SerializedObject iso = new SerializedObject(imm);
        iso.FindProperty("villagerPrefab").objectReferenceValue = villagerPrefab;
        if (vParent != null) iso.FindProperty("villagersParent").objectReferenceValue = vParent.transform;
        if (cf != null) iso.FindProperty("spawnAnchor").objectReferenceValue = cf.transform;

        SerializedProperty tunicsProp = iso.FindProperty("tunicMaterials");
        Material[] tunics = { tunicNavy, tunicTerra, tunicOchre, tunicForest, tunicBurgundy };
        tunicsProp.ClearArray();
        for (int i = 0; i < tunics.Length; i++)
        {
            tunicsProp.InsertArrayElementAtIndex(i);
            tunicsProp.GetArrayElementAtIndex(i).objectReferenceValue = tunics[i];
        }

        iso.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(imm);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
    }

    private static Material LoadOrCreateUrpMat(string path, Color color, float smoothness)
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
        {
            return existing;
        }

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
        {
            shader = Shader.Find("Standard");
        }

        Material mat = new Material(shader);
        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Smoothness", smoothness);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private static void EnsureFolder(string parent, string child)
    {
        string full = $"{parent}/{child}";
        if (!AssetDatabase.IsValidFolder(full))
        {
            AssetDatabase.CreateFolder(parent, child);
        }
    }
}
