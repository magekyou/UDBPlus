param([string]$Original = "$PSScriptRoot\GIT_Build\Official",[switch]$Stage)
$ErrorActionPreference='Stop'
$base=Join-Path $PSScriptRoot 'Source\Plugins\BuilderModes'
$build=Join-Path $PSScriptRoot Build
if($Stage){ $build=Join-Path $PSScriptRoot GIT_Build\ISO }
if(!(Test-Path "$Original\Builder.exe")){
 $archive=Join-Path $PSScriptRoot GIT_Build\official.7z
 New-Item -ItemType Directory -Force $Original | Out-Null
 Invoke-WebRequest 'https://github.com/UltimateDoomBuilder/UltimateDoomBuilder/releases/download/R4350/UltimateDoomBuilder-r4350-x64.7z' -OutFile $archive
 if((Get-FileHash $archive).Hash -ne '8B7ACDFFEA1E7E00140D5C60738F96803EF04990E26E275C771DBCECD21D47D8'){throw 'Archive checksum mismatch'}
 tar -xf $archive -C $Original
 if($LASTEXITCODE){throw 'Extraction failed'}
}
if(!(Test-Path $build)){ Copy-Item $Original $build -Recurse }
$plugin=[Reflection.Assembly]::LoadFile("$Original\Plugins\BuilderModes.dll")
$version=$plugin.GetName().Version
$trees=[Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
[xml]$project=Get-Content "$base\BuilderModes.csproj" -Raw
foreach($file in $project.Project.ItemGroup.Compile.Include){
 if(!$file){continue}
 $path=Join-Path $base $file
 $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path),$null,$file))
}
$trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("[assembly:System.Reflection.AssemblyVersion(`"$version`")]"))
$refs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach($lib in 'mscorlib','System','System.Core','System.Drawing','System.Data','System.Xml','System.Windows.Forms','Microsoft.CSharp'){
 $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$env:windir\Microsoft.NET\Framework64\v4.0.30319\$lib.dll"))
}
$refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$build\Builder.exe"))
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithAllowUnsafe($true)
$c=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('BuilderModes',$trees,$refs,$opt)
$resources=[Collections.Generic.List[Microsoft.CodeAnalysis.ResourceDescription]]::new()
foreach($name in $plugin.GetManifestResourceNames()){
 $fn=if($name.EndsWith('.Actions.cfg')){ { [IO.File]::OpenRead("$base\Resources\Actions.cfg") }.GetNewClosure() }else{ { $plugin.GetManifestResourceStream($name) }.GetNewClosure() }
 $resources.Add([Microsoft.CodeAnalysis.ResourceDescription]::new($name,[Func[IO.Stream]]$fn,$true))
}
$out=[IO.MemoryStream]::new()
$result=$c.Emit($out,$null,$null,$null,$resources)
if(!$result.Success){$result.Diagnostics | Where-Object Severity -eq Error | Select-Object -First 15 | ForEach-Object ToString; throw 'Compile failed'}
[IO.File]::WriteAllBytes("$build\Plugins\BuilderModes.dll",$out.ToArray())
"Built BuilderModes for $version"
