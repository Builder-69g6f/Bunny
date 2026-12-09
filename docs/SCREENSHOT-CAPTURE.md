# Documentation screenshot checklist

Bunny images are rendered from the real WPF UI with an isolated empty sample profile. They are not images of the owner's desktop. Regenerate them with:

```powershell
dotnet run --project tests/Bunny.WindowsChecks -c Release -- --documentation-screenshots
```

The output is under the WindowsChecks executable's `frontend-checks` directory. The command renders both themes: `docs-*` retains the dark images below, and `docs-light-*` contains matching genuine light-theme images. Both use isolated empty profiles. Settings captures render at 192 DPI: the 1040 x 720 logical layout produces a genuine 2080 x 1440 image. This adds real text/vector detail instead of enlarging an existing bitmap. Ordinary frontend checks and overlay captures keep their existing scale. Use these reviewed images:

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

## Website light-theme assets

The website uses the API keys, Keyboard and Dictation Toolkit captures. It stores their matching light captures in website/assets/screenshots with the same base names plus -light.png. Its asset sync copies them into public/images at build time. Keep both themes at the same dimensions and inspect every image before replacing a source asset. Theme selection changes the displayed image and the enlarged viewer/original-image link; do not recolor screenshots with CSS filters.

## Native website text at Windows display scales

The documentation command also renders the three website views at widths 1040, 1300, 1560 and 1820 pixels from the unchanged 1040 x 720 logical layout. These match 100%, 125%, 150% and 175% display scaling. For each width W, copy docs-W-settings-2.png, docs-W-settings-4.png and docs-W-voice-commands.png to website/assets/screenshots/bunny-keyboard-W.png, bunny-api-keys-W.png and bunny-dictation-toolkit-W.png. Use the matching docs-light-W-* outputs for the -light-W.png variants. Keep the base 2080 x 1440 PNGs for full-size viewing and 200% displays.

The website losslessly encodes native variants directly, avoiding an extra resize of text. Smaller mobile sizes are generated separately. Do not reintroduce a CSS border inside the landing screenshot width: the app capture already includes its frame, and another border shrinks the image content. The Microsoft Edge screenshot-clarity checks verify native selection and matching decoded pixels.
