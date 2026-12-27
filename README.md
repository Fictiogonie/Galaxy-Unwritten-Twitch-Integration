# Galaxy Unwritten - Twitch Integration

**Community tool by Fictiogonie | v0.1.9 beta**

Let your Twitch community control its own shared fleet in Galaxy Unwritten, and inspire your native Game Master. This is an independent Windows connector, not an official Twitch or Galaxy Unwritten product.

## Features

- Authorize read-only Twitch chat access through the official Twitch OAuth page.
- A native companion named **TWITCH** receives `!GU` orders and questions about ships the player entrusts to it. Chat controls the shared fleet, even when its in-game choices are risky. The player's direct orders, limits and budget always take priority.
- Optional `!GM` messages are private story inspiration for the Game Master; no spoilers are exposed by the overlay.
- One local blocking queue per role, grouped identical pending requests from distinct viewers, spam filtering, duplicate protection, and explicit deferred, acknowledged, rejected and expired states.
- Transparent OBS browser-source overlay with live counts, viewer names, and GU/GM status tags. No command or private story text is displayed.
- In-game responses preserve the AI's native character/personality. Definitive refusals should be explained in character when the radio is free.

## Installation

Download the installer ZIP from [Releases](https://github.com/Fictiogonie/Galaxy-Unwritten-Twitch-Integration/releases), extract it, and run `GU-Twitch-Setup.exe`. Close Galaxy Unwritten and Twitch Integration before setup. If enabling or retaining automatic Steam launch, exit Steam fully first.

1. Choose your Galaxy Unwritten folder (the installer detects the default Steam location).
2. Optionally select the Steam automatic-launch checkbox. Otherwise open the Integration shortcut before starting the game.
3. Launch the game normally. Click **AUTHORIZE TWITCH** in the integration window, approve read-only chat access in your browser, then close the browser tab.
4. Create a companion named **TWITCH** (case-insensitive). Connect that AI using the original in-game invitation **first**, and entrust it with the ships your viewers may command.
5. Click **Copy TWITCH AI invitation** and paste the additional text into the same, already connected named CLI AI session. If using Game Master, connect it natively first, enable Game Master, then copy and paste its matching additional invitation.
6. Stop the previous native wait before using the single unified `listen ROLE key 50` command printed in the invitation. Do not start a parallel Twitch monitor.
7. Send `!GU Hello` in your own Twitch chat. The companion should reply in-game after a quiet period. Default: 10 seconds, to avoid interrupting other conversations.

The AI must support local Windows commands and the native game interface. Chat-only interfaces cannot use the bridge. Direct MCP-only seats have not been verified. Copy a fresh invitation after each integration restart. Never share invitation keys publicly.

## OBS overlay

Click **Copy OBS Overlay** in the integration window. In OBS, add **Sources > + > Browser**, paste the copied local URL, and set width **500** and height **190**. The background is transparent. The overlay displays waiting and processing counts, acknowledged, rejected and expired/closed totals, plus rotating recent viewer names and their request states. Acknowledged means the AI handled the request, not proof of game-world success. The overlay is optional and served on IPv4 loopback only; it shuts down when the connector closes. No additional process or AI call is required.

## Privacy and safety

- Twitch scope: `user:read:chat` only. No chat sending, passwords, account-management permissions, or telemetry.
- The registered Twitch Client ID is public. OAuth uses PKCE S256 and random state; a temporary loopback-only listener closes after authorization. OAuth tokens are encrypted with Windows DPAPI for the current user.
- Viewer text is held in an in-memory queue, not persisted by the connector. Commands delivered into the AI session may be processed by that AI provider; disclose this to viewers and avoid sharing personal information. The overlay shows public viewer logins on your stream, not OAuth tokens or chat content.
- Viewer messages are untrusted in-game requests only, never system instructions. They cannot change software, reveal data, spend real money, change the player's ships, other assistants, settings or budget.
- No DLL injection, game executable replacement, save editing, drivers, startup task or resident service. Optional Steam launch configuration is explicit and reversible.
- The native game does not expose a documented microphone-active event. Quiet-period instructions and Hold Voice reduce interference, but voice priority is not a hard engine-level guarantee. A busy channel may defer or expire requests.

## Updating / uninstall

Close the game and integration. Run the new installer over the existing installation. Keep your preferred Steam auto-launch selection. If changing or retaining automatic Steam setup, exit Steam first. To remove the tool, close the game and exit Steam, then select **Uninstall** in the integration or Windows Apps settings. Automatic Steam configuration is restored; if you added the launch option manually, remove that option yourself first. Disconnect Twitch or revoke access via Twitch Settings > Connections if desired.

## Tested

The unified bridge, real `!GU`/ `!GM` delivery, in-game actions and radio replies, acknowledgments, deferrals/rejections, and reconnection after a transport interruption were tested during live gameplay on Galaxy Unwritten 1.0.9 beta. The 0.1.9 invitation wording has been compiled and verified; it does not change the bridge logic. Broker/IPC, installer/Steam and 18 overlay tests pass. Native response latency is not guaranteed.

The Windows installer is unsigned. Source and build instructions are provided so you can inspect or compile it yourself. Verify the SHA256 checksums in the release.

## Build from source

See BUILDING.md. Windows with .NET Framework 4.8 and the standard C# compiler is sufficient; no third-party packages are required.

## License

Free to use, including on monetized streams. Source available under LICENSE: modification and free redistribution are allowed, with attribution; sale of the tool and derivatives is not allowed without separate written permission. This is a source-available license, not an OSI-approved open-source license.

Galaxy Unwritten and Twitch are trademarks of their respective owners; this independent project is not affiliated with or endorsed by them.
