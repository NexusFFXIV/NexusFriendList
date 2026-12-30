# Contributing to NexusFriendList

NexusFriendList is a local-first Dalamud plugin that augments the native FFXIV friend list. Changes should remain small, reviewable and tied to a documented native API or addon-lifecycle behaviour.

## Pull requests

- Use a short-lived branch based on `main`.
- Keep PR titles, descriptions and commit messages in English.
- Explain which native addon, service or client struct is affected.
- Include the build command and, for runtime changes, an in-game smoke-test note.
- Do not commit generated release artifacts or generated DalamudRepo files.

## Build

Install the Dalamud development hook for API 15, then run:

```powershell
dotnet build NexusFriendList.sln -c Debug -p:Platform=x64
```

The output is `NexusFriendList.Plugin/bin/x64/Debug/NexusFriendList.dll`.

## Architecture rules

- Integrate with the native Friend List; do not create a replacement social window.
- Keep native memory access in a small service boundary and document every struct/offset assumption.
- Persist only local preferences and derived observations in the Dalamud config directory.
- Do not add a remote service, account database or telemetry requirement.
- Never display a remote friendship/block state as certain when the game does not expose a reliable flag.

## Status validation

Friend-request and friendship indicators must be tested with two characters. A diagnostic mode should record the observed native flags so a status transition can be reproduced before it is promoted to a user-facing claim.

## Licensing

Contributions are accepted under [AGPL-3.0-only](LICENSE).
