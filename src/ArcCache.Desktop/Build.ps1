param([switch]$Quick)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot\..\..").Path
$out="$root\bin\ArcCache-9261-V4"
$zip="$root\bin\ArcCache-9261-base.zip"
if(!(Test-Path $out)){
 if((Get-FileHash $zip).Hash -ne 'D46D8B8C1088508B044B805EE21CF65491CC7DCDC83251ACF6AD0B5541EF6387'){throw 'Unexpected base'}
 New-Item -ItemType Directory $out|Out-Null
 tar -xf $zip -C $out
 if($LASTEXITCODE){throw 'Extraction failed'}
}
$engine="$root\src\ArcCache.Engine"
$files=([xml](Get-Content "$engine\IntelArcCacheCap.csproj" -Raw)).Project.ItemGroup.Compile.Include | Where-Object {$_ -and $_ -ne 'Program.cs'} | ForEach-Object {"$engine\$_"}
$files+= (Get-ChildItem "$root\src\ArcCache.WinUI\Worker\*.cs").FullName
$files+="$root\src\ArcCache.WinUI\Core\RecorderSettings.cs"
$csc="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$opts='/nologo','/platform:x64','/optimize+','/codepage:65001','/reference:System.Web.Extensions.dll'
& $csc @opts /main:Worker "/out:$out\ArcCache.SafetyEngine.exe" @files
if($LASTEXITCODE){throw 'Worker failed'}
& $csc @opts /target:winexe /reference:Microsoft.VisualBasic.dll /main:ArcDesktop.Dashboard "/out:$out\ArcCache.UA.exe" @files "$PSScriptRoot\Session.cs" "$PSScriptRoot\Prepare.cs" "$PSScriptRoot\Panel.cs"
if($LASTEXITCODE){throw 'Panel failed'}
if(!$Quick){
 & "$root\research\OfflineDX12\Build.ps1" -DesktopFolder "$out\Offline"
 if(!(Test-Path "$out\Offline\OfflineDX12.exe.local")){
 Copy-Item "$root\bin\Stress9261\v3\Xe1Stress.exe.local" "$out\Offline\OfflineDX12.exe.local" -Recurse
 }
}
