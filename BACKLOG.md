# MedievalSimulator — Dev Backlog

Implement a **Mercenary Contract** system allowing players to hire ready-to-fight mercenary squads using **Gold**, directly from the **`Trading Post`** (no new 3D building or villager population drain required).

### 1. Mercenary Squad Data & Contracts
- Create a lightweight ScriptableObject or config (`MercenaryContractConfig`) defining 3 balanced rotating squads:
  1. **Shieldbearers (7 units):** Tough melee front-line, good for blocking cliff choke points.
  2. **Crossbow / Archer Skirmishers (7 units):** Ranged support that benefits from high-ground plateaus.
  3. **Raider Horsemen (7 units):** Fast cavalry ideal for chasing down enemy `LootCarrier` units before they escape.
- Each contract includes:
  - `goldCost` (e.g., `60–120` Gold)
  - `hireCooldownSeconds` (e.g., `90–120s` per contract to prevent instant Gold spamming)
  - `contractDurationSeconds` (optional timed service, e.g., `600s`, after which they depart—or toggleable periodic Gold upkeep)
- Reuse our existing humanoid/horse unit prefabs, applying a distinct **mercenary visual tint** (e.g., dark crimson, charcoal, or brass cloak/shield accent) so hired guns are immediately readable apart from standard militia.

### 2. Trading Post UI & Spawning
- Add a compact **`Mercenaries`** tab/section to the **`Trading Post`** selection panel showing each available squad, its Gold cost, unit count, and cooldown timer.
- On click (when the player has enough Gold and the contract is off cooldown):
  - Deduct Gold from the player's `Trading Post` / `Keep` storage (keeping the global UI total in sync).
  - Spawn the squad at the `Trading Post` rally point (or nearest edge-of-map entry path, marching straight to the rally point).
  - Show a brief HUD toast (e.g., `"Shieldbearers Hired!"`) and start the contract cooldown timer.
- Mercenaries respond to standard **Left-Click select / Right-Click context actions** (move, attack, loot, garrison) just like regular military units.

### 3. Persistence & 1v1 PvP / Co-op Sync
- Persist active mercenary squads (remaining contract time) and contract cooldowns in `F5`/`F9` save/load.
- Ensure hiring requests and spawned mercenary `ownerId` assignments are host-authoritative and synced cleanly over TCP LAN so both players can hire mercenaries symmetrically in 1v1 PvP.

### Verification
- Confirm `0` compiler errors.
- Verify a player can open the `Trading Post`, spend Gold to hire a mercenary squad, see them spawn with a distinct visual tint, command them with Left/Right-Click, and confirm the contract enters cooldown properly.