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
    public const string PluginVersion = "0.2.0";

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
    private bool _windowOpen;
    private int _menuPage;
    private bool _guiLogged;
    private Rect _windowRect = new Rect(20f, 70f, 410f, 470f);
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

        // In the main menu there is no Player.main yet. Place our entry point
        // in the central menu column, immediately above the standard Play area.
        bool mainMenu = _localPlayer == null;
        if (mainMenu)
        {
            Rect networkButton = new Rect(
                (Screen.width - 270f) * 0.5f,
                Screen.height * 0.615f,
                270f,
                42f);
            if (GUI.Button(networkButton, "СЕТЕВАЯ ИГРА"))
            {
                _menuPage = 0;
                _windowOpen = true;
            }
        }
        else if (_toggleWindowKey.Value.IsDown())
        {
            _windowOpen = !_windowOpen;
            if (_windowOpen)
                _menuPage = 0;
        }

        if (_windowOpen)
        {
            _windowRect.x = Mathf.Clamp(_windowRect.x, 8f, Mathf.Max(8f, Screen.width - _windowRect.width - 8f));
            _windowRect.y = Mathf.Clamp(_windowRect.y, 8f, Mathf.Max(8f, Screen.height - _windowRect.height - 8f));
            _windowRect = GUI.Window(781204, _windowRect, DrawWindow, "SUBNAUTICA TOGETHER");
        }

        GUI.depth = previousDepth;
        GUI.color = previousColor;
        GUI.backgroundColor = previousBackground;
        GUI.contentColor = previousContent;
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
            if (GUILayout.Button("СОЗДАТЬ СЕРВЕР", GUILayout.Height(42f)))
            {
                RefreshHostAddresses();
                _menuPage = 1;
            }
            if (GUILayout.Button("ПОДКЛЮЧИТЬСЯ К ИГРЕ", GUILayout.Height(42f)))
                _menuPage = 2;
        }
        else if (_menuPage == 1)
        {
            GUILayout.Label("СОЗДАНИЕ СЕРВЕРА");
            GUILayout.Label("Выбери сетевой адаптер, через который друг подключится:");
            string selectedLabel = _hostAddresses.Count == 0
                ? "Нет активных IPv4-адресов"
                : _hostAddresses[Mathf.Clamp(_selectedHostAddress, 0, _hostAddresses.Count - 1)].Label;

            if (GUILayout.Button("СЕТЬ: " + selectedLabel, GUILayout.Height(32f)))
                _addressListOpen = !_addressListOpen;

            if (_addressListOpen)
            {
                if (GUILayout.Button("Обновить список адресов"))
                    RefreshHostAddresses();

                foreach (HostAddressOption option in _hostAddresses)
                {
                    bool selected = _hostAddresses.Count > 0 &&
                        _hostAddresses[Mathf.Clamp(_selectedHostAddress, 0, _hostAddresses.Count - 1)].Address == option.Address;
                    if (GUILayout.Button((selected ? "✓ " : "") + option.Label, GUILayout.Height(27f)))
                    {
                        _selectedHostAddress = _hostAddresses.IndexOf(option);
                        _addressListOpen = false;
                    }
                }
            }

            GUILayout.Label("Твой IP: " + (_hostAddresses.Count == 0
                ? "не найден"
                : _hostAddresses[Mathf.Clamp(_selectedHostAddress, 0, _hostAddresses.Count - 1)].Address));
            GUILayout.Label("Для игры через Radmin выбирай адрес [Radmin].");
            if (GUILayout.Button("ЗАПУСТИТЬ СЕРВЕР", GUILayout.Height(40f)))
            {
                ClearRemotePlayers();
                if (_hostAddresses.Count == 0)
                    RefreshHostAddresses();

                if (_hostAddresses.Count == 0)
                    _status = "Не найден активный IPv4-адрес.";
                else
                {
                    string selectedIp = _hostAddresses[Mathf.Clamp(_selectedHostAddress, 0, _hostAddresses.Count - 1)].Address;
                    _friendAddress = selectedIp;
                    if (_network != null && _network.StartHost(selectedIp))
                        _roomCode = _network.RoomCode;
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
            GUILayout.Label("Важно: сейчас сервер создаёт сетевую комнату. Общий мир и постоянное сохранение ещё разрабатываются.");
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
            {
                ClearRemotePlayers();
                _network?.StartClient(_friendAddress.Trim(), _roomCode.Trim());
            }
        }

        GUILayout.Space(10f);
        GUILayout.Label("СОСТОЯНИЕ: " + _status);
        if (_network != null && (_status.StartsWith("Room created", StringComparison.Ordinal) ||
            _status.StartsWith("Connected", StringComparison.Ordinal)))
        {
            if (GUILayout.Button("ОТКЛЮЧИТЬСЯ"))
            {
                _network.Stop();
                ClearRemotePlayers();
                _roomCode = "";
            }
        }

        GUILayout.BeginHorizontal();
        if (_menuPage != 0 && GUILayout.Button("НАЗАД", GUILayout.Height(30f)))
        {
            _menuPage = 0;
            _addressListOpen = false;
        }
        if (GUILayout.Button("ЗАКРЫТЬ", GUILayout.Height(30f)))
            _windowOpen = false;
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
