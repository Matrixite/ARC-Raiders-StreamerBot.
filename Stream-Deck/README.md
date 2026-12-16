# Stream Deck: ARC Tracker Sync V3.1

This is the Windows Stream Deck 7.1+ plugin source. It works alongside the
repository's existing Violentmonkey bridge and Streamer.bot actions. It
does not replace either C# action or change the Twitch title template.

Before installing locally, generate a new random token for your own setup
and set it in both the plugin's plugin.js and your local copy of the bridge.
Do not commit either configured file. The plugin refuses bridge authentication
while its placeholder is unchanged. Keep the bridge and Streamer.bot HTTP
server on loopback; do not expose either service to the network.

Open your signed-in ARC Tracker stash tab before testing the Sync Now button.
Sync Now requests a site sync and shows the site's cooldown. Refresh Overlays
requests the Streamer.bot actions without syncing the site. The 60-second
Streamer.bot timer reads the latest available data; it does not sync the game.

Suggested test: confirm a manual site sync moves the source timestamp, then
check what the Stream Deck button does and separately verify the OBS refresh.
The original V3.1 worked on Matrixite's setup; this public-source candidate
needs its own installed test after local token configuration.
