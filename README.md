# NexusFriendList

**Native friend-list enhancements for FINAL FANTASY XIV, built for the NexusFFXIV plugin family.**

[![Build](https://github.com/NexusFFXIV/NexusFriendList/actions/workflows/release.yml/badge.svg)](https://github.com/NexusFFXIV/NexusFriendList/actions/workflows/release.yml)
[![CodeQL](https://github.com/NexusFFXIV/NexusFriendList/actions/workflows/codeql.yml/badge.svg)](https://github.com/NexusFFXIV/NexusFriendList/actions/workflows/codeql.yml)
[![Dalamud API](https://img.shields.io/badge/Dalamud_API-15-9D5BFF)](https://github.com/goatcorp/Dalamud)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![License: AGPL v3](https://img.shields.io/badge/License-AGPL_v3-blue.svg)](https://www.gnu.org/licenses/agpl-3.0)

## Overview

NexusFriendList improves the native FFXIV friend list instead of replacing it with a second social window. The project is local-first and does not require an external server.

The first release establishes the native addon lifecycle integration. Follow-up PRs add the friend data model, favorites, local groups, configurable sorting, quick actions and status indicators in small reviewable increments.

## Planned status indicators

The plugin distinguishes information the game exposes locally from information it does not expose reliably:

- mutual friendship and pending friend-list states are derived from the native friend-list data;
- account and character blocks on the local client are shown separately;
- a remote character removal or remote block is never presented as certain unless the game data can prove it;
- diagnostic logging is available for validating transitions with two test characters.

## Install

Add the NexusFFXIV custom repository in Dalamud:

```text
https://raw.githubusercontent.com/NexusFFXIV/DalamudRepo/main/pluginmaster.json
```

Then install **NexusFriendList** from `/xlplugins`.

## Build from source

```powershell
git clone https://github.com/NexusFFXIV/NexusFriendList.git
cd NexusFriendList
dotnet build NexusFriendList.sln -c Debug -p:Platform=x64
```

The build requires the Dalamud SDK/API 15 and the .NET 10 SDK. The development assembly version is intentionally `0.0.0.0`; release versions come from annotated Git tags.

## Architecture

- `Plugin.cs` is the Dalamud entry point and lifecycle registration.
- Native friend-list access is isolated behind services that will be added in follow-up PRs.
- Local preferences are persisted in the Dalamud plugin configuration directory.
- No shared server, account database or remote telemetry is required.

## Contributing

Please open a PR against `main`. Every PR should explain the affected native addon/API surface and include a build or in-game verification note. See [CONTRIBUTING.md](CONTRIBUTING.md) and [RELEASING.md](RELEASING.md).

## License

[AGPL-3.0-only](LICENSE).
