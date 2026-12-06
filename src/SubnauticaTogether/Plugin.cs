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
    public const string PluginVersion = "0.1.1";

    internal static ManualLogSource Log = null!;
    private LobbyNetwork? _network;
    private string _address = "127.0.0.1";
    private string _roomCode = "";
    private string _status = "Not connected";
    private bool _windowOpen = true;

    private void Awake()
    {
        Log = Logger;
        _network = new LobbyNetwork();
        _network.StatusChanged += message => { _status = message; Log.LogInfo(message); };
        Log.LogInfo($"{PluginName} {PluginVersion} loaded. Unity {Application.unityVersion}; game {Application.version}.");
    }

    private void Update()
    {
        _network?.PollEvents();
    }

    private void OnGUI()
    {
        if (!_windowOpen)
        {
            if (GUI.Button(new Rect(12, 12, 150, 28), "Subnautica Together"))
                _windowOpen = true;
            return;
        }

        GUILayout.BeginArea(new Rect(12, 12, 330, 220), GUI.skin.box);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Subnautica Together", GUILayout.Width(250));
        if (GUILayout.Button("X", GUILayout.Width(28)))
            _windowOpen = false;
        GUILayout.EndHorizontal();

        GUILayout.Label("Prototype: maximum 3 players (host + 2)");
        GUILayout.Space(6);

        if (GUILayout.Button("Create room"))
        {
            _network?.StartHost();
            _roomCode = _network?.RoomCode ?? "";
        }

        GUILayout.BeginHorizontal();
        GUILayout.Label("Host IP:", GUILayout.Width(65));
        _address = GUILayout.TextField(_address, GUILayout.Width(150));
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label("Room code:", GUILayout.Width(75));
        _roomCode = GUILayout.TextField(_roomCode, GUILayout.Width(140));
        GUILayout.EndHorizontal();

        if (GUILayout.Button("Join room"))
            _network?.StartClient(_address.Trim(), _roomCode);

        if (GUILayout.Button("Disconnect"))
            _network?.Stop();

        GUILayout.Space(6);
        GUILayout.Label("Status: " + _status);
        GUILayout.EndArea();
    }

    private void OnDestroy()
    {
        _network?.Dispose();
    }
}
