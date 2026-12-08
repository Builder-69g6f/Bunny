# Architecture and implementation constraints

[Contributor guide](DEVELOPMENT.md) | [User guide](../README.md)

This document records behavior contributors must preserve. User setup belongs in the README; historical changes belong in versioned release notes.

## Application structure

`src/Bunny.App/App.xaml.cs` is the Windows application entry point. `ShellController` connects the tray, overlay, Settings and session pipeline. Core contracts and session coordination live in `Bunny.Core`. Provider calls, storage and routing live in `Bunny.Infrastructure`; `ProductionRouter` handles full-provider fallback.

## Settings reference pages

Settings has nine sections: How to Use, General, Keyboard, Audio, API keys, Storage, Dictation Toolkit, FAQ and About. How to Use remains the default opening page. Dictation Toolkit combines keyboard controls and spoken formatting tables. FAQ groups eight expandable answers; About remains the target of update navigation.

The written FAQ is `docs/FAQ.md`; app entries are defined by `SettingsWindow.LoadFaq()`. Keep additions, corrections and removals synchronized according to the [contributor rule](DEVELOPMENT.md#keep-faqs-synchronized). Shared facts and recovery steps must agree even when the app uses shorter wording. These are separately maintained copies, not an automatically generated view.

## API keys and privacy

- **Gemini, default:** separate transcription and formatting stages. The raw transcript, final text and per-stage usage are saved when history is enabled.
- **OpenAI:** separate transcription and formatting stages, using one OpenAI API key.
- Each provider uses one key for both jobs. No Cloudflare, Groq or local-model configuration is included in the production runtime.
- If a provider fails, Bunny tries the other configured provider's complete pipeline, using the original recording. Each configured provider is tried at most once per session.
- Production does not apply a failure-streak cooldown. Your preferred provider is tried again on every new session; immediate fallback still applies within that session.
- Keys are encrypted with Windows DPAPI for the current Windows account. Production data is in `%LOCALAPPDATA%\Bunny.Production`; personal Bunny continues using its own data root.
- Bunny is not an always-listening assistant. Wake-word detection is not included in this release. Audio is captured only during dictation or the explicit fileless microphone-level check.
- Formatting instructions preserve wording and language, remove explicit rejected wording/fillers, and prefer sensible lists without shortening the message. AI results can still contain mistakes. The current formatter uses context-aware self-correction rules and preserves meaningful negatives.
- The app normalizes existing list markers and blank lines and replaces em dashes before saving, copying or insertion. It does not infer lists by splitting punctuation in ordinary prose.

## Shortcuts and delivery

| Action | Shortcut or control | Scope |
| --- | --- | --- |
| Hold to dictate | Right Ctrl by default; release to finish | Supported editable field |
| Persistent dictation | Double-tap configured key; tap again to finish | Supported editable field |
| Open/hide Settings | Ctrl + B + comma, all three held | Bring Settings forward from other windows; hide only when foreground |
| Cancel | Escape or overlay hide | Active Bunny session; local cleanup is attempted |
| Finish recording | Overlay square button | Recording |
| Quit | Ctrl + Q or tray Quit | Bunny controls, without taking other apps' Ctrl + Q |

Bunny pastes into the same verified field using a temporary clipboard, then attempts to restore its previous contents or preserve a newer copy; cleanup can fail. If a different field is detected at delivery, Bunny copies the formatted output to the clipboard. If it cannot verify the field at all, it avoids insertion and clipboard replacement. Fields identified as passwords are excluded; custom controls can report their type incorrectly.

The overlay is draggable for its current appearance and resets when hidden/reopened. Windows capture exclusion is requested through `WDA_EXCLUDEFROMCAPTURE`; actual behavior depends on the recorder and Windows version. It does not hide Bunny from an external camera or every capture method.

## History and uninstall

History is disabled by default for new profiles; existing explicitly saved preferences are preserved. Users must opt in before a session to retain its output for later recovery. Storage offers automatic deletion after **30 days**, **3 calendar months**, or **6 calendar months**; 30 days is the default retention choice when history is enabled. Only completed Bunny-owned folders are eligible. Disabling history uses temporary working files and attempts to remove them after success/failure/cancellation; it does not immediately delete earlier retained history. Orphan cleanup is attempted at startup and during idle maintenance. Failures can leave files behind; file deletion is not secure erasure.

Uninstall offers optional deletion of keys, preferences and recordings for the Windows account running the uninstaller. Other Windows users' data and personal Bunny data are preserved. Silent uninstall retains user data. If you elevate with another account, the optional cleanup concerns that account, as shown in the dialog.

## Updates

Bunny checks the public `Builder-69g6f/Bunny` repository for newer stable releases once a day, and About has a manual check. A lower-left Update available button opens About. Download and install cancels active dictation, verifies the release origin/size/SHA-256 digest, and starts the installer immediately. All-users upgrades still require administrator approval. Keys, preferences and history remain outside the installation folder.

No release has been published by this local build. A 404/no newer release is a normal result until the owner publishes matching assets. Publisher signing is pending SignPath Foundation review; the local installer is **unsigned**. See [signing and release steps](SIGNING.md).

## Personal and production coexistence

Both displayed names stay Bunny. Installation directories, Start menu shortcut paths, startup values, instance mutex/IPC and profile roots differ. Production yields a matching dictation shortcut to an already running personal Bunny; different saved dictation keys can coexist. The shared global Settings chord gives personal Bunny priority unless production Settings has focus. Production automatically retries shortcut ownership during maintenance, or use Enable dictation shortcuts in its tray menu. It never imports personal keys.

## Prompts and historical source

Production's configured two-stage route loads `src/Bunny.Infrastructure/Prompts/transcription-verbatim-v2.txt` and `src/Bunny.App/Prompts/formatter-user-v11.txt`. Resource names and package-check hashes are referenced in code. Preserve LF line endings as specified by `.gitattributes`; intentional prompt edits require corresponding verification updates.

The old combined-audio implementation and its `gemini-audio-dictation-v6.txt` resource remain compiled and embedded for now. The configured two-stage route does not load this prompt. An active test references its no-speech constant, so removing it needs coordinated code and test changes. This compatibility cleanup has not been approved.

Historical formatter and audio prompts, excluded personal-provider implementations and excluded legacy tests have been removed from production source. The removed Settings preview handlers and simulation pipeline are also gone. The real-session guard remains in `ShellController` under the name `sessionRunning`; it must still protect active dictation.

## Documentation and distribution scope

Not all local context needs to be published. The repository and source archive are distinct from the installed runtime:

- Publish the README, provider walkthroughs, privacy and provider-terms notes, contributor guide, architecture, signing instructions and versioned release notes when sharing the source.
- Keep third-party license notices with the distributed dependencies. `THIRD-PARTY-NOTICES.txt` is not disposable planning history.
- Historical production discussions, implementation logs and prompt comparisons are preserved under the root `local-context/` folder. That folder is ignored by Git and is outside the source exporter's directory whitelist. It is local project context, not public contributor documentation or an authoritative description of current behavior.
- `SCREENSHOT-CAPTURE.md` helps maintain the README images; it is optional contributor documentation, not an end-user requirement.
- Do not publish credentials, personal settings, recordings, session metadata, build caches or local toolchains. `.gitignore` and the source-export filters cover several of these paths, but publication still requires inspecting the actual files being shared.

The source exporter includes public documentation, source, tests, tools and installer source. It intentionally excludes the root `local-context/` folder. Git ignore rules do not remove files already tracked by Git; if these notes are ever tracked, remove them from the index before publication while retaining local copies.
