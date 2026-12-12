$ErrorActionPreference='Stop'
$plugin=Join-Path (Split-Path $PSScriptRoot) 'Source\Plugins\BuilderModes'
Add-Type -Path "$plugin\ClassicModes\ArenaPlan.cs","$plugin\VisualModes\BlockPlan.cs","$PSScriptRoot\Overlook.cs"
[CodeImp.DoomBuilder.BuilderModes.Overlook]::Generate("$PSScriptRoot\Overlook.wad")
