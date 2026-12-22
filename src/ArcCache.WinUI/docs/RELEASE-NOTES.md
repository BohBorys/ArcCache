# Unreleased

- Experimental 2, 3 and 4 GiB copies for the exact Xe1 driver 32.0.101.9261. Each needs its own passing test. SCSKiller preparation doesn't support the 3 GiB copy.
- Shader cache card: fill level, growth and a warning at 90%, plus verified cache backups and restore. A backup can only be restored under the driver that made it.
- English and Ukrainian interface. Engine and library-scan messages are not translated yet.

# Unified library preview

The Windows x64 download runs as `ArcCache.exe`. It contains the reviewed graphics-test and large-cache features previously shipped in two editions. Source and development instructions are in the repository root. Extract the full ZIP; no Python, terminal commands or SDK are required to run it.

## Included

- Combined local game library with launcher filtering and manual AMD64 executable selection.
- Store-scoped profiles and receipts; legacy Steam names preserved.
- First-run introduction, a single setup guide, visible size buttons and driver-update monitoring.
- Reviewed 8/16 GiB Xe2 options with explicit experimental/RAM confirmation; separate graphics tests and default/1 GiB game trials remain available where eligible.
- Local diagnostics, recovery and an external read-only overlay. SCSKiller integration remains Steam-only.

See [launcher coverage](../../../docs/GAME-LIBRARIES.md), [driver coverage](../../../docs/INTEL-GRAPHICS-COVERAGE.md) and [test evidence](../../../docs/TESTING.md). A discovered title is not automatically game-compatible. 8/16 GiB remain limited to the reviewed Xe2 image; Xe1/Xe3 larger patches and real large-cache capacity are unverified. Windows driver files and integrity enforcement are unchanged.
