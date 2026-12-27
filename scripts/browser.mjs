// Drives a Chrome or Edge with a new, empty profile through its debugging port, for the scripts that open Hasana.
import { spawn } from "node:child_process";
import { existsSync, mkdtempSync, readFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";

const START_MS = 30_000;

/** Starts the browser at a path, in a window or without one, and connects to its page. */
export async function openBrowser(path, isHeadless) {
    const folder = mkdtempSync(join(tmpdir(), "hasana-browser-"));
    const browser = spawn(path, ["--remote-debugging-port=0", `--user-data-dir=${folder}`, "--no-first-run", ...isHeadless ? ["--headless=new"] : [], "about:blank"]);
    const portFile = join(folder, "DevToolsActivePort");
    const latest = Date.now() + START_MS;
    while (!existsSync(portFile)) {
        if (browser.exitCode !== null || Date.now() > latest)
            throw new Error(`The browser at ${path} did not start.`);

        await sleep(200);
    }

    const [port] = readFileSync(portFile, "utf8").split("\n");
    const page = (await (await fetch(`http://127.0.0.1:${port}/json/list`)).json()).find(target => target.type === "page");
    const socket = new WebSocket(page.webSocketDebuggerUrl);
    await new Promise(resolve => socket.addEventListener("open", resolve, { once: true }));

    const answers = new Map();
    const listeners = new Map();
    let lastId = 0;
    let isClosing = false;
    socket.addEventListener("close", () => {
        if (isClosing)
            return;

        console.error("The browser closed too early.");
        process.exit(1);
    });
    socket.addEventListener("message", ({ data }) => {
        const message = JSON.parse(data);
        listeners.get(message.method)?.(message.params);
        answers.get(message.id)?.(message.result ?? {});
        answers.delete(message.id);
    });

    function send(method, params = {}) {
        socket.send(JSON.stringify({ id: ++lastId, method, params }));
        return new Promise(resolve => answers.set(lastId, resolve));
    }

    /** The value of an expression in the page, once its promise is done when it is one; undefined when it fails. */
    async function read(expression) {
        return (await send("Runtime.evaluate", { expression, returnByValue: true, awaitPromise: true })).result?.value;
    }

    /** Waits until an expression in the page gives something and returns that; undefined when it takes longer than the time given. */
    async function until(expression, ms = Infinity) {
        for (const latest = Date.now() + ms; Date.now() < latest;) {
            const value = await read(expression);
            if (value)
                return value;

            await sleep(200);
        }
    }

    return {
        send,
        read,
        until,
        on: (method, listener) => listeners.set(method, listener),
        close: () => {
            isClosing = true;
            browser.kill();
        },
    };
}
