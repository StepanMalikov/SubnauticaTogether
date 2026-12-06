# Building

## Requirements
- Windows
- .NET SDK 8 (for the SDK-style project build)
- Original Subnautica installed
- BepInEx 5 installed into the Subnautica game folder

## Build

The easiest Windows build is:

```powershell
.\scripts\build.ps1 -GameDir "D:\Games\Subnautica"
```

Replace the example path with the folder that contains `Subnautica.exe`. The script checks the game/BepInEx files, builds the solution, and copies the plugin dependencies into `BepInEx\plugins\SubnauticaTogether`.

Alternatively, open a terminal in the repository folder and run:

```powershell
dotnet restore .\SubnauticaTogether.sln
dotnet build .\SubnauticaTogether.sln -c Release -p:GameDir="C:\Program Files (x86)\Steam\steamapps\common\Subnautica"
```

Replace the example path with the folder that contains `Subnautica.exe`.

If BepInEx is installed in a non-standard location, pass `-p:BepInExDir="FULL_PATH_TO_BepInEx"`.

When the build succeeds, the project copies `SubnauticaTogether.dll` into:

`<Subnautica folder>\BepInEx\plugins\SubnauticaTogether\`

## Installation compatibility
The mod does not require Steam or Epic client APIs. It is designed to use direct IP/UDP networking, so Steam, Epic, and standalone installations can communicate when they run compatible game builds and the same mod protocol.

Different game builds may still expose different Unity/game assemblies. See [COMPATIBILITY.md](COMPATIBILITY.md).

## Build checks
GitHub Actions automatically restores and compiles the platform-independent network assembly on pushes and pull requests. The game plugin still requires local Subnautica and BepInEx assemblies, so its full build is performed on a machine with the game installed.

## Current prototype limitations
- The lobby uses UDP port 27015.
- Direct IP connectivity is intended for the first test. Internet connections may require router port forwarding or a VPN/LAN overlay.
- The current prototype synchronizes lobby connectivity and basic player position/yaw. Remote players appear as simple colored capsules; this is a debug representation, not the original character model.
- Hosts generate an 8-character room code; clients must enter it along with the host IP.
- The network assembly has passed its GitHub Actions build. The complete BepInEx plugin has not yet been compiled against your local game files. It does not yet synchronize the game world, player avatars, inventory, creatures, or vehicles.
- Every player must use a compatible mod build.
