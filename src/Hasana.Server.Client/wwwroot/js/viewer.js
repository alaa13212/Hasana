import { DRAG_THRESHOLD_PX } from "./page.js";

const LINK = "a[data-viewer]";
const STAGE = "[data-viewer-stage]";
const PICTURE = "img[data-file]";
const PLAYER = "video[data-file], audio[data-file]";
const TEXT = "[data-viewer-text]";
const FORM = "[data-viewer-form]";
/** Marks an open file that holds what is not saved, which only the page may leave. */
const HELD = "[data-viewer-held]";
const WIDE_TEXT = `${TEXT}[data-wide]`;

/** What the arrow keys belong to while it has focus. */
const ARROW_USERS = `${PLAYER}, input, ${FORM}, ${WIDE_TEXT}:focus-visible`;

/** How far a finger goes sideways to move to another file. */
const SWIPE_PX = 60;

/** The least a swipe goes sideways for each pixel it goes up or down. */
const SWIPE_SLANT = 1.5;

/** The longest wait between the two taps of a double tap, and how far apart they may land. */
const DOUBLE_TAP_MS = 300;
const DOUBLE_TAP_PX = 30;

/** How tall the controls along the bottom of a video are, where a finger drags the time and not the file. */
const VIDEO_CONTROLS_PX = 72;

const FITTED = 1;
const MAX_SCALE = 8;

/** How far a tap zooms a picture that is no larger than it already shows. */
const SMALL_PICTURE_SCALE = 2;

/** The least a full size exceeds the fitted one to count as larger. */
const LARGER_BY = 1.05;

const WHEEL_SPEED = 0.002;

/** How near the second a player stopped at it counts as going on from there. */
const RENEWED_WITHIN_S = 0.5;

/** How near in the file, and how soon after a renewal, a second error counts as the same one. */
const SAME_ERROR_WITHIN_S = 1;
const SAME_ERROR_WITHIN_MS = 60_000;

/**
 * Opens the viewer for clicks on links to viewable files and takes the keys, touches and history of its dialog, until the
 * returned handle's remove is called.
 */
export function attach(dialogId, listener) {
    const dialog = document.getElementById(dialogId);
    const removal = new AbortController();
    const zoom = watchZoom(dialog);
    let origin = null;
    let openedAt = null;
    let isLeaving = false;
    let isReturning = false;

    const listen = (target, type, handle, options) => target.addEventListener(type, handle, { signal: removal.signal, ...options });
    const isRightToLeft = () => getComputedStyle(dialog).direction === "rtl";
    /** Moves towards a side of the screen: the next file is at the end of the line, on the left in Arabic. */
    const moveTowards = isToRight => listener.invokeMethodAsync("MoveAsync", isToRight === isRightToLeft() ? -1 : 1);

    function show() {
        if (dialog.open)
            return;

        origin ??= document.activeElement;
        openedAt = location.href;
        isLeaving = false;
        dialog.showModal();
        history.pushState({ ...history.state }, "");
    }

    function leave() {
        if (!dialog.open || isLeaving)
            return;

        isLeaving = true;
        history.back();
    }

    const isHeld = () => !isLeaving && dialog.querySelector(HELD) !== null;

    /** Leaves as the person asks, by way of the page when the open file is held. */
    function askToLeave() {
        if (isHeld())
            listener.invokeMethodAsync("LeaveAsync");
        else
            leave();
    }

    function close() {
        const returned = origin;
        origin = null;
        openedAt = null;
        if (dialog.open)
            dialog.close();

        focusAgain(returned);
        listener.invokeMethodAsync("CloseAsync");
    }

    /** Marks text wider than its pane, where a finger and the arrow keys go sideways through the text. */
    function markWideText() {
        for (const text of dialog.querySelectorAll(TEXT))
            text.toggleAttribute("data-wide", text.scrollWidth > text.clientWidth);
    }

    function keepFocus() {
        if (dialog.open && !dialog.contains(document.activeElement))
            dialog.focus({ preventScroll: true });
    }

    listen(document, "click", event => {
        const link = event.target.closest?.(LINK);
        if (!link || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey)
            return;

        event.preventDefault();
        event.stopPropagation();
        origin = link;
        listener.invokeMethodAsync("OpenAsync", Number(link.dataset.viewer));
    }, { capture: true });

    listen(window, "historystep", event => {
        if (isReturning) {
            isReturning = false;
            event.preventDefault();
            return;
        }

        if (!dialog.open)
            return;

        if (location.href === openedAt) {
            event.preventDefault();
            if (isHeld()) {
                history.pushState({ ...history.state }, "");
                askToLeave();
                return;
            }
        }

        close();
    });

    listen(dialog, "cancel", event => {
        event.preventDefault();
        askToLeave();
    });

    listen(dialog, "close", () => {
        if (openedAt === null)
            return;

        if (isHeld()) {
            dialog.showModal();
            askToLeave();
            return;
        }

        if (!isLeaving) {
            isReturning = true;
            history.back();
        }

        close();
    });

    listen(window, "resize", markWideText);
    const drawn = new MutationObserver(markWideText);
    drawn.observe(dialog, { childList: true, subtree: true });

    listen(document, "keydown", event => {
        const isArrow = event.key === "ArrowLeft" || event.key === "ArrowRight";
        if (!dialog.open || !isArrow || event.ctrlKey || event.metaKey || event.altKey || event.shiftKey || event.target.closest?.(ARROW_USERS))
            return;

        event.preventDefault();
        moveTowards(event.key === "ArrowRight");
    });

    const stopSwipes = watchSwipes(dialog, zoom, moveTowards);
    const stopPlayers = watchLoading(dialog, id => listener.invokeMethodAsync("FailAsync", id));

    return {
        show,
        keepFocus,
        leave,
        close,
        remove() {
            removal.abort();
            drawn.disconnect();
            zoom.remove();
            stopSwipes();
            stopPlayers();
        }
    };
}

/** Returns focus to what opened the viewer, or to the link that took its place when the page was drawn again. */
function focusAgain(origin) {
    const target = origin?.isConnected ? origin : document.querySelector(`a[data-viewer="${origin?.dataset?.viewer}"]`);
    target?.focus({ preventScroll: true });
}

/** Marks pictures that have loaded, renews players whose signed link ended, and reports a file that cannot show; returns what stops it. */
function watchLoading(dialog, fail) {
    const removal = new AbortController();
    const players = new WeakMap();
    const stateOf = player => {
        if (!players.has(player))
            players.set(player, { isLoaded: false, isPlaying: false, isRenewing: false, time: 0, renewal: null });

        return players.get(player);
    };
    const on = (type, selector, handle) => dialog.addEventListener(type, event => {
        if (event.target.matches?.(selector))
            handle(event.target);
    }, { signal: removal.signal, capture: true });

    /** Whether the player already stopped here and was renewed for it: the file is damaged, not its link ended. */
    const isRepeated = ({ renewal, time }) =>
        renewal !== null && Math.abs(time - renewal.time) <= SAME_ERROR_WITHIN_S && Date.now() - renewal.at < SAME_ERROR_WITHIN_MS;

    /** Asks for the file at Hasana's own address again and goes on from the same second at the same speed. */
    function renew(player, state) {
        state.isRenewing = true;
        state.renewal = { time: state.time, at: Date.now() };
        player.defaultPlaybackRate = player.playbackRate;
        player.load();
    }

    on("load", PICTURE, picture => picture.dataset.loaded = "");
    on("error", PICTURE, picture => fail(Number(picture.dataset.file)));
    on("error", PLAYER, player => {
        const state = stateOf(player);
        if (state.isLoaded && !state.isRenewing && !isRepeated(state))
            renew(player, state);
        else
            fail(Number(player.dataset.file));
    });
    on("loadedmetadata", PLAYER, player => {
        const state = stateOf(player);
        if (state.isRenewing) {
            player.currentTime = state.time;
            if (state.isPlaying)
                player.play().catch(() => { });

            return;
        }

        state.isLoaded = true;
        if (player.dataset.hasPicture !== undefined && player.videoWidth === 0)
            fail(Number(player.dataset.file));
    });
    on("play", PLAYER, player => stateOf(player).isPlaying = true);
    on("pause", PLAYER, player => {
        const state = stateOf(player);
        if (!state.isRenewing && !player.error)
            state.isPlaying = false;
    });
    on("seeking", PLAYER, player => {
        const state = stateOf(player);
        if (!state.isRenewing)
            state.time = player.currentTime;
    });
    on("timeupdate", PLAYER, player => {
        const state = stateOf(player);
        if (player.error || player.readyState < HTMLMediaElement.HAVE_CURRENT_DATA)
            return;

        if (state.isRenewing && player.currentTime < state.time - RENEWED_WITHIN_S)
            return;

        state.isRenewing = false;
        state.time = player.currentTime;
    });
    return () => removal.abort();
}

/** Keeps how far the open picture is zoomed and moved, and zooms it with the wheel. */
function watchZoom(dialog) {
    const removal = new AbortController();
    let picture = null;
    let scale = FITTED;
    let x = 0;
    let y = 0;

    /** The open picture, fitted anew when it is not the one last zoomed; null when no picture is open. */
    function current() {
        const shown = dialog.querySelector(PICTURE);
        if (shown !== picture) {
            picture = shown;
            scale = FITTED;
            x = 0;
            y = 0;
        }

        return picture;
    }

    /** The scale at which a point of the picture is a point of the screen. */
    function fullScale() {
        return picture.naturalWidth / picture.offsetWidth;
    }

    function draw() {
        const stage = picture.closest(STAGE);
        const spareX = Math.max(0, (picture.offsetWidth * scale - stage.clientWidth) / 2);
        const spareY = Math.max(0, (picture.offsetHeight * scale - stage.clientHeight) / 2);
        x = Math.min(spareX, Math.max(-spareX, x));
        y = Math.min(spareY, Math.max(-spareY, y));
        picture.style.transform = scale === FITTED ? "" : `translate(${x}px, ${y}px) scale(${scale})`;
        picture.toggleAttribute("data-zoomed", scale !== FITTED);
    }

    /** Zooms by factor, keeping the point of the picture under the pointer where it is. */
    function zoomBy(factor, point) {
        if (!current())
            return;

        const box = picture.closest(STAGE).getBoundingClientRect();
        const fromCentreX = point.x - box.left - box.width / 2;
        const fromCentreY = point.y - box.top - box.height / 2;
        const wanted = Math.min(Math.max(MAX_SCALE, fullScale()), Math.max(FITTED, scale * factor));
        x = fromCentreX - (fromCentreX - x) * wanted / scale;
        y = fromCentreY - (fromCentreY - y) * wanted / scale;
        scale = wanted;
        draw();
    }

    /** Changes between fitted and full size around point. */
    function toggle(point) {
        if (!current())
            return;

        if (scale !== FITTED) {
            zoomBy(FITTED / scale, point);
            return;
        }

        const full = fullScale();
        zoomBy(full > LARGER_BY ? full : SMALL_PICTURE_SCALE, point);
    }

    function pan(dx, dy) {
        if (!current())
            return;

        x += dx;
        y += dy;
        draw();
    }

    dialog.addEventListener("wheel", event => {
        if (!event.target.closest(STAGE) || !current())
            return;

        event.preventDefault();
        zoomBy(Math.exp(-event.deltaY * WHEEL_SPEED), { x: event.clientX, y: event.clientY });
    }, { signal: removal.signal, passive: false });

    return { zoomBy, toggle, pan, isZoomed: () => current() !== null && scale !== FITTED, remove: () => removal.abort() };
}

/** Moves between files on a swipe, and pinches, drags and taps the open picture; returns what stops it. */
function watchSwipes(dialog, zoom, moveTowards) {
    const removal = new AbortController();
    const listen = (type, handle) => dialog.addEventListener(type, handle, { signal: removal.signal });
    const pointers = new Map();
    let start = null;
    let hasMoved = false;
    let hasPinched = false;
    let lastTap = null;

    const pointOf = event => ({ x: event.clientX, y: event.clientY });
    const between = (one, other) => ({ x: (one.x + other.x) / 2, y: (one.y + other.y) / 2 });
    const distance = (one, other) => Math.hypot(one.x - other.x, one.y - other.y);

    function isGesture(event) {
        if (!event.target.closest(STAGE) || event.target.closest("a, button, input, audio") || event.button !== 0)
            return false;

        if (event.target.closest(FORM) || event.target.closest(WIDE_TEXT) || event.pointerType === "mouse" && event.target.closest(TEXT))
            return false;

        const video = event.target.closest("video");
        return !video || event.clientY < video.getBoundingClientRect().bottom - VIDEO_CONTROLS_PX;
    }

    listen("pointerdown", event => {
        if (!isGesture(event))
            return;

        pointers.set(event.pointerId, pointOf(event));
        if (pointers.size === 1) {
            start = pointOf(event);
            hasMoved = false;
            hasPinched = false;
        }
    });

    listen("pointermove", event => {
        const before = pointers.get(event.pointerId);
        if (!before)
            return;

        const now = pointOf(event);
        if (pointers.size === 2) {
            const other = [...pointers].find(([id]) => id !== event.pointerId)[1];
            const middle = between(now, other);
            const earlier = between(before, other);
            hasPinched = true;
            zoom.pan(middle.x - earlier.x, middle.y - earlier.y);
            zoom.zoomBy(distance(now, other) / Math.max(1, distance(before, other)), middle);
        } else if (hasMoved || distance(now, start) > DRAG_THRESHOLD_PX) {
            if (!hasMoved)
                event.target.closest(STAGE)?.setPointerCapture(event.pointerId);

            hasMoved = true;
            if (zoom.isZoomed())
                zoom.pan(now.x - before.x, now.y - before.y);
        }

        pointers.set(event.pointerId, now);
    });

    listen("pointerup", event => {
        if (!pointers.delete(event.pointerId) || pointers.size > 0 || hasPinched)
            return;

        const end = pointOf(event);
        if (hasMoved)
            swipe(event, end);
        else
            tap(event, end);
    });

    listen("pointercancel", event => pointers.delete(event.pointerId));

    function swipe(event, end) {
        const dx = end.x - start.x;
        if (event.pointerType === "mouse" || zoom.isZoomed() || Math.abs(dx) < SWIPE_PX || Math.abs(dx) < Math.abs(end.y - start.y) * SWIPE_SLANT)
            return;

        moveTowards(dx < 0);
    }

    function tap(event, end) {
        if (!event.target.closest(PICTURE))
            return;

        const isSecond = lastTap && event.timeStamp - lastTap.at < DOUBLE_TAP_MS && distance(end, lastTap) < DOUBLE_TAP_PX;
        lastTap = isSecond ? null : { ...end, at: event.timeStamp };
        if (event.pointerType === "mouse" || isSecond)
            zoom.toggle(end);
    }

    return () => removal.abort();
}
