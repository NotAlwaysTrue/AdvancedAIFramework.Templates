# AdvancedAIFramework template

This repository is one buildable [BaroPlugin](https://github.com/NotAlwaysTrue/BaroPlugin/tree/e10e489b8991b565e7ce47877abc2c54ebfcd0ca) mod for Barotrauma 1.15.38.1. It includes individual walking, centralized team decisions, character control and PathFindingOverhaul navigation.

## Use the GitHub template

1. Click **Use this template** on GitHub and clone your repository. The root is the mod directory. You can build it directly with the .NET 8 SDK or newer.
2. Set `ModName` in `CsProjectSource/BuildData.props` to a unique C# identifier. The build updates both manifests and assembly names. The plugin uses the same name for its Harmony ID, binding owner and lowercase console prefix. Rename the example namespace in your IDE if desired.
3. Configure the NuGet sources described below. Open `CsProjectSource/WindowsSolution.sln`, `LinuxSolution.sln` or `MacSolution.sln`, or build from the repository root.

```powershell
dotnet build CsProjectSource/ClientProject/WindowsClient.csproj -c Release
dotnet build CsProjectSource/ServerProject/WindowsServer.csproj -c Release
```

The shared logic lives in `CsProjectSource/SharedProject/SharedSource`. Each target produces one mod DLL under `bin/<platform>/<target>`. Place the mod in `LocalMods` to play. See [BUILD.md](BUILD.md) for the console commands and how to bind the navigation adapter.

## Generate a named project

To create a new folder with the namespace and manifests already renamed, run these commands from this repository. The generated folder includes only the mod files.

```powershell
dotnet new install .
dotnet new aaf -n MyCrew -o ../MyCrew
```

For `MyCrew`, use `mycrew_walk`, `mycrew_team` and `mycrew_release`. In an open compartment, `mycrew_team 200 101 102 103` asks three example bots to compete for a station 200 units to the right of bot 101. Replace these entity IDs with your bots. The winner moves and the others hold position. See [BUILD.md](BUILD.md) for setup and limitations.

## Dependencies

Both dependencies use standard `PackageReference` entries in `CsProjectSource/References.props`. NuGet selects the compiler references for the platform and target. Enable both runtime mods above your mod in the game.

| NuGet package | Version | Runtime mod |
|---|---|---|
| `AdvancedAIFramework.ReferenceAssemblies` | 1.1.0 | [AdvancedAIFramework](https://github.com/NotAlwaysTrue/AdvancedAIFramework) |
| `PathFindingOverhaul.ReferenceAssemblies` | 1.1.6 | [PathFinding Overhaul](https://github.com/NotAlwaysTrue/PathFindingOverhaul) |

### Local package sources

Each mod builds and publishes its own package. See the manual workflows for [AdvancedAIFramework](https://github.com/NotAlwaysTrue/AdvancedAIFramework/blob/main/NuGet/PUBLISH.md) and [PathFinding Overhaul](https://github.com/NotAlwaysTrue/PathFindingOverhaul/blob/main/NuGet/PUBLISH.md). Leave `publish_version` blank to download a build-only artifact. You can use extracted Actions artifacts as local NuGet sources.

To build local packages, run `./NuGet/Pack.ps1` in each source repository. Each script writes to its own `bin/Packages` directory. The commands below assume sibling folders named `AdvancedAIFramework` and `PathFindingOverhaul`. To use those packages alongside your configured NuGet sources, run the following in PowerShell.

```powershell
$aaf = (Resolve-Path ../AdvancedAIFramework/bin/Packages).Path
$pfo = (Resolve-Path ../PathFindingOverhaul/bin/Packages).Path
dotnet build CsProjectSource/WindowsSolution.sln -c Release "-p:RestoreAdditionalProjectSources=$aaf%3B$pfo"
```

## Pack the template

Run `dotnet pack Templates/AAF.Templates.csproj -c Release -o bin/Packages`. Install the resulting template with `dotnet new install ./bin/Packages/AdvancedAIFramework.Templates.1.1.0.nupkg`. The template package contains project sources only. The two reference packages stay in their source repositories.
