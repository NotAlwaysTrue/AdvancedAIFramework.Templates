# AdvancedAIFramework template

This Barotrauma 1.15.40.0 plugin demonstrates single-bot movement and centralized station assignment. [AdvancedAIFramework](https://github.com/NotAlwaysTrue/AdvancedAIFramework) (AAF) owns character input and route execution. The template owns policy, station reservations and console commands. The template has no direct dependency on PathFinding Overhaul (PFO).

The generated policies use `ControlSnapshot` and `ControlIntent`. [Control commands](BUILD.md#keep-a-binding-while-changing-control) choose the source, return an arrived member or explicitly retake control.

## Policy behavior

The sample enables independent member recovery and releases affected station reservations through MasterAgent. TeamNavigation uses route estimates when available and otherwise requests ordinary complete costs. TeamPolicy prefers a complete route. A work point requires both TeamTask.AllowedDestruction and ControlSnapshot.Movement.Tools. Both default to none. Connect CharacterAgent.AvailableTools to a live tool check and supply a clearance handler before enabling destructive work. Read the agent receipt history with a per-consumer cursor and use an ITaskProgressReader to confirm business completion. Ordinary sightings require ObservePerception. Privileged observation remains disabled.

Run the policy checks from the template checkout using dotnet run --project Verification -c Release with a sibling AAF checkout.

## Build the template with the CharacterAgent preview

Run these commands from the template repository root with .NET 8 or newer. Place this repository beside the corresponding AAF checkout. Build the matching compiler references and supply the local package source to the template. Use a fresh package directory when rebuilding the same version to avoid reusing an older copy.

```powershell
$feed = Join-Path (Resolve-Path ../AdvancedAIFramework) 'bin/Packages'
dotnet pack ../AdvancedAIFramework/NuGet/AdvancedAIFramework.ReferenceAssemblies.csproj -c Release -o $feed
foreach ($os in 'Windows','Linux','Mac') {
    foreach ($side in 'Client','Server') {
        dotnet build "CsProjectSource/${side}Project/$os$side.csproj" -c Release "-p:RestoreAdditionalProjectSources=$feed"
        if ($LASTEXITCODE) { throw "Build failed for $os $side" }
    }
}
```

The template package is `2.1.0-preview` and references `AdvancedAIFramework.ReferenceAssemblies` version `2.1.0-preview`. Generated mods manage their own assembly versions. The reference package has no PFO dependency. Install the AAF runtime separately to play.

Each target produces a plugin in `bin/<platform>/<target>`. To use the repository directly, change `ModName` in `CsProjectSource/BuildData.props` to a unique C# identifier. The build updates the manifests and assembly names. The binding owner and lowercase console prefix follow the same name.

Enable AAF above your mod. AAF uses the game’s WayPoint network for live navigation by default. AAF includes compatibility support for PathFinding Overhaul 2.1.0. Enable PFO above AAF to use it automatically. Compatibility code is part of the main AAF assembly. AAF selects the service and the same team policy uses it for route costs and movement. See [BUILD.md](BUILD.md) for commands, reservation rules and deployment.

## Generate a project

Keep `$feed` from the previous step. The template installs the command guide as `Doc/BUILD.md` inside your new mod.

```powershell
dotnet pack Templates/AAF.Templates.csproj -c Release -o bin/Packages
dotnet new install ./bin/Packages/AdvancedAIFramework.Templates.2.1.0-preview.nupkg
dotnet new aaf -n MyCrew -o ../MyCrew
dotnet build ../MyCrew/CsProjectSource/ClientProject/WindowsClient.csproj -c Release "-p:RestoreAdditionalProjectSources=$feed"
dotnet build ../MyCrew/CsProjectSource/ServerProject/WindowsServer.csproj -c Release "-p:RestoreAdditionalProjectSources=$feed"
```

The package contains project sources. For a generated project named `MyCrew`, use `mycrew_walk`, `mycrew_path`, `mycrew_team` and `mycrew_release`.

## Custom data and actions

Build the [three device and patrol examples](../Examples/CustomExtensions/README.md) separately. They ship under `Examples/CustomExtensions` in the package. The generated project keeps its own version and does not enable device subscriptions or actions by default.

## Extend route interpretation

The standalone [route interpreter example](../Examples/Interpreter/Doc/README.md) uses the public AAF package and the standard game references. It registers a WayPoint interpreter, adds midpoints on simple walks and releases its registration when unloaded. Its source is included in the template package under `Examples/Interpreter` and stays separate from the generated team project.
