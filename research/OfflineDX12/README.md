# PoE 2 offline DX12 experiment

This local research tool reads a snapshot of the existing Shaders\data.mdb database.
It does not unpack Bundles2, run the game, dispatch shaders, or import anything into
the game's cache. It uses the local DriverProbe source and the isolated V3 test
driver on the A530M. Keep snapshot, driver files and output blobs local.

## Reproduce with the prepared fixture

Run from D:\ArcCache in PowerShell 7 with PoE 2 closed. The build needs the
portable LLVM-MinGW directory under bin\Stress9261. The prepared fixture in
bin\OfflineDX12 includes snapshot.mdb and OfflineDX12.exe.local. Run in the
isolated environment used to prepare the fixture. The write pass replaces only
the probe's own PSO files in probe-pso. Use the same snapshot and driver for both
passes. Rebuild after moving the lab because the cache output path is compiled in.

    .\research\OfflineDX12\Build.ps1
    Set-Location .\bin\OfflineDX12
    .\OfflineDX12.exe
    foreach ($mode in 'write','reload') {
        .\OfflineDX12.exe igd12um64xeh.dll 'Intel(R) Arc(TM) A530M Graphics' size $mode none
        if ($LASTEXITCODE) { throw "Failed $mode" }
    }

## Results on 32.0.101.9261

The scanner found 5875 pixel, 5647 vertex and 15 compute containers passing
its structure checks. Five other signatures were skipped. Only compute shaders
were submitted. The test inferred descriptor tables from PSV0, so the original
root signatures may differ. Both processes returned success for 15/15 PSOs.
GetCachedBlob produced 15 files totalling 2,949,796 bytes. A fresh process
passed them back to CreateComputePipelineState via CachedPSO.

CacheWriteCalls was zero. The private blobs do not establish a hit in the
Intel disk cache or PoE 2. The graphics stages still need verified stage pairs,
root signatures, render targets and fixed-function state. Do not guess pairs
or treat a successful compute test as a measurement of game performance.

## Driver cache experiment

Build.ps1 -CacheFixture takes a 64-character hexadecimal file name from a
previously verified game association. This mode builds in bin\PoE-Cache-Test
and requires a private ShaderCache copy, snapshot.mdb and OfflineDX12.exe.local.
It never supplies a D3D12 cached blob. Run the same workload twice with the
absolute path of the isolated file as the last argument, first write then reload.
Keep the original in backup. The executable itself does not publish results.

On the refreshed snapshot, 15 compute PSOs succeeded in both runs. The driver
read 1,500,677,525 bytes, made 30 writes and grew the copy by 1,203,070 bytes.
The next process read all 1,501,880,595 bytes with zero writes. Sum of measured
creation times (including inferred root signatures) was 8,501,507 us then
5,606 us. The original prefix SHA-256 was unchanged. Use CacheCompletedReadBytes,
not the aggregate that includes pending requests. The lab's repeat hit does
not demonstrate that the game uses the same descriptors or gains FPS.
