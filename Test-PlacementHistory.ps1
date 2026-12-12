# Run in fresh PowerShell 7. Exercises the production history code against an
# isolated in-memory geometry model. No UDB window, WAD or game resources required.
$ErrorActionPreference='Stop'
$src=Get-Content (Join-Path $PSScriptRoot 'Source/Plugins/BuilderModes/ClassicModes/PlacementHistory.cs') -Raw
$body=$src.Substring($src.IndexOf('internal static class RoomImage')).Split('public partial class BuilderPlug')[0]
$fixture=Get-Content (Join-Path $PSScriptRoot 'Tests/PlacementFixture.cs') -Raw
Add-Type ($fixture+$body)
$file=Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N')+'.wad')
try { [PlacementTest]::Run($file) }
finally { [IO.File]::Delete($file+'.MAP01.udbplus') }