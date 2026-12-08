# Documentation screenshot checklist

Bunny images are rendered from the real WPF UI with an isolated empty sample profile. They are not images of the owner's desktop. Regenerate them with:

```powershell
dotnet run --project tests/Bunny.WindowsChecks -c Release -- --documentation-screenshots
```

The output is under the WindowsChecks executable's `frontend-checks` directory. Use these reviewed images:

| Generated file | Documentation asset |
| --- | --- |
| `docs-settings-4.png` | `docs/images/bunny-api-keys.png` |
| `docs-settings-2.png` | `docs/images/bunny-keyboard.png` |
| `docs-overlay-Recording.png` | `docs/images/bunny-listening.png` |
| `docs-voice-commands.png` | `docs/images/bunny-dictation-toolkit.png` |
| `docs-settings-7.png` | `docs/images/bunny-faq.png` |

Inspect every image before including it in public documentation. Current Settings renders include all nine navigation sections, including Dictation Toolkit and FAQ. If pages are reordered, update this mapping before copying. Refresh affected screenshots whenever labels, navigation or visible controls change; do not leave old sidebar images in the setup guides.

The Toolkit image shows the spoken-command table after scrolling; the FAQ image shows the initial expanded recovery answer. Existing API-key and Keyboard assets are replaced at the same paths, so README and provider-guide links pick up the current UI.

## Provider walkthroughs are text-only

The Google AI Studio screenshot plan has been cancelled at the owner's request. Do not collect or add Google AI Studio screenshots. The Gemini and OpenAI guides use direct official links and numbered text instructions.

Keep the existing Bunny-only images. They show an isolated empty sample profile, never the owner's real desktop or provider credentials. Update these images when Bunny's own interface changes. No provider-account access is needed for documentation captures.
