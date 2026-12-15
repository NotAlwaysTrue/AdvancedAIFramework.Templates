# AAFExample

Build this BaroPlugin project with .NET 8 or newer. Your NuGet sources must contain both packages listed in `CsProjectSource/References.props`. The same project contains the character controller and navigation adapter.

```powershell
dotnet build CsProjectSource/ClientProject/WindowsClient.csproj -c Release
dotnet build CsProjectSource/ServerProject/WindowsServer.csproj -c Release
```

For Linux or macOS, replace `Windows` in both filenames with `Linux` or `Mac`. You can also open the platform solution in `CsProjectSource`. To customize the launch profile, copy `UserBuildData.props.example` to `UserBuildData.props` and edit the executable path.

## Try the character controller

Enable AdvancedAIFramework and PathFinding Overhaul above AAFExample. Run `aafexample_walk <botEntityId> <signedDistance>` in single player or on the server. Positive distances move right. The bot holds position on arrival. Use `aaf_list` to find the binding and `aafexample_release <bindingId>` to return control. The command prefix follows the lowercase `ModName` from `CsProjectSource/BuildData.props`.

## Add navigation

The walking policy moves in a straight line. The navigation adapter remains idle until bound. All shared code lives in `CsProjectSource/SharedProject/SharedSource`.

- Edit `WalkPolicy.cs` to change the example policy. Keep game object access on the simulation thread in `CharacterAgent.cs`.
- Derive from `NavigationAgent<T, A>` in `Navigation.cs`. Implement `IsValid`, return a snapshot and a nonempty query batch from `Observe`, and implement `ApplyAction`.
- Pass the same navigation instance as agent and observation enricher to `AgentRuntime.TryBind`. Use the plugin owner for each binding so the existing unload handler releases it. Each navigation binding owns its session and closes it on detach.

Distribute one `filelist.xml`, one `PluginInfo.xml` and the corresponding `bin/<platform>/<target>` folders. Install the two runtime dependencies separately.
