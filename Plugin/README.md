# Hired Hands plugin

The server half of the [Hired Hands](../README.md) mod. A Space Engineers mod cannot give bots new behaviour, so this
plugin adds the `HiredHandsCrew` bot behaviour: every vanilla combat astronaut action plus the crew's own (names
start with `HH_`). The mod tells the plugin what each crew member is for; the plugin's actions do the work.

## Where it runs

Bots run on the server, so the plugin is needed where the world is simulated:

| Game | Loader | Build |
|---|---|---|
| Single player, or hosting a listen server | Pulsar | `ClientPlugin` |
| Dedicated server | Magnetar | `ServerPlugin` |

Players joining a server don't need it. Without it, the mod offers only the roles that work with vanilla bot actions
(Security and Pilot).

## How it works

- **Registering the behaviour.** The game registers bot behaviours from the assemblies in `MyPlugins.Plugins`, but
  Pulsar and Magnetar list only their own loader there. `Shared/Crew/BotFactoryPatch.cs` therefore hands our assembly
  to the bot factory when the factory is built.
- **Talking to the mod.** Both run in the server process and exchange one-line text messages through
  `MyAPIGateway.Utilities.SendModMessage` on two channels (`Data/Scripts/HiredHands/Core/PluginProtocol.cs`). The mod
  sends Hello until the plugin answers, then publishes each crew member's assignment, keyed by the bot's identity.
  The plugin reports events back.
- **Shared code.** The protocol and the records it carries are the mod's own pure `Core` sources, compiled into the
  plugin unchanged. Keep them C# 6, because the mod's copy is compiled by the game.

## Settings

The dedicated server reads `Storage/HiredHandsPlugin.cfg` in the instance folder (written with defaults on first
start); under Pulsar they are on the plugin's settings screen. Both default to the game's own behaviour.

| Setting | Default | What it does |
|---|---|---|
| BotRemovalRangeMeters | 400 | The game removes any bot farther than this from every player every 2 minutes; near planets with fauna, 600 m further out. Applies to every bot (100–20000). Crew come back from standby within this minus 150 m. |
| KeepCrewWhenNobodyOnline | false | With nobody online the game removes every bot. On, Hired Hands crew stay deployed and keep working. |

## Building

`dotnet build HiredHandsPlugin.sln -c Release` builds both targets for `net48` and `net10.0`. Local folders live in the
uncommitted `Directory.Build.props.user`: `Bin64`, `Dedicated64` (SE Dedicated Server), `Magnetar`, and the optional
deploy targets `Pulsar` and `MagnetarData`.

Run it inside the real dedicated server, under Magnetar, with the mod: `pwsh -File ..\tools\scenarios\Run-Scenarios.ps1`
(SE Offline-Server). Check the behaviour against the game's own bot factory, headless:

```powershell
~\Projects\SE-Offline\bin\Release\SEOffline.exe bt-check HiredHandsCrew [TREE...] --mod .. --plugin ServerPlugin\bin\Release\net48\HiredHandsPlugin.dll
```

Started from CometWorks' [server-plugin-template](https://github.com/CometWorks/server-plugin-template) (MIT); the
template's documentation is in its repository.
