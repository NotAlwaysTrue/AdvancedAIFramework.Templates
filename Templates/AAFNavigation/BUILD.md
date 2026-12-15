# AAFNavigation

Place this folder beside `AdvancedAIFramework` and `PathFindingRework` in Barotrauma's `LocalMods`. Use the .NET 8 SDK or newer and run these commands here.

```powershell
dotnet build -c Release -p:BuildTarget=Client
dotnet build -c Release -p:BuildTarget=Server
```

The defaults are Windows and Client. For Linux or macOS, add `-p:PlatformName=Linux` or `-p:PlatformName=Mac`. Override dependency locations with `-p:AafDir="D:/Mods/AdvancedAIFramework"` and `-p:PfrDir="D:/Mods/PathFindingRework"`. Each dependency needs its matching DLL under `bin/<platform>/<target>`.

Enable AdvancedAIFramework and PathFinding Overhaul above AAFNavigation. The adapter starts idle. Derive from `NavigationAgent<T, A>` in `Navigation.cs`, provide a snapshot and a nonempty request batch in `Observe`, and implement `IsValid` and `ApplyAction`. Pass the same instance as agent and enricher to `AgentRuntime.TryBind` during a round. Release your bindings on unload.

For distribution, include `filelist.xml`, `PluginInfo.xml` and the matching `bin` directories.
