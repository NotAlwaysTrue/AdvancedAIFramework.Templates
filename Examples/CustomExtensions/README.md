# Independent device and patrol mods

Each subdirectory is a standalone mod referencing AdvancedAIFramework.ReferenceAssemblies 2.1.0-preview. The three mods do not reference one another. The readings are synthetic and the sonar simulates a beacon. Use a clear, level deck for the example.

From the Templates checkout with the matching local AAF feed, build each package for the selected platform and side.

```powershell
$feed = (Resolve-Path ../AdvancedAIFramework/bin/Packages).Path
foreach ($mod in 'Sensors','Sonar','Patrol') {
    foreach ($side in 'Client','Server') {
        dotnet build "Examples/CustomExtensions/$mod" -c Release -p:PlatformName=Windows "-p:BuildTarget=$side" "-p:RestoreAdditionalProjectSources=$feed"
    }
}
```

Copy the individual mod folders with their filelist.xml, PluginInfo.xml and bin directories into LocalMods. Enable AAF above the samples. Start with Patrol alone and issue `aaf_custom_patrol <bot id>` on the single-player or server console. Use `aaf_custom_patrol stop` to release all sample bindings.

* Patrol walks 120 display units to either side of its starting point. It uses a separate policy instance per binding.
* Sensors adds a simulated heat cycle and a passive bearing. At 90 percent heat the bot pauses until the next cycle. The bearing is available for custom investigation logic.
* Sonar adds an active scan at each turn. Charging requires three granted input steps. The device records a point 100 units to the right. Patrol follows the matching sample once, then resumes its route. An absent or unavailable device cannot permanently stall the patrol.

The consumer demonstrates separate action authorization, subscription, exact renewal, origin matching and a bounded wait. In a real mod, replace simulated values with qualified readings, apply equipment and power checks, and synchronize world effects on the authority.
