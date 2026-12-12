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
 $required=if($class -eq 'BuilderPlug'){'isolateorbit'}else{'blockoutwall','extrudewall','repeatblock'}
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
