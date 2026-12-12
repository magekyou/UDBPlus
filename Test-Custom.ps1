$ErrorActionPreference='Stop'
$asm=[Reflection.Assembly]::LoadFile("$PSScriptRoot\Build\Plugins\BuilderModes.dll")
$name=$asm.GetManifestResourceNames() | Where-Object { $_.EndsWith('.Actions.cfg') }
$cfg=[IO.StreamReader]::new($asm.GetManifestResourceStream($name)).ReadToEnd()
if($cfg -notmatch '(?s)extrudewall\s*\{[^}]*default = 196677;'){throw 'Missing shortcut'}
$t=$asm.GetType('CodeImp.DoomBuilder.BuilderModes.ExtrusionBox',$true)
foreach($coords in @(@(0,0,128,0,0,64),@(128,64,0,64,0,-64))){
 $box=[Activator]::CreateInstance($t,[object[]][double[]]$coords)
 foreach($case in @(
 @(0,0,0,-64,$true,$false,$false),
 @(128,-64,128,0,$false,$true,$false),
 @(0,0,0,64,$true,$false,$true),
 @(-10,32,150,32,$false,$false,$true),
 @(16,16,24,24,$false,$false,$true),
 @(128,64,160,80,$false,$false,$true),
 @(1,65,10,100,$false,$false,$false),
 @(0,0,128,0,$true,$true,$true)
 )){
 if($box.Blocked($case[0],$case[1],$case[2],$case[3],$case[4],$case[5]) -ne $case[6]){throw "Failed $case"}
 }
}
# Diagonal wall (0,0) to (100,100), outward offset (-50,50).
$box=[Activator]::CreateInstance($t,[object[]][double[]]@(0,0,100,100,-50,50))
foreach($case in @(
 @(0,0,64,-64,$true,$false,$false),
 @(150,100,100,100,$false,$true,$false),
 @(-25,25,75,125,$false,$false,$true),
 @(0,0,-50,50,$true,$false,$true),
 @(-49,1,-40,1,$false,$false,$false),
 @(49,150,51,150,$false,$false,$true),
 @(20,50,20,70,$false,$false,$true),
 @(-70,70,80,70,$false,$false,$true)
)){
 if($box.Blocked($case[0],$case[1],$case[2],$case[3],$case[4],$case[5]) -ne $case[6]){throw "Failed diagonal $case"}
}
'Shortcut and 24 footprint tests passed'
