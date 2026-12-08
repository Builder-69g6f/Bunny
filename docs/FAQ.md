# Frequently asked questions

These topics are also available in **Bunny Settings > FAQ** as expandable answers. Use **Dictation Toolkit** in Settings for keyboard shortcuts and spoken formatting examples.

![Bunny FAQ page with grouped, expandable answers](images/bunny-faq.png)

## I spoke, but nothing appeared in the text field. What should I do?

**To recover text from storage, enable Settings > Storage > Save session history before dictating.** History is off by default for new profiles. Enabling it later cannot recover temporary files that have already been deleted.

First check whether Bunny finished processing or showed an error:

1. **Bunny says the API provider failed:** the provider could not complete the request. Follow the [provider-failure checks below](#bunny-says-the-api-provider-failed-what-do-i-check). This is different from a paste failure.
2. **Bunny says the text was copied:** the selected field changed while Bunny was working. Click where you want the text and press **Ctrl + V**. Bunny avoids typing into a different field automatically.
3. **Bunny says the output was saved:** it could not safely verify the original field, keys were still held, or delivery could not be confirmed. If history is enabled, open **Settings > Storage > Open latest session**, open `formatted.txt` if present, and copy the text yourself. Use **Open folder** to find earlier saved sessions.

For the next attempt, click inside the intended field, use your dictation shortcut, release it when done, and avoid changing fields or holding other shortcut keys while Bunny inserts the result. If insertion still fails, try a simple editable field in Notepad to see whether the issue is specific to the original app.

A failed provider request may leave no final `formatted.txt`. Bunny attempts to delete cancelled sessions and temporary files after processing when history is disabled. Cleanup can fail or be interrupted, and deletion is not secure erasure. Do not rely on temporary files for recovery. Cancellation cannot retract uploads already sent to a provider.

## Bunny says the API provider failed. What do I check?

1. Check that your internet connection works.
2. Open **Settings > API keys** and confirm that a key is saved for your chosen provider. A saved-key message confirms local storage, not that the provider accepted it.
3. Check that provider's account for remaining quota, usable billing where required, and permission to use the service. Repeated retries will not fix an exhausted quota or an invalid key.
4. If the key was revoked or replaced, paste the replacement into Bunny and press **Enter** or click outside the field to save it.
5. Try a short dictation again after resolving the problem.

With both keys configured, Bunny tries the other provider before reporting that every provider failed. That fallback can incur the other provider's API charges. See the [Gemini setup guide](GOOGLE-GEMINI-SETUP.md), [OpenAI setup guide](OPENAI-SETUP.md) and [cost explanation](../README.md#what-does-it-cost).

## The overlay does not appear when I press my shortcut.

Click an editable field first. Bunny does not start in fields it identifies as passwords or in unsupported controls. Custom controls may report their type incorrectly, so this is not a guarantee of detecting every password field. Open **Settings > Keyboard** to check the saved shortcut. Hold it while speaking, or double-tap it to start; a quick single tap does not start recording. If the chosen shortcut conflicts with another app, choose a different one.

## Bunny records silence or does not hear me.

Open **Settings > Audio**, select the intended microphone, and click **Test microphone**. Speak and check whether the level moves. This test does not save or upload audio. If there is no signal, check the microphone's mute switch, connection and Windows microphone permissions. Stop the test before trying dictation again.

## Will Bunny replace everything in my clipboard?

For normal insertion into the original field, Bunny temporarily uses the clipboard and attempts to restore its previous contents, or preserve something newer you copied. Restoration can fail if the clipboard is unavailable. Check the clipboard if Bunny reports a cleanup problem; other clipboard tools may keep copies. When the field changes, Bunny intentionally leaves the finished text copied so you can paste it yourself. If the clipboard is unavailable, delivery may fail; check saved history as described above.

## The words, language or formatting are wrong.

AI can make mistakes. Check **Settings > Audio** with a short microphone test, then try a short, clear recording. Review names, numbers and wording before sending the result. If the saved `formatted.txt` looks correct but the destination looks different, try manually copying it into the same field; that helps distinguish an AI-output problem from a delivery or destination-formatting problem.

When reporting an issue, describe the destination app and what happened. Do not attach API keys or private recordings. Share only an example you are comfortable making public.

## How do I keep text to retrieve later?

Before dictating, open **Settings > Storage** and turn on **Save session history**. History is off by default for new profiles. Existing saved preferences are preserved on upgrade. Retained audio/text and temporary files are not encrypted by Bunny.

After a retained session, use **Open latest session** or **Open folder** in Storage. Open `formatted.txt` if processing completed and copy its text. Choose automatic deletion after 30 days, 3 months or 6 months. Turning history off does not immediately delete older retained sessions. Enabling it later cannot recover deleted temporary files. Provider-side retention is separate; see [privacy and data handling](PRIVACY.md).

## Where do I find Settings again?

Use Bunny's tray icon or hold **Ctrl + B + comma** together. If Settings is behind another window, this brings it forward. If Settings is already in front, the same chord hides it. Closing Settings leaves Bunny running; use the tray's **Quit Bunny** action to stop it completely.

[Back to README.md](../README.md)
