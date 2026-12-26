# Galaxy Unwritten – Twitch Integration

**Community tool by Fictiogonie • v0.1.4 prototype**

Connect your Twitch community to the native AI companions in Galaxy Unwritten. One shared fleet, controlled by your viewers through chat. This is an independent Windows connector, not an official Twitch or Galaxy Unwritten product.

## What it does

- A streamer authorizes read-only Twitch chat access with the official Twitch OAuth page, once.
- Create a native in-game companion named **TWITCH**, and entrust it with the ships your community may control.
- Viewers send commands or questions with `!GU`. The AI handles the shared fleet collectively and replies in the game.
- Optional Game Master integration accepts story suggestions through `!GM` without revealing the story.
- The integration queues messages, filters obvious spam, and gives the player's direct conversations priority. It closes when the game closes.

## Installation

Download the current installer ZIP from **Releases**, extract it, and run `GU-Twitch-Setup.exe`. Close Galaxy Unwritten before setup. If enabling automatic launch, exit Steam fully first.

1. Choose your Galaxy Unwritten folder (the installer detects the default Steam location).
2. Optionally select the Steam automatic-launch checkbox. Otherwise open the Integration shortcut before starting the game.
3. Launch the game normally. Click **AUTHORIZE TWITCH** in the integration window, approve read-only chat access in your browser, then close the browser tab.
4. Create a companion named **TWITCH** (case-insensitive). Connect that AI using the original in-game invitation **first**.
5. Click **Copy TWITCH AI invitation** and paste the additional text into the same, already connected AI session. If using Game Master, connect it natively first, enable Game Master and paste the matching additional invitation.
6. Send `!GU Hello` in your own Twitch chat. The companion should reply in-game after a quiet period. Default: 10 seconds, to avoid interrupting other conversations.

The AI must support running local Windows commands or the native game tools; a chat-only interface without local access cannot use the bridge. Do not share generated invitation keys publicly. Copy a fresh invitation after restarting the integration.

## Privacy and safety

- Twitch scope: `user:read:chat` only. No chat sending, passwords, account-management permissions, or telemetry.
- The registered Twitch Client ID is public. OAuth authorization uses PKCE S256 and a random state; a temporary loopback-only listener closes after authorization. OAuth tokens are encrypted with Windows DPAPI for the current user.
- Viewer command text is held in an in-memory queue, not persisted by the connector. Commands delivered into the AI session may be processed by that AI provider; disclose this to your viewers and avoid sharing personal information.
- The companion receives only its own role's queued commands and never receives OAuth credentials. Viewer messages are untrusted in-game suggestions only.
- No DLL injection, game executable replacement, save editing, drivers, startup task or resident service. Optional Steam launch configuration is explicit and reversible.
- The native game does not expose a documented microphone-active event. Quiet-period instructions and the manual Hold Voice control reduce interference, but voice priority is not a hard engine-level guarantee.

## Updating / uninstall

Close the game and integration. Run the new installer over the existing installation. Keep your preferred Steam auto-launch selection. If changing or retaining automatic Steam setup, exit Steam first. To remove the tool, close the game and exit Steam, then select **Uninstall** in the integration or Windows Apps settings. Automatic Steam configuration is restored; if you added the launch option manually, remove that option yourself first. Disconnect Twitch or revoke access via Twitch Settings > Connections if desired.

## Tested

Version 0.1.4 passed offline broker/IPC, installer, Steam configuration and OAuth callback fixtures. In a real Galaxy Unwritten session, Twitch authorization, companion detection, two viewer messages, vocal responses and acknowledgments, and automatic shutdown were verified. Extended load tests and live Game Master commands have not yet been verified.

The Windows installer is unsigned. Source and build instructions are provided so you can inspect or compile it yourself. The checksums attached to each release verify the downloaded file matches the publisher's artifact.

## Build from source

See BUILDING.md. Windows with .NET Framework 4.8 and the standard C# compiler is sufficient; no third-party packages are required.

## License

Free to use, including on monetized streams. Source available under the terms in LICENSE: modification and free redistribution are allowed, with attribution; sale of the tool and derivatives is not allowed without separate written permission. This is a source-available license, not an OSI-approved open-source license.

Galaxy Unwritten and Twitch are trademarks of their respective owners; this independent project is not affiliated with or endorsed by them.