<p align="center">
  <img src="src/Bunny.App/Assets/bunny-logo.png" width="96" alt="Bunny mascot">
</p>

# Bunny

**Speak naturally. Bunny types it for you.**

Bunny is a simple Windows dictation app. Click a text field, hold your shortcut and speak. Bunny turns your voice into clean text and puts it where you were typing.

Use it for messages, notes, search queries, emails and longer thoughts. It supports English and Hinglish, so Hindi words can stay in Roman letters alongside English. You bring a Gemini or OpenAI API key; Bunny handles the recording, transcription and formatting.

[Download for Windows](https://github.com/Builder-69g6f/Bunny/releases) | [Step-by-step setup](#get-started) | [Privacy & data handling](docs/PRIVACY.md) | [FAQ](docs/FAQ.md) | [Contributing](docs/DEVELOPMENT.md#contributing-to-bunny)

<p align="center">
  <img src="docs/images/bunny-listening.png" width="344" alt="Bunny's small Listening overlay with its waveform and stop button">
</p>

## What can Bunny do?

- **Type as you speak.** Dictate into supported text fields with a small recording overlay.
- **Clean up your message.** Add punctuation, remove fillers and apply clear spoken self-corrections.
- **Keep your language.** English stays English; Hinglish stays in Roman script.
- **Structure your thoughts.** Use spoken commands such as "new line", "topic number one" and "point number one".
- **Fit your workflow.** Choose your dictation shortcut, microphone and theme, and control whether recordings are kept.

Bunny processes your speech as dictation. Speaking a question should produce that question as text, ready to search or send.

## Get started

You need a Windows 10 (version 2004 or newer) or Windows 11 x64 computer, a microphone, an internet connection and an API key. You do not need Python, a code editor or the .NET SDK.

### 1. Install Bunny

1. Open [Bunny Releases](https://github.com/Builder-69g6f/Bunny/releases).
2. Download the latest `Bunny-Setup-<version>-win-x64.exe`.
3. Run it and choose installation for yourself or everyone on the computer. Installing for everyone requires Windows administrator approval.
4. Finish setup, then open **Bunny** from Start or your app launcher.
5. Settings opens on **How to Use**. Bunny also appears in the system tray; closing Settings leaves it running in the background.

If Windows warns that the installer is unsigned, check that it came from this repository's release page before deciding whether to run it. Do not disable Windows security protections to install Bunny.

### 2. Choose an API provider

An **API key** is a secret access code connecting Bunny to your provider account. You only need one key, and no programming is required. These guides assume you have never created one before:

- [Google Gemini: create a Bunny project and key](docs/GOOGLE-GEMINI-SETUP.md). Google offers a limited free tier in some regions for eligible accounts/models; check your eligibility and account tier first.
- [OpenAI: create a key and set up billing](docs/OPENAI-SETUP.md). OpenAI API usage is paid and billed separately from ChatGPT subscriptions.

Each guide gives direct links and small, numbered steps. Read [provider eligibility and terms](docs/PROVIDER-TERMS.md) before choosing Gemini; its conditions extend beyond free-tier availability.

### 3. Add the key to Bunny

Open **API keys** in Bunny Settings. Paste the key into the matching **Google Gemini API key** or **OpenAI API key** field. Press **Enter** or click outside the field to save it. Select the same provider under **Preferred provider**. If both keys are saved, Bunny can fall back to the other provider, including paid OpenAI usage. To use only one provider, configure only its key.

![Bunny API keys page, with empty key fields and Gemini selected](docs/images/bunny-api-keys.png)

*Bunny UI shown with an empty sample profile. Never share your real API key in screenshots, issues or chat.*

### 4. Choose your shortcut

1. Click **Keyboard** in Settings.
2. Keep the default **Right Ctrl**, or click **Change shortcut** and press the key or chord you want.
3. Choose something you can comfortably hold while speaking. Preferences save automatically; existing profiles keep their saved shortcut when updating.

![Bunny Keyboard page showing Right Ctrl and Change shortcut](docs/images/bunny-keyboard.png)

Fn is controlled by the hardware on many keyboards and may not be available to Windows apps.

### 5. Make your first recording

1. Click an editable text field, such as a blank note or message draft.
2. Hold your configured shortcut and say: "This is my first dictation with Bunny."
3. Release the key. Bunny transcribes, formats and inserts the result into the original field.
4. Check the text before sending it.

For longer dictation, **double-tap your shortcut** to start, then press it once to finish. The overlay stays available in this mode. A quick single tap does not start a new dictation. Press **Esc** to cancel an active session.

### 6. Try line breaks and lists

Say "new line" when you want a line break. You can introduce headings with "topic number one" or list items with "point number one". Bunny's formatter uses context to distinguish commands from words you are simply discussing.

Try saying:

> Topic number one, today's tasks. Inside that, point number one, review my notes. Point number two, send the email.

Review the output, especially names and numbers. AI-generated text may need a correction.

## What does it cost?

Bunny is free and open source. API-provider charges are separate:

- **Gemini:** limited free quota may be available in some regions for eligible accounts/models, subject to Google's terms. It is not unlimited or guaranteed. [Google pricing](https://ai.google.dev/gemini-api/docs/pricing).
- **OpenAI:** API usage is paid. Set up API billing and review automatic-payment settings before using it. A ChatGPT subscription alone does not cover Bunny's API usage. [OpenAI billing](https://help.openai.com/en/articles/9039756-managing-billing-for-chatgpt-and-the-api-platform).

With both keys saved, fallback can use the other provider and its billing. Follow the [provider conditions](docs/PROVIDER-TERMS.md) rather than assuming that obtaining a key makes all usage free or permitted.

## A few useful controls

Open **Settings > Dictation Toolkit** for keyboard controls and spoken formatting examples. For troubleshooting, open **Settings > FAQ** or read the [written FAQ](docs/FAQ.md).

| Action | How |
| --- | --- |
| Dictate a short message | Hold your shortcut; release to finish |
| Dictate with the overlay staying open | Double-tap your shortcut; press once to finish |
| Cancel the current dictation | Press Esc or the overlay's hide button |
| Open or hide Settings | Hold Ctrl + B + comma together |
| Quit Bunny | Use the tray menu, or Ctrl + Q while Bunny's controls are active |

If you change fields while Bunny is processing, it copies the result to your clipboard and notifies you instead of typing into the other field. Press **Ctrl + V** wherever you want the text.

### Verbal formatting commands

![Bunny Dictation Toolkit showing spoken formatting commands](docs/images/bunny-dictation-toolkit.png)

You can say these while dictating to control the layout. Bunny is instructed to apply clear formatting commands and remove the command words from the finished text.

| Say | Intended formatting |
| --- | --- |
| "new line" or "next line" | Insert a single line break and continue. |
| "new paragraph" or "next paragraph" | Start a paragraph after a blank line. |
| "make that into list" | Turn clearly separate items into a list. Context determines whether you mean the items just spoken or the ones coming next. |
| "bullet point" | Start a new bulleted item. |
| "point number one", then "point number two" | Start numbered items, preserving the numbers you say. |
| "topic number one, today's tasks" | Create a heading such as "Topic 1: Today's tasks". |
| "section number two, shopping" | Create a heading such as "Section 2: Shopping". |
| "inside that" | Start a list under the current heading, or a nested list under the current item when the relationship is clear. |
| "comma", "full stop", "period", "question mark" or "colon" | Insert the punctuation when clearly used as a command. |
| "scratch that" or "delete that" | Remove the immediately preceding phrase or sentence when the target is clear. |

For example, say:

> Today's tasks. Make that into list. Bullet point, review my notes. Bullet point, send the email.

Or introduce the list naturally with "make a list of the following", then make each item clear with "bullet point" or "point number one". Natural wording variations are interpreted by the AI, so results can vary.

**Ending a list:** the current prompt does not explicitly define "end list here". Use "new paragraph" and clearly introduce your next sentence to signal a return to prose; check the result. This is a formatting cue, not a guaranteed list-ending command.

Bunny uses context: discussing the phrase "next line" should keep those words, rather than insert a line break. Review the result when a command could have more than one meaning.

## Your audio and keys

Bunny sends recordings to your selected API provider, so it needs an internet connection. It does not listen continuously or support wake words in this release. Fields identified as passwords are excluded; custom controls may not identify themselves correctly.

Saved keys are encrypted on disk for your Windows account. This does not protect against a compromised Windows account or malicious software running as you. **History is off by default for new profiles.** Bunny uses unencrypted temporary session files and attempts to remove them when the session ends. Cleanup failures or a crash can leave files behind; deletion is not secure erasure. To retrieve text later, enable **Storage > Save session history before dictating**. When enabled, choose automatic deletion after 30 days, 3 months or 6 months. Existing saved history preferences are preserved on upgrade. Enabling history later cannot recover files already deleted. Your provider's own data policies still apply. Read [audio privacy and local storage](docs/PRIVACY.md) before dictating sensitive information.

AI can make mistakes. Check names, numbers and important wording before sending the result.

## Need help or want to contribute?

- [FAQ and troubleshooting](docs/FAQ.md)
- [Report a problem](https://github.com/Builder-69g6f/Bunny/issues), without including API keys or private recordings
- [Build and development notes](docs/DEVELOPMENT.md#build-test-and-contribute)

Bunny is licensed under [MIT](LICENSE). Contributions are welcome through pull requests; the maintainer reviews what goes into the official app.

Bunny is independent and is not affiliated with or endorsed by Google or OpenAI. Product names belong to their respective owners. Provider setup guides use text and official links, without Google AI Studio screenshots.
