# Set up Google Gemini for Bunny

Google AI Studio is Google's website for working with Gemini and managing Gemini API keys. An **API key** is a secret code that lets Bunny send your recording to Gemini using your account. You paste it into Bunny once; you do not need to write code.

This guide uses a separate project named **Bunny**, so its key and usage are easy to find later. A **project** is simply a container for this setup.

## Before you begin: check the cost and eligibility

Google offers a limited free tier in some regions for eligible accounts and models. A new key does not guarantee free access. Read [provider eligibility](PROVIDER-TERMS.md) and [audio privacy](PRIVACY.md) first. Google also offers paid usage; check your project's tier before making requests.

You will need Bunny installed, an internet connection and a Google account eligible to use this service. Keep this guide open. Open each link below in a new browser tab so you can return here after each step.

## Step 1: open Google's key website

1. Click [Open Google AI Studio's API keys page](https://aistudio.google.com/api-keys).
2. If a sign-in page appears, sign in to your eligible Google account.
3. Read any terms or account-setup questions Google shows. Continue only if you meet the requirements and accept the terms.
4. Leave that tab open. We will return to it after creating the Bunny project.

You do not need to type a message into a chat box or choose a Gemini model.

## Step 2: create a project named Bunny

We use a direct link to Google's project form so you do not have to find it in a menu.

1. Click [Open the New project form](https://console.cloud.google.com/projectcreate).
2. Sign in with the same Google account if asked.
3. Click the box labelled **Project name**.
4. Type **Bunny**.
5. Leave the automatically generated **Project ID** unchanged.
6. Keep other optional fields at their defaults. If your work/school account requires an organization you cannot select, ask its administrator before continuing.
7. Click **Create**.
8. Wait until Google reports that the project has been created. Do not create it again while it is still loading.

**Checkpoint:** you have created a project called Bunny. You have not created its API key yet.

## Step 3: make that project appear in AI Studio

1. Return to the Google AI Studio tab from Step 1.
2. Open **Dashboard** in its left menu.
3. Click **Projects**.
4. Look for **Bunny**. If it is already listed, go to Step 4 below.
5. If it is missing, click **Import projects**.
6. Search for **Bunny** and select the project you just created.
7. Click **Import**.

**Checkpoint:** Bunny is listed in AI Studio's Projects page. An automatically supplied default project can stay there; this guide uses your new Bunny project.

## Step 4: create and copy the key

1. Click [Open the API keys page again](https://aistudio.google.com/api-keys).
2. Click **Create API key**.
3. In the project selector, choose **Bunny**.
4. If a key-name box appears, enter **Bunny desktop**.
5. Click **Create key** or **Create API key**, whichever label appears in the dialog.
6. When the key appears, use its **Copy** button.
7. Keep this tab open until you have pasted the key into Bunny.

Do not paste the key into chat, an issue, a public document or a screenshot. Anyone with the key may be able to use your API account.

## Step 5: put the key into Bunny

1. Open **Bunny** from the Windows Start menu. If it is already running, open Settings from its tray icon.
2. Click **API keys** in Bunny's left sidebar.
3. Click inside **Google Gemini API key**.
4. Press **Ctrl + V** to paste the copied key.
5. Press **Enter**, or click outside the box, to save it.
6. Look for the message that the Gemini key is saved.
7. Under **Preferred provider**, select **Gemini**.

![Bunny API keys page with empty sample fields](images/bunny-api-keys.png)

The image is Bunny's own interface, using an empty sample profile. No Google AI Studio screenshots are used in this guide.

A saved-key message confirms local storage, not that Google has accepted the key or that quota is available. Bunny checks that when you make your first dictation. The field may be blank when you reopen Settings; that does not remove a saved key.

**Checkpoint:** Bunny has your Gemini key and Gemini is selected. You do not need an OpenAI key to complete this route.

## Step 6: choose a shortcut and try speaking

Continue with [Choose your shortcut and make your first recording](../README.md#4-choose-your-shortcut).

## If a step does not work

| What you see | What to do next |
| --- | --- |
| Google says you are not eligible | Check Google's requirements. Creating a different project does not remove account or use restrictions. |
| Bunny project is missing | Confirm both tabs use the same account, then repeat Step 3's import steps. |
| Create project/key is unavailable | Your account may lack permission. See Google's help linked below. |
| Google asks you to enable billing | Stop and review the pricing and regional rules before agreeing to charges. Free access is not guaranteed. |
| Bunny reports quota or provider failure | Check the project's usage/tier and the saved key. A saved key can still lack usable quota. |
| You accidentally shared a key | Replace it in AI Studio, update Bunny, and revoke the exposed key. |

## Official help

Instructions checked December 8, 2026. Button placement may vary by account.

- [Google: create a project](https://docs.cloud.google.com/resource-manager/docs/creating-managing-projects)
- [Google: API keys and project import](https://ai.google.dev/gemini-api/docs/api-key)
- [Google: pricing](https://ai.google.dev/gemini-api/docs/pricing)
- [Google: service terms](https://ai.google.dev/gemini-api/terms)

[Back to README.md](../README.md)
