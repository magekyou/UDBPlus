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
if($cfg -notmatch '(?s)blockoutwall\s*\{[^}]*default = 196674;'){throw 'Build from Wall shortcut missing'}
$plan=$asm.GetType("CodeImp.DoomBuilder.BuilderModes.BlockPlan",$true)
$checks=0
foreach($case in @(
 @('Room',128,128,0,3,'1/0'),@('Door',96,128,0,3,'2/1'),
 @('Stairs',96,256,128,3,'9/8'),@('Stairs',96,256,-128,3,'9/8'),
 @('Lift',128,256,128,3,'2/1'),@('Loop',513,399,0,3,'6/6'),
 @('Resize',256,64,0,3,'1/0')
)){
 $actual=$plan::Check($case[0],$case[1],$case[2],$case[3],$case[4],0)
 if($actual -ne $case[5]){throw "Wrong connectivity $actual in $case"}
 $checks++
}
foreach($n in 2..12){
 if($plan::Check('Hub',112*$n,256,0,$n,0) -ne "$($n*2+1)/$($n*2)"){throw 'Hub failure'}
 if($plan::Check('Chain',128,96*$n,0,$n,0) -ne "$($n*2-1)/$($n*2-2)"){throw 'Chain failure'}
 $checks+=2
}
"$checks layout checks passed"
if($asm.GetType('CodeImp.DoomBuilder.BuilderModes.Smoke')){throw 'Test runner in release'}
if($cfg -notmatch '(?s)arenastamp\s*\{[^}]*default = 196685;'){throw 'Missing stamp shortcut'}
foreach($width in 96,112,128,256){
 if($plan::Check('Loop',512,512,0,3,$width) -ne '7/7'){throw 'Loop with door failure'}
 if($plan::Check('Room',512,512,0,3,$width) -ne '2/1'){throw 'Wide room failure'}
}
'8 expanded room checks passed'
$arena=$asm.GetType('CodeImp.DoomBuilder.BuilderModes.ArenaPlan',$true)
foreach($sides in 8,16,24,32,48,64){
 foreach($seed in 1..20){
 if($arena::Verify(1152,$sides,20,128,20,$seed) -ne 20){throw 'Bad actor count'}
 }
}
'120 arena placement checks passed'
if($cfg -notmatch '(?s)repeatblock\s*\{[^}]*default = 196692;'){throw 'Missing repeat shortcut'}
foreach($invalid in @(@('Lift',64,64,128,3,64),@('Stairs',64,96,128,3,64),@('Hub',96,256,0,3,96),@('Loop',200,200,0,3,200))){
 $rejected=$false
 try {$null=$plan::Check($invalid[0],$invalid[1],$invalid[2],$invalid[3],$invalid[4],$invalid[5])}
 catch {if($_.Exception.GetBaseException() -is [ArgumentException]){$rejected=$true}else{throw}}
 if(!$rejected){throw "Accepted invalid layout $invalid"}
}
'4 invalid layouts rejected'
