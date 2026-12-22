# Cache monitoring

| State | Display | Action |
| --- | --- | --- |
| Home | Intel cache total, RAM usage and change since the first reading | Refresh |
| Missing game or invalid setup | Hide the card | None |
| Unavailable cache file | Explain why readings are unavailable | None |
| Linked file | Size, percentage, growth, rate and history | None |
| At least 90% full | Show a warning | None |
| Verified driver copy | Identify the version by file hash | None |

Changing the game, file, limit or running state resets the baseline.

## Cache backups

| State | Display | Action |
| --- | --- | --- |
| No linked file, or no driver hash in the setup record | Hide the backup row | None |
| Game running | One line asking to close the game | None |
| Game closed, no backup | No cache backup yet | Back up cache |
| Game closed, backup exists | Date of the latest backup | Back up cache, Restore latest backup |

Restore saves the current file first and checks SHA-256 before replacing it.
