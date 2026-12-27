# Changelog

## 0.1.9 - live-tested beta

- Added a unified local blocking listener for native game events and Twitch suggestions; avoids continuous chat polling and preserves native event handling.
- Grouped identical pending requests from different viewers without an added batching delay, preserving individual IDs and authors.
- Added the in-window event queue with status labels, authenticated lease acknowledgments, deferred, rejected and expired requests.
- Added an optional transparent OBS browser-source overlay with request counts, recent viewer names and GU/GM status tags. Shows no command text, credentials or private story content.
- Updated the copied TWITCH invitation: the community can give feasible orders to its entrusted fleet, including risky in-game orders; direct player authority remains paramount. Definitive refusals should be explained in character when voice is available.
- Both copied invitations now explicitly preserve the AI's established native personality and natural responses. No change to native automatic acknowledgments.
- Live gameplay verified real GU/GM delivery, in-game actions, radio replies and reconnection after a transport interruption.
- Offline CLI, installer/Steam and 18 overlay tests pass.

## 0.1.4 - first public prototype

- Embedded registered public Twitch Client ID; one-click browser authorization with PKCE S256.
- Twitch EventSub chat receiver, read-only access and DPAPI token storage.
- Companion detection, separate TWITCH and optional Game Master queues and invitation helpers.
- Configurable prefixes, quiet period, spam filtering, deduplication, pause, hold and clear.
- Optional reversible Steam auto-launch; clean installer and uninstaller.
- Real-world smoke test passed: authorization, companion detection, two viewer messages, in-game vocal replies, acknowledgment, automatic shutdown.
