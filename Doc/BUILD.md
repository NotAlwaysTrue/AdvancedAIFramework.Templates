# AAFExample

Use .NET 8 or newer and a NuGet source containing `AdvancedAIFramework.ReferenceAssemblies` version `1.1.1-nav4`. Build the matching local reference package first. Run these PowerShell commands from the mod root with a sibling `AdvancedAIFramework` checkout.

```powershell
$feed = Join-Path (Resolve-Path ../AdvancedAIFramework) 'bin/Packages'
dotnet pack ../AdvancedAIFramework/NuGet/AdvancedAIFramework.ReferenceAssemblies.csproj -c Release -p:PackageVersion=1.1.1-nav4 -o $feed
dotnet build CsProjectSource/ClientProject/WindowsClient.csproj -c Release "-p:RestoreAdditionalProjectSources=$feed"
dotnet build CsProjectSource/ServerProject/WindowsServer.csproj -c Release "-p:RestoreAdditionalProjectSources=$feed"
```

The reference package is for compilation. Install the matching AAF mod for play.

Replace `Windows` with `Linux` or `Mac` for the other platforms. Distribute `filelist.xml`, `PluginInfo.xml` and the matching `bin/<platform>/<target>` folders. Enable AdvancedAIFramework above AAFExample. Install matching mods on server and clients.

## Console commands

Use single player or the local server console. IDs below refer to the current round. Positions are world coordinates in display units. Use a decimal point. The lowercase command prefix follows `ModName` in `CsProjectSource/BuildData.props`.

```text
aafexample_walk <botId> <signedDistance>
aafexample_path <botId> <worldX> <worldY> [<worldX> <worldY> ...]
aafexample_team <signedDistance> <botId> <botId> ...
aafexample_team point <worldX> <worldY> <botId> <botId> ...
aafexample_team item <itemId> <botId> <botId> ...
aafexample_team status <groupId>
aaf_list
aaf_info <groupId>
aaf_pause <groupId>
aaf_resume <groupId>
aafexample_release <bindingId or groupId>
```

For a first run, choose two human bots in a stationary submarine. Replace the sample IDs with the entity IDs from this round.

1. Run `aafexample_team 200 101 102` to assign one station 200 display units to the right of bot 101's starting position.
2. Use the group ID printed by the command. For group 3, run `aafexample_team status 3`. Check the station, lease, query status and `arrived` for the assigned member. If both bots wait, inspect `aaf_info 3` and check the WayPoint connections.
3. Run `aafexample_release 3` to hand control back to the game.

Walking uses an integer horizontal offset. Positive values move right. The path command uses supplied points in order without live pathfinding. For a route with interactions, register the original items via `CharacterAgent.TrackItem`, call `SetRoute` with complete route nodes and emit `Motion.FollowRoute` with a `NavigationGoal`.

Team commands use AAF’s built-in WayPoint navigation when running with AAF alone. For optional integration, enable PathFinding Overhaul 1.1.7 above AAF. The main AAF assembly activates the integration automatically when available. The commands and policy stay the same. A missing or disconnected WayPoint network can leave a station unassigned. Choose human bots aboard a stationary submarine. A distance creates a fixed point relative to the first bot's initial position. An item task keeps its original item and position. Removing or replacing it, or moving it more than one display unit, ends the task. Binding failure releases the whole team. Release by binding ID to remove just one member.

## Team behavior

- `MasterAgent.cs` owns station leases. The console creates a separate reservation book for each group. Share one `TeamReservations` across teams competing for the same IDs. Call `master.Track(binding.Id, () => agent.Progress)` after each successful bind. A terminal failure releases the exact lease and excludes the member from that station for five simulation seconds. Healthy leases can survive that reassignment until the original plan expires.
- `TeamNavigation.cs` submits a cost batch through AAF. Results can arrive from a later simulation frame. Changing services or rounds invalidates pending results before a plan can be published. A transient query failure on a reserved station skips that decision without extending the deadline. Unknown costs cannot create a new lease. `RequirePathData` also skips the decision for missing results on unreserved stations. `QueryPath = false` uses distance to rank candidates and still requests navigation for the winner.
- `TeamPolicy.cs` considers stations by descending priority. Members must meet the skill threshold. Lower cost wins and binding ID breaks ties. The selected member receives the station, goal and lease version in its intent. Other members hold position. AAF verifies arrival, interactions and physical support and restores character control on invalidation.
- An active route can keep its existing lease while swimming, operating a passage, climbing or leaving a ladder if a fresh cost query reports `NoProjection` or `Unreachable`. The owner, station, lease and goal version must still match. AAF continues checking progress, deadlines and replanning. Neither result grants a new lease. Queue congestion still skips the decision.
- `WalkPolicy.cs` contains the individual walking and supplied-path examples. Character control hooks live in AAF, shared by every generated plugin.
