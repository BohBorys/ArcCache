. "$PSScriptRoot\Build.ps1" -Quick
& $csc @opts /reference:Microsoft.VisualBasic.dll /define:DESKTOP_TEST /main:ArcDesktop.Tests "/out:$root\bin\QA3\DesktopTests.exe" @files "$PSScriptRoot\Session.cs" "$PSScriptRoot\Prepare.cs" "$PSScriptRoot\Panel.cs" "$PSScriptRoot\Tests.cs"
if($LASTEXITCODE){throw 'Test build failed'}
& "$root\bin\QA3\DesktopTests.exe"
if($LASTEXITCODE){throw 'Tests failed'}

