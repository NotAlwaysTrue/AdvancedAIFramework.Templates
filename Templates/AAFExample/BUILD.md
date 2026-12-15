# AAFExample

Place this folder beside `AdvancedAIFramework` in Barotrauma's `LocalMods`. Use the .NET 8 SDK or newer and run these commands here.

```powershell
dotnet build -c Release -p:BuildTarget=Client
dotnet build -c Release -p:BuildTarget=Server
```

The defaults are Windows and Client. For Linux or macOS, add `-p:PlatformName=Linux` or `-p:PlatformName=Mac`. If AAF is elsewhere, add `-p:AafDir="D:/Mods/AdvancedAIFramework"`. The selected AAF DLL must exist under `bin/<platform>/<target>` in that directory.

Enable AdvancedAIFramework above AAFExample. In a round, use the single-player or server console to run `aaf_walk <botEntityId> <signedDistance>`. Positive distances move right. The bot holds position on arrival. Find the binding with `aaf_list` and use `aaf_release <bindingId>` to return control.

Replace `WalkPolicy` in `Plugin.cs` to change decisions. Keep game object access in `CharacterAgent.cs` on the simulation thread. For distribution, include `filelist.xml`, `PluginInfo.xml` and the matching `bin` directories.
