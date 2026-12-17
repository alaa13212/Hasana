const EMAIL = { width: 480, height: 144 };
const FAVICON = 64;
const HOME_ICON = 180;
const VECTOR_SIZE = 512;
const UNSIZED = { width: 300, height: 150 };
const HOME_ICON_BACKGROUND = "#ffffff";

/**
 * The file picked in input, with the PNG pictures drawn from it, and forgets the pick. A file over sizeLimit is not read; one
 * that does not draw comes back without content.
 */
export async function readLogo(input, sizeLimit) {
    const file = input.files?.[0];
    if (!file)
        return null;

    input.value = "";
    if (file.size > sizeLimit)
        return { isTooLarge: true };

    const bytes = new Uint8Array(await file.arrayBuffer());
    const isPng = bytes[0] === 0x89 && bytes[1] === 0x50;
    const type = isPng ? "image/png" : "image/svg+xml";
    try {
        const picture = await load(isPng ? new Blob([bytes], { type }) : sized(bytes, type));
        const content = base64(bytes);
        return {
            content,
            emailPng: fitted(picture, EMAIL, isPng),
            favicon: squared(picture, FAVICON),
            homeIcon: squared(picture, HOME_ICON, HOME_ICON_BACKGROUND),
            preview: `data:${type};base64,${content}`,
        };
    } catch {
        return { content: null };
    }
}

/** Gives the page the brand style sheet and icons. */
export function apply({ css, favicon, homeIcon }) {
    document.getElementById("brand-style").textContent = css;
    document.getElementById("brand-favicon").href = favicon;
    document.getElementById("brand-home-icon").href = homeIcon;
}

/** An SVG with a size of its own, large enough to draw sharply. */
function sized(bytes, type) {
    const document = new DOMParser().parseFromString(new TextDecoder().decode(bytes), type);
    const root = document.documentElement;
    const box = root.viewBox?.baseVal;
    const width = box?.width || parseFloat(root.getAttribute("width")) || UNSIZED.width;
    const height = box?.height || parseFloat(root.getAttribute("height")) || UNSIZED.height;
    const scale = VECTOR_SIZE / Math.max(width, height);
    if (!box?.width)
        root.setAttribute("viewBox", `0 0 ${width} ${height}`);
    root.setAttribute("width", width * scale);
    root.setAttribute("height", height * scale);
    return new Blob([new XMLSerializer().serializeToString(document)], { type });
}

function load(blob) {
    return new Promise((resolve, reject) => {
        const image = new Image();
        const address = URL.createObjectURL(blob);
        image.onload = () => { URL.revokeObjectURL(address); resolve(image); };
        image.onerror = () => { URL.revokeObjectURL(address); reject(new Error("Not a picture.")); };
        image.src = address;
    });
}

/** The picture within the bounds, its shape kept; a PNG is never enlarged. */
function fitted(picture, bounds, isPng) {
    const scale = Math.min(bounds.width / picture.width, bounds.height / picture.height, isPng ? 1 : Infinity);
    const width = Math.max(1, Math.round(picture.width * scale));
    const height = Math.max(1, Math.round(picture.height * scale));
    return drawn(width, height, context => context.drawImage(picture, 0, 0, width, height));
}

/** The whole picture in the middle of a square. */
function squared(picture, size, background) {
    const scale = Math.min(size / picture.width, size / picture.height);
    const width = picture.width * scale;
    const height = picture.height * scale;
    return drawn(size, size, context => {
        if (background) {
            context.fillStyle = background;
            context.fillRect(0, 0, size, size);
        }
        context.drawImage(picture, (size - width) / 2, (size - height) / 2, width, height);
    });
}

function drawn(width, height, draw) {
    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    draw(canvas.getContext("2d"));
    return canvas.toDataURL("image/png").split(",")[1];
}

function base64(bytes) {
    let text = "";
    for (const byte of bytes)
        text += String.fromCharCode(byte);
    return btoa(text);
}
