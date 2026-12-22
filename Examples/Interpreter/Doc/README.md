# AAF.InterpreterExample

A separate Barotrauma plugin that adds intermediate destinations to long, level walking segments. It works with AAF and the game's ordinary WayPoints. The team policy, character controller and movement commands stay unchanged. The example depends on AAF's public reference package and the standard game references. It needs neither publicized assemblies nor PathFinding Overhaul.

## Build and run

From the `Examples/Interpreter` project directory, with the AAF checkout next to the Templates checkout and its `2.1.0-preview` reference package already built, run the following commands.

```powershell
$feed = Join-Path (Resolve-Path ../../../AdvancedAIFramework) 'bin/Packages'
foreach ($os in 'Windows','Linux','Mac') {
    foreach ($side in 'Client','Server') {
        dotnet build Interpreter.csproj -c Release "-p:PlatformName=$os" "-p:BuildTarget=$side" "-p:RestoreAdditionalProjectSources=$feed"
        if ($LASTEXITCODE) { throw "Build failed for $os $side" }
    }
}
```

Copy `filelist.xml`, `PluginInfo.xml` and the matching `bin/<platform>/<side>/AAF.InterpreterExample<side>.dll` into a new `LocalMods/AAF.InterpreterExample` directory. Enable AAF above the example. The optional AAFExample team commands are useful for testing. Use the built-in navigation service for this test. Disable PathFinding Overhaul for this test so AAF uses the WayPoint network. AAF needs only its main assembly for each platform and side. Assign a horizontal walk that includes a segment longer than 128 display units.

## Extend WayPoint interpretation

[Plugin.cs](../Plugin.cs) implements the following sequence.

1. During plugin initialization, call `RouteInterpreters.Register<IReadOnlyList<WayPoint>>(interpreter, priority: 10)` once and save the returned `IDisposable`. The path type must match exactly. Higher priorities run first, and earlier registrations break ties.
2. AAF calls `IRouteInterpreter<TPath>.TryInterpret` on the simulation thread while a round is active. Return `false` for paths your mod does not handle. AAF can then try the next interpreter or the built-in one. Exceptions and invalid results also fall through. Neither the path nor game state should be mutated.
3. Use `RouteInterpreters.TryInterpretDefault(request, path, out var route)` inside a decorator to get AAF's built-in interpretation directly. Calling the full chain recursively fails. This example accepts only level walks without interactions, keeps all original nodes and adds a midpoint on each long segment. It leaves ladders, doors, swimming, stairs and low ceilings to the normal chain.
4. Return an immutable, nonempty array of `RouteNode` values in traversal order. Use finite world positions, finite nonnegative costs, valid actions and real item and passage IDs for interactions. Preserve required transitions and the final destination. The controller still checks reachability, interactions and arrival.
5. Dispose the registration on plugin unload. `Plugin.Unregister()` supports early release and is safe to call again from `Dispose`. It removes this registration only. New queries then use the remaining chain. Existing route values belong to the controller.

`Plugin.Registered`, `Attempts`, `Hits`, `OriginalNodeCount` and `LastNodeCount` are diagnostic properties. Both cost estimates and full path requests can call the interpreter. A hit counts an accepted interpretation, not an arrival.

## Supply your own path type

An independent navigation provider can register an `IRouteInterpreter<MyPath>` and invoke `RouteInterpreters.TryInterpret<MyPath>(request, path, out var nodes)` on the simulation thread. Use those nodes in the successful navigation result. A provider using another path representation will not trigger this example automatically. Registering a path interpreter does not select a service or authorize any character input.
