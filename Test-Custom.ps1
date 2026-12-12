param([switch]$Stage)
$build=Join-Path $PSScriptRoot Build
if($Stage){ $build=Join-Path $PSScriptRoot GIT_Build\ISO }
$ErrorActionPreference='Stop'
$asm=[Reflection.Assembly]::LoadFile("$build\Plugins\BuilderModes.dll")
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
 if($arena::Verify(1152,$sides,20,128,20,$seed,$false) -ne 20){throw 'Bad actor count'}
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
if($cfg -notmatch '(?s)resizearena\s*\{[^}]*default = 196693;'){throw 'Missing resize shortcut'}
if($plan::Check('Balcony',320,240,128,3,320) -ne '4/5'){throw 'Balcony graph'}
$outline=$asm.GetType('CodeImp.DoomBuilder.BuilderModes.ArenaOutline',$true)
foreach($n in 12,16,24,32,48,64,96,128){
 foreach($d in 384,512,576,704,1024,2048,4096){
  if($outline::Verify(576,$d,$n) -le $n){throw 'Wing lost'}
  if($arena::Verify(2*$d,$n,20,128,20,12,$true) -ne 20){throw 'Stamp failed'}
 }
}
'113 balcony, wing and resize checks passed'
$recipe=$asm.GetType("CodeImp.DoomBuilder.BuilderModes.BlockRecipe",$true)
foreach($case in @(
 @('room full 256',320,'1/0'),@('door 96 128',192,'2/1'),@('stairs 96 320 +128',128,'9/8'),
 @('stairs 96 320 -128',128,'9/8'),@('lift full 320 128',112,'2/1'),@('balcony full 240 128',320,'4/5'),
 @('loop 640 512',320,'7/7'),@('chain 192 640 4',320,'7/6'),@('hub 640 384 4',640,'9/8'),@('resize full 64',128,'1/0')
)){
 if($recipe::Check($case[0],$case[1]) -ne $case[2]){throw "Command failed $case"}
}
foreach($text in 'room','resize 64 32','lift 80 256 -10','loop 192 256 4','stairs full 10 300','99 full 256','room full invalid','hub 640 384 9000'){
 $rejected=$false
 try{$null=$recipe::Check($text,320)}catch{if($_.Exception.GetBaseException() -is [ArgumentException]){$rejected=$true}else{throw}}
 if(!$rejected){throw "Unexpected command accepted $text"}
}
'18 command checks passed'
if($cfg -notmatch '(?s)isolateorbit\s*\{[^}]*default = 196681;'){throw 'Missing ISO shortcut'}
$camera=$asm.GetType('CodeImp.DoomBuilder.BuilderModes.IsoCamera',$true)
if($camera::Check() -ne 800){throw 'Camera projection suite did not finish'}
'800 orbit, pan, zoom and picking checks passed'
if($camera::CheckInset() -ne 72){throw 'Inset checks failed'}
'72 upper wall and opening hit checks passed'
foreach($yaw in 0,45,90,135,180,225,270,315){
 foreach($i in 0..7){
  $facing=(270-$yaw-45*$i+720)%360
  foreach($offset in -22,0,22){
   if($camera::SpriteIndex(($yaw+$offset),$facing,8) -ne $i){throw "Wrong sprite angle at $yaw / $facing"}
  }
  if($camera::SpriteIndex($yaw,$facing,1) -ne 0){throw 'Single sprite rotated'}
 }
}
'256 sprite angle checks passed'
foreach($angle in 0..71){
 $r=$angle*[Math]::PI/36
 $dx=[Math]::Cos($r); $dy=[Math]::Sin($r)
 foreach($depth in 0.5,8,64,1024){
  $t=0.0; $d=0.0
  $ax=$depth*$dx+16*$dy; $ay=$depth*$dy-16*$dx
  $bx=$depth*$dx-48*$dy; $by=$depth*$dy+48*$dx
  if(!$camera::GuideHit($ax,$ay,$bx,$by,$dx,$dy,[ref]$t,[ref]$d) -or [Math]::Abs($t-0.25) -gt 1e-6 -or [Math]::Abs($d-$depth) -gt 1e-6){throw 'Working plane edge failed'}
  if($camera::GuideHit($ax,$ay,$bx,$by,(-$dx),(-$dy),[ref]$t,[ref]$d)){throw 'Guide hit behind cursor'}
  if($camera::GuideHit($ax,$ay,$bx,$by,(-$dy),$dx,[ref]$t,[ref]$d)){throw 'Parallel guide hit'}
 }
}
'864 working plane intersection checks passed'
