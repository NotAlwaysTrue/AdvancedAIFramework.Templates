# AAFExample

Use .NET 8 or newer and a NuGet source containing `AdvancedAIFramework.ReferenceAssemblies` version `2.1.0-preview`. Build the matching local reference package first. Run these PowerShell commands from the mod root with a sibling `AdvancedAIFramework` checkout.

```powershell
$feed = Join-Path (Resolve-Path ../AdvancedAIFramework) 'bin/Packages'
dotnet pack ../AdvancedAIFramework/NuGet/AdvancedAIFramework.ReferenceAssemblies.csproj -c Release -o $feed
dotnet build CsProjectSource/ClientProject/WindowsClient.csproj -c Release "-p:RestoreAdditionalProjectSources=$feed"
dotnet build CsProjectSource/ServerProject/WindowsServer.csproj -c Release "-p:RestoreAdditionalProjectSources=$feed"
```

This preview uses a local rebuild of the same reference version. To prevent a cached package masking new APIs, use a fresh restore directory and a feed containing the matching AAF package and dependencies. For example, append `"-p:RestoreSources=$feed" "-p:RestorePackagesPath=$cache"` to both build commands after preparing that feed and setting `$cache` to a fresh folder.

The reference package is for compilation. Install the matching AAF mod for play.

Replace `Windows` with `Linux` or `Mac` for the other platforms. Distribute `filelist.xml`, `PluginInfo.xml` and the matching `bin/<platform>/<target>` folders. Enable AdvancedAIFramework above AAFExample. Install matching mods on server and clients.

## Console commands

Use single player or the local server console. IDs below refer to the current round. Positions are world coordinates in display units. Use a decimal point. The lowercase command prefix follows `ModName` in `CsProjectSource/BuildData.props`.

```text
aafexample_walk <botId> <signedDistance>
aafexample_navigate <botId> <worldX> <worldY>
aafexample_path <botId> <worldX> <worldY> [<worldX> <worldY> ...]
aafexample_team <signedDistance> <botId> <botId> ...
aafexample_team point <worldX> <worldY> <botId> <botId> ...
aafexample_team item <itemId> <botId> <botId> ...
aafexample_team status <groupId>
aaf_list
aaf_info <groupId>
aaf_pause <groupId>
aaf_resume <groupId>
aafexample_control <bindingId> off|vanilla|return|arrive|retake
aafexample_control <bindingId> engage|once <targetCharacterId>
aafexample_control <bindingId> engage|once direction <worldDX> <worldDY> <distance>
aafexample_control <bindingId> engage|once point <worldX> <worldY>
aafexample_control <bindingId> engage|once cover <targetCharacterId>
aafexample_control_status <bindingId>
aafexample_release <bindingId or groupId>
```

For a first run, choose two human bots in a stationary submarine. Replace the sample IDs with the entity IDs from this round.

1. Run `aafexample_team 200 101 102` to assign one station 200 display units to the right of bot 101's starting position.
2. Use the group ID printed by the command. For group 3, run `aafexample_team status 3`. Check the station, lease, query status and `arrived` for the assigned member. If both bots wait, inspect `aaf_info 3` and check the active navigation service below.
3. Run `aafexample_release 3` to hand control back to the game.

Walking uses an integer horizontal offset. Positive values move right. The path command uses supplied points in order without live pathfinding. For a route with interactions, register the original items via `CharacterAgent.TrackItem`, call `SetRoute` with complete route nodes and emit `Motion.FollowRoute` with a `NavigationGoal`.

## Keep a binding while changing control

Start a path or walk and use its printed binding ID. The initial policy is Off. Give the bot a melee weapon, a loaded ranged weapon or a fueled tool with positive combat priority. Use `aafexample_control 3 vanilla` for native combat, `aafexample_control 3 engage 105` for a visible hostile in range, or `aafexample_control 3 once 105` for a single attempt. Policy combat automatically equips a suitable weapon from inventory. The score is `CombatPriority / (1 + secondsUntilReady)`, including equip cooldown and remaining charge or swing wind-up. Ties favor equipped weapons. Prefer `engage` for sustained tool use or when equipping and charging may exceed this example's 2.5-second single-attempt deadline. Use `off` to cancel combat.

Use `return` for immediate handoff or `arrive` for handoff when a path reports arrival. A straight walk has no route arrival receipt. Use `retake` to start a fresh generation and `aafexample_control_status 3` to inspect the owner, epoch, plan, station, lease and combat feedback.

For a shot to the right use `aafexample_control 3 once direction 1 0 600`. The check distance is in display units, up to 1,000. A projectile can continue beyond it. Use `aafexample_control 3 engage point 500 100` for a fixed world point. Neither tracks a character. Both wait for a clear lane. For a tracked enemy use `aafexample_control 3 engage cover 105`. This opts into visual and thermal fixes and conditional penetration. The bot needs functioning thermal headgear to locate a hidden target. Shooting through a wall also requires a suitable single hitscan round. The policy renews sustained requests and preserves a single order's original sequence and 2.5-second deadline.

Team members also accept `once` and `engage` with all four aim choices. Use the member binding ID. The policy attaches fire to the existing station or Stop assignment. It keeps the station and lease unchanged. Team bindings also accept `arrive`, `off` and `retake`. The next plan frees an arrived member's station. A later plan can assign it to another eligible bot. Off cancels a pending handoff. A returned bot requires explicit Retake. The release command removes the binding entirely.

## Check the navigation service

Use `aafexample_navigate` to request a live path across a dry ladder. Equip a loaded, non-charging firearm before the climb. Use the resulting binding ID with `aafexample_control <bindingId> once direction 1 0 90` to request a shot to the right. Check `aafexample_control_status` for input conflicts and the ladder phase. A shot requires an eligible interval, a clear line and a stationary climber. Navigation resumes after the attempt or an interruption. The supplied points in `aafexample_path` do not authorize a stop on a ladder.

With AAF alone, team commands use the game's WayPoint graph. Check for missing or disconnected WayPoints if a station stays unassigned. To use mesh routes, enable PathFinding Overhaul 2.1.0 above AAF and look for `[AAF] PFO round=` at round start on the server or single-player host. Keep the same commands, team policy and AAF package reference.

PFO can project a station onto a nearby surface. Check `arrived` for physical arrival even when the query succeeds. At a submarine exterior, the projected node can belong to the vessel while the swimmer is outside. AAF handles those owner IDs. PFO's crew obstacle clearing setting does not make AAF cut through obstructions. For `NoProjection` or `Unreachable`, check clearance and access to the station. A later decision can use a newly opened route.

## Team behavior

A distance creates a fixed point relative to the first bot's initial position. An item task keeps its original item and position. Removing or replacing it, or moving it more than one display unit, ends the task. Binding failure releases the whole team. Release by binding ID to remove just one member.

- `MasterAgent.cs` owns station leases. The console creates a separate reservation book for each group. Share one `TeamReservations` across teams competing for the same IDs. Call `master.Track(binding.Id, () => agent.Progress)` after each successful bind. A terminal failure releases the exact lease and excludes the member from that station for five simulation seconds. Healthy leases can survive that reassignment until the original plan expires.
- `TeamNavigation.cs` submits a cost batch through AAF. Results can arrive from a later simulation frame. Changing services or rounds invalidates pending results before a plan can be published. A transient query failure on a reserved station skips that decision without extending the deadline. Unknown costs cannot create a new lease. `RequirePathData` also skips the decision for missing results on unreserved stations. `QueryPath = false` uses distance to rank candidates and still requests navigation for the winner.
- `TeamPolicy.cs` considers stations by descending priority. Members must meet the skill threshold. Lower cost wins and binding ID breaks ties. The selected member receives the station, goal and lease version in its intent. Other members hold position. AAF verifies arrival, interactions and physical support and restores character control on invalidation.
- An active route can keep its existing lease while swimming, operating a passage, climbing or leaving a ladder if a fresh cost query reports `NoProjection` or `Unreachable`. The owner, station, lease and goal version must still match. AAF continues checking progress, deadlines and replanning. Neither result grants a new lease. Queue congestion still skips the decision.
- `WalkPolicy.cs` contains the individual walking and supplied-path examples. Character control hooks live in AAF, shared by every generated plugin.
