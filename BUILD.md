# AAFExample

Build this BaroPlugin project with .NET 8 or newer. Your NuGet sources must contain both packages listed in `CsProjectSource/References.props`. The same project contains the character controller and navigation adapter.

```powershell
dotnet build CsProjectSource/ClientProject/WindowsClient.csproj -c Release
dotnet build CsProjectSource/ServerProject/WindowsServer.csproj -c Release
```

For Linux or macOS, replace `Windows` in both filenames with `Linux` or `Mac`. You can also open the platform solution in `CsProjectSource`. To customize the launch profile, copy `UserBuildData.props.example` to `UserBuildData.props` and edit the executable path.

## Try the character controller

Enable AdvancedAIFramework and PathFinding Overhaul above AAFExample. Run `aafexample_walk <botEntityId> <signedDistance>` in single player or on the server. Positive distances move right. The bot holds position on arrival. Use `aaf_list` to find the binding and `aafexample_release <bindingId>` to return control. The command prefix follows the lowercase `ModName` from `CsProjectSource/BuildData.props`.

## Assign one station to a team

Run `aafexample_team <signedDistance> <botId> <botId> ...` in single player or at the local server console. Choose human bots on the same open deck. The station is a fixed world point offset horizontally from the first bot at registration. The command releases the entire team if any bot cannot be bound.

Use `aaf_list` to find the group and its individual bindings. Inspect the group with `aaf_info <groupId>`, pause and resume it with `aaf_pause <groupId>` and `aaf_resume <groupId>`, and return control with `aafexample_release <groupId>`. Releasing one member by its binding ID keeps the team alive. Release an empty team when you no longer need its session.

- `MasterAgent.cs` collects stations and reservations. Share a `TeamReservations` instance between masters when they use the same station IDs. An external owner must release the exact lease it received. A new reservation cannot be released using an older token.
- `TeamNavigation.cs` starts one low-latency PFO batch per decision when needed. It filters candidates by availability, skill and live reservations. Only successful finite costs can win. Unreachable or unprojectable pairs, optional failures and unknown costs leave other pairs eligible. Set `TeamTask.RequirePathData` to make a missing cost block that decision. `QueryPath = false` uses straight-line distance.
- `TeamPolicy.cs` assigns at most one job to each member. Higher priority stations go first. Lower path cost wins, with binding ID breaking ties. Other members receive an explicit stop action.
- `CharacterAgent.cs` validates ownership, ability and action version before the team publishes and before it writes input. The example uses PFO to rank stations and moves directly along the deck or toward a point in water. Use a route-following policy for doors, ladders, obstacles or moving submarine targets.

## Add navigation

The walking policy moves in a straight line. The navigation adapter remains idle until bound. All shared code lives in `CsProjectSource/SharedProject/SharedSource`.

- Edit `WalkPolicy.cs` to change the example policy. Keep game object access on the simulation thread in `CharacterAgent.cs`.
- Derive from `NavigationAgent<T, A>` in `Navigation.cs`. Implement `IsValid`, return a snapshot and a nonempty query batch from `Observe`, and implement `ApplyAction`.
- Pass the same navigation instance as agent and observation enricher to `AgentRuntime.TryBind`. Use the plugin owner for each binding so the existing unload handler releases it. Each navigation binding owns its session and closes it on detach.

Distribute one `filelist.xml`, one `PluginInfo.xml` and the corresponding `bin/<platform>/<target>` folders. Install the two runtime dependencies separately.
