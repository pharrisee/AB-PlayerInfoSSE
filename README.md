# AB-PlayerInfoSSE

Example server-side mod showing how to add a new SSE channel to the game's web
dashboard. It publishes one `playerInfo` event per online player with location,
stats, buffs, party/vehicle state and inventory (backpack, belt, equipment and
what is currently held).

## Registration

The webserver's `SseHandler` reflects every concrete `AbsEvent` subclass in the
loaded mod assemblies, constructs it with a `(SseHandler)` constructor and
registers it with `SseHandler.AddEvent(event.Name, event)`; that call creates the
permission module `webevent.<Name>`.

So a new channel is just:

1. an `IModApi` class that loads config/handlers (`src/PlayerInfoMod.cs`);
2. a `public class ... : AbsEvent` with a public `(SseHandler)` constructor
   (`src/PlayerInfoEvent.cs`).

This example's `Name` is `playerinfo`, so it is requested with:

```
GET /sse/?events=playerinfo
```

`SseHandler` looks event names up case-insensitively, and the permission module
is `webevent.playerinfo` (default level 0 / admin). To expose it to regular
dashboard users:

```xml
<webmodules>
    <module name="webevent.playerinfo" permission_level="1000" />
</webmodules>
```

The SSE event name is `playerInfo`:

```
event: playerInfo
data: {"timestamp":"...","trigger":"spawn","respawnReason":"JoinMultiplayer","entityId":171,...}
```

## Payload

One JSON object per player per event.

| Field | Contents |
|---|---|
| `timestamp`, `trigger`, `respawnReason` | UTC ISO timestamp; `spawn` or `interval`; `RespawnType` on spawn |
| `entityId`, `name`, `platformId` | Player identity |
| `client` | `platformId`, `crossPlatformId`, `ping`, `ip` (`null` when unavailable); the whole object is `null` when no `ClientInfo` exists (host local player) |
| `admin`, `spectator`, `dead`, `godMode`, `crouching`, `inTrader`, `teamNumber` | Player flags |
| `position`, `blockPosition`, `rotation` | World and block location |
| `biome`, `prefab`, `day`, `worldTime` | Biome object, POI name (if tracked), world clock |
| `stats` | `health`/`stamina`/`food`/`water` objects `{value,max,modifiedMax,percent}`, `level`, `xpNeededForNextLevel`, `xpRemaining`, `levelProgress`, `skillPoints`, `gameStage`, `killedZombies`, `killedPlayers`, `deaths`, `score`, `totalItemsCrafted`, `playTimeSeconds`, `currentLifeSeconds`, `longestLifeSeconds` |
| `buffs` | Active buffs: `{name,durationSeconds,stackEffectMultiplier,paused}` |
| `inventory.backpack` | `capacity`, `usedSlots`, `items` |
| `inventory.belt` | `size`, `selectedSlot`, `items` |
| `inventory.equipment` | `size`, `items` |
| `inventory.held` | `slot`, `usingBareHand`, `item` (`null` when bare hand/empty) |
| `party`, `attachedTo`, `activeQuest` | Party id/leader/members, vehicle/entity attachment, active quest `{name,state,phase}` if present (`phase` only when state is `InProgress`) |

Inventory items include `slot`, `item` (internal name), `name`, `count`,
`quality`, `durability`, `maxDurability`, `percentUsesLeft` and `mods`
(installed modification internal names). Empty slots are omitted; the `slot`
field preserves their position.

On a dedicated server the live `EntityPlayer` backpack and toolbelt are not
updated by client inventory changes, so they are read from the latest client
snapshot (`ClientInfo.latestPlayerData`); equipment and held item are live
server state. `score` and `skillPoints` are read from that same snapshot
because the server does not update them live for remote players.
`activeQuest` is resolved from the server-side quest journal, which is
refreshed when the client sends its player data.

Example (truncated):

```json
{
  "timestamp": "2026-12-15T12:00:00.0000000Z",
  "trigger": "spawn",
  "respawnReason": "JoinMultiplayer",
  "entityId": 171,
  "name": "Player",
  "platformId": "Steam_76561198000000000",
  "client": {"platformId":"Steam_76561198000000000","crossPlatformId":null,"ping":42,"ip":"203.0.113.10"},
  "admin": false,
  "spectator": false,
  "dead": false,
  "godMode": false,
  "crouching": false,
  "inTrader": false,
  "teamNumber": 0,
  "position": {"x":123.5,"y":64.0,"z":-456.25},
  "blockPosition": {"x":123,"y":64,"z":-457},
  "rotation": {"x":0.0,"y":90.0,"z":0.0},
  "biome": {"id": 1, "name": "pine_forest", "localizedName": "Pine Forest"},
  "prefab": "house_old_ranch_01",
  "day": 8,
  "worldTime": 192345,
  "stats": {
    "health": {"value":100.0,"max":100.0,"modifiedMax":100.0,"percent":1.0},
    "stamina": {"value":100.0,"max":100.0,"modifiedMax":100.0,"percent":1.0},
    "food": {"value":85.0,"max":100.0,"modifiedMax":100.0,"percent":0.85},
    "water": {"value":90.0,"max":100.0,"modifiedMax":100.0,"percent":0.9},
    "level": 12,
    "xpNeededForNextLevel": 15000,
    "xpRemaining": 4200,
    "levelProgress": 0.72,
    "skillPoints": 3,
    "gameStage": 24,
    "killedZombies": 310,
    "killedPlayers": 0,
    "deaths": 4,
    "score": 1200,
    "totalItemsCrafted": 55,
    "playTimeSeconds": 72000.0,
    "currentLifeSeconds": 3600.0,
    "longestLifeSeconds": 5400.0
  },
  "buffs": [{"name":"buffNearDeathTrauma","durationSeconds":30.0,"stackEffectMultiplier":1,"paused":false}],
  "inventory": {
    "backpack": {"capacity":45,"usedSlots":1,"items":[
      {"slot":0,"item":"resourceWood","name":"Wood","count":120,"quality":0,"durability":0.0,"maxDurability":0,"percentUsesLeft":1.0,"mods":[]}
    ]},
    "belt": {"size":10,"selectedSlot":0,"items":[
      {"slot":0,"item":"gunHandgunT1Pistol","name":"Pipe Pistol","count":1,"quality":2,"durability":180.0,"maxDurability":200,"percentUsesLeft":0.9,"mods":[]}
    ]},
    "equipment": {"size":13,"items":[]},
    "held": {"slot":0,"usingBareHand":false,"item":{
      "item":"gunHandgunT1Pistol","name":"Pipe Pistol","count":1,"quality":2,"durability":180.0,"maxDurability":200,"percentUsesLeft":0.9,"mods":[]
    }}
  },
  "party": {"id":-1,"leader":"Player","members":[{"entityId":171,"name":"Player"}]},
  "attachedTo": null,
  "activeQuest": null
}
```

## Triggers and config

`mod-config.xml` next to `ModInfo.xml`:

```xml
<Config>
    <Enabled>true</Enabled>
    <DebugLog>false</DebugLog>
    <IntervalSeconds>30</IntervalSeconds>
    <SendOnSpawn>true</SendOnSpawn>
</Config>
```

| Element | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | Master switch; false registers no snapshot handlers |
| `DebugLog` | `false` | Log an extra `channel ready` line when the SSE event is constructed (event name + permission module); config load/reload lines are always logged |
| `IntervalSeconds` | `30` | Periodic snapshot interval per online player; `0` disables periodic snapshots; clamped 0-3600 |
| `SendOnSpawn` | `true` | Emit a snapshot on `PlayerSpawnedInWorld` (join/respawn) |

`mod-config.xml` is polled about once a second during gameplay; edits are
reloaded without restarting the game or world.

## Files

| File | Purpose |
|---|---|
| `src/PlayerInfoMod.cs` | `IModApi`, config reader, handler cleanup on `WorldShuttingDown` / `GameShutdown` |
| `src/PlayerInfoEvent.cs` | `AbsEvent` subclass and JSON payload writer |
| `src/PlayerInfoSSE.csproj` | Builds `PlayerInfoSSE.dll` into the mod folder |

## Safety

- Server-side only, no `NetPackage`; clients never load the DLL.
- No Harmony patches: `PlayerSpawnedInWorld`, `GameUpdate` and `AbsEvent.SendData`.
- JSON is built on the game thread and queued to the SSE thread; no entity
  references are kept between events.
- `ModInfo.xml` carries `status="disabled"` while this is a reference example.
  Enable it with `task enable MOD=AB-PlayerInfoSSE`, then `task build MOD=AB-PlayerInfoSSE`
  and `task install MOD=AB-PlayerInfoSSE` (close the game first; it locks DLLs).
  Dedicated servers load it with EAC on (the game skips the EAC mod check in
  dedicated-server mode); a client-hosted world needs Anti-Cheat off because the
  host loads the DLL.

## Build

```
cd src
dotnet build -c Release
```

Override the Steam path with `-p:GameDir=/path/to/install` or `7DTD_DIR=...`.
