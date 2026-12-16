# ARC Raiders Streamer.bot

Matrixite's unofficial ARC Raiders streaming integrations for Streamer.bot, OBS Studio, Stream Deck and ARC Tracker.

## Recovered source

| File | Purpose |
| --- | --- |
| `StreamerBot/ARC_Tracker_MCP_OBS_V3_1.cs` | V3.1 Raider progression, XP, sync-time validation, OBS events and Twitch title updates; duplicate refresh and API concurrency guards. |
| `StreamerBot/ARC_Tracker_MCP_Twitch.cs` | MCP-based Raider level and Twitch title updater. |
| `StreamerBot/ARC_Weapon_Tracker.cs` | Retrieves synced inventory/loadout and sends it to OBS. |
| `StreamerBot/ARC_Tracker_Profile.cs` | Earlier ARC Tracker profile integration. |
| `StreamerBot/ARC_Tracker_Profile_Fixed.cs` | Revised profile integration. |
| `OBS-Overlays/ARC_Raider_Overlay_V2.html` | Raider level, XP progress, sync age and animated level-up alert with embedded chime. |
| `OBS-Overlays/ARC_Weapon_Overlay_V2.html` | Two weapon display slots and last synced loadout age. |
| `Browser-Extension/ARC_Tracker_Sync_Bridge_V1_1.user.js` | Violentmonkey bridge for the Stream Deck sync button. |
| [`Stream-Deck/`](Stream-Deck/) | ARC Tracker Sync V3.1 plugin source and setup notes for Windows. |

## Setup notes

1. Import the desired C# source as a separate Streamer.bot Execute C# Code action; each script defines its own `CPHInline` class. Use your own ARC Tracker credentials locally. For the MCP Twitch action, adjust the minimum expected level to match your account before testing. The earlier profile scripts are retained as historical versions, not additional required actions. Use the V3.1 OBS action to feed the progression overlay; avoid running the older Twitch title action alongside it if both update the title. The V3.1 shared API gate requires compatible actions to use the same mutex name.
2. Add the HTML files as OBS Browser Sources. They receive custom browser events rather than querying ARC Tracker directly. The progression overlay listens for `matrixiteArcProgress` and `matrixiteArcTestLevelUp`; the weapon overlay listens for `matrixiteArcWeapons`. Preview the progression overlay with `?preview=1` and the weapon overlay with `?demo=1`. Double-click the progression header in OBS Interact to test the level-up alert.
3. Install the bridge locally in Violentmonkey. Replace its token placeholder with the token matching your own local Stream Deck bridge service. The userscript alone is not a complete Stream Deck integration.

4. See the [Stream Deck setup notes](Stream-Deck/README.md) or [download the V3.1 ZIP](Stream-Deck/Matrixite_Stream_Deck_V3_1_GitHub_Review.zip). Configure the bridge token locally. The 60-second Streamer.bot timer refreshes the overlays from the last available data; it does not sync the game.

## Still to import

- Original packages and any other supporting files not yet recovered.

## Known limitations

The weapon overlay displays the order of the returned weapons array, not independently verified equipment slot IDs. Weapon position changes or moving weapons to the backpack may not be reflected correctly. Data is last synced, not live. The recovered source has not been retested end to end after import.

## Security

Keep ARC Tracker API credentials and personal configuration out of Git. The userscript's embedded bridge token was replaced by a placeholder before import. Logs and duplicate downloaded copies are excluded. This is an unofficial community project, not affiliated with Embark Studios or ARC Tracker.
