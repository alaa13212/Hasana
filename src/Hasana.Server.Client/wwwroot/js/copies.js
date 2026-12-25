/** The copies of what a person read that this device keeps, by key in the browser's own database. */
const DATABASE = "hasana-copies";
const STORE = "copies";
const BY_TIME = "at";

/** How many copies stay before the oldest go. */
export const MAX_COUNT = 400;

let opening = null;

/** The text kept under the key; null for none. */
export async function find(key) {
    const kept = await run("readonly", store => store.get(key));
    return kept?.text ?? null;
}

/** Keeps the text under the key, and drops the oldest copies past the most that stay. */
export async function keep(key, text) {
    await run("readwrite", store => store.put({ key, text, at: Date.now() }));
    const keys = await list();
    if (keys.length > MAX_COUNT)
        await remove(keys.slice(MAX_COUNT));
}

/** The key of every copy, newest first. */
export async function list() {
    const keys = await run("readonly", store => store.index(BY_TIME).getAllKeys());
    return keys.reverse();
}

export function remove(keys) {
    return run("readwrite", store => {
        keys.forEach(key => store.delete(key));
        return null;
    });
}

export function clear() {
    return run("readwrite", store => store.clear());
}

/** Does the work on the copies and answers what its request found, once the browser has stored it. */
async function run(mode, work) {
    const database = await open();
    return await new Promise((resolve, reject) => {
        const transaction = database.transaction(STORE, mode);
        const request = work(transaction.objectStore(STORE));
        transaction.oncomplete = () => resolve(request?.result ?? null);
        transaction.onabort = transaction.onerror = () => reject(transaction.error);
    });
}

function open() {
    return opening ??= new Promise((resolve, reject) => {
        const request = indexedDB.open(DATABASE, 1);
        request.onupgradeneeded = () => request.result.createObjectStore(STORE, { keyPath: "key" }).createIndex(BY_TIME, BY_TIME);
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => {
            opening = null;
            reject(request.error);
        };
    });
}
