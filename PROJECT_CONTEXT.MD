# MedievalSimulator — Project Context & Rules

## Tech Stack
- Unity 7.0 Beta (URP, modern .NET / CoreCLR)
- Input: `UnityEngine.InputSystem` (no legacy `Input.GetKey` / `Input.mouseScrollDelta`)
- Editor workflow: VS Code Insiders + Antigravity (MCP for Unity)

## Core Architecture Rules
- **Composition over inheritance:** Every village unit stays `RTSVillager`. Layer military/combat behavior via components (`VillagerSkills`, `VillagerToolController`, `Health`) and states instead of creating subclasses like `Soldier : RTSVillager`. Only use separate classes for genuinely distinct entities (e.g., `EnemyUnit`, wildlife).
- **Data-driven:** Use `ScriptableObject` definitions for buildings and resources (`ResourceType`: Wood, Stone, Iron, Food).
- **Logistics & Persistence:** Reuse `StorageNode` (`ProducerBuffer` vs. `Deposit`) + `LogisticsManager`. Any new placed building or stateful unit must include `SaveableEntity` and be handled in `SaveGameManager` (`F5` / `F9`).
- **Scene Hierarchy:** Keep all objects under the existing `(0,0,0)` root groups: `[Systems]`, `[Lighting & Camera]`, `[Environment]`, `[Buildings]` (`Landmarks` / `PlacedBuildings`), and `[Units]` (`Villagers`).
- **Art Swaps:** Keep gameplay components (`HarvestableNode`, `NavMeshObstacle`, `BoxCollider`, `SaveableEntity`) on root prefabs so visual child meshes can be swapped without breaking logic.
- **Performance:** Target clean URP Lit materials (Alpha Clipping for foliage, no unnecessary high-poly MeshColliders, reasonable texture sizes).

## Control Scheme
- Direct RTS control: left-click select, right-click move/command (gather, train, haul, attack).
- Placement: mouse-wheel rotates ghosts (pausing camera zoom when `BuildingPlacer.IsPlacing` is `true`), magnetic edge snapping for defensive pieces, `Physics.OverlapBox` red/green collision check.