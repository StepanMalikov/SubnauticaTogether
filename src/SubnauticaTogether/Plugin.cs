using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using SubnauticaTogether.Network;
using UnityEngine;

namespace SubnauticaTogether;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string PluginGuid = "com.stepan.subnauticatogether";
    public const string PluginName = "Subnautica Together";
    public const string PluginVersion = "0.5.0";

    internal static ManualLogSource Log = null!;
    private LobbyNetwork? _network;
    private ConfigEntry<KeyboardShortcut> _toggleWindowKey = null!;
    private readonly Dictionary<int, RemoteAvatar> _remotePlayers = new Dictionary<int, RemoteAvatar>();
    private readonly Dictionary<int, PlayerAnimationSnapshot> _pendingRemoteAnimations = new Dictionary<int, PlayerAnimationSnapshot>();
    private readonly Dictionary<int, List<PlayerAnimationTriggerEvent>> _pendingRemoteTriggers = new Dictionary<int, List<PlayerAnimationTriggerEvent>>();
    private readonly Dictionary<string, RemoteWorldMarker> _remoteWorldMarkers = new Dictionary<string, RemoteWorldMarker>();
    private readonly List<HostAddressOption> _hostAddresses = new List<HostAddressOption>();
    private readonly List<WorldObjectSnapshot> _latestWorldSnapshot = new List<WorldObjectSnapshot>();
    private readonly List<WorldObjectSnapshot> _latestBeaconSnapshot = new List<WorldObjectSnapshot>();
    private readonly WorldEntityTracker _worldEntityTracker = new WorldEntityTracker();
    private readonly Dictionary<ulong, ReplicatedEntityState> _replicatedWorldEntities = new Dictionary<ulong, ReplicatedEntityState>();
    private readonly Dictionary<ulong, Component> _hostPickupables = new Dictionary<ulong, Component>();
    private readonly Dictionary<ulong, Component> _replicatedPickupables = new Dictionary<ulong, Component>();
    private readonly HashSet<ulong> _spawnedPickupableReplicas = new HashSet<ulong>();
    private readonly HashSet<ulong> _pendingPickupableReplicaSpawns = new HashSet<ulong>();
    private readonly Dictionary<int, Vector3> _remotePlayerPositions = new Dictionary<int, Vector3>();
    private readonly Dictionary<int, float> _remotePlayerPositionTimes = new Dictionary<int, float>();
    private readonly Dictionary<ulong, PendingPickup> _pendingLocalPickups = new Dictionary<ulong, PendingPickup>();
    private ulong _nextPickupRequestId;
    private ulong _nextWorldDropRequestId;
    private static bool _executingApprovedPickup;
    private readonly Dictionary<ulong, int> _mapEntityIds = new Dictionary<ulong, int>();
    private int _nextMapEntityId = int.MinValue;
    private string _friendAddress = "";
    private bool _addressListOpen;
    private int _selectedHostAddress;
    private string _roomCode = "";
    private string _status = "Not connected";
    private bool _windowOpen;
    private bool _worldMapOpen;
    private int _menuPage;
    private bool _guiLogged;
    private Rect _windowRect = new Rect(20f, 70f, 410f, 470f);
    private Rect _worldMapRect = new Rect(20f, 70f, 390f, 390f);
    private Transform? _localPlayer;
    private float _nextPlayerLookup;
    private float _nextPoseSend;
    private float _nextAnimationSend;
    private uint _animationSequence;
    private float _nextWorldSync;
    private float _nextMapMarkerSend;
    private Vector3 _lastLocalPosePosition;
    private float _lastLocalPoseTime;
    private bool _hasLocalPoseSample;
    private bool _inventoryApiDumped;
    private float _nextInventoryApiCheck;
    private bool _inventoryDirty;
    private bool _inventoryConnectionWasActive;
    private float _nextInventorySnapshotTime;
    private uint _inventorySnapshotSequence;
    private bool _menuApiDumped;
    private float _nextMenuApiCheck;
    private static Plugin? _instance;
    private object? _harmony;
    private Transform? _nativeMenuButtons;
    private GameObject? _nativeNetworkButton;
    private readonly List<GameObject> _nativeOriginalButtons = new List<GameObject>();
    private readonly List<GameObject> _nativePageObjects = new List<GameObject>();
    private readonly List<GameObject> _nativeMainPage = new List<GameObject>();
    private readonly List<GameObject> _nativeHostPage = new List<GameObject>();
    private readonly List<GameObject> _nativeJoinPage = new List<GameObject>();
    private readonly Dictionary<GameObject, Action> _nativeButtonFallbacks = new Dictionary<GameObject, Action>();
    private GameObject? _nativeMainStatus;
    private GameObject? _nativeHostStatus;
    private GameObject? _nativeJoinStatus;
    private object? _nativeIpInput;
    private object? _nativeRoomInput;
    private bool _nativeMenuInjected;
    private Component? _nativeMenuOwner;
    private Component? _nativeRightSide;
    private GameObject? _nativeRightPanel;
    private GameObject? _nativeRightStatus;

    private void Awake()
    {
        Log = Logger;
        _instance = this;
        InstallMainMenuPatch();
        _toggleWindowKey = Config.Bind("General", "ToggleWindowKey", new KeyboardShortcut(KeyCode.F6), "Keyboard shortcut for showing or hiding the multiplayer window.");
        _network = new LobbyNetwork();
        _network.StatusChanged += message => { _status = message; Log.LogInfo(message); };
        _network.RemotePlayerMotionReceived += OnRemotePoseMotion;
        _network.RemoteAnimationReceived += OnRemoteAnimationReceived;
        _network.RemoteAnimationTriggerReceived += OnRemoteAnimationTriggerReceived;
        _network.RemotePlayerLeft += OnRemotePlayerLeft;
        _network.ConnectionLost += OnConnectionLost;
        _network.WorldPickupRequested += OnWorldPickupRequested;
        _network.WorldPickupResultReceived += OnWorldPickupResultReceived;
        _network.WorldPickupCommitted += OnWorldPickupCommitted;
        _network.WorldDropRequested += OnWorldDropRequested;
        _network.WorldSnapshotReceived += OnWorldSnapshot;
        _network.EntityStateReceived += OnReplicatedEntityState;
        _network.RemotePrivateInventorySnapshotReceived += (peerId, snapshot) =>
            Log.LogInfo("Stored private inventory snapshot for peer " + peerId +
                " (" + snapshot.Stacks.Count + " slots).");
        InstallInventoryHooks();
        InstallAnimatorTriggerHooks();
        RefreshHostAddresses();
        Log.LogInfo($"{PluginName} {PluginVersion} loaded. Unity {Application.unityVersion}; game {Application.version}.");
    }

    private void Update()
    {
        _network?.PollEvents();
        ProcessPendingPickupTimeouts();
        ProcessNativeButtonFallbackClicks();
        ProcessInventorySnapshotSync();
        RefreshNativeMenuStatus();

        // Discover the exact main-menu API and live hierarchy in this game build.
        // This is intentionally diagnostic-only until the runtime signatures and
        // menu lifecycle are known; it avoids injecting a fragile duplicate UI.
        if (!_menuApiDumped && _localPlayer == null && Time.unscaledTime >= _nextMenuApiCheck)
        {
            _nextMenuApiCheck = Time.unscaledTime + 2f;
            // Game types are loaded before the menu scene is instantiated. Do not
            // consume the one-shot diagnostic until actual menu components exist.
            if (HasLiveMainMenuInstances())
            {
                DumpMainMenuApi();
                _menuApiDumped = true;
            }
        }

        // Emit a one-time API map from the actual installed game build.
        // Inventory mutations are now observed through the verified runtime hooks;
        // this dump remains diagnostic and does not change game state.
        if (!_inventoryApiDumped && Time.unscaledTime >= _nextInventoryApiCheck)
        {
            _nextInventoryApiCheck = Time.unscaledTime + 2f;
            if (FindGameType("Inventory") != null)
            {
                DumpInventoryApi();
                _inventoryApiDumped = true;
            }
        }

        if (_localPlayer == null && Time.unscaledTime >= _nextPlayerLookup)
        {
            _localPlayer = FindLocalPlayerTransform();
            _nextPlayerLookup = Time.unscaledTime + 1f;
        }

        if (_network != null && _localPlayer != null && Time.unscaledTime >= _nextPoseSend)
        {
            Vector3 position = _localPlayer.position;
            float sampleTime = Time.unscaledTime;
            float sampleDelta = sampleTime - _lastLocalPoseTime;
            Vector3 velocity = new Vector3(0f, 0f, 0f);
            if (_hasLocalPoseSample && sampleDelta > 0.001f)
            {
                velocity = new Vector3(
                    Mathf.Clamp((position.x - _lastLocalPosePosition.x) / sampleDelta, -15f, 15f),
                    Mathf.Clamp((position.y - _lastLocalPosePosition.y) / sampleDelta, -15f, 15f),
                    Mathf.Clamp((position.z - _lastLocalPosePosition.z) / sampleDelta, -15f, 15f));
            }
            _network.SendLocalPose(position.x, position.y, position.z, _localPlayer.eulerAngles.y,
                velocity.x, velocity.y, velocity.z);
            _lastLocalPosePosition = position;
            _lastLocalPoseTime = sampleTime;
            _hasLocalPoseSample = true;
            _nextPoseSend = sampleTime + 0.1f;
        }

        // Mirror the real player's Animator parameters, rather than trying to
        // guess swimming/tool/vehicle states from position alone.
        if (_network != null && _localPlayer != null && Time.unscaledTime >= _nextAnimationSend)
        {
            PlayerAnimationSnapshot? animation = CaptureLocalAnimationSnapshot();
            if (animation != null)
            {
                if (_network.IsHost) _network.PublishLocalAnimationState(animation);
                else _network.SendLocalAnimationState(animation);
            }
            _nextAnimationSend = Time.unscaledTime + 0.1f;
        }

        if (_network != null && _localPlayer != null && Time.unscaledTime >= _nextMapMarkerSend)
        {
            if (!_network.IsHost)
            {
                List<WorldObjectSnapshot> sightings = ScanWorldObjects("Beacon", WorldObjectKind.Beacon, 96, 500f);
                _network.SendClientWorldSightings(sightings);
            }
            _nextMapMarkerSend = Time.unscaledTime + 2f;
        }

        if (_network != null && _network.IsHost && _localPlayer != null && Time.unscaledTime >= _nextWorldSync)
        {
            List<WorldObjectSnapshot> objects = ScanWorldObjects("Beacon", WorldObjectKind.Beacon, 96, 500f);
            _network.BroadcastWorldSnapshot(objects);
            SyncNearbyWorldEntities();
            _nextWorldSync = Time.unscaledTime + 2f;
        }

        foreach (RemoteAvatar avatar in _remotePlayers.Values)
            avatar.Smooth(Time.deltaTime);
        foreach (RemoteWorldMarker marker in _remoteWorldMarkers.Values)
            marker.Smooth(Time.deltaTime);
    }

    private static List<WorldObjectSnapshot> ScanWorldObjects(string typeName, WorldObjectKind kind, int limit, float maxDistance)
        => ScanWorldObjects(typeName, kind, limit, maxDistance, out _);

    private static List<WorldObjectSnapshot> ScanWorldObjects(string typeName, WorldObjectKind kind,
        int limit, float maxDistance, out bool scanSucceeded)
    {
        scanSucceeded = false;
        var result = new List<WorldObjectSnapshot>();
        Type? targetType = FindGameType(typeName);
        if (targetType == null) return result;

        UnityEngine.Object[] found;
        try
        {
            found = UnityEngine.Object.FindObjectsOfType(targetType);
            scanSucceeded = true;
        }
        catch { return result; }

        Transform? player = FindLocalPlayerTransform();
        Vector3 origin = player != null ? player.position : new Vector3(0f, 0f, 0f);
        float maxDistanceSquared = maxDistance * maxDistance;

        foreach (UnityEngine.Object item in found)
        {
            if (result.Count >= limit) break;
            Component? component = item as Component;
            if (component == null || component.transform == null) continue;
            Vector3 position = component.transform.position;
            float dx = position.x - origin.x;
            float dy = position.y - origin.y;
            float dz = position.z - origin.z;
            if ((dx * dx) + (dy * dy) + (dz * dz) > maxDistanceSquared) continue;

            string label = kind == WorldObjectKind.Beacon ? component.gameObject.name : component.GetType().Name;
            if (string.IsNullOrEmpty(label)) label = kind.ToString();
            result.Add(new WorldObjectSnapshot(-1, item.GetInstanceID(), kind, label,
                position.x, position.y, position.z, component.transform.eulerAngles.y));
        }
        return result;
    }

    private void SyncNearbyWorldEntities()
    {
        if (_network == null || !_network.IsHost || _localPlayer == null) return;

        List<WorldObjectSnapshot> creatures =
            ScanWorldObjectsNearPlayers("Creature", WorldObjectKind.Creature, 128, 300f, out bool creatureScanSucceeded);
        // A failed reflection lookup is not an empty world. Never despawn tracked
        // entities merely because a game type could not be inspected this frame.
        if (!creatureScanSucceeded) return;
        var seen = new HashSet<int>();

        foreach (WorldObjectSnapshot creature in creatures)
        {
            seen.Add(creature.ObjectId);
            ReplicatedEntityState state = _worldEntityTracker.Observe(
                creature.ObjectId, ReplicatedEntityKind.Creature, creature.Label,
                creature.X, creature.Y, creature.Z, creature.Yaw);
            _network.PublishEntityState(state);
        }

        bool pickupScanSucceeded = ScanPickupables(seen);
        if (pickupScanSucceeded)
        {
            foreach (ReplicatedEntityState despawn in _worldEntityTracker.CompleteScan(seen))
                _network.PublishEntityState(despawn);
        }
    }

    private List<WorldObjectSnapshot> ScanWorldObjectsNearPlayers(string typeName,
        WorldObjectKind kind, int limit, float maxDistance, out bool scanSucceeded)
    {
        scanSucceeded = false;
        var result = new List<WorldObjectSnapshot>();
        Type? targetType = FindGameType(typeName);
        if (targetType == null) return result;

        UnityEngine.Object[] found;
        try
        {
            found = UnityEngine.Object.FindObjectsOfType(targetType);
            scanSucceeded = true;
        }
        catch { return result; }

        float maxDistanceSquared = maxDistance * maxDistance;
        foreach (UnityEngine.Object item in found)
        {
            if (result.Count >= limit) break;
            Component? component = item as Component;
            if (component == null || component.transform == null) continue;
            Vector3 position = component.transform.position;
            if (!IsWithinAnyActivePlayerRange(position, maxDistanceSquared)) continue;

            string label = kind == WorldObjectKind.Beacon ? component.gameObject.name : component.GetType().Name;
            if (string.IsNullOrEmpty(label)) label = kind.ToString();
            result.Add(new WorldObjectSnapshot(-1, item.GetInstanceID(), kind, label,
                position.x, position.y, position.z, component.transform.eulerAngles.y));
        }
        return result;
    }

    private bool IsWithinAnyActivePlayerRange(Vector3 position, float maxDistanceSquared)
    {
        if (_localPlayer != null && IsWithinRange(position, _localPlayer.position, maxDistanceSquared))
            return true;

        foreach (KeyValuePair<int, Vector3> pair in _remotePlayerPositions)
        {
            if (!_remotePlayerPositionTimes.TryGetValue(pair.Key, out float sampleTime) ||
                Time.unscaledTime - sampleTime > 2f)
                continue;
            if (IsWithinRange(position, pair.Value, maxDistanceSquared))
                return true;
        }
        return false;
    }

    private static bool IsWithinRange(Vector3 position, Vector3 origin, float maxDistanceSquared)
    {
        float dx = position.x - origin.x;
        float dy = position.y - origin.y;
        float dz = position.z - origin.z;
        return dx * dx + dy * dy + dz * dz <= maxDistanceSquared;
    }

    private bool ScanPickupables(ISet<int> seen)
    {
        Type? pickupableType = FindGameType("Pickupable");
        if (pickupableType == null) return false;

        UnityEngine.Object[] found;
        try { found = UnityEngine.Object.FindObjectsOfType(pickupableType); }
        catch { return false; }

        _hostPickupables.Clear();
        const float maximumDistanceSquared = 300f * 300f;
        int scanned = 0;
        foreach (UnityEngine.Object item in found)
        {
            if (scanned++ >= 256) break;
            Component? pickupable = item as Component;
            if (pickupable == null || pickupable.transform == null ||
                !TryReadPickupable(pickupable, out string techName, out int techTypeId, out bool canPickup) ||
                !canPickup)
                continue;

            Vector3 position = pickupable.transform.position;
            if (!IsWithinAnyActivePlayerRange(position, maximumDistanceSquared)) continue;

            int instanceId = item.GetInstanceID();
            seen.Add(instanceId);
            ReplicatedEntityState state = _worldEntityTracker.Observe(instanceId,
                ReplicatedEntityKind.Item, techName, position.x, position.y, position.z,
                pickupable.transform.eulerAngles.y);
            _hostPickupables[state.NetworkId] = pickupable;
            _replicatedPickupables[state.NetworkId] = pickupable;
            _network?.PublishEntityState(state);
        }
        return true;
    }

    private static Type? FindGameType(string typeName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type? type = assembly.GetType(typeName, false);
            if (type != null) return type;
        }
        return null;
    }

    private void InstallInventoryHooks()
    {
        try
        {
            Type? harmonyType = FindGameType("HarmonyLib.Harmony");
            Type? harmonyMethodType = FindGameType("HarmonyLib.HarmonyMethod");
            Type? inventoryType = FindGameType("Inventory");
            Type? itemsContainerType = FindGameType("ItemsContainer");
            Type? equipmentType = FindGameType("Equipment");
            if (harmonyType == null || harmonyMethodType == null ||
                inventoryType == null || itemsContainerType == null || equipmentType == null)
            {
                Log.LogWarning("Inventory sync hooks unavailable: required Subnautica or Harmony types were not found.");
                return;
            }

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static |
                BindingFlags.Public | BindingFlags.NonPublic;
            if (_harmony == null)
                _harmony = Activator.CreateInstance(harmonyType, new object[] { PluginGuid + ".Inventory" });

            MethodInfo? patchMethod = harmonyType.GetMethods(flags).FirstOrDefault(method =>
                method.Name == "Patch" && method.GetParameters().Length == 5);
            MethodInfo? postfix = typeof(Plugin).GetMethod(nameof(InventoryMutationPostfix),
                BindingFlags.Static | BindingFlags.NonPublic);
            if (_harmony == null || patchMethod == null || postfix == null)
            {
                Log.LogWarning("Inventory sync hooks unavailable: Harmony Patch API could not be resolved.");
                return;
            }

            int installed = 0;
            installed += PatchInventoryMethod(inventoryType, "OnAddItem",
                new[] { "InventoryItem" }, patchMethod, harmonyMethodType, postfix);
            installed += PatchInventoryMethod(inventoryType, "OnRemoveItem",
                new[] { "InventoryItem" }, patchMethod, harmonyMethodType, postfix);
            installed += PatchInventoryMethod(inventoryType, "OnEquip",
                new[] { "String", "InventoryItem" }, patchMethod, harmonyMethodType, postfix);
            installed += PatchInventoryMethod(inventoryType, "OnUnequip",
                new[] { "String", "InventoryItem" }, patchMethod, harmonyMethodType, postfix);
            installed += PatchInventoryMethod(itemsContainerType, "NotifyAddItem",
                new[] { "InventoryItem" }, patchMethod, harmonyMethodType, postfix);
            installed += PatchInventoryMethod(itemsContainerType, "NotifyRemoveItem",
                new[] { "InventoryItem" }, patchMethod, harmonyMethodType, postfix);
            installed += PatchInventoryMethod(equipmentType, "NotifyEquip",
                new[] { "String", "InventoryItem" }, patchMethod, harmonyMethodType, postfix);
            installed += PatchInventoryMethod(equipmentType, "NotifyUnequip",
                new[] { "String", "InventoryItem" }, patchMethod, harmonyMethodType, postfix);

            Type? pickupableType = FindGameType("Pickupable");
            if (pickupableType != null)
                installed += PatchPickupableDrop(pickupableType, patchMethod, harmonyMethodType);

            Log.LogInfo("Installed " + installed + " inventory mutation hooks.");
        }
        catch (Exception exception)
        {
            Log.LogWarning("Could not install inventory mutation hooks: " + exception);
        }
    }

    private int PatchPickupableDrop(Type pickupableType, MethodInfo patchMethod, Type harmonyMethodType)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        MethodInfo? target = pickupableType.GetMethods(flags).FirstOrDefault(method =>
            method.Name == "Drop" && method.GetParameters().Length == 3);
        MethodInfo? postfix = typeof(Plugin).GetMethod(nameof(PickupableDropPostfix),
            BindingFlags.Static | BindingFlags.NonPublic);
        if (target == null || postfix == null)
        {
            Log.LogWarning("Pickupable.Drop(3 parameters) was not found; world drop sync is unavailable.");
            return 0;
        }

        try
        {
            object? harmonyMethod = Activator.CreateInstance(harmonyMethodType, new object[] { postfix });
            if (harmonyMethod == null) return 0;
            patchMethod.Invoke(_harmony, new object?[] { target, null, harmonyMethod, null, null });
            Log.LogInfo("Hooked Pickupable.Drop for multiplayer world-drop synchronization.");
            return 1;
        }
        catch (Exception exception)
        {
            Log.LogWarning("Could not hook Pickupable.Drop: " + exception.GetBaseException().Message);
            return 0;
        }
    }

    private static void PickupableDropPostfix(object __instance)
    {
        try
        {
            Component? pickupable = __instance as Component;
            if (pickupable == null ||
                !TryReadPickupable(pickupable, out string techName, out int techTypeId, out bool canPickup) ||
                !canPickup)
                return;
            _instance?.HandleNativePickupableDrop(pickupable, techName);
        }
        catch (Exception exception)
        {
            Log.LogWarning("Could not process native item drop: " +
                exception.GetBaseException().Message);
        }
    }

    private void HandleNativePickupableDrop(Component pickupable, string techName)
    {
        if (_network == null || pickupable == null || pickupable.transform == null) return;
        Vector3 position = pickupable.transform.position;
        float yaw = pickupable.transform.eulerAngles.y;

        if (_network.IsHost)
        {
            RegisterHostDroppedPickupable(pickupable, techName);
            return;
        }

        if (!_network.IsConnected) return;
        _network.SendWorldDropRequest(new WorldDropRequest(
            ++_nextWorldDropRequestId, techName,
            position.x, position.y, position.z, yaw));
    }

    private void RegisterHostDroppedPickupable(Component pickupable, string techName)
    {
        if (_network == null || !_network.IsHost || pickupable == null ||
            pickupable.transform == null) return;
        Vector3 position = pickupable.transform.position;
        ReplicatedEntityState state = _worldEntityTracker.Observe(
            pickupable.GetInstanceID(), ReplicatedEntityKind.Item, techName,
            position.x, position.y, position.z, pickupable.transform.eulerAngles.y);
        _hostPickupables[state.NetworkId] = pickupable;
        _replicatedPickupables[state.NetworkId] = pickupable;
        _network.PublishEntityState(state);
    }

    private void OnWorldDropRequested(int peerId, WorldDropRequest request)
    {
        if (_network == null || !_network.IsHost ||
            !_remotePlayerPositions.TryGetValue(peerId, out Vector3 playerPosition) ||
            !_remotePlayerPositionTimes.TryGetValue(peerId, out float poseTime) ||
            Time.unscaledTime - poseTime > 1f)
            return;

        float dx = request.X - playerPosition.x;
        float dy = request.Y - playerPosition.y;
        float dz = request.Z - playerPosition.z;
        if (dx * dx + dy * dy + dz * dz > 25f)
        {
            Log.LogWarning("Rejected remote item drop outside the player's interaction range.");
            return;
        }

        if (!_network.TryConsumePeerInventoryItem(peerId, request.TechType))
        {
            Log.LogWarning("Rejected remote item drop: owner inventory did not contain " + request.TechType + ".");
            return;
        }

        try
        {
            MethodInfo? startCoroutine = GetType().GetMethods(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(method =>
                {
                    if (method.Name != "StartCoroutine") return false;
                    ParameterInfo[] parameters = method.GetParameters();
                    return parameters.Length == 1 &&
                        typeof(IEnumerator).IsAssignableFrom(parameters[0].ParameterType);
                });
            if (startCoroutine == null)
                throw new MissingMethodException("MonoBehaviour.StartCoroutine(IEnumerator) was not found.");
            startCoroutine.Invoke(this, new object[] { SpawnAuthoritativeDroppedPickupable(request) });
        }
        catch (Exception exception)
        {
            Log.LogWarning("Could not start authoritative item drop: " +
                exception.GetBaseException().Message);
        }
    }

    private IEnumerator SpawnAuthoritativeDroppedPickupable(WorldDropRequest request)
    {
        Type? craftDataType = FindGameType("CraftData");
        Type? techType = FindGameType("TechType");
        Type? pickupableType = FindGameType("Pickupable");
        object? prefabTask = null;
        try
        {
            if (craftDataType == null || techType == null || pickupableType == null)
                throw new InvalidOperationException("CraftData, TechType or Pickupable type was unavailable.");
            object techTypeValue = Enum.Parse(techType, request.TechType, true);
            MethodInfo? loadMethod = craftDataType.GetMethods(
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(method =>
                {
                    if (method.Name != "GetPrefabForTechTypeAsync") return false;
                    ParameterInfo[] parameters = method.GetParameters();
                    return parameters.Length >= 1 && parameters.Length <= 2 &&
                        parameters[0].ParameterType == techType &&
                        (parameters.Length == 1 || parameters[1].ParameterType == typeof(bool));
                });
            if (loadMethod == null)
                throw new MissingMethodException("CraftData.GetPrefabForTechTypeAsync was not found.");
            ParameterInfo[] loadParameters = loadMethod.GetParameters();
            prefabTask = loadMethod.Invoke(null, loadParameters.Length == 1
                ? new object?[] { techTypeValue }
                : new object?[] { techTypeValue, true });
            if (prefabTask == null) throw new InvalidOperationException("CraftData returned a null prefab task.");
        }
        catch (Exception exception)
        {
            Log.LogWarning("Could not load dropped item prefab " + request.TechType + ": " +
                exception.GetBaseException().Message);
            yield break;
        }

        while (true)
        {
            object? completed = GetMember(prefabTask, "IsCompleted") ??
                GetMember(prefabTask, "isDone") ?? GetMember(prefabTask, "IsDone");
            if (completed == null || Convert.ToBoolean(completed)) break;
            yield return null;
        }

        GameObject? prefab = GetMember(prefabTask, "Result") as GameObject ??
            GetMember(prefabTask, "result") as GameObject;
        if (prefab == null)
        {
            MethodInfo? getResult = prefabTask.GetType().GetMethod("GetResult",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, Type.EmptyTypes, null);
            if (getResult != null)
                prefab = getResult.Invoke(prefabTask, null) as GameObject;
        }
        if (prefab == null)
        {
            Log.LogWarning("Dropped item prefab load returned no object for " + request.TechType + ".");
            yield break;
        }

        GameObject clone;
        Component? pickupable;
        try
        {
            clone = UnityEngine.Object.Instantiate(prefab);
            clone.name = "SubnauticaTogether_Dropped_" + request.RequestId.ToString("X16");
            clone.transform.position = new Vector3(request.X, request.Y, request.Z);
            clone.transform.rotation = Quaternion.Euler(0f, request.Yaw, 0f);
            pickupable = GetComponentByType(clone, pickupableType!);
            if (pickupable == null)
            {
                UnityEngine.Object.Destroy(clone);
                throw new InvalidOperationException("Dropped prefab has no Pickupable component.");
            }
        }
        catch (Exception exception)
        {
            Log.LogWarning("Could not instantiate dropped item " + request.TechType + ": " +
                exception.GetBaseException().Message);
            yield break;
        }

        RegisterHostDroppedPickupable(pickupable, request.TechType);
    }

    private int PatchInventoryMethod(Type targetType, string methodName,
        string[] parameterTypeNames, MethodInfo patchMethod, Type harmonyMethodType, MethodInfo postfix)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        MethodInfo? target = targetType.GetMethods(flags).FirstOrDefault(method =>
        {
            if (method.Name != methodName) return false;
            ParameterInfo[] parameters = method.GetParameters();
            if (parameters.Length != parameterTypeNames.Length) return false;
            for (int i = 0; i < parameters.Length; i++)
                if (!string.Equals(parameters[i].ParameterType.Name, parameterTypeNames[i], StringComparison.Ordinal))
                    return false;
            return true;
        });

        if (target == null)
        {
            Log.LogWarning("Inventory hook target not found: " + targetType.Name + "." + methodName);
            return 0;
        }

        try
        {
            object? harmonyMethod = Activator.CreateInstance(harmonyMethodType, new object[] { postfix });
            if (harmonyMethod == null) return 0;
            patchMethod.Invoke(_harmony, new object?[] { target, null, harmonyMethod, null, null });
            Log.LogInfo("Hooked " + targetType.Name + "." + target);
            return 1;
        }
        catch (Exception exception)
        {
            Log.LogWarning("Could not hook " + targetType.Name + "." + methodName + ": " +
                exception.GetBaseException().Message);
            return 0;
        }
    }

    private static void InventoryMutationPostfix(object __instance)
    {
        _instance?.ScheduleInventorySnapshot();
    }

    private void InstallAnimatorTriggerHooks()
    {
        Type? animatorType = FindGameType("UnityEngine.Animator");
        Type? harmonyType = FindGameType("HarmonyLib.Harmony");
        Type? harmonyMethodType = FindGameType("HarmonyLib.HarmonyMethod");
        if (animatorType == null || harmonyType == null || harmonyMethodType == null || _harmony == null)
        {
            Log.LogWarning("Animator trigger relay unavailable: Animator or Harmony was not found.");
            return;
        }

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static |
            BindingFlags.Public | BindingFlags.NonPublic;
        MethodInfo? patchMethod = harmonyType.GetMethods(flags).FirstOrDefault(method =>
            method.Name == "Patch" && method.GetParameters().Length == 5);
        MethodInfo? integerPostfix = typeof(Plugin).GetMethod(nameof(AnimatorSetTriggerByIdPostfix),
            BindingFlags.Static | BindingFlags.NonPublic);
        MethodInfo? stringPostfix = typeof(Plugin).GetMethod(nameof(AnimatorSetTriggerByNamePostfix),
            BindingFlags.Static | BindingFlags.NonPublic);
        if (patchMethod == null || integerPostfix == null || stringPostfix == null)
        {
            Log.LogWarning("Animator trigger relay unavailable: Harmony Patch API was not found.");
            return;
        }

        int installed = 0;
        installed += PatchInventoryMethod(animatorType, "SetTrigger",
            new[] { "Int32" }, patchMethod, harmonyMethodType, integerPostfix);
        installed += PatchInventoryMethod(animatorType, "SetTrigger",
            new[] { "String" }, patchMethod, harmonyMethodType, stringPostfix);
        Log.LogInfo("Installed " + installed + " local Animator trigger hooks.");
    }

    private static void AnimatorSetTriggerByIdPostfix(object __instance, int id)
    {
        _instance?.HandleLocalAnimatorTrigger(__instance as Animator, id);
    }

    private static void AnimatorSetTriggerByNamePostfix(object __instance, string name)
    {
        if (string.IsNullOrEmpty(name)) return;
        Type? animatorType = FindGameType("UnityEngine.Animator");
        MethodInfo? hashMethod = animatorType?.GetMethod("StringToHash",
            BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
        if (hashMethod == null) return;
        try
        {
            int hash = Convert.ToInt32(hashMethod.Invoke(null, new object[] { name }));
            _instance?.HandleLocalAnimatorTrigger(__instance as Animator, hash);
        }
        catch { }
    }

    private void HandleLocalAnimatorTrigger(Animator? animator, int nameHash)
    {
        if (animator == null || nameHash == 0 || _network == null || !_network.IsConnected)
            return;

        Transform? player = _localPlayer ?? FindLocalPlayerTransform();
        if (player == null) return;
        Transform? body = player.Find("body");
        if (body == null)
        {
            foreach (Transform child in player.GetComponentsInChildren<Transform>(true))
            {
                if (child != player && string.Equals(child.name, "body", StringComparison.OrdinalIgnoreCase))
                {
                    body = child;
                    break;
                }
            }
        }
        if (body == null) return;

        Animator[] animators = body.GetComponentsInChildren<Animator>(true);
        int animatorIndex = -1;
        for (int i = 0; i < animators.Length && i < PlayerAnimationSnapshot.MaximumAnimators; i++)
            if (animators[i] == animator) { animatorIndex = i; break; }
        if (animatorIndex < 0) return;

        var trigger = new PlayerAnimationTriggerEvent((byte)animatorIndex, nameHash);
        if (_network.IsHost) _network.PublishLocalAnimationTrigger(trigger);
        else _network.SendLocalAnimationTrigger(trigger);
    }

    private void ScheduleInventorySnapshot()
    {
        if (_network == null || _network.IsHost) return;
        _inventoryDirty = true;
        _nextInventorySnapshotTime = Time.unscaledTime + 0.15f;
    }

    private void ProcessInventorySnapshotSync()
    {
        if (_network == null) return;

        bool connected = _network.IsConnected;
        if (connected && !_inventoryConnectionWasActive && !_network.IsHost)
            ScheduleInventorySnapshot();
        _inventoryConnectionWasActive = connected;

        if (!_inventoryDirty || !connected || _network.IsHost ||
            Time.unscaledTime < _nextInventorySnapshotTime || _localPlayer == null)
            return;

        PlayerInventorySnapshot? snapshot = CaptureLocalInventorySnapshot();
        if (snapshot == null) return;

        _inventoryDirty = false;
        _network.SendLocalPrivateInventorySnapshot(snapshot);
    }

    private PlayerInventorySnapshot? CaptureLocalInventorySnapshot()
    {
        Type? inventoryType = FindGameType("Inventory");
        if (inventoryType == null) return null;

        object? inventory = null;
        try
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            MethodInfo? getter = inventoryType.GetMethod("Get", flags, null, Type.EmptyTypes, null);
            if (getter != null) inventory = getter.Invoke(null, null);
            if (inventory == null)
                inventory = inventoryType.GetField("main", flags)?.GetValue(null);
        }
        catch (Exception exception)
        {
            Log.LogWarning("Could not access local inventory: " + exception.GetBaseException().Message);
            return null;
        }
        if (inventory == null) return null;

        object? container = GetMember(inventory, "container");
        object? equipment = GetMember(inventory, "equipment");
        if (container == null) return null;

        int width = ReadPositiveInt(container, "sizeX", 6);
        int height = ReadPositiveInt(container, "sizeY", 8);
        if (width > PlayerInventorySnapshot.MaximumSlots) width = 8;
        int equipmentOffset = Math.Min(63, Math.Max(48, width * height));

        var stacks = new List<InventoryStack>(PlayerInventorySnapshot.MaximumStacks);
        var occupiedSlots = new HashSet<int>();
        AddInventoryContainerItems(container, stacks, occupiedSlots, width, 0, true);
        if (equipment != null && stacks.Count < PlayerInventorySnapshot.MaximumStacks)
            AddInventoryContainerItems(equipment, stacks, occupiedSlots, 1, equipmentOffset, false);

        int mainCapacity = Math.Max(1, Math.Min(PlayerInventorySnapshot.MaximumSlots, width * height));
        return new PlayerInventorySnapshot(++_inventorySnapshotSequence, stacks, mainCapacity);
    }

    private static int ReadPositiveInt(object source, string memberName, int fallback)
    {
        try
        {
            int value = Convert.ToInt32(GetMember(source, memberName));
            return value > 0 ? value : fallback;
        }
        catch { return fallback; }
    }

    private static void AddInventoryContainerItems(object source,
        List<InventoryStack> stacks, HashSet<int> occupiedSlots,
        int width, int slotOffset, bool useGridPosition)
    {
        IEnumerable? enumerable = source as IEnumerable;
        if (enumerable == null) return;

        int fallbackSlot = slotOffset;
        foreach (object? item in enumerable)
        {
            if (item == null || stacks.Count >= PlayerInventorySnapshot.MaximumStacks)
                continue;

            string techType = Convert.ToString(GetMember(item, "techType")) ?? string.Empty;
            if (string.IsNullOrWhiteSpace(techType) || techType == "None")
                continue;

            int slot = -1;
            if (useGridPosition)
            {
                try
                {
                    int x = Convert.ToInt32(GetMember(item, "x"));
                    int y = Convert.ToInt32(GetMember(item, "y"));
                    if (x >= 0 && x < width && y >= 0)
                        slot = y * width + x;
                }
                catch { }
            }

            if (slot < 0 || slot >= PlayerInventorySnapshot.MaximumSlots ||
                occupiedSlots.Contains(slot))
            {
                while (fallbackSlot < PlayerInventorySnapshot.MaximumSlots &&
                    occupiedSlots.Contains(fallbackSlot))
                    fallbackSlot++;
                slot = fallbackSlot++;
            }
            if (slot < 0 || slot >= PlayerInventorySnapshot.MaximumSlots)
                continue;

            int itemWidth = useGridPosition ? Math.Min(8, ReadPositiveInt(item, "width", 1)) : 1;
            int itemHeight = useGridPosition ? Math.Min(8, ReadPositiveInt(item, "height", 1)) : 1;
            occupiedSlots.Add(slot);
            stacks.Add(new InventoryStack(slot, techType, 1, itemWidth, itemHeight));
        }
    }

    private static bool HasLiveMainMenuInstances()
    {
        string[] candidates =
        {
            "uGUI_MainMenu", "MainMenuPrimaryOption", "MainMenuGroup",
            "MainMenuPrimaryOptionsMenu", "MainMenuController"
        };

        foreach (string typeName in candidates)
        {
            Type? type = FindGameType(typeName);
            if (type == null) continue;
            try
            {
                UnityEngine.Object[] instances = UnityEngine.Object.FindObjectsOfType(type);
                if (instances != null && instances.Length > 0) return true;
            }
            catch { }
        }
        return false;
    }

    private void InstallMainMenuPatch()
    {
        try
        {
            Type? harmonyType = FindGameType("HarmonyLib.Harmony");
            Type? harmonyMethodType = FindGameType("HarmonyLib.HarmonyMethod");
            Type? menuType = FindGameType("uGUI_MainMenu");
            if (harmonyType == null || harmonyMethodType == null || menuType == null)
            {
                Log.LogWarning("Native menu patch unavailable: Harmony or uGUI_MainMenu type was not found.");
                return;
            }

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static |
                BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo? awake = menuType.GetMethod("Awake", flags);
            MethodInfo? postfix = typeof(Plugin).GetMethod(nameof(MainMenuAwakePostfix),
                BindingFlags.Static | BindingFlags.NonPublic);
            if (awake == null || postfix == null)
            {
                Log.LogWarning("Native menu patch unavailable: uGUI_MainMenu.Awake or postfix method was not found.");
                return;
            }

            object? harmony = Activator.CreateInstance(harmonyType, new object[] { PluginGuid });
            object? harmonyMethod = Activator.CreateInstance(harmonyMethodType, new object[] { postfix });
            MethodInfo? patchMethod = null;
            foreach (MethodInfo candidate in harmonyType.GetMethods(flags))
            {
                if (candidate.Name == "Patch" && candidate.GetParameters().Length == 5)
                {
                    patchMethod = candidate;
                    break;
                }
            }
            if (harmony == null || harmonyMethod == null || patchMethod == null)
            {
                Log.LogWarning("Native menu patch unavailable: Harmony Patch API could not be resolved.");
                return;
            }

            patchMethod.Invoke(harmony, new object?[] { awake, null, harmonyMethod, null, null });
            _harmony = harmony;
            InstallPickupableClickPatch(harmony, harmonyType, harmonyMethodType, patchMethod);
            Log.LogInfo("Installed native main-menu patch on uGUI_MainMenu.Awake.");

            // Also handle the uncommon case where the menu was created before
            // this plugin finished initializing.
            UnityEngine.Object[] liveMenus = UnityEngine.Object.FindObjectsOfType(menuType);
            foreach (UnityEngine.Object item in liveMenus)
            {
                Component? component = item as Component;
                if (component != null) InjectNativeMainMenu(component);
            }
        }
        catch (Exception exception)
        {
            Log.LogWarning("Could not install native main-menu patch: " + exception);
        }
    }

    private void InstallPickupableClickPatch(object harmony, Type harmonyType,
        Type harmonyMethodType, MethodInfo patchMethod)
    {
        Type? pickupableType = FindGameType("Pickupable");
        if (pickupableType == null)
        {
            Log.LogWarning("World pickup interception unavailable: Pickupable type was not found.");
            return;
        }

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        MethodInfo? onHandClick = pickupableType.GetMethods(flags).FirstOrDefault(method =>
            method.Name == "OnHandClick" && method.GetParameters().Length == 1);
        MethodInfo? prefix = typeof(Plugin).GetMethod(nameof(PickupableOnHandClickPrefix),
            BindingFlags.Static | BindingFlags.NonPublic);
        if (onHandClick == null || prefix == null)
        {
            Log.LogWarning("World pickup interception unavailable: Pickupable.OnHandClick signature was not found.");
            return;
        }

        object? harmonyPrefix = Activator.CreateInstance(harmonyMethodType, new object[] { prefix });
        if (harmonyPrefix == null)
        {
            Log.LogWarning("World pickup interception unavailable: HarmonyMethod could not be created.");
            return;
        }

        patchMethod.Invoke(harmony, new object?[] { onHandClick, harmonyPrefix, null, null, null });
        Log.LogInfo("Installed host-authorized world pickup interception on Pickupable.OnHandClick.");
    }

    private static bool PickupableOnHandClickPrefix(object __instance, object[] __args)
    {
        if (_executingApprovedPickup) return true;
        Plugin? plugin = _instance;
        Component? pickupable = __instance as Component;
        if (plugin == null || pickupable == null) return true;
        return plugin.HandleNetworkPickupClick(pickupable, __args);
    }

    private bool HandleNetworkPickupClick(Component pickupable, object[] arguments)
    {
        if (_network == null || _network.IsHost || !_network.IsConnected)
            return true;

        if (!TryReadPickupable(pickupable, out string techName, out int techTypeId, out bool canPickup))
            return false;
        if (!canPickup) return true;
        try
        {
            MethodInfo? allowed = pickupable.GetType().GetMethod("AllowedToPickUp",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, Type.EmptyTypes, null);
            if (allowed != null && !Convert.ToBoolean(allowed.Invoke(pickupable, null)))
                return true;
        }
        catch { return true; }

        ReplicatedEntityState? match = null;
        float bestDistanceSquared = 6.25f;
        Vector3 localPosition = pickupable.transform.position;
        foreach (ReplicatedEntityState state in _replicatedWorldEntities.Values)
        {
            if (state.Kind != ReplicatedEntityKind.Item ||
                !string.Equals(state.Payload, techName, StringComparison.Ordinal))
                continue;
            float dx = localPosition.x - state.X;
            float dy = localPosition.y - state.Y;
            float dz = localPosition.z - state.Z;
            float distanceSquared = dx * dx + dy * dy + dz * dz;
            if (distanceSquared > bestDistanceSquared) continue;
            bestDistanceSquared = distanceSquared;
            match = state;
        }

        if (match == null)
        {
            _status = "Предмет ещё не синхронизирован с сервером";
            return false;
        }

        if (_pendingLocalPickups.Values.Any(pending => pending.NetworkId == match.NetworkId))
        {
            _status = "Подбор этого предмета уже ожидает подтверждения сервера";
            return false;
        }

        if (_nextPickupRequestId == ulong.MaxValue) _nextPickupRequestId = 0;
        ulong requestId = ++_nextPickupRequestId;
        if (requestId == 0) requestId = ++_nextPickupRequestId;
        var request = new WorldPickupRequest(requestId, match.NetworkId);
        _pendingLocalPickups[requestId] = new PendingPickup(
            pickupable, arguments, techTypeId, match.NetworkId);
        _network.SendWorldPickupRequest(request);
        _status = "Проверка подбора предмета сервером…";
        return false;
    }

    private void RemoveLocalPickupableReplica(ReplicatedEntityState state)
    {
        if (_replicatedPickupables.TryGetValue(state.NetworkId, out Component? replica))
        {
            _replicatedPickupables.Remove(state.NetworkId);
            _spawnedPickupableReplicas.Remove(state.NetworkId);
            if (replica != null) UnityEngine.Object.Destroy(replica.gameObject);
            return;
        }

        Type? pickupableType = FindGameType("Pickupable");
        if (pickupableType == null) return;
        UnityEngine.Object[] found;
        try { found = UnityEngine.Object.FindObjectsOfType(pickupableType); }
        catch { return; }

        Component? nearest = null;
        float nearestDistanceSquared = 2.25f;
        foreach (UnityEngine.Object item in found)
        {
            Component? pickupable = item as Component;
            if (pickupable == null || pickupable.transform == null ||
                !TryReadPickupable(pickupable, out string techName, out int techTypeId, out bool canPickup) ||
                !string.Equals(techName, state.Payload, StringComparison.Ordinal))
                continue;

            Vector3 position = pickupable.transform.position;
            float dx = position.x - state.X;
            float dy = position.y - state.Y;
            float dz = position.z - state.Z;
            float distanceSquared = dx * dx + dy * dy + dz * dz;
            if (distanceSquared < nearestDistanceSquared)
            {
                nearestDistanceSquared = distanceSquared;
                nearest = pickupable;
            }
        }
        if (nearest != null)
            UnityEngine.Object.Destroy(nearest.gameObject);
    }

    private void OnWorldPickupRequested(int peerId, WorldPickupRequest request)
    {
        if (_network == null || !_network.IsHost) return;
        if (!_hostPickupables.TryGetValue(request.NetworkId, out Component? component) ||
            component == null ||
            !_remotePlayerPositions.TryGetValue(peerId, out Vector3 playerPosition) ||
            !_remotePlayerPositionTimes.TryGetValue(peerId, out float poseTime) ||
            Time.unscaledTime - poseTime > 1f ||
            !_network.CanPeerReceivePickup(peerId) ||
            !TryReadPickupable(component, out string techName, out int techTypeId, out bool canPickup) ||
            !canPickup ||
            !_replicatedWorldEntities.TryGetValue(request.NetworkId, out ReplicatedEntityState? state) ||
            state.Kind != ReplicatedEntityKind.Item ||
            !string.Equals(state.Payload, techName, StringComparison.Ordinal))
        {
            _network.CompleteWorldPickupRequest(peerId, request, false);
            return;
        }

        Vector3 itemPosition = component.transform.position;
        float dx = playerPosition.x - itemPosition.x;
        float dy = playerPosition.y - itemPosition.y;
        float dz = playerPosition.z - itemPosition.z;
        if (dx * dx + dy * dy + dz * dz > 25f)
        {
            _network.CompleteWorldPickupRequest(peerId, request, false);
            return;
        }

        if (_network.CompleteWorldPickupRequest(peerId, request, true, techTypeId, 1))
            _status = "Ожидание подтверждения подбора клиентом: " + techName;
    }

    private void ProcessPendingPickupTimeouts()
    {
        if (_pendingLocalPickups.Count == 0) return;
        const float requestTimeout = 12f;
        List<ulong> expired = new List<ulong>();
        foreach (KeyValuePair<ulong, PendingPickup> pair in _pendingLocalPickups)
            if (Time.unscaledTime - pair.Value.CreatedAt >= requestTimeout)
                expired.Add(pair.Key);

        foreach (ulong requestId in expired)
            _pendingLocalPickups.Remove(requestId);
        if (expired.Count > 0)
            _status = "Сервер не подтвердил подбор; нажми на предмет ещё раз";
    }

    private void OnWorldPickupResultReceived(WorldPickupResult result)
    {
        if (!_pendingLocalPickups.TryGetValue(result.RequestId, out PendingPickup? pending))
            return;

        if (!result.Accepted)
        {
            _pendingLocalPickups.Remove(result.RequestId);
            if (!_replicatedWorldEntities.ContainsKey(pending.NetworkId))
                ForgetApprovedPickupReplica(pending, true);
            _status = "Сервер отклонил подбор предмета";
            return;
        }
        if (result.TechTypeId != pending.TechTypeId || result.Amount != 1)
        {
            _pendingLocalPickups.Remove(result.RequestId);
            ForgetApprovedPickupReplica(pending, true);
            _status = "Сервер вернул несовпадающий предмет";
            return;
        }

        if (pending.Pickupable == null || pending.Pickupable.gameObject == null)
        {
            _pendingLocalPickups.Remove(result.RequestId);
            _network?.SendWorldPickupCommit(
                new WorldPickupRequest(result.RequestId, pending.NetworkId), false);
            _status = "Предмет исчез до подтверждения игры";
            return;
        }

        try
        {
            Type? pickupableType = FindGameType("Pickupable");
            MethodInfo? onHandClick = pickupableType?.GetMethods(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(method => method.Name == "OnHandClick" &&
                    method.GetParameters().Length == pending.Arguments.Length);
            if (onHandClick == null)
            {
                _pendingLocalPickups.Remove(result.RequestId);
                _network?.SendWorldPickupCommit(
                    new WorldPickupRequest(result.RequestId, pending.NetworkId), false);
                ForgetApprovedPickupReplica(pending, true);
                _status = "Не удалось вызвать штатный подбор предмета";
                return;
            }

            _executingApprovedPickup = true;
            onHandClick.Invoke(pending.Pickupable, pending.Arguments);
            bool attached = false;
            try { attached = Convert.ToBoolean(GetMember(pending.Pickupable, "attached")); }
            catch { }

            if (pending.Pickupable != null && pending.Pickupable.gameObject != null && !attached)
            {
                _pendingLocalPickups.Remove(result.RequestId);
                _network?.SendWorldPickupCommit(
                    new WorldPickupRequest(result.RequestId, pending.NetworkId), false);
                ForgetApprovedPickupReplica(pending, true);
                _status = "Игра не приняла предмет; сервер сохранит его в мире";
                return;
            }

            // Do not remove the local entity from tracking until the host commits.
            _network?.SendWorldPickupCommit(
                new WorldPickupRequest(result.RequestId, pending.NetworkId), true);
            _status = "Предмет добавлен локально; подтверждение сервера…";
        }
        catch (Exception exception)
        {
            _pendingLocalPickups.Remove(result.RequestId);
            _network?.SendWorldPickupCommit(
                new WorldPickupRequest(result.RequestId, pending.NetworkId), false);
            ForgetApprovedPickupReplica(pending, true);
            _status = "Ошибка штатного подбора: " + exception.GetBaseException().Message;
            Log.LogWarning(_status);
        }
        finally
        {
            _executingApprovedPickup = false;
        }
    }

    private void OnWorldPickupCommitted(int peerId, WorldPickupRequest request, bool committed)
    {
        if (_network?.IsHost == true)
        {
            if (!committed) return;
            if (_hostPickupables.TryGetValue(request.NetworkId, out Component? hostItem))
            {
                _hostPickupables.Remove(request.NetworkId);
                if (hostItem != null) UnityEngine.Object.Destroy(hostItem.gameObject);
            }
            _status = "Подбор предмета подтверждён сервером";
            return;
        }

        if (!_pendingLocalPickups.TryGetValue(request.RequestId, out PendingPickup? pending) ||
            pending.NetworkId != request.NetworkId)
            return;

        _pendingLocalPickups.Remove(request.RequestId);
        if (committed)
        {
            ForgetApprovedPickupReplica(pending, false);
            _status = "Предмет подобран";
        }
        else
        {
            // The game accepted locally but the host rejected the final commit.
            // Keep the item visible only if the host still has an authoritative copy.
            ForgetApprovedPickupReplica(pending, true);
            _status = "Сервер не подтвердил подбор; проверь инвентарь перед повторной попыткой";
            Log.LogWarning(_status);
        }
    }

    private void ForgetApprovedPickupReplica(PendingPickup pending, bool destroyObject)
    {
        _replicatedPickupables.Remove(pending.NetworkId);
        _spawnedPickupableReplicas.Remove(pending.NetworkId);
        if (destroyObject && pending.Pickupable != null &&
            pending.Pickupable.gameObject != null)
            UnityEngine.Object.Destroy(pending.Pickupable.gameObject);
    }

    private static bool TryReadPickupable(Component pickupable, out string techName,
        out int techTypeId, out bool canPickup)
    {
        techName = string.Empty;
        techTypeId = -1;
        canPickup = false;
        if (pickupable == null) return false;

        try
        {
            object? pickupableFlag = GetMember(pickupable, "isPickupable");
            object? destroyedFlag = GetMember(pickupable, "isDestroyed");
            object? attachedFlag = GetMember(pickupable, "attached");
            canPickup = Convert.ToBoolean(pickupableFlag) &&
                !Convert.ToBoolean(destroyedFlag) &&
                !Convert.ToBoolean(attachedFlag);

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type type = pickupable.GetType();
            MethodInfo? getTechName = type.GetMethod("GetTechName", flags, null, Type.EmptyTypes, null);
            MethodInfo? getTechType = type.GetMethod("GetTechType", flags, null, Type.EmptyTypes, null);
            if (getTechName == null || getTechType == null) return false;
            techName = Convert.ToString(getTechName.Invoke(pickupable, null)) ?? string.Empty;
            object? techType = getTechType.Invoke(pickupable, null);
            techTypeId = Convert.ToInt32(techType);
            return !string.IsNullOrWhiteSpace(techName) && techTypeId >= 0;
        }
        catch { return false; }
    }

    private void OnRemotePlayerLeft(int playerId)
    {
        _remotePlayerPositions.Remove(playerId);
        _remotePlayerPositionTimes.Remove(playerId);
        _pendingRemoteAnimations.Remove(playerId);
        _pendingRemoteTriggers.Remove(playerId);
        RemoveRemotePlayer(playerId);
    }

    private static void MainMenuAwakePostfix(object __instance)
    {
        Component? menu = __instance as Component;
        if (menu != null) _instance?.InjectNativeMainMenu(menu);
    }

    private void InjectNativeMainMenu(Component menu)
    {
        if (_nativeMenuInjected && _nativeMenuOwner == menu && _nativeMenuButtons != null) return;

        Type? optionsType = FindGameType("MainMenuPrimaryOptionsMenu");
        Type? rightSideType = FindGameType("MainMenuRightSide");
        if (optionsType == null || rightSideType == null)
        {
            Log.LogWarning("Native menu injection failed: original menu components were not found.");
            return;
        }

        Component[] options = GetComponentsInChildren(menu.gameObject, optionsType);
        Component[] rightSides = GetComponentsInChildren(menu.gameObject, rightSideType);
        if (options.Length == 0 || rightSides.Length == 0) return;

        Transform? playButton = options[0].transform.Find("PrimaryOptions/MenuButtons/ButtonPlay");
        if (playButton == null || playButton.parent == null) return;

        Transform buttonsRoot = playButton.parent;
        Component rightSide = rightSides[0];
        Transform rightRoot = rightSide.transform;
        Transform? savedGames = rightRoot.Find("SavedGames");
        Transform? inputTemplate = rightRoot.Find("Home/EmailBox/InputField");
        // Use the same native button prefab as Nitrox for controls inside
        // MainMenuRightSide. ButtonPlay belongs to the left menu canvas.
        Transform? rightSideButtonTemplate = savedGames?.Find(
            "Scroll View/Viewport/SavedGameAreaContent/NewGame/NewGameButton");
        if (savedGames == null || inputTemplate == null || rightSideButtonTemplate == null)
        {
            Log.LogWarning("Native menu injection failed: SavedGames, NewGameButton or native input template was not found.");
            return;
        }

        _nativeMenuButtons = buttonsRoot;
        _nativeButtonFallbacks.Clear();
        _nativeOriginalButtons.Clear();
        for (int i = buttonsRoot.childCount - 1; i >= 0; i--)
        {
            Transform child = buttonsRoot.GetChild(i);
            if (child != null && IsSubnauticaTogetherMenuObject(child.gameObject.name))
                UnityEngine.Object.Destroy(child.gameObject);
        }
        for (int i = 0; i < buttonsRoot.childCount; i++)
        {
            Transform child = buttonsRoot.GetChild(i);
            if (child != null) _nativeOriginalButtons.Add(child.gameObject);
        }

        Transform? oldPanel = rightRoot.Find("SubnauticaTogetherRightPanel");
        if (oldPanel != null)
        {
            Component? oldGroup = GetComponentByType(oldPanel.gameObject, FindGameType("MainMenuGroup"));
            object? oldGroups = GetMember(rightSide, "groups");
            if (oldGroups is System.Collections.IList oldList && oldGroup != null)
                oldList.Remove(oldGroup);
            Destroy(oldPanel.gameObject);
        }

        _nativeNetworkButton = CreateNativeButton(playButton.gameObject, buttonsRoot,
            "ButtonSubnauticaTogether", "СЕТЕВАЯ ИГРА", OpenNativeRightPanel, false);
        SetSiblingIndex(_nativeNetworkButton.transform, 1);

        GameObject panel = UnityEngine.Object.Instantiate(savedGames.gameObject);
        panel.name = "SubnauticaTogetherRightPanel";
        SetParent(panel.transform, rightRoot);
        DisableNativeLayout(panel);
        Component? loadPanel = GetComponentByType(panel, FindGameType("MainMenuLoadPanel"));
        if (loadPanel != null) Destroy(loadPanel);
        Component? loadMenu = GetComponentByType(panel, FindGameType("MainMenuLoadMenu"));
        if (loadMenu != null) Destroy(loadMenu);
        Transform? scroll = panel.transform.Find("Scroll View");
        if (scroll != null) Destroy(scroll.gameObject);
        Transform? header = panel.transform.Find("Header");
        if (header != null) SetNativeButtonText(header.gameObject, "СЕТЕВАЯ ИГРА");

        // Clone the actual NewGameButton prefab for right-side controls.
        // ButtonPlay is on the left menu canvas and is not a valid hit target here.
        Type? textType = FindGameType("TMPro.TextMeshProUGUI") ?? FindGameType("TMPro.TMP_Text");
        Component? rowText = textType == null ? null :
            GetComponentsInChildren(rightSideButtonTemplate.gameObject, textType).FirstOrDefault();
        GameObject? textTemplate = rowText?.gameObject;

        RefreshHostAddresses();
        string defaultHostAddress = _hostAddresses.Count == 0 ? string.Empty :
            _hostAddresses[Mathf.Clamp(_selectedHostAddress, 0, _hostAddresses.Count - 1)].Address;
        _nativeIpInput = CreateRightSideInput(inputTemplate.gameObject, panel.transform,
            "ST_HostAddressInput", "IP АДРЕС ХОСТА / СЕРВЕРА", new Vector3(24f, 235f, 0f));
        if (_nativeIpInput != null) SetMember(_nativeIpInput, "text", defaultHostAddress);
        _nativeRoomInput = CreateRightSideInput(inputTemplate.gameObject, panel.transform,
            "ST_RoomCodeInput", "КОД КОМНАТЫ", new Vector3(24f, 155f, 0f));

        CreateRightSideButton(rightSideButtonTemplate.gameObject, panel.transform, "ST_CreateServer",
            "СОЗДАТЬ СЕРВЕР", StartHostFromNativeMenu, new Vector3(24f, 75f, 0f));
        CreateRightSideButton(rightSideButtonTemplate.gameObject, panel.transform, "ST_JoinServer",
            "ПОДКЛЮЧИТЬСЯ", StartClientFromNativeMenu, new Vector3(24f, 15f, 0f));
        CreateRightSideButton(rightSideButtonTemplate.gameObject, panel.transform, "ST_Disconnect",
            "ОТКЛЮЧИТЬСЯ", DisconnectFromNativeMenu, new Vector3(24f, -45f, 0f));
        _nativeRightStatus = textTemplate == null ? null :
            CreateRightSideLabel(textTemplate, panel.transform, "ST_NetworkStatus", _status,
                new Vector3(24f, -105f, 0f));

        // SavedGames can carry a disabled CanvasGroup/raycast state. Restore
        // interaction on the cloned panel and every newly created control.
        EnableNativeUiInteraction(panel);
        EnableNativeUiInteraction(_nativeNetworkButton);
        foreach (Transform child in panel.transform)
            EnableNativeUiInteraction(child.gameObject);
        EnsureNativeUiEventRouting(panel);

        Component? group = GetComponentByType(panel, FindGameType("MainMenuGroup"));
        object? groups = GetMember(rightSide, "groups");
        if (group == null || !(groups is System.Collections.IList groupList))
        {
            Destroy(panel);
            Log.LogWarning("Native menu injection failed: MainMenuGroup could not be registered.");
            return;
        }
        if (!groupList.Contains(group)) groupList.Add(group);

        _nativeMenuOwner = menu;
        _nativeRightSide = rightSide;
        _nativeRightPanel = panel;
        _nativeMenuInjected = true;
        ReturnToOriginalMainMenu();
        Log.LogInfo("Inserted native multiplayer button. Its settings open in Subnautica's built-in right-side panel.");
    }

    private object? CreateRightSideInput(GameObject template, Transform parent,
        string name, string placeholderText, Vector3 position)
    {
        GameObject clone = UnityEngine.Object.Instantiate(template);
        clone.name = name;
        SetParent(clone.transform, parent);
        ConfigureNativeControlRect(clone, position, new Vector2(300f, 40f));

        Component? input = GetComponentByType(clone, FindGameType("TMPro.TMP_InputField"));
        if (input == null)
        {
            Destroy(clone);
            return null;
        }
        SetMember(input, "text", string.Empty);
        Component? placeholder = GetMember(input, "placeholder") as Component;
        if (placeholder != null)
        {
            SetMember(placeholder, "text", placeholderText);
            Component? translation = GetComponentByType(placeholder.gameObject, FindGameType("TranslationLiveUpdate"));
            if (translation != null) Destroy(translation);
        }
        return input;
    }

    private GameObject CreateRightSideLabel(GameObject template, Transform parent,
        string name, string value, Vector3 position)
    {
        GameObject label = UnityEngine.Object.Instantiate(template);
        label.name = name;
        SetParent(label.transform, parent);
        ConfigureNativeControlRect(label, position, new Vector2(320f, 40f));
        SetNativeButtonText(label, value);
        Component? translation = GetComponentByType(label, FindGameType("TranslationLiveUpdate"));
        if (translation != null) Destroy(translation);
        return label;
    }

    private static void DisableNativeLayout(GameObject root)
    {
        if (root == null) return;
        string[] layoutTypes = { "UnityEngine.UI.LayoutGroup", "UnityEngine.UI.ContentSizeFitter" };
        foreach (string typeName in layoutTypes)
        {
            Type? type = FindGameType(typeName);
            if (type == null) continue;
            foreach (Component component in GetComponentsInChildren(root, type))
                if (component != null) SetMember(component, "enabled", false);
        }
    }

    private static void ConfigureNativeControlRect(GameObject control, Vector3 position, Vector2 size)
    {
        Component? rect = GetComponentByType(control, FindGameType("UnityEngine.RectTransform"));
        if (rect == null) return;
        // Align controls to the left edge of the right-side content area.
        // Center anchors made the whole group float in the middle of the screen
        // on some aspect ratios instead of following the native panel column.
        Vector2 leftCenter = new Vector2(0.08f, 0.5f);
        SetMember(rect, "anchorMin", leftCenter);
        SetMember(rect, "anchorMax", leftCenter);
        SetMember(rect, "pivot", new Vector2(0f, 0.5f));
        SetMember(rect, "sizeDelta", size);
        SetMember(rect, "anchoredPosition", new Vector2(position.x, position.y));
        SetMember(rect, "localScale", Vector3.one);
    }

    private GameObject CreateRightSideButton(GameObject template, Transform parent,
        string name, string label, Action callback, Vector3 position)
    {
        GameObject button = UnityEngine.Object.Instantiate(template);
        button.name = name;
        SetParent(button.transform, parent);
        ConfigureNativeControlRect(button, position, new Vector2(320f, 52f));
        SetNativeButtonText(button, label);

        // Preserve the actual Unity Button click event instead of relying on
        // the fallback-only path, which allowed hover highlighting without action.
        BindNativeButton(button, callback);
        _nativeButtonFallbacks.Remove(button);
        EnableNativeUiInteraction(button);
        button.SetActive(true);
        Log.LogInfo("Created native multiplayer control " + name +
            "; click target=" + button.name +
            "; callback=" + callback.Method.Name);
        return button;
    }

    private static void EnableNativeUiInteraction(GameObject root)
    {
        if (root == null) return;
        try
        {
            Type? canvasGroupType = FindGameType("UnityEngine.CanvasGroup");
            if (canvasGroupType != null)
            {
                foreach (Component group in GetComponentsInChildren(root, canvasGroupType))
                {
                    SetMember(group, "interactable", true);
                    SetMember(group, "blocksRaycasts", true);
                }
                // Also restore CanvasGroups on ancestors, because a disabled
                // parent group blocks raycasts for every cloned child.
                Transform? parent = root.transform.parent;
                while (parent != null)
                {
                    Component? group = GetComponentByType(parent.gameObject, canvasGroupType);
                    if (group != null)
                    {
                        SetMember(group, "interactable", true);
                        SetMember(group, "blocksRaycasts", true);
                    }
                    parent = parent.parent;
                }
            }

            // Restore Selectables, but preserve each Graphic's original
            // raycastTarget setting. Forcing every decorative Image/Text to
            // receive raycasts can place invisible hit targets above buttons.
            Type? selectableType = FindGameType("UnityEngine.UI.Selectable");
            if (selectableType != null)
                foreach (Component selectable in GetComponentsInChildren(root, selectableType))
                    SetMember(selectable, "interactable", true);
        }
        catch (Exception exception)
        {
            Log.LogWarning("Could not restore native UI interaction for " + root.name + ": " + exception.Message);
        }
    }

    /// <summary>
    /// The right-side menu is rendered on the game's existing canvas. A cloned
    /// panel can still be visible while being impossible to click if its canvas
    /// has no GraphicRaycaster or the menu EventSystem has no active input module.
    /// Restore only missing pieces; never create a second EventSystem.
    /// </summary>
    private static void EnsureNativeUiEventRouting(GameObject panel)
    {
        Type? canvasType = FindGameType("UnityEngine.Canvas");
        Type? raycasterType = FindGameType("UnityEngine.UI.GraphicRaycaster");
        Transform? cursor = panel.transform;
        Component? canvas = null;

        while (cursor != null && canvas == null)
        {
            canvas = GetComponentByType(cursor.gameObject, canvasType);
            cursor = cursor.parent;
        }

        if (canvas == null)
        {
            Log.LogWarning("Native multiplayer panel has no parent Canvas; pointer hit-testing cannot work.");
        }
        else if (raycasterType != null)
        {
            Component? raycaster = GetComponentByType(canvas.gameObject, raycasterType);
            if (raycaster == null)
            {
                try
                {
                    MethodInfo? addComponent = typeof(GameObject).GetMethod("AddComponent", new[] { typeof(Type) });
                    raycaster = addComponent?.Invoke(canvas.gameObject, new object[] { raycasterType }) as Component;
                    Log.LogInfo(raycaster != null
                        ? "Added missing GraphicRaycaster to the native menu Canvas."
                        : "Could not add GraphicRaycaster to the native menu Canvas.");
                }
                catch (Exception exception)
                {
                    Log.LogWarning("Could not restore native menu GraphicRaycaster: " + exception.Message);
                }
            }
            if (raycaster != null) SetMember(raycaster, "enabled", true);
        }

        Type? eventSystemType = FindGameType("UnityEngine.EventSystems.EventSystem");
        object? eventSystem = eventSystemType?.GetProperty("current",
            BindingFlags.Public | BindingFlags.Static)?.GetValue(null, null);
        Component? eventSystemComponent = eventSystem as Component;
        if (eventSystemComponent == null)
        {
            Log.LogWarning("No active Unity EventSystem was found for native multiplayer menu pointer input.");
            return;
        }

        Type? inputModuleType = FindGameType("UnityEngine.EventSystems.BaseInputModule");
        Component[] inputModules = inputModuleType == null
            ? Array.Empty<Component>()
            : GetComponentsInChildren(eventSystemComponent.gameObject, inputModuleType);
        bool hasEnabledInputModule = inputModules.Any(module =>
            module != null && Convert.ToBoolean(GetMember(module, "enabled")) &&
            Convert.ToBoolean(module.GetType().GetMethod("IsActive", Type.EmptyTypes)?.Invoke(module, null) ?? true));

        if (!hasEnabledInputModule)
        {
            Type? standaloneModuleType = FindGameType("UnityEngine.EventSystems.StandaloneInputModule");
            if (standaloneModuleType != null)
            {
                try
                {
                    MethodInfo? addComponent = typeof(GameObject).GetMethod("AddComponent", new[] { typeof(Type) });
                    Component? module = addComponent?.Invoke(eventSystemComponent.gameObject,
                        new object[] { standaloneModuleType }) as Component;
                    if (module != null)
                    {
                        SetMember(module, "enabled", true);
                        Log.LogInfo("Added StandaloneInputModule to the existing main-menu EventSystem.");
                    }
                }
                catch (Exception exception)
                {
                    Log.LogWarning("Could not restore native menu input module: " + exception.Message);
                }
            }
        }

        Log.LogInfo("Native menu pointer routing check: Canvas=" + canvas?.gameObject.name +
            ", EventSystem=" + eventSystemComponent.gameObject.name +
            ", active input module=" + hasEnabledInputModule + ".");
    }

    private static Component[] GetComponentsInChildren(GameObject root, Type type)
    {
        try
        {
            MethodInfo? method = typeof(GameObject).GetMethod("GetComponentsInChildren",
                new[] { typeof(Type), typeof(bool) });
            return method?.Invoke(root, new object[] { type, true }) as Component[] ?? Array.Empty<Component>();
        }
        catch { return Array.Empty<Component>(); }
    }

    private GameObject CreateNativeButton(GameObject template, Transform parent, string name,
        string label, Action? callback, bool pageObject)
    {
        GameObject clone = UnityEngine.Object.Instantiate(template);
        clone.name = name;
        SetParent(clone.transform, parent);
        SetNativeButtonText(clone, label);
        BindNativeButton(clone, callback);
        if (pageObject) _nativePageObjects.Add(clone);
        clone.SetActive(false);
        return clone;
    }

    private object? CreateNativeInput(GameObject template, Transform parent, string name, string initialText, string placeholderLabel)
    {
        Type? inputType = FindGameType("TMPro.TMP_InputField");
        if (inputType == null)
        {
            Log.LogWarning("TMP_InputField was not found; native join fields could not be created.");
            return null;
        }

        GameObject clone = UnityEngine.Object.Instantiate(template);
        clone.name = name;
        SetParent(clone.transform, parent);

        Type? buttonType = FindGameType("UnityEngine.UI.Button");
        if (buttonType != null)
        {
            Component? oldButton = GetComponentByType(clone, buttonType);
            if (oldButton != null) Destroy(oldButton);
        }

        object? input = null;
        try
        {
            MethodInfo? addComponent = typeof(GameObject).GetMethod("AddComponent", new[] { typeof(Type) });
            input = addComponent?.Invoke(clone, new object[] { inputType });
        }
        catch (Exception exception)
        {
            Log.LogWarning("Could not create native text input " + name + ": " + exception.Message);
        }
        if (input == null) return null;
        Type? textType = FindGameType("TMPro.TextMeshProUGUI");
        Component? textComponent = textType == null ? null : GetComponentsInChildren(clone, textType).FirstOrDefault();
        if (textComponent == null)
        {
            textType = FindGameType("TMPro.TMP_Text");
            textComponent = textType == null ? null : GetComponentsInChildren(clone, textType).FirstOrDefault();
        }
        if (textComponent != null)
        {
            Type? translationType = FindGameType("TranslationLiveUpdate");
            if (translationType != null)
            {
                Component? translation = GetComponentByType(textComponent.gameObject, translationType);
                if (translation != null) Destroy(translation);
            }
            SetMember(input, "textComponent", textComponent);
            SetMember(textComponent, "text", initialText);

            // Reuse the game's own TMP label as a real input placeholder, so the
            // fields remain visually consistent with the native menu buttons.
            GameObject placeholderObject = UnityEngine.Object.Instantiate(textComponent.gameObject);
            placeholderObject.name = name + "Placeholder";
            SetParent(placeholderObject.transform, clone.transform);
            Component? placeholder = GetComponentByType(placeholderObject, textComponent.GetType());
            if (placeholder != null)
            {
                SetMember(placeholder, "text", placeholderLabel);
                SetMember(placeholder, "color", new Color(0.68f, 0.72f, 0.76f, 0.8f));
                SetMember(input, "placeholder", placeholder);
                if (translationType != null)
                {
                    Component? placeholderTranslation = GetComponentByType(placeholderObject, translationType);
                    if (placeholderTranslation != null) Destroy(placeholderTranslation);
                }
            }

            try
            {
                PropertyInfo? alignment = textComponent.GetType().GetProperty("alignment");
                if (alignment != null && alignment.PropertyType.IsEnum)
                {
                    object value = Enum.Parse(alignment.PropertyType, "MidlineLeft", true);
                    alignment.SetValue(textComponent, value, null);
                }
            }
            catch { }
        }

        Component? image = GetComponentByType(clone, FindGameType("UnityEngine.UI.Image"));
        if (image != null) SetMember(input, "targetGraphic", image);
        Component? rect = GetComponentByType(clone, FindGameType("UnityEngine.RectTransform"));
        if (rect != null) SetMember(input, "textViewport", rect);
        SetMember(input, "text", initialText);
        _nativePageObjects.Add(clone);
        clone.SetActive(false);
        return input;
    }

    private static GameObject FindLastCreatedInput(Transform parent, string name)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            Transform child = parent.GetChild(i);
            if (child != null && child.gameObject.name == name) return child.gameObject;
        }
        return null!;
    }

    private static Component? GetComponentByType(GameObject gameObject, Type? type)
    {
        if (type == null) return null;
        try
        {
            MethodInfo? method = typeof(GameObject).GetMethod("GetComponent", new[] { typeof(Type) });
            return method?.Invoke(gameObject, new object[] { type }) as Component;
        }
        catch { return null; }
    }

    private static void SetParent(Transform child, Transform parent)
    {
        try
        {
            MethodInfo? method = typeof(Transform).GetMethod("SetParent", new[] { typeof(Transform), typeof(bool) });
            method?.Invoke(child, new object[] { parent, false });
        }
        catch { }
    }

    private static void SetSiblingIndex(Transform transform, int index)
    {
        try
        {
            MethodInfo? method = typeof(Transform).GetMethod("SetSiblingIndex", new[] { typeof(int) });
            method?.Invoke(transform, new object[] { index });
        }
        catch { }
    }

    private static bool SetMember(object target, string name, object? value)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        PropertyInfo? property = target.GetType().GetProperty(name, flags);
        if (property != null && property.CanWrite)
        {
            try { property.SetValue(target, value, null); return true; } catch { }
        }
        FieldInfo? field = target.GetType().GetField(name, flags);
        if (field != null)
        {
            try { field.SetValue(target, value); return true; } catch { }
        }
        return false;
    }

    private static object? GetMember(object target, string name)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        PropertyInfo? property = target.GetType().GetProperty(name, flags);
        if (property != null) { try { return property.GetValue(target, null); } catch { } }
        FieldInfo? field = target.GetType().GetField(name, flags);
        if (field != null) { try { return field.GetValue(target); } catch { } }
        return null;
    }

    private static void SetNativeButtonText(GameObject buttonObject, string text)
    {
        Type? textType = FindGameType("TMPro.TextMeshProUGUI")
            ?? FindGameType("TextMeshProUGUI")
            ?? FindGameType("UnityEngine.UI.Text");
        if (textType == null) return;
        Component[] labels = GetComponentsInChildren(buttonObject, textType);
        if (labels.Length == 0)
        {
            Type? tmpTextType = FindGameType("TMPro.TMP_Text");
            if (tmpTextType != null) labels = GetComponentsInChildren(buttonObject, tmpTextType);
        }
        foreach (Component label in labels)
        {
            SetMember(label, "text", text);
            Type? translationType = FindGameType("TranslationLiveUpdate");
            if (translationType != null)
            {
                Component? translation = GetComponentByType(label.gameObject, translationType);
                if (translation != null) Destroy(translation);
            }
        }
    }

    private void BindNativeButton(GameObject buttonObject, Action? callback)
    {
        Type? buttonType = FindGameType("UnityEngine.UI.Button");
        if (buttonType == null)
        {
            Log.LogWarning("Cannot bind " + buttonObject.name + ": UnityEngine.UI.Button type was not found.");
            return;
        }
        Component? button = GetComponentByType(buttonObject, buttonType) ??
            GetComponentsInChildren(buttonObject, buttonType).FirstOrDefault();
        if (button == null)
        {
            Log.LogWarning("Cannot bind " + buttonObject.name + ": no Button component on click target.");
            return;
        }
        // Make the actual Unity Button a valid pointer target. Some of the
        // game's menu templates have a disabled target Graphic even when the
        // button itself is visible and interactable.
        SetMember(button, "interactable", true);
        object? targetGraphic = GetMember(button, "targetGraphic");
        if (targetGraphic != null)
            SetMember(targetGraphic, "raycastTarget", true);
        SetMember(button, "enabled", true);

        object? clickEvent = GetMember(button, "onClick");
        if (clickEvent == null)
        {
            Log.LogWarning("Cannot bind " + buttonObject.name + ": Button.onClick event was null.");
            return;
        }
        try
        {
            // Replace the cloned Play button's UnityEvent entirely. RemoveAllListeners
            // would leave persistent Play-button listeners attached to the clone.
            Type? eventType = buttonType?.GetNestedType("ButtonClickedEvent",
                BindingFlags.Public | BindingFlags.NonPublic);
            object? cleanEvent = eventType == null ? null : Activator.CreateInstance(eventType);
            if (cleanEvent != null)
            {
                SetMember(button, "onClick", cleanEvent);
                clickEvent = cleanEvent;
            }
            else
            {
                clickEvent.GetType().GetMethod("RemoveAllListeners", Type.EmptyTypes)?.Invoke(clickEvent, null);
            }

            if (callback == null) return;
            MethodInfo? addListener = clickEvent.GetType().GetMethod("AddListener");
            Type? delegateType = addListener?.GetParameters()[0].ParameterType;
            if (addListener == null || delegateType == null) return;
            Delegate listener = Delegate.CreateDelegate(delegateType, callback.Target, callback.Method);
            addListener.Invoke(clickEvent, new object[] { listener });
            Log.LogInfo("Bound click listener to " + buttonObject.name +
                "; interactable=" + Convert.ToString(GetMember(button, "interactable")) +
                "; targetGraphic=" + (targetGraphic as Component)?.gameObject.name +
                "; raycastTarget=" + Convert.ToString(targetGraphic == null ? null : GetMember(targetGraphic, "raycastTarget")) + ".");
        }
        catch (Exception exception)
        {
            Log.LogWarning("Could not bind native menu button " + buttonObject.name + ": " + exception.Message);
        }
    }

    private void ProcessNativeButtonFallbackClicks()
    {
        if (_nativeButtonFallbacks.Count == 0) return;

        Type? inputType = FindGameType("UnityEngine.Input");
        Type? rectUtilityType = FindGameType("UnityEngine.RectTransformUtility");
        Type? rectTransformType = FindGameType("UnityEngine.RectTransform");
        Type? vector2Type = FindGameType("UnityEngine.Vector2");
        if (inputType == null || rectUtilityType == null ||
            rectTransformType == null || vector2Type == null) return;

        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        MethodInfo? getMouseButtonDown = inputType.GetMethod("GetMouseButtonDown",
            flags, null, new[] { typeof(int) }, null);
        if (getMouseButtonDown == null) return;

        bool clicked;
        object? pointerPosition;
        try
        {
            clicked = Convert.ToBoolean(getMouseButtonDown.Invoke(null, new object[] { 0 }));
            if (!clicked) return;
            pointerPosition = inputType.GetProperty("mousePosition", flags)?.GetValue(null, null);
        }
        catch { return; }
        if (pointerPosition == null) return;

        object? pointer2D;
        try
        {
            float pointerX = Convert.ToSingle(GetMember(pointerPosition, "x"));
            float pointerY = Convert.ToSingle(GetMember(pointerPosition, "y"));
            ConstructorInfo? vectorConstructor = vector2Type.GetConstructor(new[] { typeof(float), typeof(float) });
            pointer2D = vectorConstructor?.Invoke(new object[] { pointerX, pointerY });
        }
        catch { return; }
        if (pointer2D == null) return;

        MethodInfo? containsPoint = rectUtilityType.GetMethods(flags).FirstOrDefault(method =>
        {
            if (method.Name != "RectangleContainsScreenPoint") return false;
            ParameterInfo[] parameters = method.GetParameters();
            return parameters.Length == 3 &&
                parameters[0].ParameterType == rectTransformType &&
                parameters[1].ParameterType == vector2Type;
        });
        if (containsPoint == null) return;

        var callbacks = new List<KeyValuePair<GameObject, Action>>(_nativeButtonFallbacks);
        foreach (KeyValuePair<GameObject, Action> pair in callbacks)
        {
            GameObject button = pair.Key;
            if (button == null || !Convert.ToBoolean(GetMember(button, "activeInHierarchy"))) continue;

            Component? rect = GetComponentByType(button, rectTransformType);
            if (rect == null) continue;
            object? canvasCamera = null;
            Transform? cursor = button.transform;
            Type? canvasType = FindGameType("UnityEngine.Canvas");
            while (cursor != null && canvasCamera == null)
            {
                Component? canvas = GetComponentByType(cursor.gameObject, canvasType);
                if (canvas != null) canvasCamera = GetMember(canvas, "worldCamera");
                cursor = cursor.parent;
            }

            try
            {
                bool hit = Convert.ToBoolean(containsPoint.Invoke(null,
                    new[] { rect, pointer2D, canvasCamera }));
                if (!hit) continue;
                Log.LogInfo("Native menu mouse fallback activated: " + button.name);
                pair.Value.Invoke();
                RefreshNativeMenuStatus();
                return;
            }
            catch (Exception exception)
            {
                Log.LogWarning("Native menu pointer fallback failed for " +
                    button.name + ": " + exception.GetBaseException().Message);
            }
        }
    }

    private void OpenNativeNetworkPage() => OpenNativeRightPanel();

    private void OpenNativeRightPanel()
    {
        if (_nativeRightSide == null) return;
        try
        {
            _nativeRightSide.GetType().GetMethod("OpenGroup", new[] { typeof(string) })
                ?.Invoke(_nativeRightSide, new object[] { "SubnauticaTogetherRightPanel" });
        }
        catch (Exception exception)
        {
            Log.LogWarning("Could not open native multiplayer panel: " + exception.Message);
        }
        RefreshNativeMenuStatus();
    }
    private void OpenNativeHostPage() => ShowNativePage(_nativeHostPage);
    private void OpenNativeJoinPage()
    {
        SetMember(_nativeIpInput ?? new object(), "text", _friendAddress);
        SetMember(_nativeRoomInput ?? new object(), "text", _roomCode);
        ShowNativePage(_nativeJoinPage);
    }

    private static bool IsSubnauticaTogetherMenuObject(string name)
        => name == "ButtonSubnauticaTogether"
            || name.StartsWith("ButtonST", StringComparison.Ordinal)
            || name.StartsWith("InputST", StringComparison.Ordinal);

    private void SetNativeMenuVisibleItems(IEnumerable<GameObject> visibleItems)
    {
        if (_nativeMenuButtons == null) return;
        HashSet<GameObject> visible = new HashSet<GameObject>(
            visibleItems.Where(item => item != null));

        // Control every direct child of the game's layout container, not just
        // the objects tracked by this plugin. This prevents stale/cloned Play
        // buttons from remaining visible after menu recreation or page changes.
        for (int i = 0; i < _nativeMenuButtons.childCount; i++)
        {
            Transform child = _nativeMenuButtons.GetChild(i);
            if (child == null) continue;
            GameObject item = child.gameObject;
            item.SetActive(visible.Contains(item));
        }
    }

    private void ShowNativePage(List<GameObject> page)
    {
        SetNativeMenuVisibleItems(page);
        RefreshNativeMenuStatus();
    }

    private void ReturnToOriginalMainMenu()
    {
        List<GameObject> visible = new List<GameObject>(_nativeOriginalButtons);
        if (_nativeNetworkButton != null) visible.Add(_nativeNetworkButton);
        SetNativeMenuVisibleItems(visible);
    }

    private void StartHostFromNativeMenu()
    {
        RefreshHostAddresses();
        string requestedAddress = ReadInputText(_nativeIpInput).Trim();
        if (string.IsNullOrWhiteSpace(requestedAddress) && _hostAddresses.Count > 0)
            requestedAddress = _hostAddresses[Mathf.Clamp(_selectedHostAddress, 0, _hostAddresses.Count - 1)].Address;

        bool isLocalAddress = false;
        foreach (HostAddressOption option in _hostAddresses)
            if (string.Equals(option.Address, requestedAddress, StringComparison.Ordinal))
            { isLocalAddress = true; break; }

        if (!isLocalAddress)
        {
            _status = "Для сервера укажи локальный IPv4 этого ПК (например, Radmin VPN)";
        }
        else
        {
            ClearRemotePlayers();
            ResetLocalPoseSampling();
            _friendAddress = requestedAddress;
            if (_network != null && _network.StartHost(requestedAddress))
            {
                _roomCode = _network.RoomCode;
                _status = "Сервер создан · IP " + requestedAddress + " · код " + _roomCode;
            }
        }
        RefreshNativeMenuStatus();
    }

    private void DisconnectFromNativeMenu()
    {
        _network?.Stop();
        ClearRemotePlayers();
        ResetLocalPoseSampling();
        _roomCode = string.Empty;
        _status = "Отключено";
        RefreshNativeMenuStatus();
    }

    private void StartClientFromNativeMenu()
    {
        _friendAddress = ReadInputText(_nativeIpInput).Trim();
        _roomCode = ReadInputText(_nativeRoomInput).Trim();
        if (string.IsNullOrWhiteSpace(_friendAddress) || string.IsNullOrWhiteSpace(_roomCode))
            _status = "Введи IP хоста и код комнаты";
        else
        {
            ClearRemotePlayers();
            ResetLocalPoseSampling();
            _network?.StartClient(_friendAddress, _roomCode);
        }
        RefreshNativeMenuStatus();
    }

    private static string ReadInputText(object? input)
        => input == null ? string.Empty : Convert.ToString(GetMember(input, "text")) ?? string.Empty;

    private void RefreshNativeMenuStatus()
    {
        if (_nativeMainStatus != null) SetNativeButtonText(_nativeMainStatus, _status);
        if (_nativeHostStatus != null)
        {
            string details = string.IsNullOrEmpty(_roomCode) ? _status :
                _status + " · IP " + _friendAddress + " · код " + _roomCode;
            SetNativeButtonText(_nativeHostStatus, details);
        }
        if (_nativeJoinStatus != null) SetNativeButtonText(_nativeJoinStatus, _status);
        if (_nativeRightStatus != null) SetNativeButtonText(_nativeRightStatus, _status);
    }

    private void DumpMainMenuApi()
    {
        string[] typeNames =
        {
            "MainMenuController", "MainMenuPrimaryOption", "MainMenuGroup",
            "MainMenuPrimaryOptionsMenu", "StartScreen"
        };
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        Log.LogInfo("=== Subnautica main menu API diagnostic: begin ===");
        foreach (string typeName in typeNames)
        {
            Type? type = FindGameType(typeName);
            if (type == null)
            {
                Log.LogWarning("Main menu API type not found: " + typeName);
                continue;
            }

            Log.LogInfo("MENU TYPE " + type.FullName + " base=" + type.BaseType?.FullName);
            foreach (FieldInfo field in type.GetFields(flags))
                Log.LogInfo("  FIELD " + field.FieldType.FullName + " " + field.Name);
            foreach (PropertyInfo property in type.GetProperties(flags))
            {
                MethodInfo? getter = property.GetGetMethod(true);
                MethodInfo? setter = property.GetSetMethod(true);
                Log.LogInfo("  PROPERTY " + property.PropertyType.FullName + " " + property.Name +
                    " get=" + (getter != null) + " set=" + (setter != null));
            }
            foreach (MethodInfo method in type.GetMethods(flags))
            {
                if (!method.IsSpecialName)
                    Log.LogInfo("  METHOD " + method);
            }

            try
            {
                UnityEngine.Object[] instances = UnityEngine.Object.FindObjectsOfType(type);
                Log.LogInfo("  LIVE INSTANCES " + instances.Length);
                int logged = 0;
                foreach (UnityEngine.Object instance in instances)
                {
                    Component? component = instance as Component;
                    if (component == null || component.transform == null) continue;
                    Log.LogInfo("  INSTANCE " + component.GetType().FullName +
                        " object=" + component.gameObject.name +
                        " path=" + GetTransformPath(component.transform));
                    DumpMenuHierarchy(component.transform, 0, ref logged);
                    if (logged >= 300) break;
                }
            }
            catch (Exception exception)
            {
                Log.LogWarning("Could not inspect live menu instances for " +
                    typeName + ": " + exception.Message);
            }
        }
        Log.LogInfo("=== Subnautica main menu API diagnostic: end ===");
    }

    private static string GetTransformPath(Transform transform)
    {
        string path = transform.name;
        Transform? parent = transform.parent;
        int depth = 0;
        while (parent != null && depth++ < 12)
        {
            path = parent.name + "/" + path;
            parent = parent.parent;
        }
        return path;
    }

    private void DumpMenuHierarchy(Transform root, int depth, ref int logged)
    {
        if (root == null || depth > 5 || logged >= 300) return;
        string indent = new string(' ', depth * 2);
        string componentNames = "";
        Component[] components = root.GetComponents<Component>();
        foreach (Component component in components)
        {
            if (component == null) continue;
            componentNames += (componentNames.Length == 0 ? "" : ",") +
                component.GetType().FullName;
        }
        Log.LogInfo("  TREE " + indent + root.name + " [" + componentNames + "]");
        logged++;
        for (int i = 0; i < root.childCount && logged < 300; i++)
            DumpMenuHierarchy(root.GetChild(i), depth + 1, ref logged);
    }

    private void DumpInventoryApi()
    {
        string[] typeNames = { "Inventory", "ItemsContainer", "Pickupable", "InventoryItem", "Equipment", "TechType" };
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        Log.LogInfo("=== Subnautica inventory API diagnostic: begin ===");

        foreach (string typeName in typeNames)
        {
            Type? type = FindGameType(typeName);
            if (type == null)
            {
                Log.LogWarning("Inventory API type not found: " + typeName);
                continue;
            }

            Log.LogInfo("API TYPE " + type.FullName);
            if (type.IsEnum)
            {
                string[] values = Enum.GetNames(type);
                Log.LogInfo("  enum values: " + string.Join(", ", values));
            }

            foreach (FieldInfo field in type.GetFields(flags))
                Log.LogInfo("  FIELD " + field.FieldType.FullName + " " + field.Name);

            foreach (PropertyInfo property in type.GetProperties(flags))
            {
                MethodInfo? getter = property.GetGetMethod(true);
                MethodInfo? setter = property.GetSetMethod(true);
                Log.LogInfo("  PROPERTY " + property.PropertyType.FullName + " " + property.Name +
                    " get=" + (getter != null) + " set=" + (setter != null));
            }

            foreach (MethodInfo method in type.GetMethods(flags))
            {
                if (method.IsSpecialName) continue;
                Log.LogInfo("  METHOD " + method.ToString());
            }
        }

        Log.LogInfo("=== Subnautica inventory API diagnostic: end ===");
    }

    private void OnWorldSnapshot(IReadOnlyList<WorldObjectSnapshot> snapshot)
    {
        _latestBeaconSnapshot.Clear();
        var seen = new HashSet<string>();
        foreach (WorldObjectSnapshot item in snapshot)
        {
            if (item.Kind != WorldObjectKind.Beacon) continue;
            string key = item.OwnerId + ":" + item.ObjectId;
            seen.Add(key);
            _latestBeaconSnapshot.Add(item);

            if (_network?.IsHost == true && item.OwnerId == -1) continue;
            UpsertWorldMarker(key, item.Kind,
                new Vector3(item.X, item.Y, item.Z), item.Yaw);
        }

        var stale = new List<string>();
        foreach (string key in _remoteWorldMarkers.Keys)
            if (!key.StartsWith("entity:", StringComparison.Ordinal) && !seen.Contains(key))
                stale.Add(key);
        foreach (string key in stale)
        {
            RemoteWorldMarker marker = _remoteWorldMarkers[key];
            if (marker.Transform != null) Destroy(marker.Transform.gameObject);
            _remoteWorldMarkers.Remove(key);
        }

        RebuildLatestWorldSnapshot();
    }

    private void OnReplicatedEntityState(ReplicatedEntityState state)
    {
        if (state.Kind != ReplicatedEntityKind.Creature &&
            state.Kind != ReplicatedEntityKind.Item &&
            state.Kind != ReplicatedEntityKind.WorldResource &&
            state.Kind != ReplicatedEntityKind.Interactable)
            return;

        string markerKey = "entity:" + state.NetworkId.ToString("X16");
        if (state.Operation == ReplicatedEntityOperation.Despawn)
        {
            _replicatedWorldEntities.Remove(state.NetworkId);
            if (_hostPickupables.TryGetValue(state.NetworkId, out Component? authoritativePickup))
            {
                _hostPickupables.Remove(state.NetworkId);
                if (_network?.IsHost == true && authoritativePickup != null)
                    UnityEngine.Object.Destroy(authoritativePickup.gameObject);
            }
            _pendingPickupableReplicaSpawns.Remove(state.NetworkId);
            bool pickupPending = _pendingLocalPickups.Values.Any(pending =>
                pending.NetworkId == state.NetworkId);
            if (_replicatedPickupables.TryGetValue(state.NetworkId, out Component? replica))
            {
                if (_network?.IsHost == true)
                {
                    _replicatedPickupables.Remove(state.NetworkId);
                    _spawnedPickupableReplicas.Remove(state.NetworkId);
                }
                else if (!pickupPending)
                {
                    _replicatedPickupables.Remove(state.NetworkId);
                    _spawnedPickupableReplicas.Remove(state.NetworkId);
                    if (replica != null) UnityEngine.Object.Destroy(replica.gameObject);
                }
                // Keep the replica reference while our request is pending. The
                // result packet decides whether it becomes inventory or is removed.
            }
            else if (_network?.IsHost != true && !pickupPending)
            {
                RemoveLocalPickupableReplica(state);
            }
            if (_remoteWorldMarkers.TryGetValue(markerKey, out RemoteWorldMarker? oldMarker))
            {
                if (oldMarker.Transform != null) Destroy(oldMarker.Transform.gameObject);
                _remoteWorldMarkers.Remove(markerKey);
            }
            _mapEntityIds.Remove(state.NetworkId);
            RebuildLatestWorldSnapshot();
            return;
        }

        _replicatedWorldEntities[state.NetworkId] = state;
        if (!_mapEntityIds.ContainsKey(state.NetworkId))
            _mapEntityIds[state.NetworkId] = _nextMapEntityId++;

        if (state.Kind == ReplicatedEntityKind.Item)
        {
            // Keep a visible locator while the native TechType prefab is loading,
            // or if this game build cannot resolve the prefab API.
            UpsertWorldMarker(markerKey, WorldObjectKind.Item,
                new Vector3(state.X, state.Y, state.Z), state.Yaw);
            UpsertPickupableReplica(state);
            RebuildLatestWorldSnapshot();
            return;
        }

        WorldObjectKind markerKind = state.Kind == ReplicatedEntityKind.Creature
            ? WorldObjectKind.Creature : WorldObjectKind.Beacon;
        UpsertWorldMarker(markerKey, markerKind,
            new Vector3(state.X, state.Y, state.Z), state.Yaw);
        RebuildLatestWorldSnapshot();
    }

    private void UpsertPickupableReplica(ReplicatedEntityState state)
    {
        if (_network?.IsHost == true &&
            _hostPickupables.TryGetValue(state.NetworkId, out Component? hostPickupable) &&
            hostPickupable != null)
        {
            _replicatedPickupables[state.NetworkId] = hostPickupable;
            return;
        }

        if (_replicatedPickupables.TryGetValue(state.NetworkId, out Component? existing) &&
            existing != null)
        {
            existing.transform.position = new Vector3(state.X, state.Y, state.Z);
            existing.transform.rotation = Quaternion.Euler(0f, state.Yaw, 0f);
            return;
        }

        Component? localPickupable = FindLocalPickupableReplica(state);
        if (localPickupable != null)
        {
            _replicatedPickupables[state.NetworkId] = localPickupable;
            localPickupable.transform.position = new Vector3(state.X, state.Y, state.Z);
            localPickupable.transform.rotation = Quaternion.Euler(0f, state.Yaw, 0f);
            RemoveWorldMarker("entity:" + state.NetworkId.ToString("X16"));
            return;
        }

        if (!_pendingPickupableReplicaSpawns.Add(state.NetworkId)) return;
        try
        {
            MethodInfo? startCoroutine = GetType().GetMethods(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(method =>
                {
                    if (method.Name != "StartCoroutine") return false;
                    ParameterInfo[] parameters = method.GetParameters();
                    return parameters.Length == 1 &&
                        typeof(IEnumerator).IsAssignableFrom(parameters[0].ParameterType);
                });
            if (startCoroutine == null)
                throw new MissingMethodException("MonoBehaviour.StartCoroutine(IEnumerator) was not found.");
            startCoroutine.Invoke(this, new object[] { SpawnPickupableReplica(state.NetworkId, state.Payload) });
        }
        catch (Exception exception)
        {
            _pendingPickupableReplicaSpawns.Remove(state.NetworkId);
            Log.LogWarning("Could not start item prefab load for " + state.Payload + ": " +
                exception.GetBaseException().Message);
        }
    }

    private Component? FindLocalPickupableReplica(ReplicatedEntityState state)
    {
        Type? pickupableType = FindGameType("Pickupable");
        if (pickupableType == null) return null;

        UnityEngine.Object[] found;
        try { found = UnityEngine.Object.FindObjectsOfType(pickupableType); }
        catch { return null; }

        Component? nearest = null;
        float nearestDistanceSquared = 6.25f;
        Vector3 target = new Vector3(state.X, state.Y, state.Z);
        foreach (UnityEngine.Object item in found)
        {
            Component? candidate = item as Component;
            if (candidate == null || candidate.transform == null ||
                _replicatedPickupables.Values.Any(value => value == candidate) ||
                !TryReadPickupable(candidate, out string techName, out int techTypeId, out bool canPickup) ||
                !canPickup ||
                !string.Equals(techName, state.Payload, StringComparison.Ordinal))
                continue;

            Vector3 position = candidate.transform.position;
            float dx = position.x - target.x;
            float dy = position.y - target.y;
            float dz = position.z - target.z;
            float distanceSquared = dx * dx + dy * dy + dz * dz;
            if (distanceSquared < nearestDistanceSquared)
            {
                nearestDistanceSquared = distanceSquared;
                nearest = candidate;
            }
        }
        return nearest;
    }

    private IEnumerator SpawnPickupableReplica(ulong networkId, string techTypeName)
    {
        Type? craftDataType = FindGameType("CraftData");
        Type? techType = FindGameType("TechType");
        Type? pickupableType = FindGameType("Pickupable");
        object? prefabTask = null;

        try
        {
            if (craftDataType == null || techType == null || pickupableType == null)
                throw new InvalidOperationException("CraftData, TechType or Pickupable type was unavailable.");

            object techTypeValue = Enum.Parse(techType, techTypeName, true);
            MethodInfo? loadMethod = craftDataType.GetMethods(
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(method => method.Name == "GetPrefabForTechTypeAsync")
                .FirstOrDefault(method =>
                {
                    ParameterInfo[] parameters = method.GetParameters();
                    return parameters.Length >= 1 && parameters.Length <= 2 &&
                        parameters[0].ParameterType == techType &&
                        (parameters.Length == 1 || parameters[1].ParameterType == typeof(bool));
                });
            if (loadMethod == null)
                throw new MissingMethodException("CraftData.GetPrefabForTechTypeAsync(TechType[, bool]) was not found.");

            ParameterInfo[] loadParameters = loadMethod.GetParameters();
            object?[] loadArguments = loadParameters.Length == 1
                ? new object?[] { techTypeValue }
                : new object?[] { techTypeValue, true };
            prefabTask = loadMethod.Invoke(null, loadArguments);
            if (prefabTask == null)
                throw new InvalidOperationException("CraftData returned a null prefab task.");
        }
        catch (Exception exception)
        {
            _pendingPickupableReplicaSpawns.Remove(networkId);
            Log.LogWarning("Could not request item prefab " + techTypeName + ": " +
                exception.GetBaseException().Message);
            if (_replicatedWorldEntities.TryGetValue(networkId, out ReplicatedEntityState? fallbackState))
                UpsertWorldMarker("entity:" + networkId.ToString("X16"), WorldObjectKind.Item,
                    new Vector3(fallbackState.X, fallbackState.Y, fallbackState.Z), fallbackState.Yaw);
            yield break;
        }

        // CraftData builds differ: some return Task<GameObject>, others expose
        // an AsyncOperation-style isDone/Result pair. Yielding a Task object itself
        // does not wait for completion in Unity, so poll its completion explicitly.
        bool completionPropertyFound = false;
        while (true)
        {
            object? completedValue = GetMember(prefabTask, "IsCompleted");
            if (completedValue == null) completedValue = GetMember(prefabTask, "isDone");
            if (completedValue == null) completedValue = GetMember(prefabTask, "IsDone");
            if (completedValue != null)
            {
                completionPropertyFound = true;
                if (Convert.ToBoolean(completedValue)) break;
                yield return null;
                continue;
            }

            // Unknown awaitable: give the engine one frame before inspecting result.
            if (!completionPropertyFound) yield return null;
            break;
        }

        GameObject? prefab = null;
        try
        {
            object? resultObject = GetMember(prefabTask, "Result");
            if (resultObject == null) resultObject = GetMember(prefabTask, "result");
            prefab = resultObject as GameObject;

            MethodInfo? getResult = prefabTask.GetType().GetMethod("GetResult",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, Type.EmptyTypes, null);
            if (prefab == null && getResult != null)
                prefab = getResult.Invoke(prefabTask, null) as GameObject;

            object? faulted = GetMember(prefabTask, "IsFaulted");
            if (faulted != null && Convert.ToBoolean(faulted))
                throw new InvalidOperationException("The asynchronous prefab task failed.");
            if (prefab == null)
                throw new InvalidOperationException("The asynchronous prefab task returned no GameObject.");
        }
        catch (Exception exception)
        {
            _pendingPickupableReplicaSpawns.Remove(networkId);
            Log.LogWarning("Could not complete item prefab load " + techTypeName + ": " +
                exception.GetBaseException().Message);
            if (_replicatedWorldEntities.TryGetValue(networkId, out ReplicatedEntityState? fallbackState))
                UpsertWorldMarker("entity:" + networkId.ToString("X16"), WorldObjectKind.Item,
                    new Vector3(fallbackState.X, fallbackState.Y, fallbackState.Z), fallbackState.Yaw);
            yield break;
        }

        if (!_replicatedWorldEntities.TryGetValue(networkId, out ReplicatedEntityState? latestState) ||
            latestState.Kind != ReplicatedEntityKind.Item)
        {
            _pendingPickupableReplicaSpawns.Remove(networkId);
            yield break;
        }

        GameObject clone;
        Component? pickupable;
        try
        {
            clone = UnityEngine.Object.Instantiate(prefab);
            clone.name = "SubnauticaTogether_Item_" + networkId.ToString("X16");
            clone.transform.position = new Vector3(latestState.X, latestState.Y, latestState.Z);
            clone.transform.rotation = Quaternion.Euler(0f, latestState.Yaw, 0f);
            pickupable = GetComponentByType(clone, pickupableType);
            if (pickupable == null)
            {
                UnityEngine.Object.Destroy(clone);
                throw new InvalidOperationException("Loaded TechType prefab has no Pickupable component.");
            }
            _replicatedPickupables[networkId] = pickupable;
            _spawnedPickupableReplicas.Add(networkId);
            RemoveWorldMarker("entity:" + networkId.ToString("X16"));
        }
        catch (Exception exception)
        {
            Log.LogWarning("Could not instantiate item replica " + techTypeName + ": " +
                exception.GetBaseException().Message);
            if (_replicatedWorldEntities.TryGetValue(networkId, out ReplicatedEntityState? fallbackState))
                UpsertWorldMarker("entity:" + networkId.ToString("X16"), WorldObjectKind.Item,
                    new Vector3(fallbackState.X, fallbackState.Y, fallbackState.Z), fallbackState.Yaw);
        }

        _pendingPickupableReplicaSpawns.Remove(networkId);
    }

    private void RemoveWorldMarker(string key)
    {
        if (!_remoteWorldMarkers.TryGetValue(key, out RemoteWorldMarker? marker)) return;
        if (marker.Transform != null) Destroy(marker.Transform.gameObject);
        _remoteWorldMarkers.Remove(key);
    }

    private void UpsertWorldMarker(string key, WorldObjectKind kind, Vector3 position, float yaw)
    {
        if (!_remoteWorldMarkers.TryGetValue(key, out RemoteWorldMarker? marker))
        {
            PrimitiveType primitive = kind == WorldObjectKind.Creature
                ? PrimitiveType.Capsule : PrimitiveType.Sphere;
            GameObject visual = GameObject.CreatePrimitive(primitive);
            visual.name = "SubnauticaTogether_" + kind + "_" + key;
            visual.transform.localScale = kind == WorldObjectKind.Creature
                ? new Vector3(0.45f, 0.65f, 0.45f)
                : kind == WorldObjectKind.Item
                    ? new Vector3(0.22f, 0.22f, 0.22f)
                    : new Vector3(0.35f, 0.35f, 0.35f);
            Collider? collider = visual.GetComponent<Collider>();
            if (collider != null) collider.enabled = false;
            Renderer? renderer = visual.GetComponent<Renderer>();
            if (renderer != null)
                renderer.material.color = kind == WorldObjectKind.Beacon
                    ? new Color(0.1f, 0.75f, 1f)
                    : kind == WorldObjectKind.Item
                        ? new Color(1f, 0.8f, 0.15f)
                        : new Color(1f, 0.25f, 0.18f);
            marker = new RemoteWorldMarker(visual.transform);
            _remoteWorldMarkers[key] = marker;
        }

        marker.SetTarget(position, Quaternion.Euler(0f, yaw, 0f));
    }

    private void RebuildLatestWorldSnapshot()
    {
        _latestWorldSnapshot.Clear();
        _latestWorldSnapshot.AddRange(_latestBeaconSnapshot);
        foreach (KeyValuePair<ulong, ReplicatedEntityState> pair in _replicatedWorldEntities)
        {
            ReplicatedEntityState state = pair.Value;
            int localMapId = _mapEntityIds[pair.Key];
            WorldObjectKind kind = state.Kind == ReplicatedEntityKind.Item
                ? WorldObjectKind.Item
                : state.Kind == ReplicatedEntityKind.Creature
                    ? WorldObjectKind.Creature : WorldObjectKind.Beacon;
            _latestWorldSnapshot.Add(new WorldObjectSnapshot(-1, localMapId, kind,
                state.Payload, state.X, state.Y, state.Z, state.Yaw));
        }
    }

    private void RefreshHostAddresses()
    {
        _hostAddresses.Clear();
        try
        {
            foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (networkInterface.OperationalStatus != OperationalStatus.Up ||
                    networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (UnicastIPAddressInformation unicast in networkInterface.GetIPProperties().UnicastAddresses)
                {
                    IPAddress ip = unicast.Address;
                    if (ip.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ip) ||
                        ip.ToString().StartsWith("169.254.", StringComparison.Ordinal)) continue;
                    string adapter = networkInterface.Name + " " + networkInterface.Description;
                    bool isRadmin = adapter.IndexOf("Radmin", StringComparison.OrdinalIgnoreCase) >= 0;
                    string label = (isRadmin ? "[Radmin] " : "") + networkInterface.Name + " - " + ip;
                    _hostAddresses.Add(new HostAddressOption(label, ip.ToString(), isRadmin));
                }
            }
        }
        catch (Exception exception) { Log.LogWarning("Could not enumerate network adapters: " + exception.Message); }

        _hostAddresses.Sort((a, b) =>
        {
            if (a.IsRadmin != b.IsRadmin) return a.IsRadmin ? -1 : 1;
            return string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase);
        });
        if (_hostAddresses.Count == 0) { _selectedHostAddress = 0; return; }
        _selectedHostAddress = Mathf.Clamp(_selectedHostAddress, 0, _hostAddresses.Count - 1);
    }

    private static Transform? FindLocalPlayerTransform()
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        Type? playerType = FindGameType("Player");
        if (playerType == null) return null;
        object? player = playerType.GetProperty("main", flags)?.GetValue(null, null)
            ?? playerType.GetField("main", flags)?.GetValue(null);
        return (player as Component)?.transform;
    }

    private void OnRemotePoseMotion(int playerId, float x, float y, float z, float yaw,
        float velocityX, float velocityY, float velocityZ)
    {
        _remotePlayerPositions[playerId] = new Vector3(x, y, z);
        _remotePlayerPositionTimes[playerId] = Time.unscaledTime;
        if (!_remotePlayers.TryGetValue(playerId, out RemoteAvatar? avatar))
        {
            GameObject? body = CreateRemotePlayerBody(playerId);
            if (body == null)
            {
                Log.LogWarning($"Could not clone Subnautica's original player body for peer {playerId}; refusing to spawn a capsule placeholder.");
                return;
            }
            avatar = new RemoteAvatar(body.transform, body.GetComponentsInChildren<Animator>(true));
            _remotePlayers[playerId] = avatar;

            if (_pendingRemoteAnimations.TryGetValue(playerId, out PlayerAnimationSnapshot? pendingSnapshot))
            {
                avatar.ApplyAnimation(pendingSnapshot);
                _pendingRemoteAnimations.Remove(playerId);
            }
            if (_pendingRemoteTriggers.TryGetValue(playerId, out List<PlayerAnimationTriggerEvent>? pendingTriggers))
            {
                foreach (PlayerAnimationTriggerEvent pendingTrigger in pendingTriggers)
                    avatar.ApplyTrigger(pendingTrigger);
                _pendingRemoteTriggers.Remove(playerId);
            }
        }
        avatar.SetTarget(new Vector3(x, y, z), Quaternion.Euler(0f, yaw, 0f));
        avatar.SetMotion(velocityX, velocityY, velocityZ, yaw);
    }

    private void OnRemoteAnimationReceived(int playerId, PlayerAnimationSnapshot snapshot)
    {
        if (_remotePlayers.TryGetValue(playerId, out RemoteAvatar? avatar))
            avatar.ApplyAnimation(snapshot);
        else
            _pendingRemoteAnimations[playerId] = snapshot;
    }

    private void OnRemoteAnimationTriggerReceived(int playerId, PlayerAnimationTriggerEvent trigger)
    {
        if (_remotePlayers.TryGetValue(playerId, out RemoteAvatar? avatar))
        {
            avatar.ApplyTrigger(trigger);
            return;
        }

        if (!_pendingRemoteTriggers.TryGetValue(playerId, out List<PlayerAnimationTriggerEvent>? pending))
        {
            pending = new List<PlayerAnimationTriggerEvent>(4);
            _pendingRemoteTriggers[playerId] = pending;
        }
        // Triggers are one-shot events; retain only a small bounded burst until
        // the first pose creates the remote avatar.
        if (pending.Count == 16) pending.RemoveAt(0);
        pending.Add(trigger);
    }

    private PlayerAnimationSnapshot? CaptureLocalAnimationSnapshot()
    {
        if (_localPlayer == null) return null;
        Transform? bodyTransform = _localPlayer.Find("body");
        if (bodyTransform == null)
        {
            foreach (Transform child in _localPlayer.GetComponentsInChildren<Transform>(true))
            {
                if (child != _localPlayer &&
                    string.Equals(child.name, "body", StringComparison.OrdinalIgnoreCase))
                {
                    bodyTransform = child;
                    break;
                }
            }
        }
        if (bodyTransform == null) return null;

        Animator[] animators = bodyTransform.GetComponentsInChildren<Animator>(true);
        if (animators.Length == 0) return null;

        var parameters = new List<PlayerAnimationParameter>(PlayerAnimationSnapshot.MaximumParameters);
        int animatorCount = Math.Min(animators.Length, PlayerAnimationSnapshot.MaximumAnimators);
        for (int animatorIndex = 0; animatorIndex < animatorCount; animatorIndex++)
        {
            Animator animator = animators[animatorIndex];
            if (animator == null || !animator.enabled) continue;
            AnimatorControllerParameter[] animatorParameters;
            try { animatorParameters = animator.parameters; }
            catch { continue; }
            if (animatorParameters == null) continue;

            foreach (AnimatorControllerParameter parameter in animatorParameters)
            {
                if (parameters.Count >= PlayerAnimationSnapshot.MaximumParameters) break;
                if (parameter == null) continue;
                try
                {
                    switch (parameter.type)
                    {
                        case AnimatorControllerParameterType.Float:
                            parameters.Add(new PlayerAnimationParameter((byte)animatorIndex,
                                parameter.nameHash, PlayerAnimationParameterKind.Float,
                                animator.GetFloat(parameter.nameHash), 0, false));
                            break;
                        case AnimatorControllerParameterType.Int:
                            parameters.Add(new PlayerAnimationParameter((byte)animatorIndex,
                                parameter.nameHash, PlayerAnimationParameterKind.Integer,
                                0f, animator.GetInteger(parameter.nameHash), false));
                            break;
                        case AnimatorControllerParameterType.Bool:
                            parameters.Add(new PlayerAnimationParameter((byte)animatorIndex,
                                parameter.nameHash, PlayerAnimationParameterKind.Boolean,
                                0f, 0, animator.GetBool(parameter.nameHash)));
                            break;
                    }
                }
                catch
                {
                    // Ignore a parameter that the running game's Animator cannot read.
                }
            }
        }

        return new PlayerAnimationSnapshot(++_animationSequence, parameters);
    }


    /// <summary>
    /// Clones only the game's body child, never the full Player root (which owns
    /// local camera, input, inventory and survival controllers).
    /// </summary>
    private static GameObject? CreateRemotePlayerBody(int playerId)
    {
        Transform? localPlayer = FindLocalPlayerTransform();
        if (localPlayer == null) return null;

        Transform? bodyTransform = localPlayer.Find("body");
        if (bodyTransform == null)
        {
            foreach (Transform child in localPlayer.GetComponentsInChildren<Transform>(true))
            {
                if (child != localPlayer && string.Equals(child.name, "body", StringComparison.OrdinalIgnoreCase))
                {
                    bodyTransform = child;
                    break;
                }
            }
        }

        if (bodyTransform == null) return null;

        // Network coordinates describe the Player root, not its visual body
        // child. Preserve the body's local offset/rotation under a separate root
        // so the remote model lines up with the host's actual player transform.
        Vector3 bodyLocalPosition = bodyTransform.localPosition;
        Quaternion bodyLocalRotation = bodyTransform.localRotation;
        Vector3 bodyLocalScale = bodyTransform.localScale;
        GameObject avatarRoot = new GameObject("SubnauticaTogether_RemotePlayer_" + playerId);
        avatarRoot.transform.position = localPlayer.position;
        avatarRoot.transform.rotation = localPlayer.rotation;

        GameObject clone = UnityEngine.Object.Instantiate(bodyTransform.gameObject);
        clone.name = "RemoteBody";
        SetParent(clone.transform, avatarRoot.transform);
        clone.transform.localPosition = bodyLocalPosition;
        clone.transform.localRotation = bodyLocalRotation;
        clone.transform.localScale = bodyLocalScale;
        clone.SetActive(true);
        avatarRoot.SetActive(true);

        // Disable cloned colliders so the visual replica cannot interfere with
        // local physics. The Animator and renderers are intentionally preserved.
        Collider[] colliders = clone.GetComponentsInChildren<Collider>(true);
        foreach (Collider collider in colliders)
            if (collider != null) collider.enabled = false;

        Rigidbody[] rigidbodies = clone.GetComponentsInChildren<Rigidbody>(true);
        foreach (Rigidbody rigidbody in rigidbodies)
            if (rigidbody != null) rigidbody.isKinematic = true;

        // The cloned body may contain game-specific scripts that still reference
        // Player.main. Disable those scripts so they cannot drive the remote copy
        // from the local player's state. Keep Unity Animator active for visuals.
        MonoBehaviour[] behaviours = clone.GetComponentsInChildren<MonoBehaviour>(true);
        foreach (MonoBehaviour behaviour in behaviours)
            if (behaviour != null) behaviour.enabled = false;

        Log.LogInfo("Created detached player root for remote player " + playerId +
            " with " + clone.GetComponentsInChildren<Animator>(true).Length + " Animator component(s).");
        return avatarRoot;
    }

    private void OnConnectionLost()
    {
        ClearRemotePlayers();
        ResetLocalPoseSampling();
        _roomCode = string.Empty;
        _status = "Соединение с хостом потеряно";
    }

    private void ResetLocalPoseSampling()
    {
        _hasLocalPoseSample = false;
        _lastLocalPosePosition = new Vector3(0f, 0f, 0f);
        _lastLocalPoseTime = 0f;
    }

    private void RemoveRemotePlayer(int playerId)
    {
        if (_remotePlayers.TryGetValue(playerId, out RemoteAvatar? avatar))
        {
            if (avatar.Transform != null) Destroy(avatar.Transform.gameObject);
            _remotePlayers.Remove(playerId);
        }
    }

    private void ClearRemotePlayers()
    {
        foreach (RemoteAvatar avatar in _remotePlayers.Values)
            if (avatar.Transform != null) Destroy(avatar.Transform.gameObject);
        _remotePlayers.Clear();
        _remotePlayerPositions.Clear();
        _remotePlayerPositionTimes.Clear();
        _pendingRemoteAnimations.Clear();
        _pendingRemoteTriggers.Clear();
        _hostPickupables.Clear();
        _pendingLocalPickups.Clear();
        ClearWorldMarkers();
    }

    private void ClearWorldMarkers()
    {
        foreach (RemoteWorldMarker marker in _remoteWorldMarkers.Values)
            if (marker.Transform != null) Destroy(marker.Transform.gameObject);
        _remoteWorldMarkers.Clear();

        foreach (ulong networkId in _spawnedPickupableReplicas)
            if (_replicatedPickupables.TryGetValue(networkId, out Component? pickupable) &&
                pickupable != null)
                UnityEngine.Object.Destroy(pickupable.gameObject);
        _spawnedPickupableReplicas.Clear();
        _replicatedPickupables.Clear();
        _hostPickupables.Clear();
        _pendingPickupableReplicaSpawns.Clear();
        _latestWorldSnapshot.Clear();
        _latestBeaconSnapshot.Clear();
        _replicatedWorldEntities.Clear();
        _mapEntityIds.Clear();
        _worldEntityTracker.Reset();
        _nextMapEntityId = int.MinValue;
    }

    private void OnGUI()
    {
        int previousDepth = GUI.depth;
        Color previousColor = GUI.color;
        Color previousBackground = GUI.backgroundColor;
        Color previousContent = GUI.contentColor;
        GUI.depth = -10000;
        GUI.color = Color.white;
        GUI.backgroundColor = new Color(0.035f, 0.12f, 0.17f, 0.97f);
        GUI.contentColor = Color.white;

        if (!_guiLogged)
        {
            _guiLogged = true;
            Log.LogInfo($"Subnautica Together menu UI is running. Screen: {Screen.width}x{Screen.height}.");
        }

        bool mainMenu = _localPlayer == null;
        // The main-menu entry and its pages are real Unity UI objects cloned
        // from the game's own Play button. The legacy IMGUI window is in-game only.
        if (mainMenu)
        {
            _windowOpen = false;
        }
        else if (_toggleWindowKey.Value.IsDown())
        {
            _windowOpen = !_windowOpen;
            if (_windowOpen) _menuPage = 0;
        }

        if (_windowOpen && !mainMenu)
        {
            _windowRect.x = Mathf.Clamp(_windowRect.x, 8f, Mathf.Max(8f, Screen.width - _windowRect.width - 8f));
            _windowRect.y = Mathf.Clamp(_windowRect.y, 8f, Mathf.Max(8f, Screen.height - _windowRect.height - 8f));
            _windowRect = GUI.Window(781204, _windowRect, DrawWindow, "SUBNAUTICA TOGETHER");
        }

        if (_worldMapOpen && _localPlayer != null)
            _worldMapRect = GUI.Window(781205, _worldMapRect, DrawWorldMap, "ОБЩАЯ КАРТА · РАДИУС 500 М");

        GUI.depth = previousDepth;
        GUI.color = previousColor;
        GUI.backgroundColor = previousBackground;
        GUI.contentColor = previousContent;
    }

    private void DrawWorldMap(int windowId)
    {
        Rect map = new Rect(22f, 42f, 330f, 285f);
        GUI.Box(map, "");
        float centerX = map.x + map.width * 0.5f;
        float centerY = map.y + map.height * 0.5f;
        GUI.Box(new Rect(centerX - 5f, centerY - 5f, 10f, 10f), "Я");
        if (_localPlayer != null)
        {
            Vector3 origin = _localPlayer.position;
            foreach (WorldObjectSnapshot item in _latestWorldSnapshot)
            {
                float dx = item.X - origin.x;
                float dz = item.Z - origin.z;
                float px = centerX + (dx / 1000f) * map.width;
                float py = centerY + (dz / 1000f) * map.height;
                if (px < map.x || px > map.x + map.width - 12f || py < map.y || py > map.y + map.height - 12f)
                    continue;
                string marker = item.Kind == WorldObjectKind.Beacon ? "М" :
                    item.Kind == WorldObjectKind.Item ? "П" : "С";
                GUI.Box(new Rect(px - 5f, py - 5f, 12f, 12f), marker);
            }
        }
        GUI.Label(new Rect(22f, 335f, 330f, 24f), "Я · игрок   М · маяк   С · существо   П · предмет");
        GUI.Label(new Rect(22f, 357f, 330f, 22f), "Метки обновляются автоматически");
        GUI.DragWindow(new Rect(0f, 0f, 10000f, 24f));
    }

    private void DrawWindow(int windowId)
    {
        GUILayout.Label("СЕТЕВАЯ ИГРА");
        GUILayout.Label("До 3 игроков · хост + 2 друга");
        GUILayout.Space(10f);

        if (_menuPage == 0)
        {
            GUILayout.Label("Выбери, что хочешь сделать:");
            GUILayout.Space(8f);
            if (GUILayout.Button("СОЗДАТЬ СЕРВЕР", GUILayout.Height(42f))) { RefreshHostAddresses(); _menuPage = 1; }
            if (GUILayout.Button("ПОДКЛЮЧИТЬСЯ К ИГРЕ", GUILayout.Height(42f))) _menuPage = 2;
            if (_localPlayer != null && GUILayout.Button("ОБЩАЯ КАРТА", GUILayout.Height(36f))) _worldMapOpen = !_worldMapOpen;
        }
        else if (_menuPage == 1)
        {
            GUILayout.Label("СОЗДАНИЕ СЕРВЕРА");
            GUILayout.Label("Выбери сетевой адаптер, через который друг подключится:");
            string selectedLabel = _hostAddresses.Count == 0 ? "Нет активных IPv4-адресов" :
                _hostAddresses[Mathf.Clamp(_selectedHostAddress, 0, _hostAddresses.Count - 1)].Label;
            if (GUILayout.Button("СЕТЬ: " + selectedLabel, GUILayout.Height(32f))) _addressListOpen = !_addressListOpen;
            if (_addressListOpen)
            {
                if (GUILayout.Button("Обновить список адресов")) RefreshHostAddresses();
                foreach (HostAddressOption option in _hostAddresses)
                {
                    bool selected = _hostAddresses.Count > 0 &&
                        _hostAddresses[Mathf.Clamp(_selectedHostAddress, 0, _hostAddresses.Count - 1)].Address == option.Address;
                    if (GUILayout.Button((selected ? "✓ " : "") + option.Label, GUILayout.Height(27f)))
                    { _selectedHostAddress = _hostAddresses.IndexOf(option); _addressListOpen = false; }
                }
            }
            GUILayout.Label("Твой IP: " + (_hostAddresses.Count == 0 ? "не найден" :
                _hostAddresses[Mathf.Clamp(_selectedHostAddress, 0, _hostAddresses.Count - 1)].Address));
            GUILayout.Label("Для игры через Radmin выбирай адрес [Radmin].");
            if (GUILayout.Button("ЗАПУСТИТЬ СЕРВЕР", GUILayout.Height(40f)))
            {
                ClearRemotePlayers();
                ResetLocalPoseSampling();
                if (_hostAddresses.Count == 0) RefreshHostAddresses();
                if (_hostAddresses.Count == 0) _status = "Не найден активный IPv4-адрес.";
                else
                {
                    string selectedIp = _hostAddresses[Mathf.Clamp(_selectedHostAddress, 0, _hostAddresses.Count - 1)].Address;
                    _friendAddress = selectedIp;
                    if (_network != null && _network.StartHost(selectedIp)) _roomCode = _network.RoomCode;
                }
            }
            if (!string.IsNullOrEmpty(_roomCode))
            {
                GUILayout.Space(6f);
                GUILayout.Label("IP ДЛЯ ДРУГА: " + _friendAddress);
                GUILayout.Label("КОД КОМНАТЫ: " + _roomCode);
                GUILayout.Label("Отправь другу IP и код комнаты.");
            }
            GUILayout.Space(8f);
            GUILayout.Label("Хост передаёт маяки и координаты существ.");
        }
        else if (_menuPage == 2)
        {
            GUILayout.Label("ПОДКЛЮЧЕНИЕ К СЕРВЕРУ");
            GUILayout.Label("IP компьютера хоста:");
            _friendAddress = GUILayout.TextField(_friendAddress);
            GUILayout.Space(5f);
            GUILayout.Label("Код комнаты:");
            _roomCode = GUILayout.TextField(_roomCode);
            if (GUILayout.Button("ПОДКЛЮЧИТЬСЯ", GUILayout.Height(40f)))
            { ClearRemotePlayers(); ResetLocalPoseSampling(); _network?.StartClient(_friendAddress.Trim(), _roomCode.Trim()); }
        }

        GUILayout.Space(10f);
        GUILayout.Label("СОСТОЯНИЕ: " + _status);
        if (_network != null && (_status.StartsWith("Room created", StringComparison.Ordinal) ||
            _status.StartsWith("Connected", StringComparison.Ordinal)))
        {
            if (GUILayout.Button("ОТКЛЮЧИТЬСЯ"))
            { _network.Stop(); ClearRemotePlayers(); ResetLocalPoseSampling(); _roomCode = ""; }
        }
        GUILayout.BeginHorizontal();
        if (_menuPage != 0 && GUILayout.Button("НАЗАД", GUILayout.Height(30f))) { _menuPage = 0; _addressListOpen = false; }
        if (GUILayout.Button("ЗАКРЫТЬ", GUILayout.Height(30f))) _windowOpen = false;
        GUILayout.EndHorizontal();
        GUI.DragWindow(new Rect(0f, 0f, 10000f, 24f));
    }

    private void OnDestroy()
    {
        ClearRemotePlayers();
        _network?.Dispose();
    }

    private sealed class HostAddressOption
    {
        public string Label { get; }
        public string Address { get; }
        public bool IsRadmin { get; }
        public HostAddressOption(string label, string address, bool isRadmin)
        { Label = label; Address = address; IsRadmin = isRadmin; }
    }

    private sealed class PendingPickup
    {
        public Component Pickupable { get; }
        public object[] Arguments { get; }
        public int TechTypeId { get; }
        public ulong NetworkId { get; }
        public float CreatedAt { get; }

        public PendingPickup(Component pickupable, object[] arguments, int techTypeId, ulong networkId)
        {
            Pickupable = pickupable;
            Arguments = arguments == null ? Array.Empty<object>() : (object[])arguments.Clone();
            TechTypeId = techTypeId;
            NetworkId = networkId;
            CreatedAt = Time.unscaledTime;
        }
    }

    private sealed class RemoteAvatar
    {
        public Transform Transform { get; }
        private Vector3 _targetPosition;
        private Quaternion _targetRotation;
        private bool _hasTarget;
        private readonly Animator[] _animators;
        public RemoteAvatar(Transform transform, Animator[] animators) { Transform = transform; _animators = animators; }
        public void SetTarget(Vector3 position, Quaternion rotation)
        {
            _targetPosition = position; _targetRotation = rotation;
            if (!_hasTarget) { Transform.position = position; Transform.rotation = rotation; _hasTarget = true; }
        }
        public void SetMotion(float velocityX, float velocityY, float velocityZ, float yaw)
        {
            // Animator movement axes are local to the avatar, not world-space.
            double radians = yaw * (Math.PI / 180.0);
            float localX = (float)(Math.Cos(radians) * velocityX - Math.Sin(radians) * velocityZ);
            float localZ = (float)(Math.Sin(radians) * velocityX + Math.Cos(radians) * velocityZ);
            float speed = (float)Math.Sqrt(localX * localX + velocityY * velocityY + localZ * localZ);
            foreach (Animator animator in _animators)
            {
                if (animator == null) continue;
                animator.SetFloat("move_speed", speed);
                animator.SetFloat("move_speed_x", localX);
                animator.SetFloat("move_speed_y", velocityY);
                animator.SetFloat("move_speed_z", localZ);
            }
        }
        public void ApplyAnimation(PlayerAnimationSnapshot snapshot)
        {
            foreach (PlayerAnimationParameter parameter in snapshot.Parameters)
            {
                if (parameter.AnimatorIndex >= _animators.Length) continue;
                Animator animator = _animators[parameter.AnimatorIndex];
                if (animator == null || !animator.enabled) continue;
                switch (parameter.Kind)
                {
                    case PlayerAnimationParameterKind.Float:
                        animator.SetFloat(parameter.NameHash, parameter.FloatValue);
                        break;
                    case PlayerAnimationParameterKind.Integer:
                        animator.SetInteger(parameter.NameHash, parameter.IntegerValue);
                        break;
                    case PlayerAnimationParameterKind.Boolean:
                        animator.SetBool(parameter.NameHash, parameter.BooleanValue);
                        break;
                }
            }
        }
        public void ApplyTrigger(PlayerAnimationTriggerEvent trigger)
        {
            if (trigger.AnimatorIndex >= _animators.Length) return;
            Animator animator = _animators[trigger.AnimatorIndex];
            if (animator != null && animator.enabled)
                animator.SetTrigger(trigger.NameHash);
        }
        public void Smooth(float deltaTime)
        {
            if (!_hasTarget || Transform == null) return;
            float blend = Mathf.Clamp01(deltaTime * 12f);
            Transform.position = Vector3.Lerp(Transform.position, _targetPosition, blend);
            Transform.rotation = Quaternion.Slerp(Transform.rotation, _targetRotation, blend);
        }
    }

    private sealed class RemoteWorldMarker
    {
        public Transform Transform { get; }
        private Vector3 _targetPosition;
        private Quaternion _targetRotation;
        private bool _hasTarget;
        public RemoteWorldMarker(Transform transform) { Transform = transform; }
        public void SetTarget(Vector3 position, Quaternion rotation)
        {
            _targetPosition = position; _targetRotation = rotation;
            if (!_hasTarget) { Transform.position = position; Transform.rotation = rotation; _hasTarget = true; }
        }
        public void Smooth(float deltaTime)
        {
            if (!_hasTarget || Transform == null) return;
            float blend = Mathf.Clamp01(deltaTime * 8f);
            Transform.position = Vector3.Lerp(Transform.position, _targetPosition, blend);
            Transform.rotation = Quaternion.Slerp(Transform.rotation, _targetRotation, blend);
        }
    }
}
