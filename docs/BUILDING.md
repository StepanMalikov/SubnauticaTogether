# Building

## Requirements
- Windows
- .NET SDK 8 (for the SDK-style project build)
- Original Subnautica installed
- BepInEx 5 installed into the Subnautica game folder

## Build

Open a terminal in the repository folder and run:

```powershell
dotnet restore .\SubnauticaTogether.sln
dotnet build .\SubnauticaTogether.sln -c Release -p:GameDir="C:\Program Files (x86)\Steam\steamapps\common\Subnautica"
```

Replace the example path with the folder that contains `Subnautica.exe`.

If BepInEx is installed in a non-standard location, pass `-p:BepInExDir="FULL_PATH_TO_BepInEx"`.

When the build succeeds, the project copies `SubnauticaTogether.dll` into:

`<Subnautica folder>\BepInEx\plugins\SubnauticaTogether\`

## Current prototype limitations
- The lobby uses UDP port 27015.
- Direct IP connectivity is intended for the first test. Internet connections may require router port forwarding or a VPN/LAN overlay.
- The current milestone synchronizes lobby connectivity only. It does not yet synchronize the game world, player avatars, inventory, creatures, or vehicles.
- Every player must use a compatible mod build.
