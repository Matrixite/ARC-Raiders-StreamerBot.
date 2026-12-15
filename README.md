# ARC Raiders Streamer.bot

Matrixite's unofficial ARC Raiders streaming integrations for Streamer.bot, OBS Studio, Stream Deck and ARC Tracker.

## Recovered source

- `OBS-Overlays/ARC_Raider_Overlay_V2.html`: raider level, XP progress, sync age and animated level-up alert with embedded chime. Preview with `?preview=1`; double-click the header to test the level-up alert.
- `OBS-Overlays/ARC_Weapon_Overlay_V2.html`: two weapon slots and last synced loadout age. Preview with `?demo=1`.

Add the HTML files as OBS Browser Sources. These overlays receive custom browser events from the Streamer.bot integration; they do not query ARC Tracker themselves. The progression overlay listens for `matrixiteArcProgress` and `matrixiteArcTestLevelUp`; the weapon overlay listens for `matrixiteArcWeapons`.

## Still to import

- Streamer.bot C# actions (including `ARC_Tracker_MCP_OBS.cs`, Twitch title updater and weapon data action).
- Stream Deck ARC Tracker sync plugin, including countdown and 60-second timer configuration.
- `ARC_Tracker_Sync_Bridge.user.js` for Violentmonkey.
- Original packages and any other supporting files.

## Known limitations

The weapon overlay displays the order of the returned weapons array, not independently verified equipment slot IDs. Weapon position changes or moving weapons to the backpack may not be reflected correctly. Data is last synced, not live. Full end-to-end testing requires the missing integrations.

## Security

Keep ARC Tracker API credentials and personal configuration out of Git. This is an unofficial community project, not affiliated with Embark Studios or ARC Tracker.
