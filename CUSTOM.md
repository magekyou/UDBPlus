# Custom UDB visual construction prototype

On Windows x64 use PowerShell 7 with Roslyn and Windows tar. Run ./Build-Custom.ps1 then ./Test-Custom.ps1 in separate PowerShell sessions. The quick build uses official R4350 binaries and embedded plugin resources, recompiles BuilderModes from source and replaces its Actions.cfg. Use the upstream solution for full builds and other resource changes.

Launch Build/Builder.exe. Use a disposable map. In Visual Mode point at a plain one-sided exterior wall at least 32 units wide, including an angled segment of a polygonal arena. Ctrl+Shift+E extends its entire width four grid steps outward (minimum 32 units, rounded to the map format precision). Rebind Extrude Wall into Room in Controls if necessary. Avoid slopes, control sectors and special flags. The build may share preferences with regular UDB. An upstream auto-update may replace the custom plugin.

Manual checks still needed: try all four walls with grid 32, verify 128-unit depth, walk through the opening, undo and redo, save and reopen, and verify refusal with another room in the way. The automated test covers footprint intersection and shortcut packaging only.
