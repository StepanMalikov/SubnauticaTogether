# Game build compatibility

Subnautica Together uses direct IP over UDP and does not depend on Steamworks or Epic Online Services.

Different releases or repacks may contain different Unity versions, managed assemblies, BepInEx compatibility, and gameplay APIs. The mod does not bypass DRM or license checks.

The 0.3 prototype discovers game types named `Beacon` and `Creature` through reflection. Those names and the Unity object lookup must be verified against each target game build. CI compiles against test-only API stubs; it does not prove that the plugin works inside the game.

Players need compatible game builds and matching mod versions. The current shared map is a local radar of nearby markers and creature sightings reported by all connected players, not a full shared PDA map. Creature data is positional only; the remote visuals are markers, not functioning creatures.
