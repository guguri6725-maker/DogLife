# DogLife and SpringValley

Treat the seasonal DogLife campaign and SpringValley as separate games in this Unity project.

- DogLife starts in `Assets/Scenes/Title.unity` and uses `Assets/Prefabs/Player.prefab`. Its controls and practice tutorial belong to the campaign.
- SpringValley starts in `Assets/Scenes/SpringValley/ValleyLobby.unity`. Its lobby, solo map, and network player use `Assets/Prefabs/ValleyPlayer.prefab`.
- Scope gameplay changes, player settings, and saves to the requested game. When editing shared code, verify both games in the editor. Create a player build only when requested.
