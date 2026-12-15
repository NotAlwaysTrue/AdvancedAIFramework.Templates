# AdvancedAIFramework templates

Build a Barotrauma plugin using [AdvancedAIFramework](https://github.com/NotAlwaysTrue/AdvancedAIFramework) (AAF). Both templates target .NET 8 and Barotrauma 1.15.38.1. They reference installed mod DLLs without copying them into your output.

## Start with GitHub

1. Click **Use this template**, create your repository and clone it into `Barotrauma/LocalMods`. Use a unique C# identifier such as `MyCrew` for your mod name.
2. Install AAF in `LocalMods/AdvancedAIFramework`. The navigation adapter also requires PathFinding Overhaul in `LocalMods/PathFindingRework`. Each dependency needs its DLLs under `bin/<platform>/<target>`.
3. From your new repository root, use the .NET 8 SDK or newer to install the templates and generate **one** mod at the root. For navigation, replace the second command with `dotnet new aaf-navigation -n MyNav -o .`.

```powershell
dotnet new install ./Templates
dotnet new aaf-character -n MyCrew -o .
dotnet build -c Release -p:BuildTarget=Client
dotnet build -c Release -p:BuildTarget=Server
```

The generated `BUILD.md` describes dependency overrides, Linux and macOS builds, and how to run the mod. The root project excludes the template sources. Enable the required dependencies above your mod in the game.

## Generate a separate project

After installing the templates, run either command from `LocalMods` to create an independent mod directory.

| Command | Creates | Required sibling directories |
|---|---|---|
| `dotnet new aaf-character -n MyCrew` | A character controller with a walking policy | `AdvancedAIFramework` |
| `dotnet new aaf-navigation -n MyNav` | A generic navigation adapter with no default policy | `AdvancedAIFramework`, `PathFindingRework` |

The generator renames the project, assembly, namespace and mod manifests. For the character template, `MyCrew` also sets the Harmony ID, binding owner and console commands (`mycrew_walk` and `mycrew_release`).

## Build the original samples or package the templates

From this repository root, run `dotnet build Templates/AAFExample -c Release` or `dotnet build Templates/AAFNavigation -c Release`. Both default to Windows Client. Add `-p:BuildTarget=Server` to build the server.

To share both templates as one package, run `dotnet pack Templates/AAF.Templates.csproj -c Release -o bin/Packages`. To install from the package instead of the source folder, run `dotnet new install ./bin/Packages/AdvancedAIFramework.Templates.1.0.0.nupkg`.
