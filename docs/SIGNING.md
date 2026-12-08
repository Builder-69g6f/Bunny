# Signing and publication

The MIT license is included. Copyright 2026 Builder-69g6f.

Local setup builds are unsigned. SignPath Foundation has not approved Bunny, so no trusted publisher is claimed. Windows can show Unknown publisher or SmartScreen warnings. Capture exclusion and signing do not guarantee compatibility with every Windows policy.

Before a public signed release:

1. Publish the reviewed source and apply to SignPath Foundation under its current open-source conditions.
2. After approval, configure the Foundation's approved CI integration and artifact-signing policy. Keep signing tokens in protected GitHub environments, never source.
3. Sign Bunny's application binaries before installer compilation. Then sign the final installer and timestamp it.
4. Verify both signatures with Windows Authenticode. Generate the installer checksum only after signing.
5. The owner reviews and publishes a stable GitHub release tagged `vMAJOR.MINOR.PATCH`, attaching `Bunny-Setup-MAJOR.MINOR.PATCH-win-x64.exe`, its SHA-256 file, and release notes. GitHub must expose a matching `sha256:` asset digest for Bunny's updater.

The updater currently validates HTTPS release origin, an allowlist of GitHub asset redirects, declared size and the GitHub SHA-256 asset digest. It does not substitute a hash for publisher trust and does not enforce a SignPath certificate that has not yet been issued. Add publisher enforcement after the approved signing identity is known, before treating signed updates as publisher-pinned.

The included workflow builds and uploads CI artifacts only. It never creates a GitHub release. No repository settings, signing application, commits or pushes have been made by the local build.

References: https://signpath.org/terms, https://docs.github.com/en/rest/releases/releases, https://jrsoftware.org/inno-setup/downloads
