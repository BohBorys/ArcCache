# PowerShell 7. Offline test fixture only, never edits the input.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../bin/Stress9261'))
$source = Join-Path $root 'v2/Xe1Stress.exe.local'
$output = Join-Path $root 'v3/Xe1Stress.exe.local'
$name = 'igd12um64xeh.dll'
$image = [IO.File]::ReadAllBytes((Join-Path $source $name))
$v2 = '59A111738AD3E87E798C650BB3B4AC525112447C9CFAEADD9AD08F9F25BAD155'
$v3 = '89DB3D0E024421C9A044916FDF487FBC51B3781E7DDE6C3E348993794E46F3C0'
if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($image)) -ne $v2) {
    throw 'Expected the exact Xe1 9261 V2 fixture.'
}
foreach ($start in 0x16C60D,0x27B599,0x4FCB12,0x13AE92C) {
    $lea = $start + $(if ($start -eq 0x13AE92C) {25} else {9})
    if ([Convert]::ToHexString($image,$start,5) -ne 'B800000080' -or
        [Convert]::ToHexString($image,$lea,4) -ne '488D0400') { throw 'Unexpected initializer' }
    # Zero-extend UINT32_MAX for a single read, then restore the 4 GiB
    # budget and RAX via LEA without changing the flags or instruction lengths.
    [Convert]::FromHexString('B8FFFFFFFF').CopyTo($image,$start)
    [Convert]::FromHexString('488D4001').CopyTo($image,$lea)
}
if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($image)) -ne $v3) {
    throw 'Unexpected output digest'
}
if (Test-Path (Join-Path $root 'v3')) { throw 'Choose a clean V3 experiment directory' }
New-Item -ItemType Directory -Path $output | Out-Null
foreach ($file in Get-ChildItem -LiteralPath $source -File -Filter '*.dll') {
    if ($file.Name -eq $name) { continue }
    $dest = Join-Path $output $file.Name
    [IO.File]::Copy($file.FullName,$dest,$false)
    if ((Get-FileHash $dest).Hash -ne (Get-FileHash $file.FullName).Hash) { throw $file.Name }
}
$target = Join-Path $output $name
$stream = [IO.File]::Open($target,[IO.FileMode]::CreateNew)
try { $stream.Write($image,0,$image.Length) } finally { $stream.Dispose() }
if ((Get-FileHash $target).Hash -ne $v3) { throw 'V3 disk image mismatch' }
