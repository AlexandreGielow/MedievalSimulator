# MedievalSimulator — Dev Backlog

## Asset Pipeline (Meshy + Community Swaps)

- [ ] **Full-Model Building Swaps (`BuildingVisual` Replacement)**
  - **Scope:** Replace modular ZNS3 hierarchies inside existing building prefabs while keeping root GameObjects, scripts, `BoxCollider`, `NavMeshObstacle`, and spot anchors (`WorkSpot`, `DropSpot`, `RoadAnchor`) untouched.
  - **Settings:** FBX export, `Origin: Bottom` (center), `1024×1024` URP/Lit PBR textures, GPU Instancing enabled, nested `MeshCollider` components stripped.
  - **Priority Targets:**
    1. `StorageHouse` (Meshy generated from concept image).
    2. `SiegeWorkshop` (custom Meshy generation).
    3. Community downloads first for `Sawpit`, `Blacksmith`/`Smelter`, `Castlekeep` (`Lv. 3 Keep`), and supply carts to save credits.
    4. `House` prefabs — ensure a clean rear `BackyardPlotAnchor` stays clear for `AppleOrchard` / `ChickenCoop` / `VegetableGarden` extensions.
  - **Follow-up:** Re-run `BuildingIconGenerator` after swaps so Build Menu thumbnails match the new models, and verify `ConstructionRig` wraps each building's `BoxCollider` footprint cleanly.
  - **Acceptance:** All swapped prefabs ground flush at `Y = 0`, pass construction/destruction transitions, and display crisp updated Build Menu icons.

## QA & Multiplayer Verification

- [ ] **End-to-End `360×360m` 1v1 LAN & Batch 10 Soak Test**
  - **Scope:** Run a two-client LAN TCP test via `CoopSessionManager.cs` / `CoopLobbyHUD.cs` across the expanded `360×360m` two-side map.
  - **Checklist:**
    - Join-time `SaveGameManager` JSON snapshot sync and P2 NE base spawning.
    - Faction-safe unit selection (`RTSUnitSelector.cs`) and `factionId` hostility checks.
    - `WoodcutterCampBuilding` worker assignment, auto-tree targeting, and LAN sync.
    - `ConstructionRig` staged build transitions (`0–35%` → `35–99%` → `100%` bounce) on both clients.
    - `WestPond` / `EastPond` Fisherman's Hut placement and `Wooden Bridge` crossing over the centered river.
    - Player `SiegeWorkshop` (`Battering Ram` + `Catapult`) production, pathing, and combat sync.
  - **Acceptance:** Zero desyncs, exceptions, or stalled workers across a full gather → build → train → bridge-crossing → raid loop.
