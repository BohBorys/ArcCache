# Supply the isolated directory containing the unchanged 9261 fixture.
param([Parameter(Mandatory=$true)][string]$FixtureDirectory)
$ErrorActionPreference = 'Stop'
$folder = (Resolve-Path -LiteralPath $FixtureDirectory).Path
$fixture = Join-Path $folder 'igd12um64xeh.dll'
if ((Get-FileHash -LiteralPath $fixture).Hash -ne 'DBCFB6FEDFAC7084D83A5D00F3CA4C2CA34AC861C2D4DE4D3FA216AAEAD499C7') {
    throw 'Expected the original Xe1 9261 fixture.'
}
$test = Join-Path $folder 'Test9261.exe'
Push-Location (Join-Path $PSScriptRoot '../../src/ArcCache.Engine')
try {
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 "/out:$test" /reference:System.Web.Extensions.dll Engine.cs GenericCachePatch.cs LargeCachePatch.cs DriverCatalog.cs DriverTrial.cs Xe1Patch.cs Xe1Hashes.cs GameIdentity.cs WindowsPlatform.cs Isolation.cs IsolationControl.cs MatchedSet.cs ArcCacheMaintenance.cs Safety\GameSafety.cs Xe1TwoGiBTests.cs
    if ($LASTEXITCODE) { throw 'Compilation failed' }
    & $test $fixture
    if ($LASTEXITCODE) { throw 'Xe1 test failed' }
} finally { Pop-Location }
