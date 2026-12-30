# Sign in with Google Workspace

Hasana connects one OpenID Connect sign-in provider. This page connects Google Workspace, so people sign in with their work Google accounts. Without a provider, people sign in with a Password account.

## What you need first

- `Hasana__SecretKey` set on your install; Hasana refuses to connect a provider without it. See [Install](install.md#start-it).
- Hasana reachable over HTTPS at its final address, for example `https://hasana.example.com`.
- A Google account that can create OAuth clients in a Google Cloud project owned by your organisation.

## 1. Find the callback address

Hasana shows it where you connect the provider ("Register this callback address with your provider"). It is your Hasana address followed by `/sign-in/provider/callback`:

```
https://hasana.example.com/sign-in/provider/callback
```

## 2. Create the OAuth client in Google

In the [Google Cloud console](https://console.cloud.google.com), in the project your organisation uses for this:

1. Open the [Google Auth Platform overview](https://console.developers.google.com/auth/overview) and press **Get started**. Fill in the app information (**App Name**, **User support email**), then set **Audience** to **Internal** so only accounts in your Workspace organisation can sign in, and add your contact email. Internal needs a project that belongs to a Google Cloud organisation; see [Google's guide to the Google Auth Platform](https://support.google.com/cloud/answer/15544987).
2. Open **Clients** and press **Create client** ([Google's guide to OAuth clients](https://support.google.com/cloud/answer/15549257)).
3. Choose the application type **Web application** and name it.
4. Under **Authorized redirect URIs**, add the callback address from step 1, exactly. Google may take from 5 minutes to a few hours to apply a change.
5. Press **Create**. Copy the **Client ID** and **Client secret** now: Google shows the full secret only once, and afterwards only its last four characters. If you lose it, add a new secret on the client's page.

## 3. Connect it in Hasana

During first-run setup, switch on **Connect a sign-in provider**. Later, a workspace admin opens **Sign-in provider** (`/admin/sign-in-provider`). Fill in:

| Field | Value | Where you find it |
|---|---|---|
| Issuer address | `https://accounts.google.com` | Google's OpenID configuration is served at `https://accounts.google.com/.well-known/openid-configuration`; its `issuer` is this address. |
| Client ID | Looks like `1234-abc.apps.googleusercontent.com` | The OAuth client you created. |
| Client secret | The secret of that client | The OAuth client you created. Hasana stores it encrypted and never shows it again, and keeps it when you leave the field empty. Type it again when you change the issuer address or the client ID. |
| Allowed email domains | Your Workspace domain, such as `example.com`; several domains separated by commas | **Admin console**, **Account**, **Domains**, **Manage domains**. At least one is required. |

Save. Hasana reads Google's configuration; if it cannot, it says so and you check the issuer address.

If you chose **I sign in with the provider, not a password** during setup, Hasana sends you to Google as soon as setup is done, and you are signed in once Google sends you back. If that fails, setup is still done: try again from the sign-in page, or, when a setting such as the client secret is wrong, sign in with [`admin-link`](install.md#when-nobody-can-sign-in) and correct it under **Sign-in provider**. Choose the Google account whose email you gave as the admin's during setup: any other account joins as an ordinary member.

Otherwise press **Sign in with it now** and sign in as yourself.

Only after you have signed in with Google, turn Password account sign-in off, if you want everyone to use Google. Hasana will not turn it off before a workspace admin has signed in with the provider. Sessions that people started with a password then end at their next re-check, within 30 minutes, and so do the agents they allowed from one. Keep `admin-link` in mind ([Install](install.md#when-nobody-can-sign-in)) in case the provider fails.

## What people see at each sign-in

Google shows its consent screen at every sign-in to Hasana, also to someone who has agreed before. Hasana asks for it because Google otherwise gives an app a refresh token only the first time a person signs in to it ([Google's guide to OpenID Connect](https://developers.google.com/identity/openid-connect/openid-connect#refresh-tokens)), and Hasana needs one for each session to ask Google later whether that session is still allowed.

## How people join

- A person signs in with Google. Hasana needs Google to say the email is verified and the domain to be on the allowed list; otherwise it refuses.
- If you remove a domain from the list, people who signed in with Google with an email on it are signed out at their next re-check, within 30 minutes, and their agents stop. Their work stays, and they can sign in again if you add the domain back. Sessions started with a password or an [`admin-link`](install.md#when-nobody-can-sign-in) go on. Hasana goes by the email Google last gave for the person, and refuses a list that would let no workspace admin sign in.
- Someone already in Hasana with the same email joins that account on their first Google sign-in. Someone with no account gets one made, named as Google names them.
- One Hasana account links to one Google account. If another Google account later presents the same email, Hasana refuses.
- When Google gives another email for someone who already signed in with it, their next Google sign-in makes it their Hasana email, also for password sign-in. Invites and password reset links sent to the earlier email stop working. If another person in Hasana already has the new email, the earlier one stays and the server log says so.
- If you later connect a provider with a different issuer, every person is unlinked and joins again by verified email.
- To go back to passwords alone, choose **Disconnect the provider** on the **Sign-in provider** page. Hasana offers it while password sign-in is on, teams are managed in Hasana and an active workspace admin has a password. Sessions started with Google end at their next re-check, within 30 minutes; the others go on. People who only signed in with Google keep their work and need a new invite to set a password. If you connect Google again, everyone gets their own account back. If you connect another provider, whoever has the verified email of an account there gets that account.

## Pictures

- Hasana shows the picture a person has at the sign-in provider when they uploaded none of their own. Shortly after each sign-in it downloads the picture that the ID token, or else the provider's user info, names as `picture`, and keeps its own copies when it changed. Browsers never ask the provider for it.
- The picture must be at an `https` address on the public internet, and pass the checks of an uploaded one. Otherwise Hasana leaves it out, and the sign-in is not affected.
- A provider whose picture can only be read with a further permission counts as giving none. Microsoft Entra ID is one: its user info names an address in Microsoft Graph that refuses anyone without such a permission.
- After a person or a workspace admin removed the picture, signing in does not bring it back. The person can choose it again under **Preferences**.

## Leavers and teams

- Deactivate people who leave in Hasana. It ends their sessions at the next re-check, within 30 minutes, and removes an invite still waiting for them. If they come back, choose **Reactivate** next to their name on **People**.
- Every 30 minutes Hasana also asks Google whether each session in use is still allowed, with the refresh token its sign-in brought, and ends the session once Google refuses that token. Google does so when, for example, the person removes Hasana's access to their account; see [Google's list of reasons](https://developers.google.com/identity/protocols/oauth2#expiration). Google also keeps at most 100 refresh tokens for one account and one client, and ends the oldest beyond that, so someone's oldest sessions can end that way.
- Hasana cannot ask about a session whose sign-in brought no refresh token. The **Sign-in provider** page shows a notice while that is so for the last sign-in of any active person; for them, deactivating in Hasana is the way to end their access. The notice goes once each of them has signed in again with a refresh token, or is deactivated. An older session of theirs without a token goes on unchecked until it ends.
- When a workspace admin is deactivated or loses the role, the links of the invites they sent and the password reset links they copied stop working. The invites stay on **Invite people** (`/invites`), where another admin can resend them with a new link. If the person becomes an admin again, their links that were not replaced and have not expired work again.
- Choose **Managed in Hasana** under **Team source** because Google's [list of ID token claims](https://developers.google.com/identity/openid-connect/reference) has no groups claim.
