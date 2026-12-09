# Steambirds Alliance Revive 0.15.0

**Status: not released.** Changes for 0.15.0 go here until the release.

Base: 0.14.0 (08/12/2026). Client **201219.1413**. Steambirds Quieter **1.34.0**.

## SteambirdsGameFiles

- **First run on a PC that never ran the game no longer stops at the language picker and the EULA.** The export opens the game with
  `-locale en-US -skipInitMenu` (no language screen), and the server the tool starts is given `STEAMBIRDS_ACCEPT_LEGAL=1`, so it signs
  the EULA and the privacy policy for the pilot at login, before the welcome (new `Server\LegalNotices.cs`, the same record the client's own
  acceptance makes; map test mode uses it too). Until now the pictures were not drawn until someone clicked through both screens. A server
  that was already answering (the launcher's) is used as it is and does not sign.
