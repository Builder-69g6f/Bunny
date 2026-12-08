# Set up an OpenAI API key for Bunny

The **OpenAI API platform** is the website where you manage access that apps such as Bunny use. An **API key** is a secret code connecting Bunny to your API account. It is not your OpenAI password.

**OpenAI API usage is paid.** Creating a key does not buy API access or add credits. API billing is separate from ChatGPT subscriptions; a ChatGPT subscription alone does not mean Bunny's API calls are covered. Any account-specific promotional credits are separate from the normal paid service.

You will need an eligible OpenAI API account and usable API billing/credits. Keep this guide open and open the links in separate browser tabs. No programming is required.

## Step 1: open the API platform

1. Click [Open the OpenAI API platform](https://platform.openai.com).
2. Click **Log in**, or create an account if you do not have one.
3. Complete the account setup or verification OpenAI asks for.
4. Stay on the API platform. Bunny's key is not created in a ChatGPT conversation.

If OpenAI says your account or region is not eligible, check its requirements before continuing.

## Step 2: create a project for Bunny

A project keeps the API key and its usage organized.

1. Find the project selector near the top of the platform page. It may initially say **Default project**.
2. Open it and click **Create project**.
3. Enter **Bunny** as the name.
4. Review any other fields, including region and pricing information, before confirming. Bunny's setup does not require a special regional project.
5. Click **Create**.
6. Select **Bunny** in the project selector.

If **Create project** is missing, ask your API organization owner for permission or a suitable project. The account owning your personal API organization normally manages this setup. Do not guess settings for someone else's organization.

## Step 3: set up paid API billing

Do this only when you are ready to pay for API usage.

1. Click [Open API billing](https://platform.openai.com/account/billing).
2. Check you are funding the same organization that contains your Bunny project.
3. If billing is already active, check the available credit balance or billing arrangement. You do not need another payment just because you created a new key.
4. For a new prepaid account, click **Add payment details** and complete the payment step.
5. Choose the credit amount shown in your account. Check the actual minimum and price on the page before purchasing.
6. Review **Use auto-reload**. Turn it off if you do not want automatic credit purchases.
7. Confirm only after reviewing the total and any automatic-payment settings.
8. Wait for your balance to update before trying Bunny.

Prepaid credit is used as API requests run. It is not a Bunny subscription. Payment and automatic-reload settings are controlled by OpenAI. Do not treat a prepaid balance as an instantaneous spending cutoff.

## Step 4: create and copy the secret key

1. Click [Open the API keys page](https://platform.openai.com/api-keys).
2. Check that **Bunny** is the selected project.
3. Click **Create new secret key**. The button may have a plus sign before its name.
4. If asked for a key name, enter **Bunny desktop**.
5. For this first setup in your dedicated Bunny project, leave **Permissions** at its default **All**. A **Read only** key cannot submit dictation requests. Keep this key private; advanced permission controls are described in the official help below.
6. Confirm key creation.
7. Click **Copy** when the secret key is displayed.
8. Keep the dialog open until you have pasted the key into Bunny.

OpenAI shows the complete secret only when it is created. If you lose it, create a replacement. Never send a secret key to the Bunny maintainer or include it in an issue.

## Step 5: put the key into Bunny

1. Open **Bunny Settings** from Start or the tray icon.
2. Click **API keys** in the left sidebar.
3. Click inside **OpenAI API key**.
4. Press **Ctrl + V** to paste your copied key.
5. Press **Enter**, or click outside the box, to save it.
6. Look for the message that the OpenAI key is saved.
7. Set **Preferred provider** to **OpenAI**.

![Bunny API keys page, showing the separate OpenAI field](images/bunny-api-keys.png)

The sample image has Gemini selected. For this route, change that dropdown to **OpenAI**. You do not need a Gemini key to use OpenAI.

The saved-key message confirms local storage. Your first dictation also needs usable billing, model access and remaining quota. An empty key field on reopening Settings keeps the existing saved key.

## Step 6: choose a shortcut and try speaking

Continue with [Choose your shortcut and make your first recording](../README.md#4-choose-your-shortcut).

## If a step does not work

| What you see | What to do next |
| --- | --- |
| You paid for ChatGPT but Bunny reports no API credit | Check the separate API billing page. ChatGPT and API billing are separate. |
| No Create project button | Check your organization role with its owner. |
| Key was saved, but Bunny cannot use it | Check billing, project selection, model access and key permissions. |
| Quota, credit or rate-limit error | Read the provider's error and usage page before buying more credit; a rate limit is not necessarily a lack of funds. |
| The key is no longer visible | Create a new key and replace the saved one in Bunny. |
| You shared the key accidentally | Revoke the exposed key, create a replacement and update Bunny. |

## Official help

Instructions checked December 8, 2026. Button placement may vary by account.

- [OpenAI: find and manage API keys](https://help.openai.com/en/articles/4936850-where-do-i-find-my-openai-api-key)
- [OpenAI: projects, key permissions and limits](https://help.openai.com/en/articles/9186755-managing-your-work-in-the-api-platform-with-projects)
- [OpenAI: API billing](https://help.openai.com/en/articles/8264644-setting-up-and-managing-prepaid-api-billing)
- [OpenAI: ChatGPT versus API billing](https://help.openai.com/en/articles/9039756-managing-billing-for-chatgpt-and-the-api-platform)

[Back to README.md](../README.md)
