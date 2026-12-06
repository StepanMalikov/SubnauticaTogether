using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using SubnauticaTogether.Network;
using UnityEngine;

namespace SubnauticaTogether;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string PluginGuid = "com.stepan.subnauticatogether";
    public const string PluginName = "Subnautica Together";
    public const string PluginVersion = "0.1.3";

    internal static ManualLogSource Log = null!;
    private LobbyNetwork? _network;
    private readonly Dictionary<int, RemoteAvatar> _remotePlayers = new Dictionary<int, RemoteAvatar>();
    private string _address = "127.0.0.1";
    private string _roomCode = "";
    private string _status = "Not connected";
    private bool _windowOpen = true;
    private Transform? _localPlayer;
    private float _nextPlayerLookup;
    private float _nextPoseSend;

    private void Awake()
    {
        Log = Logger;
        _network = new LobbyNetwork();
        _network.StatusChanged += message =>
        {
            _status = message;
            Log.LogInfo(message);
        };
        _network.RemotePoseReceived += OnRemotePose;
        _network.RemotePlayerLeft += RemoveRemotePlayer;
        Log.LogInfo($"{PluginName} {PluginVersion} loaded. Unity {Application.unityVersion}; game {Application.version}.");
    }

    private void Update()
    {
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
        if (!_windowOpen)
        {
            if (GUI.Button(new Rect(12, 12, 150, 28), "Subnautica Together"))
                _windowOpen = true;
            return;
        }

        GUILayout.BeginArea(new Rect(12, 12, 340, 270), GUI.skin.box);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Subnautica Together", GUILayout.Width(255));
        if (GUILayout.Button("X", GUILayout.Width(28)))
            _windowOpen = false;
        GUILayout.EndHorizontal();

        GUILayout.Label("Maximum 3 players (host + 2)");
        GUILayout.Space(6);

        if (GUILayout.Button("Create room"))
        {
            ClearRemotePlayers();
            _network?.StartHost();
            _roomCode = _network?.RoomCode ?? "";
        }

        GUILayout.BeginHorizontal();
        GUILayout.Label("Host IP:", GUILayout.Width(65));
        _address = GUILayout.TextField(_address, GUILayout.Width(160));
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label("Room code:", GUILayout.Width(75));
        _roomCode = GUILayout.TextField(_roomCode, GUILayout.Width(150));
        GUILayout.EndHorizontal();

        if (GUILayout.Button("Join room"))
        {
            ClearRemotePlayers();
            _network?.StartClient(_address.Trim(), _roomCode);
        }

        if (GUILayout.Button("Disconnect"))
        {
            _network?.Stop();
            ClearRemotePlayers();
        }

        GUILayout.Space(6);
        GUILayout.Label("Status: " + _status);
        GUILayout.EndArea();
    }

    private void OnDestroy()
    {
        ClearRemotePlayers();
        _network?.Dispose();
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
