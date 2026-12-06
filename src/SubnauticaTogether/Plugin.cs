using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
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
    public const string PluginVersion = "0.1.6";

    internal static ManualLogSource Log = null!;
    private LobbyNetwork? _network;
    private ConfigEntry<KeyboardShortcut> _toggleWindowKey = null!;
    private readonly Dictionary<int, RemoteAvatar> _remotePlayers = new Dictionary<int, RemoteAvatar>();
    private readonly List<HostAddressOption> _hostAddresses = new List<HostAddressOption>();
    private string _friendAddress = "";
    private bool _addressListOpen;
    private int _selectedHostAddress;
    private string _roomCode = "";
    private string _status = "Not connected";
    private bool _windowOpen = true;
    private bool _guiLogged;
    private Rect _windowRect = new Rect(20f, 20f, 390f, 390f);
    private Transform? _localPlayer;
    private float _nextPlayerLookup;
    private float _nextPoseSend;

    private void Awake()
    {
        Log = Logger;
        _toggleWindowKey = Config.Bind("General", "ToggleWindowKey", new KeyboardShortcut(KeyCode.F6), "Keyboard shortcut for showing or hiding the multiplayer window.");
        _network = new LobbyNetwork();
        _network.StatusChanged += message =>
        {
            _status = message;
            Log.LogInfo(message);
        };
        _network.RemotePoseReceived += OnRemotePose;
        _network.RemotePlayerLeft += RemoveRemotePlayer;
        RefreshHostAddresses();
        Log.LogInfo($"{PluginName} {PluginVersion} loaded. Unity {Application.unityVersion}; game {Application.version}.");
    }

    private void Update()
    {
        // Use BepInEx input abstraction for compatibility with Unity input backends.
        if (_toggleWindowKey.Value.IsDown())
        {
            _windowOpen = !_windowOpen;
            Log.LogInfo($"Multiplayer window toggled: {_windowOpen}");
        }

        _network?.PollEvents();

        if (_localPlayer == null && Time.unscaledTime >= _nextPlayerLookup)
        {
            _localPlayer = FindLocalPlayerTransform();
            _nextPlayerLookup = Time.unscaledTime + 1f;
        }

        if (_network != null && _localPlayer != null && Time.unscaledTime >= _nextPoseSend)
        {
            Vector3 position = _localPlayer.position;
            _network.SendLocalPose(position.x, position.y, position.z, _localPlayer.eulerAngles.y);
            _nextPoseSend = Time.unscaledTime + 0.1f;
        }

        foreach (RemoteAvatar avatar in _remotePlayers.Values)
            avatar.Smooth(Time.deltaTime);
    }


    private void RefreshHostAddresses()
    {
        _hostAddresses.Clear();
        try
        {
            foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (networkInterface.OperationalStatus != OperationalStatus.Up ||
                    networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;

                foreach (UnicastIPAddressInformation unicast in networkInterface.GetIPProperties().UnicastAddresses)
                {
                    IPAddress ip = unicast.Address;
                    if (ip.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ip) ||
                        ip.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                        continue;

                    string adapter = networkInterface.Name + " " + networkInterface.Description;
                    bool isRadmin = adapter.IndexOf("Radmin", StringComparison.OrdinalIgnoreCase) >= 0;
                    string label = (isRadmin ? "[Radmin] " : "") + networkInterface.Name + " - " + ip;
                    _hostAddresses.Add(new HostAddressOption(label, ip.ToString(), isRadmin));
                }
            }
        }
        catch (Exception exception)
        {
            Log.LogWarning("Could not enumerate network adapters: " + exception.Message);
        }

        _hostAddresses.Sort((a, b) =>
        {
            if (a.IsRadmin != b.IsRadmin) return a.IsRadmin ? -1 : 1;
            return string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase);
        });

        if (_hostAddresses.Count == 0)
        {
            _selectedHostAddress = 0;
            return;
        }

        _selectedHostAddress = Mathf.Clamp(_selectedHostAddress, 0, _hostAddresses.Count - 1);
    }

    private static Transform? FindLocalPlayerTransform()
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        Type? playerType = Type.GetType("Player, Assembly-CSharp");

        if (playerType == null)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                playerType = assembly.GetType("Player", false);
                if (playerType != null)
                    break;
            }
        }

        if (playerType == null)
            return null;

        object? player = playerType.GetProperty("main", flags)?.GetValue(null, null)
            ?? playerType.GetField("main", flags)?.GetValue(null);

        return (player as Component)?.transform;
    }

    private void OnRemotePose(int playerId, float x, float y, float z, float yaw)
    {
        if (!_remotePlayers.TryGetValue(playerId, out RemoteAvatar? avatar))
        {
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = $"SubnauticaTogether_RemotePlayer_{playerId}";
            body.transform.localScale = new Vector3(0.65f, 0.9f, 0.65f);

            Collider? collider = body.GetComponent<Collider>();
            if (collider != null)
                collider.enabled = false;

            Renderer? renderer = body.GetComponent<Renderer>();
            if (renderer != null)
                renderer.material.color = playerId == -1
                    ? new Color(0.2f, 0.75f, 1f)
                    : new Color(1f, 0.65f, 0.2f);

            avatar = new RemoteAvatar(body.transform);
            _remotePlayers[playerId] = avatar;
        }

        avatar.SetTarget(new Vector3(x, y, z), Quaternion.Euler(0f, yaw, 0f));
    }

    private void RemoveRemotePlayer(int playerId)
    {
        if (_remotePlayers.TryGetValue(playerId, out RemoteAvatar? avatar))
        {
            if (avatar.Transform != null)
                Destroy(avatar.Transform.gameObject);
            _remotePlayers.Remove(playerId);
        }
    }

    private void ClearRemotePlayers()
    {
        foreach (RemoteAvatar avatar in _remotePlayers.Values)
        {
            if (avatar.Transform != null)
                Destroy(avatar.Transform.gameObject);
        }

        _remotePlayers.Clear();
    }

    private void OnGUI()
    {
        // Draw above the game's IMGUI layers so the fallback control cannot be
        // covered by Subnautica's HUD or another mod's default-depth controls.
        int previousDepth = GUI.depth;
        Color previousColor = GUI.color;
        Color previousBackground = GUI.backgroundColor;
        Color previousContent = GUI.contentColor;

        GUI.depth = -10000;
        GUI.color = Color.white;
        GUI.backgroundColor = new Color(0.08f, 0.22f, 0.30f, 0.96f);
        GUI.contentColor = Color.white;

        if (!_guiLogged)
        {
            _guiLogged = true;
            Log.LogInfo($"Subnautica Together OnGUI is running. Screen: {Screen.width}x{Screen.height}.");
        }

        // This tab stays visible even when F6 hides the main window.
        Rect toggleRect = new Rect(Mathf.Max(8f, Screen.width - 218f), 12f, 206f, 34f);
        if (GUI.Button(toggleRect, _windowOpen ? "Hide Subnautica Together" : "Open Subnautica Together"))
            _windowOpen = !_windowOpen;

        if (_windowOpen)
        {
            _windowRect.x = Mathf.Clamp(_windowRect.x, 8f, Mathf.Max(8f, Screen.width - _windowRect.width - 8f));
            _windowRect.y = Mathf.Clamp(_windowRect.y, 52f, Mathf.Max(52f, Screen.height - _windowRect.height - 8f));
            _windowRect = GUI.Window(781204, _windowRect, DrawWindow, "Subnautica Together 0.1.6");
        }

        GUI.depth = previousDepth;
        GUI.color = previousColor;
        GUI.backgroundColor = previousBackground;
        GUI.contentColor = previousContent;
    }

    private void DrawWindow(int windowId)
    {
        GUILayout.Label("Maximum 3 players (host + 2)");
        GUILayout.Label("Host network adapter / IP:");

        string selectedLabel = _hostAddresses.Count == 0
            ? "No active IPv4 adapters found"
            : _hostAddresses[Mathf.Clamp(_selectedHostAddress, 0, _hostAddresses.Count - 1)].Label;

        if (GUILayout.Button((_addressListOpen ? "Hide IP list: " : "Choose IP: ") + selectedLabel, GUILayout.Height(30f)))
            _addressListOpen = !_addressListOpen;

        if (_addressListOpen)
        {
            if (GUILayout.Button("Refresh available IPs"))
                RefreshHostAddresses();

            foreach (HostAddressOption option in _hostAddresses)
            {
                if (GUILayout.Button((_hostAddresses[_selectedHostAddress].Address == option.Address ? "> " : "") + option.Label, GUILayout.Height(25f)))
                {
                    _selectedHostAddress = _hostAddresses.IndexOf(option);
                    _addressListOpen = false;
                }
            }
        }

        GUILayout.Label("Selected host IP: " + (_hostAddresses.Count == 0 ? "not available" : _hostAddresses[Mathf.Clamp(_selectedHostAddress, 0, _hostAddresses.Count - 1)].Address));
        GUILayout.Label("Choose [Radmin] for your Radmin VPN network.");

        if (GUILayout.Button("Create room on selected IP", GUILayout.Height(30f)))
        {
            ClearRemotePlayers();
            if (_hostAddresses.Count == 0) RefreshHostAddresses();
            if (_hostAddresses.Count == 0)
                _status = "No local IPv4 address found. Check your network adapter.";
            else
            {
                string selectedIp = _hostAddresses[Mathf.Clamp(_selectedHostAddress, 0, _hostAddresses.Count - 1)].Address;
                _friendAddress = selectedIp;
                if (_network != null && _network.StartHost(selectedIp))
                    _roomCode = _network.RoomCode;
            }
        }

        GUILayout.BeginHorizontal();
        GUILayout.Label("Friend IP:", GUILayout.Width(75f));
        _friendAddress = GUILayout.TextField(_friendAddress);
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label("Room code:", GUILayout.Width(75f));
        _roomCode = GUILayout.TextField(_roomCode);
        GUILayout.EndHorizontal();

        if (GUILayout.Button("Join room", GUILayout.Height(30f)))
        {
            ClearRemotePlayers();
            _network?.StartClient(_friendAddress.Trim(), _roomCode.Trim());
        }

        if (GUILayout.Button("Disconnect"))
        {
            _network?.Stop();
            ClearRemotePlayers();
        }

        GUILayout.Space(5f);
        GUILayout.Label("Status: " + _status);
        if (GUILayout.Button("Hide window"))
            _windowOpen = false;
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
        {
            Label = label;
            Address = address;
            IsRadmin = isRadmin;
        }
    }

    private sealed class RemoteAvatar
    {
        public Transform Transform { get; }
        private Vector3 _targetPosition;
        private Quaternion _targetRotation;
        private bool _hasTarget;

        public RemoteAvatar(Transform transform)
        {
            Transform = transform;
        }

        public void SetTarget(Vector3 position, Quaternion rotation)
        {
            _targetPosition = position;
            _targetRotation = rotation;

            if (!_hasTarget)
            {
                Transform.position = position;
                Transform.rotation = rotation;
                _hasTarget = true;
            }
        }

        public void Smooth(float deltaTime)
        {
            if (!_hasTarget || Transform == null)
                return;

            float blend = Mathf.Clamp01(deltaTime * 12f);
            Transform.position = Vector3.Lerp(Transform.position, _targetPosition, blend);
            Transform.rotation = Quaternion.Slerp(Transform.rotation, _targetRotation, blend);
        }
    }
}
