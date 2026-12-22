# Interface language

| State | Settings selection | Interface text |
| --- | --- | --- |
| First launch, regardless of Windows locale | English | English |
| Saved selection matches an installed pack | Saved language | Selected pack |
| Language changed | New choice and restart reminder | Current language until restart |
| Missing key or unavailable saved pack | Selected pack if available | English fallback |
| Save failed | Previous selection and error | Unchanged |

The app discovers JSON files in the Languages folder beside the executable.
The filename identifies the pack. Name is the label in Settings and Culture
controls number and time formatting. Strings maps stable keys to messages.
Only the English pack has Fallback enabled. It is also the first-run language.
To add a language, copy a pack, change its name and culture, set Fallback to
false and translate the values. Preserve format placeholders. Restart the app
to discover the new file. Action IDs, game names, paths and worker commands
are independent of display text.
