/** Shows the push messages Hasana sends to this device and opens what they are about; it keeps nothing for use offline. */

/** How long an open page has to say it goes to the address itself. */
const ANSWER_MS = 1000;

self.addEventListener("install", () => self.skipWaiting());

self.addEventListener("activate", event => event.waitUntil(self.clients.claim()));

self.addEventListener("push", event => {
    const message = event.data?.json();
    if (!message)
        return;

    event.waitUntil(self.registration.showNotification(message.title, {
        body: message.body,
        lang: message.lang,
        dir: message.dir,
        tag: message.tag,
        icon: "icon-192.png",
        data: { url: message.url },
    }));
});

self.addEventListener("notificationclick", event => {
    event.notification.close();
    event.waitUntil(open(new URL(event.notification.data.url, self.registration.scope).href));
});

/** Goes to the address in the Hasana page used last, else in a new one. */
async function open(url) {
    const [page] = await self.clients.matchAll({ type: "window", includeUncontrolled: true });
    if (!page)
        return self.clients.openWindow(url);

    await page.focus().catch(() => null);
    if (!await isTaken(page, url))
        await page.navigate(url).catch(() => self.clients.openWindow(url));
}

/** Whether the page answers that it goes to the address without loading anew. */
function isTaken(page, url) {
    return new Promise(resolve => {
        const { port1, port2 } = new MessageChannel();
        port1.onmessage = () => resolve(true);
        setTimeout(() => resolve(false), ANSWER_MS);
        page.postMessage({ open: url }, [port2]);
    });
}
