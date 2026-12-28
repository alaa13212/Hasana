/** Lets a person move and zoom a picture inside a square stage and draws the part it shows. */

/** The side of the drawn part, in pixels. */
const SIDE = 512;
const QUALITY = 0.92;
const MAX_ZOOM = 5;
const BACKGROUND = "#ffffff";

/** How far an arrow key moves the picture, in parts of the stage, and with Shift. */
const STEP = 0.05;
const FINE_STEP = 0.01;
const ZOOM_STEP = 1.1;
const WHEEL_RATE = 0.0015;

const ARROWS = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] };

/** The picture on each stage: where its top left corner is, in parts of the stage, how far it is zoomed in, and what is held. */
const crops = new WeakMap();

/** Puts the file picked in input on the stage and forgets the pick. */
export async function open(input, stage, sizeLimit) {
    const file = input.files?.[0];
    if (!file)
        return { isNothing: true };

    input.value = "";
    if (file.type === "image/svg+xml" || /\.svgz?$/i.test(file.name))
        return { isSvg: true };

    if (file.size > sizeLimit)
        return { isTooLarge: true };

    clear(stage);
    const picture = stage.querySelector("img");
    const address = URL.createObjectURL(file);
    try {
        picture.src = address;
        await picture.decode();
    } catch {
        picture.removeAttribute("src");
        URL.revokeObjectURL(address);
        return {};
    }

    start(stage, { picture, address });
    return { isShown: true };
}

/** The part of the picture the stage shows, as the bytes of a JPEG; null when the stage has none. */
export async function draw(stage) {
    const crop = crops.get(stage);
    if (!crop)
        return null;

    const canvas = document.createElement("canvas");
    canvas.width = canvas.height = SIDE;
    const context = canvas.getContext("2d");
    context.fillStyle = BACKGROUND;
    context.fillRect(0, 0, SIDE, SIDE);
    context.imageSmoothingQuality = "high";
    const { width, height } = sizeOf(crop);
    context.drawImage(crop.picture, crop.x * SIDE, crop.y * SIDE, width * SIDE, height * SIDE);
    const drawn = await new Promise(resolve => canvas.toBlob(resolve, "image/jpeg", QUALITY));
    return drawn && new Uint8Array(await drawn.arrayBuffer());
}

/** Takes the picture off the stage; whether there was one. */
export function clear(stage) {
    const crop = crops.get(stage);
    if (!crop)
        return false;

    crop.listening.abort();
    crop.picture.removeAttribute("src");
    URL.revokeObjectURL(crop.address);
    return crops.delete(stage);
}

/** Shows the middle of the picture as large as fills the stage, and follows pointers, wheel, keys and the zoom slider. */
function start(stage, { picture, address }) {
    const listening = new AbortController();
    const slider = document.getElementById(stage.dataset.zoom);
    const crop = { stage, picture, address, slider, listening, zoom: 1, x: 0, y: 0, pointers: new Map() };
    crops.set(stage, crop);
    const { width, height } = sizeOf(crop);
    crop.x = (1 - width) / 2;
    crop.y = (1 - height) / 2;
    slider.min = 1;
    slider.max = MAX_ZOOM;
    show(crop);

    const { signal } = listening;
    stage.addEventListener("pointerdown", event => hold(crop, event), { signal });
    stage.addEventListener("pointermove", event => drag(crop, event), { signal });
    for (const end of ["pointerup", "pointercancel", "lostpointercapture"])
        stage.addEventListener(end, event => crop.pointers.delete(event.pointerId), { signal });

    stage.addEventListener("wheel", event => {
        event.preventDefault();
        zoomTo(crop, crop.zoom * Math.exp(-event.deltaY * WHEEL_RATE), placeOf(crop, event));
    }, { signal, passive: false });
    stage.addEventListener("keydown", event => press(crop, event), { signal });
    slider.addEventListener("input", () => zoomTo(crop, Number(slider.value)), { signal });
}

function hold(crop, event) {
    if (event.button !== 0)
        return;

    crop.stage.setPointerCapture(event.pointerId);
    crop.pointers.set(event.pointerId, placeOf(crop, event));
}

/** Moves the picture with one pointer; with two, also zooms it by how far they move apart. */
function drag(crop, event) {
    const { pointers } = crop;
    if (!pointers.has(event.pointerId))
        return;

    const before = middleOf(pointers);
    pointers.set(event.pointerId, placeOf(crop, event));
    const after = middleOf(pointers);
    crop.x += after.x - before.x;
    crop.y += after.y - before.y;
    zoomTo(crop, before.spread > 0 ? crop.zoom * after.spread / before.spread : crop.zoom, after);
}

function press(crop, event) {
    if (event.ctrlKey || event.metaKey || event.altKey)
        return;

    const arrow = ARROWS[event.key];
    if (arrow) {
        const step = event.shiftKey ? FINE_STEP : STEP;
        crop.x += arrow[0] * step;
        crop.y += arrow[1] * step;
        show(crop);
    } else if (event.key === "+" || event.key === "=")
        zoomTo(crop, crop.zoom * ZOOM_STEP);
    else if (event.key === "-")
        zoomTo(crop, crop.zoom / ZOOM_STEP);
    else
        return;

    event.preventDefault();
}

/** Zooms the picture and keeps what is at the place, the middle of the stage unless given, where it is. */
function zoomTo(crop, zoom, place = { x: 0.5, y: 0.5 }) {
    const next = Math.min(MAX_ZOOM, Math.max(1, zoom));
    const rate = next / crop.zoom;
    crop.x = place.x - (place.x - crop.x) * rate;
    crop.y = place.y - (place.y - crop.y) * rate;
    crop.zoom = next;
    show(crop);
}

/** Draws the picture where it is, brought back to where it covers the whole stage. */
function show(crop) {
    const { width, height } = sizeOf(crop);
    crop.x = Math.min(0, Math.max(1 - width, crop.x));
    crop.y = Math.min(0, Math.max(1 - height, crop.y));
    const { style } = crop.picture;
    style.width = `${width * 100}%`;
    style.height = `${height * 100}%`;
    style.transform = `translate(${crop.x / width * 100}%, ${crop.y / height * 100}%)`;
    crop.slider.value = crop.zoom;
}

/** The size of the zoomed picture, in parts of the stage. */
function sizeOf({ picture, zoom }) {
    const shorter = Math.min(picture.naturalWidth, picture.naturalHeight);
    return { width: picture.naturalWidth / shorter * zoom, height: picture.naturalHeight / shorter * zoom };
}

/** Where on the stage an event is, in parts of the stage. */
function placeOf({ stage }, event) {
    const box = stage.getBoundingClientRect();
    return { x: (event.clientX - box.left) / box.width, y: (event.clientY - box.top) / box.height };
}

/** The middle between the pointers, and how far apart the first two are; none for one pointer. */
function middleOf(pointers) {
    const [first, second = first] = pointers.values();
    return { x: (first.x + second.x) / 2, y: (first.y + second.y) / 2, spread: Math.hypot(first.x - second.x, first.y - second.y) };
}
