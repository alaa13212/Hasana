# Personal notices in Slack from a self-hosted app

Question: [issue 355](https://github.com/alaa13212/Hasana/issues/355). Sources read 22 December 2026. Nothing here was tried against a real Slack workspace. Lines marked "Reading" are conclusions drawn from the sources, not statements in them.

## Short answer

- Each organisation makes its own Slack app from a manifest Hasana supplies, installs it in its own workspace, and pastes the bot token into Hasana. This keeps it an "internal app" in Slack's terms.
- Sending needs one scope, `chat:write`, and one call, `chat.postMessage`, with the person's Slack user ID as the channel.
- Finding that user ID needs either Sign in with Slack (the person proves it) or email lookup (two more scopes, no action by the person).
- Slack never needs to reach the install if Hasana sends plain links, not buttons, and learns about uninstalls and deactivated people from errors and checks.
- The main weak point is Arabic: Slack's own help page says it does not support right-to-left languages.
- `SlackNet` (MIT, released this week) is the clear .NET library. The need is small enough that plain `HttpClient` also works.

## 1. One Slack app per install

- A manifest is a YAML or JSON bundle of an app's settings. A person creates an app by pasting it, picking a workspace and confirming. Slack also documents links that open this screen with the manifest filled in: `https://api.slack.com/apps?new_app=1&manifest_yaml=<url-encoded>` or `manifest_json=`. ([App manifests](https://docs.slack.dev/app-manifests))
- A manifest can be shared safely; Slack says it holds no secure information. ([same page](https://docs.slack.dev/app-manifests#sharing))
- An app can also be created by API, but that needs an app configuration token, tied to one user and workspace, which expires after 12 hours. ([same page](https://docs.slack.dev/app-manifests#config-tokens)) Reading: the filled-in link is simpler, and Hasana can put its own address into the manifest.
- An app that is not distributed lives in one workspace. Clicking **Install App to Workspace** gives one access token, with no OAuth code needed. ([Distribution](https://docs.slack.dev/app-management/distribution#undistributed-apps))
- By default any member can install apps, but workspace owners can demand approval. ([App approval](https://slack.com/help/articles/222386767-Manage-app-approval-for-your-workspace))
- A free workspace can have at most 10 third-party or custom apps. ([Free workspace limits](https://slack.com/help/articles/115002422943-Usage-limits-for-free-workspaces))
- Adding a scope later needs a reinstall. Changing the redirect address does not. ([When is a reinstall required](https://docs.slack.dev/app-management/distribution#when-to-reinstall))

Sketch, using fields from the [manifest reference](https://docs.slack.dev/reference/app-manifest). Not tested:

```yaml
display_information:
  name: Hasana
features:
  bot_user:
    display_name: Hasana
    always_online: false
  app_home:
    messages_tab_enabled: true
    messages_tab_read_only_enabled: true
oauth_config:
  redirect_urls:                 # only for Sign in with Slack
    - https://tasks.example.org/<callback path>
  scopes:
    bot:
      - chat:write
      # only for email lookup:
      - users:read
      - users:read.email
settings:
  org_deploy_enabled: false
  socket_mode_enabled: false
  token_rotation_enabled: false
```

- `messages_tab_enabled` matters: posting has a named error, `messages_tab_disabled`, when that tab is off. ([chat.postMessage errors](https://docs.slack.dev/reference/methods/chat.postMessage#errors))
- `messages_tab_read_only_enabled` controls whether people can write to the app there. Reading: turning it on fits "nothing is answered from Slack". ([manifest reference](https://docs.slack.dev/reference/app-manifest))

## 2. Scopes

| Need | Bot scope | Source |
|---|---|---|
| Send a direct message | `chat:write` | [chat.postMessage](https://docs.slack.dev/reference/methods/chat.postMessage#app_home): pass a user ID as `channel` |
| Find a person by email | `users:read.email`, requested together with `users:read` | [scope page](https://docs.slack.dev/reference/scopes/users.read.email) |
| Check whether a known person is deactivated | `users:read` | [users.info](https://docs.slack.dev/reference/methods/users.info) |
| Open the direct message first (optional) | `im:write` | [conversations.open](https://docs.slack.dev/reference/methods/conversations.open) |

- `im:write` is not needed to send, since posting to a user ID opens the conversation. ([chat.postMessage](https://docs.slack.dev/reference/methods/chat.postMessage#dm))
- `chat:write.public` lets an app post in all public channels. Reading: leave it out, since Hasana posts to no channel. ([same page](https://docs.slack.dev/reference/methods/chat.postMessage#channel_membership))
- Do not send a custom `username` or icon. Slack says that a customised message sent to a `U...` ID appears in the person's conversation with Slack itself, not with the app. ([same page](https://docs.slack.dev/reference/methods/chat.postMessage#authorship))
- Slack's own guide gives `chat:write` as an example of a low-risk scope and `users:read` as one an organisation may want to review. ([Security best practices](https://docs.slack.dev/authentication/best-practices-for-security#polp))

## 3. Matching a Hasana person to a Slack person

### Sign in with Slack

- It is standard OpenID Connect with a discovery address. Scopes are `openid`, `email` and `profile`. The ID token carries `https://slack.com/user_id`, `https://slack.com/team_id`, `email` and `email_verified`. ([Sign in with Slack](https://docs.slack.dev/authentication/sign-in-with-slack))
- It needs the app's client ID and client secret and a redirect address. Redirect addresses must use HTTPS. ([Installing with OAuth](https://docs.slack.dev/authentication/installing-with-oauth#asking))
- Its scopes cannot be mixed with other Slack scopes in one OAuth round. ([same page](https://docs.slack.dev/authentication/installing-with-oauth)) Reading: with a pasted bot token this is no problem, because the only OAuth round Hasana runs is each person's sign-in.
- Check that `team_id` is the workspace the bot token belongs to; [`auth.test`](https://docs.slack.dev/reference/methods/auth.test) gives the bot's `team_id`. Also check `nonce` and `state`. The `team` parameter chooses the workspace. ([Sign in with Slack](https://docs.slack.dev/authentication/sign-in-with-slack#request)) Reading: `team` is a hint, so the check afterwards is still needed.
- The user token returned is not needed to send. Reading: keep only the team ID and user ID and do not store the token. `auth.revoke` is Slack's example for signing a person out. ([auth.revoke](https://docs.slack.dev/reference/methods/auth.revoke))
- PKCE is optional. Turning it on marks the app as a public client, and this cannot be undone without Slack support. Localhost redirects are then treated as desktop redirects. ([Using PKCE](https://docs.slack.dev/authentication/using-pkce)) Slack's [live discovery document](https://slack.com/.well-known/openid-configuration) does not list PKCE methods. Reading: a web server holding a client secret can leave the setting off. If Hasana's existing sign-in code is reused, check first that PKCE can be left out; its [ADR 11](https://github.com/alaa13212/Hasana/blob/development/docs/adr/0011-provider-sign-in-runs-through-the-http-api.md) uses PKCE.
- Workspace owners can control whether members may use their Slack account to sign in elsewhere. ([App approval](https://slack.com/help/articles/222386767-Manage-app-approval-for-your-workspace)) Reading: linking may be blocked in some workspaces.

### Email lookup

- `users.lookupByEmail` takes one address and returns the Slack user. No action by the person is needed. Its limit is Tier 3, 50 or more calls a minute. ([users.lookupByEmail](https://docs.slack.dev/reference/methods/users.lookupByEmail))
- It returns `users_not_found` both for an unknown address and for a deactivated person. ([same page](https://docs.slack.dev/reference/methods/users.lookupByEmail))
- Reading: it only works where the Hasana and Slack addresses are the same. It is only as safe as Hasana's own email checks: if anyone can set another person's address on their Hasana account without proving it, notices could go to the wrong place.

### Which

Reading: email lookup asks nothing of each person but asks the administrator for two more scopes. Sign in with Slack proves the account, handles different addresses and needs only `chat:write` on the bot, but each person must click once. They can be combined: look up by email, and offer sign-in where that fails. Either way, store the pair of team ID and user ID, never a name; Slack has deprecated posting to usernames. ([chat.postMessage](https://docs.slack.dev/reference/methods/chat.postMessage#dm))

## 4. Tokens: kinds, expiry, storage

| Secret | Looks like | Needed for | Expiry |
|---|---|---|---|
| Bot token | `xoxb-` | Sending, lookup | None unless rotation is on |
| User token | `xoxp-` | Nothing after sign-in | None unless rotation is on |
| Client ID and secret | | Sign in with Slack, token rotation | Not stated on the pages read |
| Signing secret | | Only if Slack calls Hasana | Not stated on the pages read |
| App-level token | `xapp-` | Only Socket Mode here | None by default |

Sources: [Tokens](https://docs.slack.dev/authentication/tokens), [Token rotation](https://docs.slack.dev/authentication/using-token-rotation), [Verifying requests](https://docs.slack.dev/authentication/verifying-requests-from-slack), [Socket Mode](https://docs.slack.dev/apis/events-api/using-socket-mode).

- Rotation is opt-in and cannot be turned off again. Access tokens then last 12 hours. Each refresh token works once, and the new one must be saved every time. ([Token rotation](https://docs.slack.dev/authentication/using-token-rotation))
- Reading: leave rotation off at first. A backup restored after a refresh would hold a spent refresh token, and the administrator would have to reconnect.
- Slack says to keep tokens in a database or secret store, never in source code; not to log them or show them back to people; and to delete them from production and backups when the integration is removed. ([Security best practices](https://docs.slack.dev/authentication/best-practices-for-security#token-storage)) The developer policy asks that data is stored with strong encryption. ([Developer policy](https://docs.slack.dev/developer-policy)) Reading: encrypt the bot token and client secret before they go into PostgreSQL, keeping the key outside the database.
- An administrator can restrict the token to up to 20 public IPv4 addresses or ranges. Calls from elsewhere fail with `invalid_auth`. ([same page](https://docs.slack.dev/authentication/best-practices-for-security#restrict-ip-addresses))

## 5. Must Slack reach the install?

No, for sending. The Web API is a call from Hasana to `https://slack.com/api/`. ([chat.postMessage](https://docs.slack.dev/reference/methods/chat.postMessage))

| Feature | Does Slack need to reach Hasana? |
|---|---|
| Sending, email lookup, status checks | No. Outbound HTTPS only |
| Sign in with Slack | No. Slack redirects the person's browser; Hasana then calls Slack for the token ([flow](https://docs.slack.dev/authentication/installing-with-oauth#asking)). Reading: an internal HTTPS name should do, if the browser can open it |
| Link in message text | No. The person's browser opens it |
| Link button | Practically yes. A URL button still sends an interaction that the app must acknowledge ([button](https://docs.slack.dev/reference/block-kit/block-elements/button-element)) within 3 seconds, or the person sees an error ([interactions](https://docs.slack.dev/interactivity/handling-user-interaction#acknowledgment_response)) |
| Uninstall and profile events over HTTP | Yes. Slack must verify and call a request address ([request URLs](https://docs.slack.dev/apis/events-api/using-http-request-urls)) |
| The same events over Socket Mode | No. Hasana opens a WebSocket outward. Needs an app-level token. Not allowed in the public marketplace, which does not matter for an internal app ([Socket Mode](https://docs.slack.dev/apis/events-api/using-socket-mode)) |

Reading: start with neither events nor Socket Mode. Use text links.

## 6. Sending limits

- About 1 message a second per channel, with short bursts allowed, plus a workspace-wide limit of "several hundred messages per minute". The exact number is not given. ([chat.postMessage](https://docs.slack.dev/reference/methods/chat.postMessage#rate_limiting))
- Slack does not publish burst limits and recommends designing for 1 request a second for any given call. ([Rate limits](https://docs.slack.dev/apis/web-api/rate-limits#burst-limiting))
- Over the limit, Slack answers HTTP 429 with `Retry-After` in seconds. Limits are counted per method, per workspace, per app. ([Rate limits](https://docs.slack.dev/apis/web-api/rate-limits#headers))
- Reading: a personal notice is its own direct message "channel", so the per-channel limit bites only when one person gets many at once. Send from a queue at about 1 a second for the install, honour `Retry-After`, and group bursts for one person.
- The May 2025 cut for apps outside the marketplace affects only reading history and replies, and not internal apps. It does not touch sending. ([Announcement](https://docs.slack.dev/changelog/2025/05/29/rate-limit-changes-for-non-marketplace-apps))

## 7. Message format and links

- `text` is the message, or the fallback shown in notifications when `blocks` are used. Screen readers read top-level `text` and not the blocks inside, so it must hold the full content if both are sent. ([chat.postMessage](https://docs.slack.dev/reference/methods/chat.postMessage#accessibility))
- A link is `<https://example.org/tasks/1|Task name>`. In all other text, turn `&`, `<` and `>` into `&amp;`, `&lt;` and `&gt;`. ([Formatting](https://docs.slack.dev/messaging/formatting-message-text#escaping)) Reading: do this for every task title and name. Otherwise a title such as `<!here>` could be read as a mention.
- Keep `text` under 4,000 characters; longer text may be split. A section block holds 3,000 characters, and a message holds 50 blocks. ([chat.postMessage](https://docs.slack.dev/reference/methods/chat.postMessage#truncating), [section](https://docs.slack.dev/reference/block-kit/blocks/section-block), [blocks](https://docs.slack.dev/reference/block-kit/blocks))
- Set both `unfurl_links` and `unfurl_media` to `false`, which stops Slack crawling the address. ([Unfurling](https://docs.slack.dev/messaging/unfurling-links-in-messages)) Reading: Hasana pages need sign-in, so previews would be useless.
- `<!date^timestamp^{date} at {time}|fallback>` shows a date in the time zone of the reader's device. ([Formatting](https://docs.slack.dev/messaging/formatting-message-text#date-formatting))

Smallest useful call:

```json
{
  "channel": "U0123456789",
  "text": "Sara assigned you <https://tasks.example.org/tasks/1|Prepare the budget>",
  "unfurl_links": false,
  "unfurl_media": false
}
```

## 8. Right-to-left text

- Slack's help page says: "Slack does not support right-to-left languages. We hope to include better support for these languages in the future." ([Language preferences](https://slack.com/help/articles/215058658-Manage-your-language-preferences)) The sentence sits on a page about the interface language, which offers neither Arabic nor Hebrew.
- The formatting, section, rich text, message and manifest pages read for this note offer no direction or alignment setting for right-to-left text.
- Reading: Arabic letters can be sent as normal Unicode, but Hasana cannot ask Slack to lay a message out from the right. Mixed lines are the main risk. Before release, look at real messages on web, desktop and phone. Keep each notice in one language, put the link on its own line, and test whether Unicode isolate marks around names help. No Slack source says whether those marks are honoured.

## 9. Uninstall, failure and deactivated people

**The app is removed**

- With events, Slack sends `app_uninstalled` and `tokens_revoked`, in no fixed order. ([app_uninstalled](https://docs.slack.dev/reference/events/app_uninstalled))
- Without events, the next call fails. Documented errors include `account_inactive`, `token_revoked` and `invalid_auth`. ([errors](https://docs.slack.dev/reference/methods/chat.postMessage#errors)) `auth.test` needs no scope and can check the token at any time. ([auth.test](https://docs.slack.dev/reference/methods/auth.test)) Reading: on these errors, stop sending, mark the connection broken and tell the administrator. `invalid_auth` can also mean a blocked IP address.
- To disconnect from Hasana: `apps.uninstall` removes the app and all its tokens. ([apps.uninstall](https://docs.slack.dev/reference/methods/apps.uninstall)) It also needs the client ID and secret, so a paste-only setup may instead ask the administrator to remove the app in Slack.

**The person who installed the app leaves. Slack's pages disagree.**

- The tokens page says a bot token lets the app "stay installed even when an installing user is deactivated". ([Tokens](https://docs.slack.dev/authentication/tokens#bot))
- The distribution page says apps with scopes beyond `bot`, `incoming-webhook`, `commands` and `identify` are automatically uninstalled if the installer leaves or becomes a guest. ([Distribution](https://docs.slack.dev/app-management/distribution#uninstallation)) Read literally, that includes any app using `chat:write`.
- The OAuth page also says a token is revoked when the account that first authorised the app is deactivated. ([Installing with OAuth](https://docs.slack.dev/authentication/installing-with-oauth#revoking))
- The help centre says some apps stop and others keep working, and that an internal app may stop when all its collaborators are deactivated. ([Deactivated members' apps](https://slack.com/help/articles/360000446446-Manage-deactivated-members-apps-and-integrations))
- Reading: plan for it to stop. Advise a long-lived administrator account, at least two [collaborators](https://slack.com/help/articles/7887743766291-Add-internal-app-collaborators), and a visible warning in Hasana.

**A recipient is deactivated**

- `users.info` returns a `deleted` field (scope `users:read`). ([users.info](https://docs.slack.dev/reference/methods/users.info)) `conversations.open` has a clear `user_disabled` error (scope `im:write`). ([conversations.open](https://docs.slack.dev/reference/methods/conversations.open#errors)) The `user_change` event reports profile changes and carries `deleted`. ([user_change](https://docs.slack.dev/reference/events/user_change))
- `chat.postMessage` has no error named for this case. Its page gives `channel_not_found` when the app may not enter a direct message with the person. ([chat.postMessage](https://docs.slack.dev/reference/methods/chat.postMessage#dm)) Reading: after `channel_not_found`, pause Slack for that person and ask them to link again. Do not treat it as an install failure.
- A person's Slack notices should also stop when their Hasana account is deactivated. That is Hasana's job; Slack knows nothing of it.

## 10. Rules for an app outside the marketplace

- Slack defines an internal app as one installed in the workspace or organisation where it was made. An undistributed app is always internal. ([App types](https://docs.slack.dev/app-management/distribution#app-types)) One app per install therefore avoids the "unlisted app" class.
- The API terms, in force from 10 October 2025, forbid "Commercially Distributing" an app without a separate agreement, usually a marketplace listing. This means any case where users could pay fees for the product, including freemium, or a free app connected to a paid product. The rule covers giving customers "a custom Application or Application template" that connects to a product, so one app per customer is not a way around it. Something made for a single third party is exempt. ([API terms, Commercial Distribution](https://slack.com/terms-of-service/api), [Slack's summary](https://docs.slack.dev/changelog/2025/05/29/rate-limit-changes-for-non-marketplace-apps#what-tos))
- Reading: a free MIT app with no paid edition does not appear to fall under that definition. A paid hosted version, paid features, or a third party selling it could. This is not legal advice; ask Slack before any paid offer.
- Anyone offering an app outside their own organisation must keep a user agreement and a privacy policy that are easy to find where it is downloaded. ([API terms, Transparency](https://slack.com/terms-of-service/api)) The developer policy also asks for installation instructions, a support contact and only necessary scopes; no wording that implies Slack's endorsement; and deletion of data within 14 business days once the app is removed. ([Developer policy](https://docs.slack.dev/developer-policy)) Reading: each organisation owns its app, but Hasana supplies the software and manifest, so it is safest to ship a short Slack privacy note and setup guide.

## 11. .NET libraries

Slack's [tools page](https://docs.slack.dev/tools) lists its own kits for JavaScript, Python and Java. None is for .NET, so these are community projects.

| Package | Latest stable | Licence | Notes |
|---|---|---|---|
| [SlackNet](https://www.nuget.org/packages/SlackNet) ([source](https://github.com/soxtoby/SlackNet)) | 0.20.3, 21 Dec 2026 | MIT | Targets .NET 8 and .NET Standard 2.0. Web API, OpenID calls, Block Kit, Socket Mode; ASP.NET Core package for incoming calls. Mostly one maintainer. Still below 1.0. Pulls in Newtonsoft.Json and System.Reactive |
| [Slack.NetStandard](https://www.nuget.org/packages/Slack.NetStandard) ([source](https://github.com/stoiveyp/Slack.NetStandard)) | 11.6.0, Jul 2026 | MIT | Maintained, smaller following. Pulls in Newtonsoft.Json |
| [Slackbot.Net.SlackClients.Http](https://www.nuget.org/packages/Slackbot.Net.SlackClients.Http) ([source](https://github.com/slackbot-net/slackbot.net)) | 9.2.1, Nov 2026 | MIT in the repo; the package names no licence | Targets .NET 10 and 11. Small following |
| [Slack.Webhooks](https://www.nuget.org/packages/Slack.Webhooks) | 1.1.6, Jun 2026 | MIT | Incoming webhooks are [tied to one channel](https://docs.slack.dev/authentication/best-practices-for-security#manage-creds), so they do not fit personal notices |
| [SlackAPI](https://www.nuget.org/packages/SlackAPI) ([source](https://github.com/Inumedia/SlackAPI)) | 1.1.14, Aug 2022 | MIT | Last code push August 2023. Avoid |
| [AspNet.Security.OAuth.Slack](https://www.nuget.org/packages/AspNet.Security.OAuth.Slack) | 11.0.1, Dec 2026 | Apache-2.0 | Maintained, but its [defaults](https://github.com/aspnet-contrib/AspNet.Security.OAuth.Providers/blob/dev/src/AspNet.Security.OAuth.Slack/SlackAuthenticationDefaults.cs) use the older `oauth.access` and `users.identity`, not today's OpenID addresses |

- SlackNet waits and retries by itself on a 429, unless `DisableRetryOnRateLimit` is set. ([source](https://github.com/soxtoby/SlackNet/blob/master/SlackNet/SlackApiClient.cs)) Reading: turn that off if Hasana's own queue does the waiting.
- SlackNet hands request and response bodies to its logger under its "Data" log category. ([source](https://github.com/soxtoby/SlackNet/blob/master/SlackNet/Http.cs)) Reading: keep that off in production, since bodies hold notice text and, in sign-in calls, secrets.
- Reading: the work is `chat.postMessage`, `auth.test`, perhaps `users.lookupByEmail` and `users.info`, plus the sign-in round. A small typed `HttpClient` covers that with no new dependency. Choose SlackNet if Socket Mode or richer blocks come later.

## 12. Where the sources are silent

- What `chat.postMessage` returns when the recipient is deactivated.
- Which of Slack's conflicting statements holds when the installer leaves, for an internal app with only a bot token and `chat:write`.
- How right-to-left text in app messages is shown on each client, and whether Unicode direction marks are honoured.
- The exact workspace-wide sending limit and burst sizes.
- Any way to stop a duplicate when a send times out: the `chat.postMessage` argument list has no idempotency key.
- Whether a free, open source, self-hosted app shipped as a shared manifest is "Commercial Distribution". The terms define it by fees but never mention open source.
- Whether a link button in an app with interactivity off always shows an error. The docs only say the acknowledgement is required.
- Whether Sign in with Slack redirects to a private host name are accepted. HTTPS is stated; public reachability is neither required nor ruled out.
