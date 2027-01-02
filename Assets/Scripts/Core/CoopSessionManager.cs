using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

public enum CoopSessionRole
{
    Solo = 0,
    Host = 1,
    Client = 2
}

public enum LanGameMode
{
    SharedCoop = 0,
    Versus1v1 = 1
}

/// <summary>
/// Shared-Village Co-op Prototype over zero-dependency LAN/localhost TCP (JSON line protocol).
/// Hooks directly into GameCommandDispatcher.NetworkInterceptor so all player commands
/// (Move, Attack, PlaceBuilding, AssignWorkplace, TradeRule, Muster, Garrison) and the
/// TimeManager clock stay synchronized between Host (Player 1) and Client (Player 2).
/// Ready to swap onto Unity Netcode for GameObjects (NGO) / Relay RPCs when scaling online.
/// </summary>
public class CoopSessionManager : MonoBehaviour
{
    public static CoopSessionManager Instance { get; private set; }

    public const int DefaultPort = 7777;

    [Serializable]
    private struct WireEnvelope
    {
        public string kind;    // "CMD" or "TIME"
        public int cmdType;    // (int)GameCommandType
        public string payload; // JSON of specific cmd or TimeSyncPayload
    }

    [Serializable]
    private struct TimeSyncPayload
    {
        public int currentDay;
        public int currentMonth;
        public float timeOfDay;
        public float speedMultiplier;
        public int lanMode;
        public int currentWeather;
        public string pacingProfileName;
    }

    private sealed class PeerConnection
    {
        public TcpClient client;
        public StreamWriter writer;
        public Thread readThread;
        public readonly object writeLock = new object();
        public volatile bool alive = true;
    }

    public CoopSessionRole Role { get; private set; } = CoopSessionRole.Solo;
    public LanGameMode ActiveMode { get; private set; } = LanGameMode.SharedCoop;
    public string StatusMessage { get; private set; } = "Offline (Single-Player)";
    public int ConnectedPeerCount
    {
        get
        {
            lock (_peersLock) return _peers.Count;
        }
    }
    public bool IsConnected => Role == CoopSessionRole.Host || (Role == CoopSessionRole.Client && ConnectedPeerCount > 0);

    private TcpListener _listener;
    private Thread _acceptThread;
    private volatile bool _running;
    private readonly List<PeerConnection> _peers = new List<PeerConnection>(4);
    private readonly object _peersLock = new object();
    private readonly ConcurrentQueue<string> _incomingLines = new ConcurrentQueue<string>();
    private readonly ConcurrentQueue<PeerConnection> _pendingSnapshotPeers = new ConcurrentQueue<PeerConnection>();
    private readonly Queue<WireEnvelope> _deferredCommands = new Queue<WireEnvelope>(16);
    private float _nextTimeSyncAt;
    private bool _applyingRemoteCommand;
    private bool _awaitingInitialSnapshot;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureInstance();
    }

    public static CoopSessionManager EnsureInstance()
    {
        if (Instance != null) return Instance;
        CoopSessionManager existing = FindAnyObjectByType<CoopSessionManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject gm = GameObject.Find("GameManager");
        if (gm != null) return gm.AddComponent<CoopSessionManager>();
        return new GameObject("CoopSessionManager").AddComponent<CoopSessionManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        StopSession();
        if (Instance == this) Instance = null;
    }

    private void OnApplicationQuit()
    {
        StopSession();
    }

    public bool StartHost(int port = DefaultPort, LanGameMode mode = LanGameMode.SharedCoop)
    {
        StopSession();
        try
        {
            _listener = new TcpListener(IPAddress.Any, port);
            _listener.Start();
            _running = true;
            Role = CoopSessionRole.Host;
            ActiveMode = mode;
            if (mode != LanGameMode.SharedCoop)
            {
                GamePacingProfile.SetActiveByName("PvP 1v1");
                GameObject wp = GameObject.Find("Woodpile");
                if (wp != null) GamePacingProfile.Active.ApplyStarterStockpile(wp.GetComponent<Inventory>());
            }
            else
            {
                GamePacingProfile.SetActiveByName("Single-Player");
            }
            FactionUtility.CoopAlliedPlayers = (mode == LanGameMode.SharedCoop);
            GameCommandDispatcher.LocalPlayerFactionId = FactionUtility.Player1FactionId;
            GameCommandDispatcher.NetworkInterceptor = HandleOutboundCommand;

            if (mode == LanGameMode.Versus1v1)
            {
                EnsurePlayer2RivalBase();
            }

            _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "CoopAcceptThread" };
            _acceptThread.Start();

            string modeLabel = mode == LanGameMode.Versus1v1 ? "1v1 Rival Villages" : "Shared Village Co-op";
            StatusMessage = $"Hosting {modeLabel} on port {port}";
            InventoryHUD.ShowStatusMessage(StatusMessage, 3.0f);
            return true;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Host failed: {ex.Message}";
            Debug.LogWarning($"[CoopSessionManager] {StatusMessage}");
            StopSession();
            return false;
        }
    }

    public bool JoinHost(string hostIp, int port = DefaultPort)
    {
        StopSession();
        try
        {
            string targetIp = string.IsNullOrWhiteSpace(hostIp) ? "127.0.0.1" : hostIp.Trim();
            TcpClient tcp = new TcpClient();
            tcp.NoDelay = true;
            IAsyncResult ar = tcp.BeginConnect(targetIp, port, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(3)))
            {
                tcp.Close();
                StatusMessage = $"Timed out connecting to {targetIp}:{port}";
                return false;
            }
            tcp.EndConnect(ar);

            _running = true;
            Role = CoopSessionRole.Client;
            _awaitingInitialSnapshot = true;
            _deferredCommands.Clear();
            FactionUtility.CoopAlliedPlayers = true;
            GameCommandDispatcher.LocalPlayerFactionId = FactionUtility.Player2FactionId;
            GameCommandDispatcher.NetworkInterceptor = HandleOutboundCommand;

            RegisterPeer(tcp);
            StatusMessage = $"Connected to {targetIp}:{port} (Syncing snapshot...)";
            InventoryHUD.ShowStatusMessage(StatusMessage, 3.0f);
            return true;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Join failed: {ex.Message}";
            Debug.LogWarning($"[CoopSessionManager] {StatusMessage}");
            StopSession();
            return false;
        }
    }

    public void StopSession()
    {
        _running = false;
        if (GameCommandDispatcher.NetworkInterceptor == HandleOutboundCommand)
        {
            GameCommandDispatcher.NetworkInterceptor = null;
        }
        GameCommandDispatcher.LocalPlayerFactionId = FactionUtility.Player1FactionId;

        try { _listener?.Stop(); } catch { }
        _listener = null;

        lock (_peersLock)
        {
            for (int i = 0; i < _peers.Count; i++)
            {
                _peers[i].alive = false;
                try { _peers[i].client?.Close(); } catch { }
            }
            _peers.Clear();
        }

        while (_incomingLines.TryDequeue(out _)) { }
        while (_pendingSnapshotPeers.TryDequeue(out _)) { }
        _deferredCommands.Clear();
        _awaitingInitialSnapshot = false;
        Role = CoopSessionRole.Solo;
        ActiveMode = LanGameMode.SharedCoop;
        FactionUtility.CoopAlliedPlayers = true;
        StatusMessage = "Offline (Single-Player)";
    }

    private void Update()
    {
        if (Role == CoopSessionRole.Solo) return;

        // Host: send full SaveGameManager JSON state snapshot to any newly connected Co-op client.
        if (Role == CoopSessionRole.Host)
        {
            while (_pendingSnapshotPeers.TryDequeue(out PeerConnection newPeer))
            {
                SendInitialSnapshotToPeer(newPeer);
            }
        }

        // Drain incoming network messages on the main Unity thread.
        int budget = 32;
        while (budget-- > 0 && _incomingLines.TryDequeue(out string line))
        {
            ProcessIncomingLine(line);
        }

        // Host broadcasts TimeManager clock heartbeat every 0.5s to keep simulation in sync.
        if (Role == CoopSessionRole.Host && Time.unscaledTime >= _nextTimeSyncAt && ConnectedPeerCount > 0)
        {
            _nextTimeSyncAt = Time.unscaledTime + 0.5f;
            TimeManager tm = TimeManager.Instance;
            if (tm != null)
            {
                TimeSyncPayload ts = new TimeSyncPayload
                {
                    currentDay = tm.currentDay,
                    currentMonth = tm.currentMonth,
                    timeOfDay = tm.timeOfDay,
                    speedMultiplier = tm.speedMultiplier,
                    lanMode = (int)ActiveMode,
                    currentWeather = WeatherManager.Instance != null ? (int)WeatherManager.Instance.CurrentWeather : 0,
                    pacingProfileName = GamePacingProfile.Active.profileName
                };
                BroadcastLine(JsonUtility.ToJson(new WireEnvelope
                {
                    kind = "TIME",
                    cmdType = 0,
                    payload = JsonUtility.ToJson(ts)
                }));
            }
        }
    }

    private bool HandleOutboundCommand(IGameCommand cmd)
    {
        if (_applyingRemoteCommand || Role == CoopSessionRole.Solo)
        {
            return false;
        }

        string line = SerializeCommand(cmd);
        if (string.IsNullOrEmpty(line)) return false;

        if (Role == CoopSessionRole.Host)
        {
            // Host executes locally right away and broadcasts to all Co-op clients.
            BroadcastLine(line);
            return false;
        }

        // Client forwards command to Host; Host executes & echoes back to keep lockstep order.
        BroadcastLine(line);
        return true;
    }

    private void AcceptLoop()
    {
        while (_running && _listener != null)
        {
            try
            {
                TcpClient client = _listener.AcceptTcpClient();
                client.NoDelay = true;
                RegisterPeer(client);
            }
            catch
            {
                if (!_running) break;
            }
        }
    }

    private void RegisterPeer(TcpClient tcp)
    {
        NetworkStream stream = tcp.GetStream();
        PeerConnection peer = new PeerConnection
        {
            client = tcp,
            writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true }
        };

        lock (_peersLock)
        {
            _peers.Add(peer);
        }

        if (Role == CoopSessionRole.Host)
        {
            _pendingSnapshotPeers.Enqueue(peer);
        }

        peer.readThread = new Thread(() => ReadPeerLoop(peer, stream))
        {
            IsBackground = true,
            Name = "CoopPeerReadThread"
        };
        peer.readThread.Start();
    }

    private void ReadPeerLoop(PeerConnection peer, NetworkStream stream)
    {
        try
        {
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
            {
                while (_running && peer.alive)
                {
                    string line = reader.ReadLine();
                    if (line == null) break;
                    if (line.Length > 0) _incomingLines.Enqueue(line);
                }
            }
        }
        catch { }
        finally
        {
            peer.alive = false;
            try { peer.client?.Close(); } catch { }
            lock (_peersLock) { _peers.Remove(peer); }
        }
    }

    private void BroadcastLine(string line)
    {
        if (string.IsNullOrEmpty(line)) return;
        lock (_peersLock)
        {
            for (int i = _peers.Count - 1; i >= 0; i--)
            {
                PeerConnection peer = _peers[i];
                if (!peer.alive) { _peers.RemoveAt(i); continue; }
                try
                {
                    lock (peer.writeLock) { peer.writer.WriteLine(line); }
                }
                catch
                {
                    peer.alive = false;
                    _peers.RemoveAt(i);
                }
            }
        }
    }

    private void SendInitialSnapshotToPeer(PeerConnection peer)
    {
        if (peer == null || !peer.alive) return;
        SaveGameManager saveMgr = SaveGameManager.Instance != null ? SaveGameManager.Instance : FindAnyObjectByType<SaveGameManager>();
        if (saveMgr == null) return;

        string snapshotJson = saveMgr.CaptureSnapshotJson();
        if (string.IsNullOrEmpty(snapshotJson)) return;

        string line = JsonUtility.ToJson(new WireEnvelope
        {
            kind = "SNAPSHOT",
            cmdType = (int)ActiveMode,
            payload = snapshotJson
        });

        try
        {
            lock (peer.writeLock) { peer.writer.WriteLine(line); }
            Debug.Log($"[CoopSessionManager] Sent join-time village snapshot ({snapshotJson.Length} chars) to newly connected peer.");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[CoopSessionManager] Failed to send initial snapshot: {ex.Message}");
            peer.alive = false;
        }
    }

    private void ProcessIncomingLine(string line)
    {
        WireEnvelope env;
        try { env = JsonUtility.FromJson<WireEnvelope>(line); }
        catch { return; }

        if (env.kind == "SNAPSHOT" && Role == CoopSessionRole.Client)
        {
            ActiveMode = (LanGameMode)env.cmdType;
            FactionUtility.CoopAlliedPlayers = (ActiveMode == LanGameMode.SharedCoop);

            SaveGameManager saveMgr = SaveGameManager.Instance != null ? SaveGameManager.Instance : FindAnyObjectByType<SaveGameManager>();
            if (saveMgr != null)
            {
                _applyingRemoteCommand = true;
                try
                {
                    saveMgr.LoadFromSnapshotJson(env.payload, showStatusToast: false);
                }
                finally
                {
                    _applyingRemoteCommand = false;
                }
            }

            if (ActiveMode == LanGameMode.Versus1v1)
            {
                Vector3 p2Origin = EnsurePlayer2RivalBase();
                RTSCameraController camCtrl = FindAnyObjectByType<RTSCameraController>();
                camCtrl?.FocusOnPosition(p2Origin);
            }

            _awaitingInitialSnapshot = false;
            StatusMessage = ActiveMode == LanGameMode.Versus1v1
                ? "Connected (1v1 Ã¢â‚¬â€ Player 2 Northeast Base)"
                : "Connected (Co-op Ã¢â‚¬â€ Player 2 Synced)";
            InventoryHUD.ShowStatusMessage(
                ActiveMode == LanGameMode.Versus1v1
                    ? "1v1 Match Started! Defend your Northeast village & conquer across the river!"
                    : "Synced village state from Host!",
                3.2f);

            // Replay any live commands that arrived while waiting for the initial snapshot.
            while (_deferredCommands.Count > 0)
            {
                WireEnvelope queued = _deferredCommands.Dequeue();
                _applyingRemoteCommand = true;
                try
                {
                    ExecuteWireCommand((GameCommandType)queued.cmdType, queued.payload);
                }
                finally
                {
                    _applyingRemoteCommand = false;
                }
            }
            return;
        }

        if (env.kind == "TIME" && Role == CoopSessionRole.Client)
        {
            TimeSyncPayload ts = JsonUtility.FromJson<TimeSyncPayload>(env.payload);
            ActiveMode = (LanGameMode)ts.lanMode;
            FactionUtility.CoopAlliedPlayers = (ActiveMode == LanGameMode.SharedCoop);
            TimeManager tm = TimeManager.Instance;
            if (tm != null)
            {
                tm.currentDay = Mathf.Max(1, ts.currentDay);
                tm.currentMonth = Mathf.Max(1, ts.currentMonth);
                tm.timeOfDay = Mathf.Repeat(ts.timeOfDay, 1f);
                tm.speedMultiplier = ts.speedMultiplier;
            }
            if (WeatherManager.Instance != null)
            {
                WeatherManager.Instance.SetWeather((WeatherType)Mathf.Clamp(ts.currentWeather, 0, 3));
            }
            if (!string.IsNullOrEmpty(ts.pacingProfileName) && GamePacingProfile.Active.profileName != ts.pacingProfileName)
            {
                GamePacingProfile.SetActiveByName(ts.pacingProfileName);
            }
            return;
        }

        if (env.kind != "CMD") return;

        if (Role == CoopSessionRole.Client && _awaitingInitialSnapshot)
        {
            _deferredCommands.Enqueue(env);
            return;
        }

        // If Host receives a client command, echo it to all connected peers too so everyone stays in sync.
        if (Role == CoopSessionRole.Host)
        {
            BroadcastLine(line);
        }

        _applyingRemoteCommand = true;
        try
        {
            ExecuteWireCommand((GameCommandType)env.cmdType, env.payload);
        }
        finally
        {
            _applyingRemoteCommand = false;
        }
    }

    private static string SerializeCommand(IGameCommand cmd)
    {
        string payload = JsonUtility.ToJson(cmd);
        return JsonUtility.ToJson(new WireEnvelope
        {
            kind = "CMD",
            cmdType = (int)cmd.CommandType,
            payload = payload
        });
    }

    private static void ExecuteWireCommand(GameCommandType type, string payload)
    {
        switch (type)
        {
            case GameCommandType.MoveUnits:
            {
                MoveUnitsCmd cmd = JsonUtility.FromJson<MoveUnitsCmd>(payload);
                cmd.localUnits = ResolveVillagers(cmd.unitEntityIds);
                GameCommandDispatcher.ExecuteLocal(cmd);
                break;
            }
            case GameCommandType.AttackTarget:
            {
                AttackTargetCmd cmd = JsonUtility.FromJson<AttackTargetCmd>(payload);
                cmd.localUnits = ResolveVillagers(cmd.unitEntityIds);
                cmd.localTarget = ResolveEntity<EnemyUnit>(cmd.targetEntityId);
                GameCommandDispatcher.ExecuteLocal(cmd);
                break;
            }
            case GameCommandType.PlaceBuilding:
            {
                PlaceBuildingCmd cmd = JsonUtility.FromJson<PlaceBuildingCmd>(payload);
                if (BuildingPlacer.Instance != null)
                {
                    BuildingPlacer.Instance.PlaceBuildingByNameFromNetwork(cmd.buildingDefinitionName, cmd.position, cmd.rotation);
                }
                break;
            }
            case GameCommandType.AssignWorkplace:
            {
                AssignWorkplaceCmd cmd = JsonUtility.FromJson<AssignWorkplaceCmd>(payload);
                cmd.localUnits = ResolveVillagers(cmd.unitEntityIds);
                cmd.localConstructionSite = ResolveEntity<ConstructionSite>(cmd.workplaceEntityId);
                cmd.localWoodcutter = ResolveEntity<WoodcutterCampBuilding>(cmd.workplaceEntityId);
                cmd.localStoneCamp = ResolveEntity<StoneCampBuilding>(cmd.workplaceEntityId);
                cmd.localPasture = ResolveEntity<LivestockPastureBuilding>(cmd.workplaceEntityId);
                cmd.localStorage = ResolveEntity<StorageNode>(cmd.workplaceEntityId);
                cmd.localFisherman = ResolveEntity<FishermanHutBuilding>(cmd.workplaceEntityId);
                cmd.localForester = ResolveEntity<ForesterLodgeBuilding>(cmd.workplaceEntityId);
                cmd.localResearchHall = ResolveEntity<ResearchHallBuilding>(cmd.workplaceEntityId);
                BlacksmithProduction bs = ResolveEntity<BlacksmithProduction>(cmd.workplaceEntityId);
                ArmorerProduction arm = bs == null ? ResolveEntity<ArmorerProduction>(cmd.workplaceEntityId) : null;
                ShieldmakerProduction sm = (bs == null && arm == null) ? ResolveEntity<ShieldmakerProduction>(cmd.workplaceEntityId) : null;
                RefineryProduction rf = (bs == null && arm == null && sm == null) ? ResolveEntity<RefineryProduction>(cmd.workplaceEntityId) : null;
                cmd.localWorkshop = (IProductionWorkshop)bs ?? (IProductionWorkshop)arm ?? (IProductionWorkshop)sm ?? rf;
                GameCommandDispatcher.ExecuteLocal(cmd);
                break;
            }
            case GameCommandType.SetTradeRule:
            {
                SetTradeRuleCmd cmd = JsonUtility.FromJson<SetTradeRuleCmd>(payload);
                TradingPostBuilding tp = ResolveEntity<TradingPostBuilding>(cmd.tradingPostEntityId);
                if (tp != null && tp.autoTradeRules != null)
                {
                    for (int i = 0; i < tp.autoTradeRules.Count; i++)
                    {
                        if (tp.autoTradeRules[i] != null && tp.autoTradeRules[i].resource == cmd.resource)
                        {
                            cmd.localTradingPost = tp;
                            cmd.localRule = tp.autoTradeRules[i];
                            GameCommandDispatcher.ExecuteLocal(cmd);
                            break;
                        }
                    }
                }
                break;
            }
            case GameCommandType.Muster:
            {
                MusterCmd cmd = JsonUtility.FromJson<MusterCmd>(payload);
                cmd.localMusterManager = MusterManager.Instance;
                GameCommandDispatcher.ExecuteLocal(cmd);
                break;
            }
            case GameCommandType.Garrison:
            {
                GarrisonCmd cmd = JsonUtility.FromJson<GarrisonCmd>(payload);
                cmd.localUnits = ResolveVillagers(cmd.unitEntityIds);
                cmd.localDefense = ResolveEntity<DefensiveStructure>(cmd.defenseEntityId);
                GameCommandDispatcher.ExecuteLocal(cmd);
                break;
            }
            case GameCommandType.SetCitizenLoadout:
            {
                SetCitizenLoadoutCmd cmd = JsonUtility.FromJson<SetCitizenLoadoutCmd>(payload);
                cmd.localUnit = ResolveEntity<RTSVillager>(cmd.unitEntityId);
                GameCommandDispatcher.ExecuteLocal(cmd);
                break;
            }
            case GameCommandType.SetWorkshopConfig:
            {
                SetWorkshopConfigCmd cmd = JsonUtility.FromJson<SetWorkshopConfigCmd>(payload);
                cmd.localBlacksmith = ResolveEntity<BlacksmithProduction>(cmd.workshopEntityId);
                cmd.localArmorer = ResolveEntity<ArmorerProduction>(cmd.workshopEntityId);
                cmd.localShieldmaker = ResolveEntity<ShieldmakerProduction>(cmd.workshopEntityId);
                cmd.localRefinery = ResolveEntity<RefineryProduction>(cmd.workshopEntityId);
                GameCommandDispatcher.ExecuteLocal(cmd);
                break;
            }
            case GameCommandType.StartResearch:
            {
                StartResearchCmd cmd = JsonUtility.FromJson<StartResearchCmd>(payload);
                GameCommandDispatcher.ExecuteLocal(cmd);
                break;
            }
            case GameCommandType.AttackMoveUnits:
            {
                AttackMoveUnitsCmd cmd = JsonUtility.FromJson<AttackMoveUnitsCmd>(payload);
                cmd.localUnits = ResolveVillagers(cmd.unitEntityIds);
                cmd.localSiegeUnits = ResolveEntities<PlayerSiegeUnit>(cmd.siegeEntityIds);
                GameCommandDispatcher.ExecuteLocal(cmd);
                break;
            }
            case GameCommandType.HoldPosition:
            {
                HoldPositionCmd cmd = JsonUtility.FromJson<HoldPositionCmd>(payload);
                cmd.localUnits = ResolveVillagers(cmd.unitEntityIds);
                cmd.localSiegeUnits = ResolveEntities<PlayerSiegeUnit>(cmd.siegeEntityIds);
                GameCommandDispatcher.ExecuteLocal(cmd);
                break;
            }
            case GameCommandType.DemolishBuilding:
            {
                DemolishBuildingCmd cmd = JsonUtility.FromJson<DemolishBuildingCmd>(payload);
                cmd.localLandmark = ResolveEntity<LandmarkInfo>(cmd.buildingEntityId);
                GameCommandDispatcher.ExecuteLocal(cmd);
                break;
            }
            case GameCommandType.SetHouseBackyard:
            {
                SetHouseBackyardCmd cmd = JsonUtility.FromJson<SetHouseBackyardCmd>(payload);
                cmd.localHouse = ResolveEntity<HouseBuilding>(cmd.houseEntityId);
                GameCommandDispatcher.ExecuteLocal(cmd);
                break;
            }
            case GameCommandType.CancelResearch:
            {
                CancelResearchCmd cmd = JsonUtility.FromJson<CancelResearchCmd>(payload);
                GameCommandDispatcher.ExecuteLocal(cmd);
                break;
            }
            case GameCommandType.UpgradeBuilding:
            {
                UpgradeBuildingCmd cmd = JsonUtility.FromJson<UpgradeBuildingCmd>(payload);
                cmd.localLandmark = ResolveEntity<LandmarkInfo>(cmd.buildingEntityId);
                GameCommandDispatcher.ExecuteLocal(cmd);
                break;
            }
        }
    }

    private static RTSVillager[] ResolveVillagers(string[] ids)
    {
        if (ids == null || ids.Length == 0) return Array.Empty<RTSVillager>();
        RTSVillager[] all = FindObjectsByType<RTSVillager>();
        RTSVillager[] result = new RTSVillager[ids.Length];
        for (int i = 0; i < ids.Length; i++)
        {
            string targetId = ids[i];
            if (string.IsNullOrEmpty(targetId)) continue;
            for (int j = 0; j < all.Length; j++)
            {
                if (all[j] != null && GameCommandDispatcher.GetEntityId(all[j]) == targetId)
                {
                    result[i] = all[j];
                    break;
                }
            }
        }
        return result;
    }

    private static T[] ResolveEntities<T>(string[] ids) where T : Component
    {
        if (ids == null || ids.Length == 0) return Array.Empty<T>();
        T[] all = FindObjectsByType<T>();
        T[] result = new T[ids.Length];
        for (int i = 0; i < ids.Length; i++)
        {
            string targetId = ids[i];
            if (string.IsNullOrEmpty(targetId)) continue;
            for (int j = 0; j < all.Length; j++)
            {
                if (all[j] != null && GameCommandDispatcher.GetEntityId(all[j]) == targetId)
                {
                    result[i] = all[j];
                    break;
                }
            }
        }
        return result;
    }

    private static T ResolveEntity<T>(string entityId) where T : Component
    {
        if (string.IsNullOrEmpty(entityId)) return null;
        T[] all = FindObjectsByType<T>();
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && GameCommandDispatcher.GetEntityId(all[i]) == entityId)
            {
                return all[i];
            }
        }
        return null;
    }

    /// <summary>
    /// Spawns Player 2's Rival Village (Northeast clearing at EnemySpawnCamp / +130, 0, +126)
    /// with 3 deterministic Player-2 villagers (factionId = 2) and a starter Woodpile for 1v1 LAN matches.
    /// </summary>
    public static Vector3 EnsurePlayer2RivalBase()
    {
        GameObject camp = GameObject.Find("EnemySpawnCamp");
        Vector3 p2Origin = camp != null ? camp.transform.position : FactionUtility.GetCornerBasePosition(FactionUtility.Player2FactionId);
        p2Origin.y = TerrainUtility.SampleHeight(p2Origin);

        // Spawn 3 Player 2 starter villagers if not already present.
        RTSVillager[] existing = FindObjectsByType<RTSVillager>();
        int p2Count = 0;
        RTSVillager template = null;
        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i] == null) continue;
            if (existing[i].factionId == FactionUtility.Player2FactionId) p2Count++;
            else if (template == null && existing[i].IsAlive) template = existing[i];
        }

        if (p2Count == 0 && template != null)
        {
            Transform unitsParent = GameObject.Find("[Units]/Villagers")?.transform ?? template.transform.parent;
            Vector3[] offsets = { new Vector3(-3.5f, 0f, -3.5f), new Vector3(3.5f, 0f, -3.5f), new Vector3(0f, 0f, -5.0f) };
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector3 pos = p2Origin + offsets[i];
                pos.y = TerrainUtility.SampleHeight(pos) + 1.0f;
                GameObject clone = Instantiate(template.gameObject, pos, Quaternion.Euler(0f, 180f, 0f), unitsParent);
                clone.name = $"P2_Villager_{i + 1}";

                RTSVillager v = clone.GetComponent<RTSVillager>();
                if (v != null)
                {
                    v.factionId = FactionUtility.Player2FactionId;
                    v.isDynamicallySpawned = true;
                }

                SaveableEntity se = clone.GetComponent<SaveableEntity>();
                if (se != null) se.SetId($"p2_villager_{i + 1}");

                UnityEngine.AI.NavMeshAgent agent = clone.GetComponent<UnityEngine.AI.NavMeshAgent>();
                if (agent != null) agent.Warp(pos);
            }
        }

        return p2Origin;
    }
}
