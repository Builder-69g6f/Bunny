# Audio, keys and local history

## What leaves your computer

Bunny runs on your computer and does not use a Bunny-operated dictation backend. Your configured key is used to make HTTPS requests directly to the provider. This does not keep audio entirely on your laptop.

During dictation, Bunny sends the recording to the configured provider for transcription. In the separate formatting stage, it sends the transcript to the formatter. Production supports Gemini and OpenAI. If both are configured and one fails, Bunny can send the original recording to the other provider's pipeline.

Bunny does not continuously listen or provide wake-word activation in this release. The explicit microphone check is a local level check and does not save a recording.

## Provider data practices

Google's unpaid-service terms allow submitted content and responses to be used for improvement and human review. They instruct users not to submit sensitive, confidential or personal information. Read the [Gemini terms](https://ai.google.dev/gemini-api/terms#data-use-unpaid) before deciding what to dictate. Paid-service provisions differ.

OpenAI's processing and retention depend on its API policies and account settings; consult its [API data documentation](https://developers.openai.com/api/docs/guides/your-data). Local deletion in Bunny does not delete provider-side records.

## What Bunny stores locally

- Saved API keys are encrypted on disk using Windows DPAPI for the current Windows account. Keys are decrypted in process memory to make requests. This is not protection from a compromised Windows account, malware running as that user or privileged software.
- **History is off by default for new profiles.** Temporary session files are used under `%LOCALAPPDATA%\Bunny.Production\Working` and scheduled for deletion after processing; cleanup is attempted rather than guaranteed. To retain recordings, transcripts, formatted output and metadata, enable **Storage > Save session history before dictating**. Retained sessions use the configured session folder, by default `%LOCALAPPDATA%\Bunny.Production\Sessions`. Audio/text files are not encrypted by Bunny; Windows account/device protections apply.
- Storage offers retention of 30 days, 3 months or 6 months. Thirty days is the default retention choice when history is enabled. Existing explicitly saved history preferences are preserved on upgrade.
- Disabling history uses temporary working files and removes them after the session ends. It does not immediately remove older saved history. Enabling history later cannot recover temporary files already deleted. Cleanup can fail if files are in use; orphan cleanup is retried at startup and during idle maintenance when eligible. Crashes, locked files, damaged folders or permission problems can leave data behind. File deletion is not a secure-erasure guarantee.
- Cancelling an active session requests local file cleanup. Cleanup can fail, and cancellation cannot retract a request already sent to a provider or erase its records there.

## Scope of the protections

Bunny rejects controls it identifies as password fields and unsupported fields. Custom or incorrectly labelled controls may not expose their true type, so password detection is not an absolute guarantee. Avoid dictating secrets.

Bunny is not end-to-end encrypted against the selected AI provider: HTTPS protects transport, but the provider receives the audio/text for processing. This document describes the reviewed application behavior, not an independent security certification or a promise that data can never be exposed. Operating-system compromise, other apps, backups, clipboard tools and provider policies remain relevant.

## Clipboard and updates

Same-field paste temporarily uses the clipboard and attempts to restore its previous contents while preserving a newer user copy. A detected field change leaves the output copied for manual paste. Windows history/cloud exclusion flags are used for temporary delivery; restoration can fail, and third-party clipboard managers can retain copies. Persistent changed-field copies can be captured by Windows history, cloud clipboard or clipboard managers according to their settings.

Update checks contact GitHub for release information. The project does not receive your API key through those checks.

Never attach keys or private recordings to a public issue. Describe a problem using a harmless example whenever possible.

[Back to README.md](../README.md)
