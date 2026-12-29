# MedievalSimulator

A 3D Medieval Village Builder & RTS built in **Unity (URP)** inspired by *Manor Lords* and *Age of Empires*. Gather resources, build multi-tier production chains, advance through Ages I–III, defend against combined-arms raider waves, and play **Single-Player**, **LAN Co-op**, or **1v1 Rival Villages**.

---

## Prerequisites

Before cloning the repository, install:

1. **Unity Hub** + **Unity `7000.0.0b2`** (exact version in [ProjectSettings/ProjectVersion.txt](ProjectSettings/ProjectVersion.txt)).
2. **Git** and **Git LFS** *(required — 3D models, textures, and audio are tracked via Git LFS in `.gitattributes`)*.
   - Verify Git LFS is installed:
     ```bash
     git lfs version
     ```
3. **Code Editor** (Visual Studio, VS Code with C# Dev Kit, or JetBrains Rider).

---

## How to Start the Project (First-Time Setup)

### 1. Enable Git LFS & Clone
```bash
git lfs install
git clone <YOUR_REPO_URL>
cd MedievalSimulator
git lfs pull
```
> **Important:** If you skip `git lfs pull`, `.fbx` models and `.png` textures will appear broken or missing in Unity.

### 2. Open in Unity Hub
1. Open **Unity Hub** → **Add** → **Add project from disk**.
2. Select the cloned `MedievalSimulator` folder.
3. Ensure the Unity version is set to **`7000.0.0b2`** and open the project.
4. Wait for Unity to finish the first-time `Library/` import and shader compilation (this only takes a few minutes once).

### 3. Play the Game
1. In the Project window, open **`Assets/Scenes/SampleScene.unity`**.
2. Press the **Play** button (`Ctrl + P`) at the top of the Unity Editor.
3. From the Title Screen, pick **New Settlement** (choose Pacing, Starting Resources, Fog of War, and Raids), **Continue**, or **LAN Co-op / 1v1**.

---

## In-Game Controls

| Action | Control |
|---|---|
| Pan / Rotate / Zoom Camera | `WASD` / Arrow Keys · Middle-Mouse or `Q/E` · Scroll Wheel |
| Select Unit / Box Select | Left-Click · Click & Drag (`Shift` to add, Double-Click for same type) |
| Move / Gather / Assign / Attack | Right-Click on ground, resource node, building, or enemy |
| Build Menu | `B` or `Tab` (Click & Drag for Walls) |
| Paint Dirt / Stone Roads | `R` (`1` Dirt, `2` Stone) |
| Technology Tree | `T` |
| Muster / Stand Down Militia | `M` / `Shift + M` |
| Toggle Tactical Minimap | `N` |
| Show Worker / Resource Counts | Hold `Alt` |
| Quick Save / Quick Load | `F5` / `F9` |
| Spawn Test Raid Wave | `F8` |
| Pause / Settings Menu | `Esc` |

---

## Project Structure

- `Assets/Scenes/SampleScene.unity` — Main playable valley map (`360×360m` 2-side terrain with meandering river, fishing ponds, and biomes).
- `Assets/Scripts/` — Modular C# gameplay systems:
  - `Core/` — `TimeManager`, `GamePacingProfile`, `GameStateManager`, `FactionUtility`, `Health`, `VillageAudioManager`, `VillageFoodManager`, `VillageApprovalManager`, `ImmigrationManager`
  - `Villagers/` — `RTSVillager`, `VillagerSkills`, `VillagerCombatStats`, `CitizenEquipment`, `MusterManager`, `VillagerAppearance`, `VillagerProceduralRig`
  - `Buildings/` — `BuildingPlacer`, `ConstructionSite`, `KeepBuilding`, `HouseBuilding`, `BlacksmithProduction`, `ShieldmakerProduction`, `RefineryProduction`, `DefensiveStructure`, `TradingPostBuilding`, etc.
  - `Combat/` — `EnemyUnit`, `RaidManager`, `CombatMath`, `SimpleProjectile`, `PlayerSiegeUnit`
  - `World/` — `TerrainUtility`, `DayNightController`, `WeatherManager`, `FogOfWarManager`, `DirtRoadSystem`, `HarvestableNode`, `GrassSpawner`
  - `UI/` — `InventoryHUD`, `BuildBarHUD`, `TechTreeHUD`, `TacticalMinimapHUD`, `TitleScreenHUD`, `SettingsMenuHUD`, `CoopLobbyHUD`
  - `Multiplayer/` — `CoopSessionManager`, `GameCommandDispatcher`
  - `Save/` — `SaveData`, `SaveGameManager`, `SaveableEntity`
  - `Editor/` — Idempotent `[MenuItem("Tools/...")]` setup and validation utilities
- `Assets/Data/` — ScriptableObject definitions (`Buildings/`, `Tech/`, `Pacing/`).
- `Assets/Prefabs/` — Units, buildings, tools, and world props.
- `PROJECT_CONTEXT.MD` — Architecture conventions and coding rules.
- `BACKLOG.md` — Planned features and open tasks.
- `CHANGELOG.md` — History of implemented features.

---

## How to Contribute (Git Workflow)

### 1. Create a Feature Branch
Always branch off `main` (never commit directly to `main` if working in parallel):
```bash
git checkout main
git pull origin main
git checkout -b feat/your-feature-name
```

### 2. Follow Project Conventions
- **Read [PROJECT_CONTEXT.MD](PROJECT_CONTEXT.MD)** before making architectural changes.
- **Composition over inheritance:** Add small, reusable components (`Health`, `EntityLevel`, `StorageNode`, `SaveableEntity`) instead of deep class hierarchies.
- **Input System:** Always use `UnityEngine.InputSystem` — do **not** use legacy `UnityEngine.Input`.
- **Materials:** Use `Universal Render Pipeline/Lit` with `enableInstancing = true`.
- **Keep `SampleScene.unity` clean:** Scene YAML files are hard to merge when two people edit them at once. Prefer editing prefabs, ScriptableObjects, or writing an idempotent `[MenuItem("Tools/...")]` script rather than making uncoordinated changes to `SampleScene.unity`.
- **Always commit `.meta` files:** Whenever you add, rename, or move an asset or script in Unity, include its `.meta` file in the same commit.

### Art Direction & Meshy Style Anchor
Our visual direction is **stylized medieval fantasy** (*Age of Empires* readability meets *Manor Lords* warmth): matte low-gloss materials (`Smoothness 0.10–0.22`), GPU-instanced `URP/Lit`, warm golden daylight with cool sky fill, and crisp faction banners (**P1 Royal Blue** vs. **P2/Enemy Crimson**).

When generating new 3D building assets in Meshy, use this style anchor prompt:
> *"stylized medieval fantasy RTS building, Age of Empires meets Manor Lords aesthetic, chunky hand-painted timber beams, weathered stone base, steep shingled roof, slightly exaggerated silhouette, warm inviting earthy colors, clean low-poly topology, neutral flat base, isometric 3/4 view, isolated on white background"*

Run **`Tools → Graphics → Apply Stylized Fantasy Polish`** after importing new building models to automatically normalize material smoothness, GPU instancing, and accent lighting.

### 3. Verify & Open a Pull Request
1. Confirm **0 Console errors** in Unity and test your feature in Play Mode.
2. Check `git status` to make sure no stray temporary files or accidental `SampleScene.unity` diffs are included.
3. Commit and push your branch:
   ```bash
   git add .
   git commit -m "feat: short description of your change"
   git push -u origin feat/your-feature-name
   ```
4. Open a **Pull Request** on GitHub and pick your next task from [BACKLOG.md](BACKLOG.md).

---

## Troubleshooting

- **Missing/pink models or empty textures after cloning:** Run `git lfs pull` in the repo root, then right-click `Assets` in Unity → **Reimport All**.
- **Unity version mismatch warning:** Make sure you opened the project with Unity **`7000.0.0b2`** in Unity Hub.
- **Missing third-party Asset Store pack:** `Assets/Magic Pig Games (Infinity PBR)/` is excluded in `.gitignore` to keep the repo lightweight; all core gameplay assets are already included in the repository.
- **Testing LAN Co-op / 1v1 locally:** Build a standalone Windows executable (`File → Build Profiles`) or use Unity Multiplayer Play Mode, host from one instance (`CoopLobbyHUD`), and join `127.0.0.1` from the second instance.
