# AdvancedAIFramework.Templates

Generate a .NET 8 Barotrauma mod that sends movement and team assignments to [AdvancedAIFramework](https://github.com/NotAlwaysTrue/AdvancedAIFramework). AAF provides character control and navigation. The example works with vanilla WayPoints and optionally with PathFinding Overhaul 2.1.0.

- [Build the template and generate a project](https://github.com/NotAlwaysTrue/AdvancedAIFramework.Templates/blob/main/Doc/README.md)
- [Run the example commands and customize team assignments](https://github.com/NotAlwaysTrue/AdvancedAIFramework.Templates/blob/main/Doc/BUILD.md)
- [Build the independent sensor, sonar and patrol mods](https://github.com/NotAlwaysTrue/AdvancedAIFramework.Templates/tree/main/Examples/CustomExtensions)
- [Build a separate WayPoint interpreter](https://github.com/NotAlwaysTrue/AdvancedAIFramework.Templates/blob/main/Examples/Interpreter/Doc/README.md)

Use the matching `2.1.0-preview` compiler references and install the AAF runtime above your mod. Generated projects include their own `Doc/BUILD.md` with the chosen command prefix.

Use the generated `_navigate` command for live navigation. The example enables `CharacterAgent.EnableLadderFire` for compatible policy fire requests. See `Doc/BUILD.md` for the commands and restrictions.

## License

Original code and documentation are available under the [MIT License](https://github.com/NotAlwaysTrue/AdvancedAIFramework.Templates/blob/main/LICENSE). Third-party code and game assets remain subject to their own terms. Generated projects include TEMPLATE-LICENSE.txt. Keep this notice when distributing copies or substantial portions of the template.
