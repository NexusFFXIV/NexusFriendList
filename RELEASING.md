# Releasing NexusFriendList

NexusFriendList uses tag-driven Dalamud releases. A release publishes a ZIP and the Dalamud manifest as GitHub Release assets; `NexusFFXIV/DalamudRepo` consumes them automatically.

## Versioning

- Stable: `vMAJOR.MINOR.PATCH`
- Testing: `vMAJOR.MINOR.PATCH-rc.N`
- Development builds keep `<Version>0.0.0.0</Version>`.
- The release workflow derives `Version`, `AssemblyVersion` and `FileVersion` from the tag and verifies the manifest against the assembly in the ZIP.

## Release flow

1. Merge the feature PRs into `main`.
2. Verify the build and the relevant in-game smoke tests.
3. Create and push an annotated tag:

   ```powershell
   git tag -a v0.1.0 -m "v0.1.0 — initial NexusFriendList release"
   git push origin v0.1.0
   ```

4. The `Release` workflow builds on Linux, installs the Dalamud SDK, packages `NexusFriendList`, verifies the tag/manifest/assembly versions and creates the GitHub Release.
5. The workflow sends a `plugin-release` repository dispatch to `NexusFFXIV/DalamudRepo` with `plugin=NexusFriendList`.
6. Confirm that the generated NexusFFXIV manifest contains the stable or testing pointer as expected.

## Testing releases

Use `vX.Y.Z-rc.N` for builds that should only be visible to players who enable Dalamud testing builds. Do not call a status indicator stable until the two-character friend-list test matrix has passed.

## Player installation

Players install the plugin through:

```text
https://raw.githubusercontent.com/NexusFFXIV/DalamudRepo/main/pluginmaster.json
```
