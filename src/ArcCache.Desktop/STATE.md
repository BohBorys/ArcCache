# ArcCache dashboard

GameState owns the selected game state. The dashboard reads the file size
and identifies the loaded driver by module path and on-disk hash.

| State | Display | Primary action |
| --- | --- | --- |
| No configured game | No measurements | Open ArcCache |
| Game closed | Size and configured limit | Open ArcCache |
| Game running | Session growth, rate and loaded copy | Open ArcCache |
| Unknown file | Hide cache actions | Open ArcCache |
| Driver changed | Hide restore and preparation | Open ArcCache |
| Busy | Operation and wait reason | Wait for completion |

Notify once when crossing 90%. Compare two PresentMon reports.
The 3 GiB option requires a driver copy test. Offline compute preparation
requires a verified V3 copy for Path of Exile 2.
