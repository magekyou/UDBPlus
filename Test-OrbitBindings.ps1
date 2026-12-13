param([switch]$Stage)
$ErrorActionPreference='Stop'
$folder=Join-Path $PSScriptRoot Build
if($Stage){$folder=Join-Path $PSScriptRoot GIT_Build\ISO}
# Run in a fresh Windows PowerShell 7 process. Load assemblies without starting the editor.
$core=[Reflection.Assembly]::LoadFrom("$folder\Builder.exe")
$plugin=[Reflection.Assembly]::LoadFrom("$folder\Plugins\BuilderModes.dll")
$ns='CodeImp.DoomBuilder.BuilderModes.'
$methods='Public,NonPublic,Instance,Static,DeclaredOnly'
foreach($class in 'BuilderPlug','LinedefsMode','BaseVisualMode'){
 $type=$plugin.GetType($ns+$class,$true)
 $names=foreach($m in $type.GetMethods($methods)){
  foreach($a in $m.CustomAttributes){
   if($a.AttributeType.Name -eq 'BeginActionAttribute'){$a.ConstructorArguments[0].Value}
  }
 }
 $required=if($class -eq 'BuilderPlug'){@('isolateorbit','liftbuild')}else{'blockoutwall','extrudewall','repeatblock'}
 foreach($action in $required){ if(@($names | Where-Object {$_ -eq $action}).Count -ne 1){throw "Binding error $class $action"} }
}
$count=0
foreach($name in 'IsoCamera','IsoSession','BaseClassicMode','WallCommands'){
 $type=$plugin.GetType($ns+$name,$true)
 foreach($m in $type.GetMethods($methods)){
  if(!$m.IsAbstract -and !$m.ContainsGenericParameters){ [Runtime.CompilerServices.RuntimeHelpers]::PrepareMethod($m.MethodHandle); $count++ }
 }
}
"Verified action bindings and compiled $count methods against $($core.GetName().Version) without invoking the editor"
$walls=$plugin.GetType($ns+'ExposedWalls',$true)
foreach($m in $walls.GetMethods($methods)){[Runtime.CompilerServices.RuntimeHelpers]::PrepareMethod($m.MethodHandle)}
foreach($part in 'UPPER','LOWER','MIDDLE'){
 if($walls::Choose('-', $true, $true, $part, 'BRICK') -ne $part){throw "Override failed for $part"}
 if($walls::Choose('-', $true, $false, $part, 'BRICK') -ne 'BRICK'){throw "Fallback failed for $part"}
 if($walls::Choose('KEEP', $true, $true, $part, 'BRICK')){throw "Existing $part replaced"}
 if($walls::Choose('-', $false, $true, $part, 'BRICK')){throw "Hidden $part filled"}
}
if($walls::Choose('-', $true, $true, '-', 'BRICK') -ne 'BRICK'){throw 'Blank override failed'}
if($walls::Choose('-', $true, $true, '-', '-')){throw 'Empty texture assigned'}
'14 wall texture choice checks passed'
$cellPlan=$plugin.GetType($ns+'CellPlan',$true)
if($cellPlan::Check() -ne 511){throw 'Cell coverage failed'}
foreach($step in 0.5,1,8,16,32,64,128,256){
 foreach($origin in -64,0,8){
  foreach($index in -6,-1,0,1,6){
   foreach($fraction in 0,0.5,0.999){
    if($cellPlan::Index(($origin+($index+$fraction)*$step),$origin,$step) -ne $index){throw 'Cell grid mismatch'}
   }
  }
 }
}
'511 cell footprints and 360 grid coordinate checks passed'
$builder=$plugin.GetType($ns+'BuilderPlug',$true)
foreach($class in 'BuilderPlug','BoundaryRepair','DragGeometryMode','EditSelectionMode','SectorsMode','LinedefsMode','VerticesMode'){
 $type=$plugin.GetType($ns+$class,$true)
 foreach($m in $type.GetMethods($methods)){
  if($m.Name -in 'Finish','Fill','OnSelectBegin','DrawAtFloor','PickFloor','SetDrawingHeight','OnAccept','OnDisengage','InitFloor'){
   [Runtime.CompilerServices.RuntimeHelpers]::PrepareMethod($m.MethodHandle)
  }
 }
}
foreach($base in -256,0,64,192){
 foreach($roomHeight in 64,128,192){
  foreach($z in -512,0,64,256,1024){
   if($builder::NewCeiling($base,($base+$roomHeight),$z,$false) -ne ($z+$roomHeight)){throw 'Headroom changed'}
   $expected=if($base+$roomHeight -gt $z){$base+$roomHeight}else{$z+$roomHeight}
   if($builder::NewCeiling($base,($base+$roomHeight),$z,$true) -ne $expected){throw 'Ceiling override failed'}
  }
 }
}
'120 drawing height checks passed'
$bridge=$plugin.GetType($ns+'NativeBuild',$true)
foreach($property in 'Writer','Manager'){
 $value=$bridge.GetProperty($property,[Reflection.BindingFlags]'Static,NonPublic').GetValue($null)
 if(!$value){throw "Unavailable UDB prefab API $property"}
}
foreach($name in 'BuildShelf','NativeBuild','SavedBuild','RoomImage','Placement','PlacementHistory','PlacementHistory+Slot'){
 $type=$plugin.GetType($ns+$name,$true)
 foreach($m in $type.GetMethods($methods)){
  if(!$m.IsAbstract -and !$m.ContainsGenericParameters){[Runtime.CompilerServices.RuntimeHelpers]::PrepareMethod($m.MethodHandle)}
 }
}
$saved=$plugin.GetType($ns+'SavedBuild',$true)
$temp=Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N')+'.udbbuild')
$entry=[Activator]::CreateInstance($saved,$true)
$flags=[Reflection.BindingFlags]'NonPublic,Instance'
$saved.GetField('FileName',$flags).SetValue($entry,$temp)
$saved.GetField('Count',$flags).SetValue($entry,2)
$saved.GetField('Title',$flags).SetValue($entry,'Hall Ω')
$saved.GetField('Lines',$flags).SetValue($entry,[Drawing.PointF[]]@([Drawing.PointF]::new(-32,16),[Drawing.PointF]::new(32,16)))
foreach($len in 32,1024,73){
 $bytes=[byte[]]::new($len)
 [Random]::new($len).NextBytes($bytes)
 $saved.GetMethod('Write',$flags).Invoke($entry,[object[]](,$bytes))
 $values=[object[]]@([string]$temp,$null,$true)
 $copy=$saved.GetMethod('Read',[Reflection.BindingFlags]'Static,NonPublic').Invoke($null,$values)
 if($copy.ToString() -ne 'Hall Ω   ·   2' -or [Convert]::ToBase64String($values[1]) -ne [Convert]::ToBase64String($bytes)){throw 'Saved build mismatch'}
}
[IO.File]::Delete($temp)
[IO.File]::Delete($temp+'.previous')
'Verified prefab API, shelf methods and 3 build file round trips'
