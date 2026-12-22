# What push notifications need on a self-hosted install

Research for ticket 356. Sources read on 2026-12-22. Lines marked **Inference** are conclusions drawn for this app, not statements from a source.

## Short answer

- It fits a single image with only PostgreSQL. The server needs a key pair, a table of subscriptions, a background job, and outbound HTTPS to the browser vendors' push services. No vendor account is needed for the standard protocol.
- The client needs HTTPS, a small hand-written service worker and, for iPhone and iPad, a manifest. No JavaScript build step and no offline mode are needed.
- The vendors' push services carry the messages, so an install without outbound internet access cannot use Web Push. The content is encrypted end to end; who, when and roughly how much is not hidden.
- Two .NET candidates stand out: `Lib.Net.Http.WebPush` (MIT) and `ClosureOSS.WebPush` (MPL-2.0). The best known package, `WebPush`, still sends the old encryption format.

## 1. Protocol and VAPID keys

- The browser gives the page a subscription: an endpoint URL, a P-256 public key and a 16-byte authentication secret. The server encrypts a message and sends an HTTP POST to the endpoint ([W3C Push API](https://www.w3.org/TR/push-api/), [RFC 8030](https://www.rfc-editor.org/rfc/rfc8030), [RFC 8291 section 3](https://www.rfc-editor.org/rfc/rfc8291#section-3)).
- VAPID identifies the sending server. It is a P-256 key pair that signs a short token (JWT, ES256). The token names the push service's origin in `aud`, and must expire within 24 hours ([RFC 8292 section 2](https://www.rfc-editor.org/rfc/rfc8292#section-2)).
- The contact field `sub` is optional in the RFC and should be a `mailto:` or `https:` address ([RFC 8292 section 2.1](https://www.rfc-editor.org/rfc/rfc8292#section-2.1)). Apple rejects a token whose subject is not a URL or `mailto:` ([Apple](https://developer.apple.com/documentation/usernotifications/sending-web-push-notifications-in-web-apps-and-browsers)). Mozilla says it must be present if VAPID is used ([autopush docs](https://mozilla-services.github.io/autopush-rs/http.html)). So treat it as required.
- Chrome and Edge require the public key when subscribing ([MDN `subscribe()`](https://developer.mozilla.org/en-US/docs/Web/API/PushManager/subscribe)).
- A subscription made with a key accepts messages only from that key ([RFC 8292 section 4](https://www.rfc-editor.org/rfc/rfc8292#section-4)). **Inference:** losing or changing the key kills every subscription, so generate it once per install, keep it in PostgreSQL and include it in backups. The VAPID key must be separate from the message encryption key ([RFC 8292 section 3.2](https://www.rfc-editor.org/rfc/rfc8292#section-3.2)).
- Apple says not to refresh the token more than once per hour, so tokens should be cached ([Apple](https://developer.apple.com/documentation/usernotifications/sending-web-push-notifications-in-web-apps-and-browsers)).

Useful request headers ([RFC 8030 section 5](https://www.rfc-editor.org/rfc/rfc8030#section-5)):

| Header | Meaning |
|---|---|
| `TTL` | Required. Seconds to hold the message. `0` means deliver now or drop. The service may shorten it. |
| `Urgency` | `very-low`, `low`, `normal` or `high`. |
| `Topic` | At most 32 URL-safe characters. A new message replaces an undelivered one with the same topic. The push service can see it, so do not put readable names in it ([section 8.1](https://www.rfc-editor.org/rfc/rfc8030#section-8.1)). |

## 2. Outside services the server must reach

All are outbound HTTPS. The browser chooses the service, not the server.

| Browser | Host | Source |
|---|---|---|
| Chrome | `fcm.googleapis.com` | [Chromium source](https://github.com/chromium/chromium/blob/main/components/push_messaging/push_messaging_constants.cc) |
| Firefox | `updates.push.services.mozilla.com` | [autopush docs](https://mozilla-services.github.io/autopush-rs/http.html). Mozilla says it may change the endpoint at any time, and to treat the URL as opaque. |
| Safari, iPhone and iPad web apps | `*.push.apple.com` | [Apple](https://developer.apple.com/documentation/usernotifications/sending-web-push-notifications-in-web-apps-and-browsers) |
| Edge on Windows | `*.notify.windows.com` | [Microsoft's firewall list](https://learn.microsoft.com/en-us/windows/apps/design/shell/tiles-and-notifications/firewall-allowlist-config) gives this for servers sending through its push service. It does not name Edge web push; a [forum report](https://learn.microsoft.com/en-us/answers/questions/566758/windows-push-notification-service-ttl-support-appe) shows Edge using it. |

- Apple needs no developer account ([WebKit](https://webkit.org/blog/13878/web-push-for-web-apps-on-ios-and-ipados/)). The current Chromium, Mozilla and RFC flow uses VAPID, not an account key ([RFC 8292](https://www.rfc-editor.org/rfc/rfc8292)).
- Apple needs TLS with SNI and accepts HTTP/1.1 and HTTP/2 ([Apple](https://developer.apple.com/documentation/usernotifications/sending-web-push-notifications-in-web-apps-and-browsers)).
- Devices must also reach their vendor's push service. For Windows clients that is `*.wns.windows.com`, and Microsoft warns proxies may not work ([Microsoft](https://learn.microsoft.com/en-us/windows/apps/design/shell/tiles-and-notifications/firewall-allowlist-config)).
- **Inference:** the server posts to a URL that a signed-in browser supplied. Without a check, a person could aim the server at internal addresses. Accept only `https:` endpoints on a list of known push hosts, let the admin extend the list, and do not follow redirects.
- **Inference:** the app itself need not be reachable from the internet, only from its users' browsers. The push service never calls the app.

## 3. Service worker and manifest with Blazor WebAssembly

- Service workers need a secure context, which means HTTPS, with `localhost` allowed for development ([Service Workers section 6.1](https://www.w3.org/TR/service-workers/#secure-context)). A plain `http://` install on a LAN cannot use push.
- Microsoft says push is independent of Blazor WebAssembly: any backend sends, and receiving is done in the service worker's JavaScript ([Microsoft, push for Blazor PWAs](https://learn.microsoft.com/en-us/aspnet/core/blazor/progressive-web-app/push-notifications)). .NET code does not run there in the documented approach; the page calls `subscribe()` through JavaScript interop.
- The worker needs two handlers: `push`, which calls `showNotification`, and `notificationclick`, which opens the item's page ([Microsoft](https://learn.microsoft.com/en-us/aspnet/core/blazor/progressive-web-app/push-notifications)). **Inference:** that is one plain static file served from the site root, so no build step is needed.
- Put the file at the root: a worker's scope is limited to its folder unless the server sends `Service-Worker-Allowed` ([Service Workers](https://www.w3.org/TR/service-workers/#service-worker-allowed)).
- Microsoft's PWA template also adds offline support. Its published worker is cache first, so people may run an old version of the app, and Microsoft warns that offline support adds significant complexity ([Microsoft, Blazor PWA](https://learn.microsoft.com/en-us/aspnet/core/blazor/progressive-web-app/)). **Inference:** leave out the `fetch` handler and the asset manifest. Push does not use them.
- Register with `updateViaCache: 'none'` so updates are not held back by the HTTP cache ([Microsoft, Blazor PWA](https://learn.microsoft.com/en-us/aspnet/core/blazor/progressive-web-app/)).
- A manifest is not part of the Push API. It matters for iPhone and iPad before version 26 (section 4) and for install. Chrome recommends `name` or `short_name`, `icons`, `start_url` and `display`, and has not needed a service worker for install from the menu since 108 on mobile and 112 on desktop ([Chrome](https://developer.chrome.com/blog/update-install-criteria)).
- **Seen in the repository:** `index.html` has no manifest link and only a 192 px icon, and the page is served with the organisation's branding filled in. **Inference:** the manifest should be a server endpoint too, so the installed app has the organisation's name and icon.

### Declarative Web Push

- A newer JSON format lets the browser show the notification with no service worker. It needs `"web_push": 8030` and a `notification` with `title` and `navigate`; it also carries `body`, `dir`, `lang`, `tag` and more ([W3C Push API, declarative push message](https://www.w3.org/TR/push-api/#declarative-push-message)).
- Supported from iOS and iPadOS 18.4 ([WebKit](https://webkit.org/blog/16535/meet-declarative-web-push/)) and Firefox 162 ([Firefox release notes](https://www.firefox.com/en-US/firefox/162.0/releasenotes/), [MDN](https://developer.mozilla.org/en-US/docs/Mozilla/Firefox/Releases/162)). MDN's data shows no `window.pushManager` in Chrome or Edge ([MDN data](https://github.com/mdn/browser-compat-data/blob/main/api/Window.json)).
- WebKit recommends sending this format to everyone and having the service worker show the same JSON where the browser does not know it ([WebKit](https://webkit.org/blog/16535/meet-declarative-web-push/)). One payload then works everywhere. The worker stays necessary for Chrome and Edge.

## 4. iPhone and iPad

- Needs iOS or iPadOS 16.4, and only works in a web app added to the Home Screen, not in a browser tab ([WebKit](https://webkit.org/blog/13878/web-push-for-web-apps-on-ios-and-ipados/)). In a tab the `Notification` interface does not exist ([MDN data](https://github.com/mdn/browser-compat-data/blob/main/api/Notification.json)), so the app must test for it.
- Before version 26, the manifest must set `display` to `standalone` or `fullscreen`, or the icon only opens a bookmark ([WebKit](https://webkit.org/blog/13878/web-push-for-web-apps-on-ios-and-ipados/)). From version 26 every site added opens as a web app by default, with or without a manifest, and the person can switch that off ([WebKit, Safari 26](https://webkit.org/blog/17333/webkit-features-in-safari-26-0/)).
- Other browsers on the device can also offer Add to Home Screen since 16.4 ([WebKit](https://webkit.org/blog/13878/web-push-for-web-apps-on-ios-and-ipados/)).
- The steps are done by the person through the Share menu ([WebKit](https://webkit.org/blog/13878/web-push-for-web-apps-on-ios-and-ipados/)). **Inference:** the app has to show short instructions.
- Every push must show a notification. If the worker does not, the subscription is revoked. Declarative messages have no such penalty because the message itself is the fallback ([WebKit](https://webkit.org/blog/16535/meet-declarative-web-push/)).

## 5. Android and desktop

- Chrome, Edge and Firefox support push on desktop, and Chrome and Firefox on Android, in a normal tab with no install. Android WebView has none ([MDN data](https://github.com/mdn/browser-compat-data/blob/main/api/PushManager.json)).
- Safari on Mac needs version 16 on macOS 13 or later. It works in ordinary web pages ([Apple](https://developer.apple.com/documentation/usernotifications/sending-web-push-notifications-in-web-apps-and-browsers)), and Safari need not be running ([WebKit](https://webkit.org/blog/12945/meet-web-push/)).
- For Chrome and Edge, Microsoft says the browser must be running, or the notification appears when it next opens ([Microsoft](https://learn.microsoft.com/en-us/aspnet/core/blazor/progressive-web-app/push-notifications)).
- On Android, Chrome shows notifications only through a service worker, not with `new Notification()` ([MDN data](https://github.com/mdn/browser-compat-data/blob/main/api/Notification.json)).
- If a push shows nothing, Chrome may allow it a few times from a budget, then shows a generic notification of its own ([Chromium source](https://github.com/chromium/chromium/blob/main/chrome/browser/push_messaging/push_messaging_notification_manager.cc)). A focused, open page is the accepted exception for not showing one ([web.dev](https://web.dev/articles/push-notifications-common-notification-patterns)), but Safari has no such exception in Apple's text ([Apple](https://developer.apple.com/documentation/usernotifications/sending-web-push-notifications-in-web-apps-and-browsers)). **Inference:** always show one.
- Action buttons are missing in Safari on all devices ([MDN data](https://github.com/mdn/browser-compat-data/blob/main/api/Notification.json)). They can only be an extra.

## 6. Asking permission

- Safari needs a click or tap, with `subscribe` called straight from that handler ([Apple](https://developer.apple.com/documentation/usernotifications/sending-web-push-notifications-in-web-apps-and-browsers)). Firefox needs one too, since 72 on desktop and 79 on Android ([MDN data](https://github.com/mdn/browser-compat-data/blob/main/api/Notification.json)).
- **Inference:** a Blazor click handler reaches JavaScript through asynchronous interop, and fetching the public key first adds a wait. Load the key before the button is shown, and test on a real iPhone that the call still counts as a tap.
- Ask only when it is clear why ([Microsoft](https://learn.microsoft.com/en-us/aspnet/core/blazor/progressive-web-app/push-notifications)). After allow or block, the browser does not ask again; the person must change it in browser settings ([same page](https://learn.microsoft.com/en-us/aspnet/core/blazor/progressive-web-app/push-notifications)).
- `userVisibleOnly: true` is required by Chrome, Edge ([MDN](https://developer.mozilla.org/en-US/docs/Web/API/PushManager/subscribe)) and Safari ([WebKit](https://webkit.org/blog/12945/meet-web-push/)).
- Chrome removes the permission from sites with very low engagement and many notifications. Installed web apps are exempt ([Google](https://blog.google/chromium/automatic-notification-permission/)).
- Permission and subscription belong to one browser on one device. **Inference:** store many subscriptions per person, show them as a list, and remove one at sign-out so a shared computer does not show the last person's notifications.

## 7. What the push service sees, and encryption

- Payloads must be encrypted to the browser's key with the `aes128gcm` coding, using ECDH on P-256, HKDF and AES-128-GCM, in a single record. No other coding is allowed by the RFC ([RFC 8291 sections 3 and 4](https://www.rfc-editor.org/rfc/rfc8291#section-4)). The push service cannot read or alter the content.
- It does see which server is sending to which subscription, when, and the message length unless padded ([RFC 8291 section 7](https://www.rfc-editor.org/rfc/rfc8291#section-7)). It also handles the headers, including `Topic`, and the VAPID token with its contact address and public key.
- **Inference:** task titles in the text are safe from the push service, but show on lock screens. A setting for "say only that something changed" covers that.
- The endpoint and its keys are secrets of a sort: anyone with them and the VAPID private key can send to that person. RFC 8291 requires them to travel over a protected channel ([section 2](https://www.rfc-editor.org/rfc/rfc8291#section-2)).

## 8. Payload limits

- A push service must accept 4096 bytes and may refuse more with 413 ([RFC 8030 section 7.2](https://www.rfc-editor.org/rfc/rfc8030#section-7.2)). After encryption overhead, at most 3993 bytes of content fit ([RFC 8291 section 4](https://www.rfc-editor.org/rfc/rfc8291#section-4)).
- Apple's limit is 4 KB ([Apple](https://developer.apple.com/documentation/usernotifications/sending-web-push-notifications-in-web-apps-and-browsers)).
- Mozilla's sources disagree for Firefox on Android. The [HTTP page](https://mozilla-services.github.io/autopush-rs/http.html) warns of 2744 bytes where messages pass through Google. The [configuration page](https://github.com/mozilla-services/autopush-rs/blob/master/docs/src/config_options.md) lists a default of 4096 for that route.
- **Inference:** stay under about 2 KB, cut on a character boundary, and send the title, a short text and a link. Count bytes, not letters: Arabic letters take two bytes each in UTF-8.

## 9. Expiry and dead subscriptions

Message life:

| Service | Longest hold |
|---|---|
| Google | 28 days, also the default when none is given ([Firebase](https://firebase.google.com/docs/cloud-messaging/customize-messages/setting-message-lifespan)) |
| Mozilla | 30 days; a longer value is cut ([autopush source](https://github.com/mozilla-services/autopush-rs/blob/master/autopush-common/src/lib.rs)) |
| Apple | 30 days or fewer, and only a limited number per offline device ([Apple](https://developer.apple.com/documentation/usernotifications/sending-web-push-notifications-in-web-apps-and-browsers)) |

Answers from the push service:

| Status | Do this |
|---|---|
| 201 | Accepted. It does not prove delivery. |
| 404, 410 | Delete the subscription ([web.dev](https://web.dev/articles/push-notifications-web-push-protocol), [autopush docs](https://mozilla-services.github.io/autopush-rs/http.html)). RFC 8030 requires 404 for an expired one ([section 7.3](https://www.rfc-editor.org/rfc/rfc8030#section-7.3)); Apple uses 410 for an expired token and 404 for a bad path ([Apple](https://developer.apple.com/documentation/usernotifications/sending-web-push-notifications-in-web-apps-and-browsers)). |
| 429 | Wait as `Retry-After` says ([web.dev](https://web.dev/articles/push-notifications-web-push-protocol)). |
| 413 | Payload too large. Do not retry it unchanged. |
| 400, 403 | A fault in the request or VAPID token. Log it, do not delete the subscription. **Inference.** |
| 5xx | Retry later. **Inference** from the usual meaning. |

- A subscription can expire at any time ([RFC 8030 section 7.3](https://www.rfc-editor.org/rfc/rfc8030#section-7.3)). The browser may refresh it and fire `pushsubscriptionchange` in the worker ([W3C Push API](https://www.w3.org/TR/push-api/#the-pushsubscriptionchange-event)). Chrome Status still lists that event as in development ([Chrome Status](https://chromestatus.com/feature/6242325854420992)).
- **Inference:** do not rely on that event. On each app start with permission granted, read the current subscription and send it to the server, which upserts by endpoint. Google drops Android registrations after 270 idle days ([Firebase](https://firebase.google.com/docs/cloud-messaging/manage-tokens)).
- `expirationTime` may be null ([W3C Push API](https://www.w3.org/TR/push-api/#dom-pushsubscription-expirationtime)), so 404 and 410 are the real signal.
- **Inference:** send from the existing PostgreSQL job queue, with a TTL of hours or a day and the item's id, hashed, as `Topic`.

## 10. Badges

Two things share the name: the number on the app's icon, and the small `badge` image inside a notification.

- iOS and iPadOS 16.4: `setAppBadge(count)` works in Home Screen web apps, in the open page or while handling a push. It shows only when notifications are allowed ([WebKit](https://webkit.org/blog/14112/badging-for-home-screen-web-apps/), [WebKit 16.4](https://webkit.org/blog/13878/web-push-for-web-apps-on-ios-and-ipados/)).
- Chrome and Edge: installed apps on Windows and Mac. Safari 17: installed web apps on macOS Sonoma and later. Firefox: not supported ([MDN data](https://github.com/mdn/browser-compat-data/blob/main/api/Navigator.json)).
- Android: the API is not supported. Android shows its own dot when a notification is unread ([Chrome](https://developer.chrome.com/docs/capabilities/web-apis/badging-api)).
- WebKit's declarative example has `app_badge` ([WebKit](https://webkit.org/blog/16535/meet-declarative-web-push/)), but the current W3C member list does not ([W3C Push API](https://www.w3.org/TR/push-api/#declarative-push-message)). Treat it as an Apple extra.
- **Inference:** the badge cannot be lowered by a silent push. If someone reads an item on a laptop, the phone's number stays until the app opens or the next notification arrives.

## 11. Right to left text

- A notification has `dir` (`auto`, `ltr`, `rtl`) and `lang`. The standard says browsers should apply the Unicode bidirectional rules to the title, body and each action, one paragraph at a time, with `dir` overriding ([Notifications standard, direction](https://notifications.spec.whatwg.org/#direction)).
- MDN's compatibility data says every main browser has the property ([data](https://github.com/mdn/browser-compat-data/blob/main/api/Notification.json)), yet MDN also notes that most browsers seem to ignore explicit `ltr` and `rtl` and use the browser-wide setting ([MDN `dir`](https://developer.mozilla.org/en-US/docs/Web/API/Notification/dir)).
- **Inference:** set `dir` and `lang` from the reader's language, but write text that survives without them. Wrap inserted names and titles in Unicode isolate characters (U+2068 and U+2069), because one line may mix Arabic and English. Check on real devices.
- The server must write the text in the reader's language, since the payload is final when sent.

## 12. .NET libraries

Versions and dates from NuGet on 2026-12-22.

| Package | Latest | Licence | Notes |
|---|---|---|---|
| [`Lib.Net.Http.WebPush`](https://www.nuget.org/packages/Lib.Net.Http.WebPush) | 3.3.1, 2025-03-09 | MIT | About 4.0 million downloads. Sends `aes128gcm`; supports `Topic`, `Urgency`, a token cache and `Retry-After` ([source](https://github.com/tpeczek/Lib.Net.Http.WebPush/blob/master/src/Lib.Net.Http.WebPush/PushServiceClient.cs)). Newest target is .NET 6, where its only listed dependency is the same author's MIT `Lib.Net.Http.EncryptedContentEncoding`. Last commit January 2026, documentation only. |
| [`ClosureOSS.WebPush`](https://www.nuget.org/packages/ClosureOSS.WebPush) | 2.6.0, 2026-11-11 | MPL-2.0 | Targets .NET 10 and 11 and is released often. Only `aes128gcm`; `Topic` and `Urgency`; uses .NET's own cryptography ([README](https://github.com/closureOSS/webpush-csharp)). Little used: about 36,000 downloads, 3 stars. |
| [`WebPush`](https://www.nuget.org/packages/WebPush) | 1.0.13, 2026-04-28 | MPL-2.0 | The one in Microsoft's Blazor article, about 10 million downloads. Still sends the old `aesgcm` coding ([source](https://github.com/web-push-libs/web-push-csharp/blob/master/WebPush/WebPushClient.cs)); the request for `aes128gcm` has been open since 2018 ([issue 44](https://github.com/web-push-libs/web-push-csharp/issues/44)). Depends on `Portable.BouncyCastle`. Five years passed between its last two releases. |
| [`CorePush`](https://www.nuget.org/packages/CorePush) | 6.0.0, 2026-11-17 | MIT | For native app push through Firebase and Apple accounts. Its [README](https://github.com/andrei-m-code/net-core-push-notifications) shows no VAPID support, so it does not fit. |
| [`AdsPush.Vapid`](https://www.nuget.org/packages/AdsPush.Vapid) | 2.0.0, 2023-08-20 | BSD-3-Clause ([repository](https://github.com/adessoTurkey-dotNET/AdsPush)) | No release since 2023. |

- MPL-2.0 applies file by file. A larger work may use other terms, as long as the MPL files stay under MPL and their source is available ([MPL 2.0 section 3](https://www.mozilla.org/en-US/MPL/2.0/)). It can ship beside MIT code, with a line in the third-party notices. MIT is simpler.
- A third way is to write it. .NET has the parts: [raw ECDH agreement](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.ecdiffiehellman.deriverawsecretagreement), [HKDF](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.hkdf), [AES-GCM](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.aesgcm) and [ECDSA](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.ecdsa). RFC 8291 has a full worked example to test against ([section 5](https://www.rfc-editor.org/rfc/rfc8291#section-5)).
- **Inference:** start with `Lib.Net.Http.WebPush` behind an interface of the app's own. It is small, MIT and sends the right format. If it goes stale, replacing it touches one class.

None of the packages was run for this research. The table comes from package data, READMEs and source.

## 13. What to build (inference)

1. A VAPID key pair made once per install, stored in PostgreSQL; the contact address taken from install settings.
2. A subscriptions table: person, endpoint (unique), public key, secret, device label, created, last seen.
3. A root `service-worker.js` with `push` and `notificationclick` only, and a branded manifest endpoint with 192 and 512 px icons.
4. A settings screen with a button that asks for permission, instructions for iPhone and iPad, and a list of devices.
5. A job that sends the declarative JSON, deletes on 404 and 410, and backs off on 429 and 5xx.
6. Install docs: HTTPS is required, the four host patterns to allow outbound, and a switch to turn push off.

## 14. Where sources are silent

- Google and Mozilla: no page found that lists push hosts for a sending server's firewall. The hosts come from Chromium source and Mozilla's API page.
- Microsoft: no official page found on Edge's web push host, or on its limits, longest hold or error codes for standard Web Push. Its published limits cover the native Windows protocol. The Edge host on Mac, Linux and Android is also undocumented in what was read.
- Rate limits: Apple and web.dev describe 429, but no per-subscription number for Web Push was found.
- Apple does not say whether the old `aesgcm` coding is accepted. User reports conflict ([issue 97](https://github.com/web-push-libs/web-push-csharp/issues/97)).
- Chrome does not say what counts as "very low engagement".
- No Chrome plan or date for declarative push was found.
- Right to left: no vendor documents how its notifications treat `dir`. Only the MDN note exists, and it is undated.
- No source confirms whether a tap survives Blazor's asynchronous JavaScript interop in Safari.
- Android devices without Google services: nothing found in the sources read about whether Chrome's push works there.
