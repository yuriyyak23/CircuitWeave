param(
 [string]$ModelProject='C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\HybridCPU_ISE.csproj',
 [string]$AuditRoot=(Join-Path ([IO.Path]::GetTempPath()) ('processor-ise-csc-generator-'+[guid]::NewGuid().ToString('N'))),
 [ValidateSet('Debug','Release')][string]$Configuration='Debug'
)
$ErrorActionPreference='Stop'
if((git -C (Split-Path $ModelProject -Parent) rev-parse HEAD).Trim() -ne '1bfe41a49cf11c80fa6c6aee87accb54b78b331f'){throw 'HybridCPU ISE HEAD does not match pinned project revision'}
$root=[IO.Path]::GetFullPath($AuditRoot);New-Item -ItemType Directory -Path $root -Force|Out-Null
$props=@'
<Project>
 <PropertyGroup><_OriginalDirectoryBuildProps>$([MSBuild]::GetPathOfFileAbove('Directory.Build.props','$(MSBuildProjectDirectory)'))</_OriginalDirectoryBuildProps></PropertyGroup>
 <Import Project="$(_OriginalDirectoryBuildProps)" Condition="'$(_OriginalDirectoryBuildProps)' != '' and '$(_OriginalDirectoryBuildProps)' != '$(DirectoryBuildPropsPath)'" />
 <PropertyGroup Condition="'$(HwirAuditRoot)' != ''">
  <BaseIntermediateOutputPath>$(HwirAuditRoot)\obj\$(MSBuildProjectName)\</BaseIntermediateOutputPath>
  <MSBuildProjectExtensionsPath>$(BaseIntermediateOutputPath)</MSBuildProjectExtensionsPath>
  <ShadowFrontendArtifactsRoot>$(HwirAuditRoot)\artifacts\shadow-frontend</ShadowFrontendArtifactsRoot>
  <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
  <CompilerGeneratedFilesOutputPath>$(HwirAuditRoot)\generator-output\$(MSBuildProjectName)</CompilerGeneratedFilesOutputPath>
 </PropertyGroup>
</Project>
'@
$targets=@'
<Project><PropertyGroup Condition="'$(HwirAuditRoot)' != ''">
 <OutputPath>$(HwirAuditRoot)\bin\$(MSBuildProjectName)\$(Configuration)\</OutputPath><OutDir>$(OutputPath)</OutDir><TargetDir>$(OutputPath)</TargetDir>
 <TargetFileName>$(TargetName)$(TargetExt)</TargetFileName><TargetPath>$(OutputPath)$(TargetFileName)</TargetPath>
 <IntermediateOutputPath>$(HwirAuditRoot)\obj\$(MSBuildProjectName)\$(Configuration)\$(TargetFramework)\</IntermediateOutputPath><PublishDir>$(HwirAuditRoot)\publish\$(MSBuildProjectName)\</PublishDir>
 </PropertyGroup><Target Name="HwirAuditEnsureOutputDirectories" BeforeTargets="PrepareForBuild" Condition="'$(HwirAuditRoot)' != ''"><MakeDir Directories="$(OutputPath);$(IntermediateOutputPath);$(MSBuildProjectExtensionsPath);$(PublishDir);$(CompilerGeneratedFilesOutputPath)" /></Target></Project>
'@
$propsPath=Join-Path $root 'Directory.Build.props';$targetsPath=Join-Path $root 'Directory.Build.targets';Set-Content -LiteralPath $propsPath -Value $props -Encoding utf8;Set-Content -LiteralPath $targetsPath -Value $targets -Encoding utf8
$common=@("/p:DirectoryBuildPropsPath=$propsPath","/p:DirectoryBuildTargetsPath=$targetsPath","/p:HwirAuditRoot=$root","/p:EnableVmxProjectionLineageCheck=true")
if($Configuration -eq 'Debug'){$common+=@('/p:DefineTestSupport=true','/p:EnableInternalTestHooks=true')}
$packages=Join-Path $root 'nuget-packages';dotnet restore $ModelProject --packages $packages @common;if($LASTEXITCODE -ne 0){throw 'Restore failed'}
$diag=Join-Path $root 'build.diag.log';$bin=Join-Path $root 'build.binlog';$fileLog="logfile=$diag;verbosity=diagnostic"
dotnet build $ModelProject --no-restore --configuration $Configuration @common "/bl:$bin" "/flp:$fileLog";if($LASTEXITCODE -ne 0){throw 'Build failed'}
$repo=(Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
python (Join-Path $PSScriptRoot 'ExportCapturedCscClosure.py') --log $diag --output (Join-Path $root 'closure.json');if($LASTEXITCODE -ne 0){throw 'Csc closure export failed'}
python (Join-Path $PSScriptRoot 'ExportGeneratorOutputManifest.py') --root (Join-Path $root 'generator-output') --output (Join-Path $root 'generator-output-manifest.json');if($LASTEXITCODE -ne 0){throw 'Generator output manifest failed'}
Write-Output "PASS fresh $Configuration Csc and generator capture: $root"
