# Build the research workload using the project's private-driver probe.
param([string]$CacheFixture,[string]$DesktopFolder)
$ErrorActionPreference='Stop'
$repo=(Resolve-Path "$PSScriptRoot\..\..").Path
$lab=Join-Path $repo 'bin\OfflineDX12'
if($DesktopFolder){$lab=$DesktopFolder}
if ($CacheFixture) {
    if ($CacheFixture -notmatch '^[0-9a-fA-F]{64}$') { throw 'Expected a local Intel cache file name' }
    $lab=Join-Path $repo 'bin\PoE-Cache-Test'
    if (!(Test-Path -LiteralPath "$lab\ShaderCache\$CacheFixture" -PathType Leaf)) { throw 'Missing isolated copy' }
}
$compiler=(Get-Item "$repo\bin\Stress9261\llvm-mingw-*\bin\clang++.exe").FullName
New-Item -ItemType Directory -Force "$lab\ShaderCache" | Out-Null
New-Item -ItemType Directory -Force "$lab\probe-pso" | Out-Null
$src=Get-Content "$repo\src\ArcCache.Probe\DriverProbe.cpp" -Raw
$start=$src.IndexOf('int Run(int argc')
$body=$src.IndexOf('ComPtr<ID3DBlob> error, rootData;', $start)
$end=$src.IndexOf('// The probe patches', $body)
$redirect=@'
static std::wstring localPath(LPCWSTR path) {
    if(!path || !IsCachePath(NormalizePath(path))) return path?path:L"";
    std::wstring s(path);
    auto leaf=s.substr(s.find_last_of(L"\\/")+1);
    if(leaf.size()!=64 || leaf.find_first_not_of(L"0123456789abcdefABCDEF")!=std::wstring::npos) return L"";
    return L"LOCAL_CACHE\\"+leaf;
}
'@
$redirect=$redirect.Replace('LOCAL_CACHE',"$lab\ShaderCache".Replace('\','\\'))
if ($CacheFixture) {
    $redirect=$redirect.Replace('"+leaf;', $CacheFixture+'";')
}
$src=$src.Substring(0,$start)+(Get-Content "$PSScriptRoot\ComputeProbe.inc" -Raw)+[Environment]::NewLine+$src.Substring($start,$body-$start)+@'
        int result=probe(device.Get(),reloadRun);
        device.Reset();
        adapter.Reset();
        factory.Reset();
        Sleep(2000);
        PrintFileObservation();
        return result;
    }
    return 10;
}
'@+[Environment]::NewLine+$src.Substring($end)
$src=$src.Replace('HANDLE WINAPI HookCreateFileW',$redirect+[Environment]::NewLine+'HANDLE WINAPI HookCreateFileW')
$src=$src.Replace('HANDLE h = realCreateFileW(', 'auto dest=localPath(path); if(path)path=dest.c_str(); HANDLE h = realCreateFileW(')
$src=$src.Replace('HANDLE h = realCreateFile2(', 'auto dest=localPath(path); if(path)path=dest.c_str(); HANDLE h = realCreateFile2(')
$src=$src.Replace('LPCREATEFILE2_EXTENDED_PARAMETERS','void*').Replace('int code = Run(argc, argv);','int code = argc==1 ? probe(nullptr) : Run(argc, argv);')
if ($DesktopFolder) {
    $src=$src.Replace('static std::wstring localPath','static std::wstring fixtureLeaf; static std::wstring localPath').Replace('"+leaf;', '"+fixtureLeaf;')
    $src=$src.Replace('targetModule = argv[1];','fixtureLeaf=argv[5]; fixtureLeaf=fixtureLeaf.substr(fixtureLeaf.find_last_of(L"\\/")+1); if(fixtureLeaf.size()!=64 || fixtureLeaf.find_first_not_of(L"0123456789abcdefABCDEF")!=std::wstring::npos)return 11; targetModule = argv[1];')
}
if ($CacheFixture -or $DesktopFolder) {
    $src='#define OFFLINE_DRIVER_ONLY 1'+[Environment]::NewLine+$src
    $src=$src.Replace('LoadAndHookPrivateDriver(reloadRun ? argv[5] : L"")','LoadAndHookPrivateDriver(argv[5])')
}
if(([regex]::Matches($src,'dest=localPath')).Count -ne 2){throw 'Private path routing missing'}
Set-Content "$lab\probe.cpp" $src
Copy-Item "$PSScriptRoot\segment.manifest" $lab -Force
Push-Location $lab
try {
    '1 24 "segment.manifest"' | Set-Content segment.rc -Encoding ascii
    & "$(Split-Path $compiler)\x86_64-w64-mingw32-windres.exe" segment.rc -o segment.o
    if($LASTEXITCODE){throw 'Resource failed'}
} finally {Pop-Location}
& $compiler -std=c++17 -O2 -static -municode "$lab\probe.cpp" "$lab\segment.o" -o "$lab\OfflineDX12.exe" -ld3d12 -ldxgi -ld3dcompiler -lpsapi -ldxguid
if($LASTEXITCODE){throw 'Build failed'}
