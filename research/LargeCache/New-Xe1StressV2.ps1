# PowerShell 7. Offline experiment only. Input must be the verified v1 test copy.
param([Parameter(Mandatory)][string]$V1Copy)
$ErrorActionPreference = 'Stop'
$out = Join-Path $PSScriptRoot '../../bin/Stress9261/v2/Xe1Stress.exe.local/igd12um64xeh.dll'
$bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $V1Copy).Path)
function Get-ImageDigest {
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
}
if ((Get-ImageDigest) -ne '85C20323B802F94CD7421F8FD2FBA2FD626A376B7D6276B4EEF7BBA0C014CD3A') {
    throw 'Expected the Xe1 9261 v1 copy.'
}
# Each inlined settings object uses RBP-relative stores at +8 and +16.
# EAX zero-extends to 2 GiB. LEA doubles it, preserving flags and final RAX.
foreach ($offset in 0x16C61F,0x27B5AB,0x4FCB24) {
    $start = $offset - 18
    $budget = $bytes[$offset-5].ToString('X2')
    $limit = $bytes[$offset-1].ToString('X2')
    $expected = "48B80000000001000000488945${budget}48C745${limit}00000020"
    if ([Convert]::ToHexString($bytes,$start,22) -ne $expected) { throw 'Unexpected constructor' }
    $code = "B800000080488945${limit}488D0400488945${budget}9090909090"
    [Convert]::FromHexString($code).CopyTo($bytes,$start)
}
if ((Get-ImageDigest) -ne '59A111738AD3E87E798C650BB3B4AC525112447C9CFAEADD9AD08F9F25BAD155') {
    throw 'Unexpected v2 output'
}
$stream = [IO.File]::Open($out,[IO.FileMode]::CreateNew)
try { $stream.Write($bytes,0,$bytes.Length) } finally { $stream.Dispose() }
if ((Get-FileHash -LiteralPath $out).Hash -ne (Get-ImageDigest)) { throw 'Copy verification failed' }
