$ErrorActionPreference='Stop'
$base=Join-Path (Resolve-Path "$PSScriptRoot\..\..").Path 'bin\tools'
$dest=Join-Path $base 'dotnet'
if(Test-Path $dest){throw "Directory already exists: $dest"}
New-Item -ItemType Directory -Force $base | Out-Null
$metadata=Invoke-RestMethod 'https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/10.0/releases.json'
$package=$metadata.releases[0].sdk.files | Where-Object {$_.rid -eq 'win-x64' -and $_.url.EndsWith('.zip')} | Select-Object -First 1
if($package.hash -notmatch '^[0-9a-f]{128}$' -or $package.url -notmatch '^https://(builds\.dotnet\.microsoft\.com|dotnetcli\.blob\.core\.windows\.net)/'){throw 'Unexpected SDK source'}
$zip=Join-Path $base 'sdk-10-win-x64.zip'
curl.exe -fsS --retry 2 $package.url -o $zip
if($LASTEXITCODE -or (Get-FileHash $zip -Algorithm SHA512).Hash -ne $package.hash){throw 'SDK verification failed'}
New-Item -ItemType Directory $dest | Out-Null
tar.exe -xf $zip -C $dest
if($LASTEXITCODE){throw 'SDK extraction failed'}
& "$dest\dotnet.exe" --list-sdks
