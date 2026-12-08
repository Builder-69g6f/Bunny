# Contributing to Bunny

This guide is for building, testing and contributing code. For installation and API-key setup, use the [README](../README.md). Read [architecture and implementation constraints](ARCHITECTURE.md) before changing routing, delivery, storage, shortcuts or installer behavior.

## Development prerequisites

- Windows with x64 support for the WPF app and native checks.
- The .NET 10 SDK matching `global.json` (currently `10.0.404`, with patch roll-forward).
- A code editor of your choice. Visual Studio and VS Code are both suitable.
- Inno Setup for installer builds. It is not needed just to edit and test the source.

Fork the repository on GitHub, clone your fork, and create a branch for your work. Run the commands below from the repository root. Never copy private API keys or recorded sessions into the checkout.

## Build, test and contribute

Restore and build:

```powershell
dotnet restore Bunny.slnx
dotnet build Bunny.slnx -c Release
```

Run the application from source:

```powershell
dotnet run --project src/Bunny.App -c Release
```

The development executable uses the production identity and user profile. It is not an isolated test profile. An already running production instance can receive the launch instead; quit it deliberately before testing the source build. Do not delete your installed profile to test a change. Read the [coexistence constraints](ARCHITECTURE.md#personal-and-production-coexistence) if personal Bunny is also running.

Run the regression harness and native Settings smoke check:

```powershell
dotnet run --project tests/Bunny.Tests -c Release
dotnet run --project tests/Bunny.WindowsChecks -c Release -- --settings-smoke
```

These are executable test harnesses. The native check needs an interactive Windows desktop. Run checks appropriate to your change, and report failures or untested behavior honestly. Normal automated checks do not require uploading private recordings; live-provider tests need your own credentials, consent for the audio and possible API charges.

## Project map

| Location | Purpose |
| --- | --- |
| `src/Bunny.App/App.xaml.cs` | Application entry point and startup. |
| `src/Bunny.App` | WPF Settings, overlay, tray and Windows integration. |
| `src/Bunny.Core` | Contracts, settings and session coordination. |
| `src/Bunny.Infrastructure` | API adapters, routing, storage and pipeline implementation. |
| `tests/Bunny.Tests` | Regression test harness. |
| `tests/Bunny.WindowsChecks` | Native Windows and UI checks. |
| `installer` and `tools` | Installer source, packaging, verification and source export. |

See the [prompt and compatibility inventory](ARCHITECTURE.md#prompts-and-historical-source) before changing embedded resources. The old combined-audio path is retained pending a separate decision. Local planning files belong in the ignored root `local-context/` folder, outside public docs and source exports.

## Preparing a contribution

1. Keep the change focused and preserve existing behavior outside its scope.
2. Add or update meaningful tests when behavior changes; run the relevant checks.
3. Update user documentation if setup or visible behavior changes. Keep [the written FAQ and app FAQ synchronized](#keep-faqs-synchronized) when either changes.
4. Provide detailed release notes with a version number, as described below.
5. Open a pull request explaining the problem, resulting behavior, validation and remaining limitations. Include UI images when they clarify a visual change, using sample data without real keys or recordings.

The maintainer reviews and decides what is merged and officially released. Opening a pull request does not publish a release. Bunny is licensed under [MIT](../LICENSE).

## Keep FAQs synchronized

Every new FAQ must be included in **both** [docs/FAQ.md](FAQ.md) and the **FAQ page in Bunny Settings**, in the same contribution. Apply the same rule to corrections and removals: neither copy should describe outdated behavior.

- Update the written question and answer in `docs/FAQ.md`.
- Update the corresponding app entry in `SettingsWindow.LoadFaq()` in `src/Bunny.App/SettingsWindow.xaml.cs`. Update the FAQ layout in `SettingsWindow.xaml` if a new group is needed.
- Keep the meaning, supported behavior, privacy/cost qualifications and recovery steps consistent. The app may use a shorter answer and the Markdown guide may include links or more detailed steps.
- Keep the README's FAQ links working. Check the app answer expands, wraps and scrolls correctly in both themes and at the smaller window size; run the relevant native Settings check when application content changes.
- Describe the FAQ update and its verification in that version's release notes, then link the version at the top of the Change index.

This is a contributor requirement; the Markdown and application FAQ are maintained separately, not generated automatically from each other.

## Required versioned release notes

Every contribution, including documentation changes, must include detailed release notes associated with a version number. Use **one file per version** at `docs/changes/<version>.md`; group that version's individual changes under headings in the file.

- State what changed, why it changed and the resulting behavior.
- Record the tests or checks performed and any known limitations or manual acceptance still needed.
- Include compatibility, configuration, installer or migration effects when relevant.
- Link the file from this document's **Change index**, adding the new version at the **top of the table**, above older versions.
- Coordinate the target version with the maintainer. If multiple changes belong to the same upcoming version, extend its existing file. Do not create one file per individual change, duplicate a version entry, rewrite published release history or bump application versions without agreement.

The Change index stays at the end of this document, ordered newest version first.

## Packaging and release work

Only build an installer when the contribution requires package verification or the maintainer requests a release build:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Build-Release.ps1 -Version <approved-version>
```

Replace `<approved-version>` with the agreed three-part version. The script publishes a self-contained app, verifies prompt and resource hashes, rejects private/test/debug files in the package, builds the installer and writes SHA-256 and manifest files. Use `-IsccPath` if Inno Setup is not found automatically. Existing installers are not silently overwritten. The process-scoped PowerShell option does not change the machine's execution policy.

After verifying a new release, the packaging flow keeps only that production version's installer, checksums, manifests, published files, source archive and associated validation output; older production artifacts are removed. Keep anything you need for investigation outside the managed artifact locations before running a new release build. Build tools remain available.

Read [signing and release instructions](SIGNING.md) before distributing binaries. Building locally does not sign, commit, push or publish them. The build-only GitHub Actions workflow has read-only repository permission and uploads workflow artifacts, not public releases. The maintainer must approve publication separately.

## Change index

One file per version, newest version first. Each entry links to detailed changes and verification notes. These describe local production builds; publication is a separate step.

| Version | Changes |
| --- | --- |
| [1.0.10](changes/1.0.10.md) | Qualify privacy claims about cleanup, clipboard restoration, password detection and key protection |
| [1.0.9](changes/1.0.9.md) | History off by default; prominent privacy link; storage recovery guidance in both FAQs |
| [1.0.8](changes/1.0.8.md) | Dictation Toolkit; themed FAQ page and written guide; source cleanup; documentation and FAQ synchronization policy |
| [1.0.7](changes/1.0.7.md) | Changed-field clipboard fallback; Settings redraw after window changes |
| [1.0.6](changes/1.0.6.md) | Notification when dictation is copied; Right Ctrl for new profiles |
| [1.0.5](changes/1.0.5.md) | Notification when every API provider fails |
| [1.0.4](changes/1.0.4.md) | Maximized Settings by default; Personal and production shortcut coexistence |
| [1.0.3](changes/1.0.3.md) | Clipboard delivery and layout preservation; Foreground-aware Settings shortcut; Two-stage dictation and shared formatting rules |
| [1.0.2](changes/1.0.2.md) | Provider fallback without cooldown; Simple About page; Uninstall folder cleanup |
