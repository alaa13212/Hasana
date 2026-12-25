/** How long a celebration plays, in seconds, and the last part of it, in which it fades. */
const LENGTH = 3;
const FADE = 0.36;

const COLOURS = ["#e23b32", "#f2a51d", "#1fa37a", "#2f7fd6", "#8a55d6", "#d9489c"];
const GOLDS = ["#fbbf2d", "#e09a12"];
const PETALS = ["#e85fae", "#f08bb8", "#a779e6", "#ef6a5a"];
const FULL_TURN = Math.PI * 2;

/** The parts of the high five's drawing: each hand moves on its own. */
const LEFT_HAND = "left";
const RIGHT_HAND = "right";

/** What draws each celebration on its stage, s seconds in. */
const SCENES = {
    confetti: drawConfetti,
    fireworks: drawFireworks,
    trophy: drawTrophy,
    goldstar: drawGoldStar,
    highfive: drawHighFive,
    balloons: drawBalloons,
    flowers: drawFlowers,
};

/** The celebrations drawn large, each with the parts of its drawing that move apart, or none for the whole drawing. */
const LARGE = { trophy: [], goldstar: [], highfive: [LEFT_HAND, RIGHT_HAND], flowers: [] };

let endCurrent = null;

/**
 * Plays the celebrations with these names together on the canvas, in place of what plays, and resolves once they are over: at their end, on Escape,
 * when another begins or when the canvas leaves the page. Plays nothing for someone who asks for reduced motion.
 */
export async function play(canvas, names) {
    endCurrent?.();
    if (matchMedia("(prefers-reduced-motion: reduce)").matches)
        return;

    let isOver = false;
    const removal = new AbortController();
    const end = () => {
        isOver = true;
        removal.abort();
        if (endCurrent === end)
            endCurrent = null;
    };
    endCurrent = end;
    window.addEventListener("keydown", event => {
        if (event.key !== "Escape" || event.isComposing)
            return;

        event.preventDefault();
        event.stopImmediatePropagation();
        end();
    }, { capture: true, signal: removal.signal });

    try {
        const large = names.filter(name => LARGE[name]);
        const pictures = await Promise.all(large.map(name => loadPictures(name, LARGE[name], removal.signal)));
        const stage = stageOf(canvas);
        const scenes = [
            ...names.filter(name => !LARGE[name]).map(name => ({ draw: SCENES[name], stage })),
            ...large.map((name, place) => ({ draw: SCENES[name], stage: partOfStage(stage, { place, count: large.length, pictures: pictures[place] }) })),
        ];
        const start = performance.now();
        while (!isOver && canvas.isConnected) {
            const second = (await nextFrame() - start) / 1000;
            if (second >= LENGTH)
                break;

            canvas.parentElement.style.opacity = within((LENGTH - second) / FADE);
            stage.context.clearRect(0, 0, stage.width, stage.height);
            scenes.forEach(scene => scene.draw(scene.stage, Math.max(0, second)));
        }
    } catch (error) {
        if (!isOver)
            throw error;
    } finally {
        end();
    }
}

/** Resolves once the page shows: at once unless its tab is hidden. */
export function whenShown() {
    return new Promise(resolve => {
        const check = () => {
            if (document.visibilityState === "hidden")
                return;

            document.removeEventListener("visibilitychange", check);
            resolve();
        };
        document.addEventListener("visibilitychange", check);
        check();
    });
}

/** The canvas as a scene draws on it: its size in page pixels, the middle of its width, and the size of what is drawn large. */
function stageOf(canvas) {
    const width = canvas.clientWidth;
    const height = canvas.clientHeight;
    const density = Math.min(2, devicePixelRatio || 1);
    canvas.width = width * density;
    canvas.height = height * density;
    const context = canvas.getContext("2d");
    context.scale(density, density);
    return { context, width, height, middle: width / 2, size: Math.min(width * 0.8, height * 0.5, Math.max(width, height) * 0.42) };
}

/** The stage for one of the large drawings that play side by side, each around the middle of its own part of the width. */
function partOfStage(stage, { place, count, pictures }) {
    return { ...stage, pictures, middle: stage.width * (place + 0.5) / count, size: Math.min(stage.size, stage.width * 0.8 / count) };
}

/** The drawing of a celebration as pictures: one for each of its parts, or a single one of the whole. Loading ends with the signal. */
async function loadPictures(name, parts, signal) {
    const response = await fetch(new URL(`../celebrations/${name}.svg`, import.meta.url), { signal: AbortSignal.any([signal, AbortSignal.timeout(LENGTH * 1000)]) });
    if (!response.ok)
        throw new Error(`The drawing of ${name} did not load.`);

    const text = await response.text();
    return Promise.all(parts.length === 0 ? [pictureOf(text)] : parts.map(part => pictureOf(partOf(text, part))));
}

function partOf(text, id) {
    const drawing = new DOMParser().parseFromString(text, "image/svg+xml").documentElement;
    drawing.replaceChildren(drawing.querySelector(`#${id}`));
    return new XMLSerializer().serializeToString(drawing);
}

function pictureOf(text) {
    return new Promise((resolve, reject) => {
        const image = new Image();
        const address = URL.createObjectURL(new Blob([text], { type: "image/svg+xml" }));
        image.onload = () => { URL.revokeObjectURL(address); resolve(image); };
        image.onerror = () => { URL.revokeObjectURL(address); reject(new Error("The drawing is not a picture.")); };
        image.src = address;
    });
}

/** The time of the next frame, or of a moment later in a page the browser draws no frames for. */
function nextFrame() {
    return new Promise(resolve => {
        const wait = setTimeout(() => { cancelAnimationFrame(frame); resolve(performance.now()); }, 500);
        const frame = requestAnimationFrame(now => { clearTimeout(wait); resolve(now); });
    });
}

function drawConfetti({ context, width, height }, s) {
    const scale = Math.min(1, Math.sqrt(width * height) / 900);
    const slowing = 2.1;
    for (let i = 0; i < 190; i++) {
        const time = s - scatter(i) * 0.35;
        if (time < 0)
            continue;

        const isFromStart = i % 2 === 1;
        const angle = (isFromStart ? 1 : -1) * (0.12 + 0.62 * scatter(i + 300));
        const speed = height * (1.1 + 1.5 * scatter(i + 600));
        const flown = (1 - Math.exp(-slowing * time)) / slowing;
        const x = (isFromStart ? -10 : width + 10) + speed * Math.sin(angle) * flown * Math.min(1.5, 0.55 + width / height * 0.6) + Math.sin(time * 4 + i) * 8;
        const y = height + 10 - speed * Math.cos(angle) * flown + height * 0.2 * time * time * (0.7 + 0.6 * scatter(i + 50));
        const size = (9 + 9 * scatter(i + 90)) * (0.65 + 0.45 * scale);
        placed(context, { x, y, turn: time * 3 * (scatter(i + 7) - 0.5) + i, tall: Math.cos(time * (5 + 5 * scatter(i + 8))) }, () => {
            context.fillStyle = COLOURS[i % COLOURS.length];
            context.fillRect(-size / 2, -size / 3, size, size * 0.66);
        });
    }
}

function drawFireworks({ context, width, height }, s) {
    const span = Math.min(width, height);
    const rising = 0.45;
    for (let i = 0; i < 7; i++) {
        const time = s - i * 0.3;
        if (time < 0)
            continue;

        const x = width * (0.14 + 0.72 * ((i * 0.382 + 0.36) % 1));
        const y = height * (0.16 + 0.34 * scatter(i + 4));
        const colour = COLOURS[i % COLOURS.length];
        if (time < rising) {
            const risen = easeOut(time / rising);
            line(context, { colour, thickness: 3 }, [x, height + (y - height) * risen], [x, height + (y - height) * Math.max(0, risen - 0.12)]);
            continue;
        }

        const progress = (time - rising) / 1.05;
        drawBurst(context, { x, y, radius: span * 0.3, progress, count: 26, colours: [colour, COLOURS[(i + 1) % COLOURS.length]], seed: i });
        drawBurst(context, { x, y, radius: span * 0.17, progress, count: 16, colours: ["#f2a51d", COLOURS[(i + 3) % COLOURS.length]], seed: i + 0.3 });
    }
}

function drawTrophy({ context, height, middle, size, pictures }, s) {
    const y = height * 0.44 + (1 - spring(s / 0.7)) * height * 0.7;
    placed(context, { x: middle, y, turn: s * 0.35 }, () => {
        context.globalAlpha = 0.34 * within((s - 0.45) * 3);
        context.fillStyle = GOLDS[0];
        for (let i = 0; i < 12; i++) {
            context.rotate(FULL_TURN / 12);
            context.beginPath();
            context.moveTo(0, 0);
            context.lineTo(-size * 0.14, -size * 1.05);
            context.lineTo(size * 0.14, -size * 1.05);
            context.fill();
        }
    });
    drawPicture(context, pictures[0], { x: middle, y, size, turn: Math.sin(within(s - 0.6, 1.2) * 9) * 0.07 * Math.exp(-s) });
    for (let i = 0; i < 14; i++) {
        const time = s - 0.7 - i * 0.11;
        if (time > 0 && time < 0.8) {
            const radius = size * 0.06 * Math.sin(time / 0.8 * Math.PI);
            drawStar(context, { x: middle + (scatter(i) - 0.5) * size * 1.5, y: y + (scatter(i + 40) - 0.5) * size * 1.3, radius, turn: time * 2, colour: GOLDS[i % 2] });
        }
    }
}

function drawGoldStar({ context, height, middle, size, pictures }, s) {
    const y = height * 0.43;
    const thrown = s - 0.45;
    drawRing(context, { x: middle, y, size, progress: thrown / 0.9 });
    drawRing(context, { x: middle, y, size, progress: (thrown - 0.25) / 0.9 });
    for (let i = 0; thrown > 0 && i < 22; i++) {
        const angle = i / 22 * FULL_TURN + 0.1;
        const reach = size * (0.3 + (0.6 + 0.7 * scatter(i)) * easeOut(thrown / 1.1));
        context.globalAlpha = within(2.3 - s);
        drawStar(context, {
            x: middle + reach * Math.cos(angle),
            y: y + reach * Math.sin(angle) + thrown * thrown * size * 0.12,
            radius: size * (0.04 + 0.05 * scatter(i + 3)),
            turn: thrown * 4 + i,
            colour: i % 3 ? GOLDS[0] : "#e8623a",
        });
    }
    context.globalAlpha = 1;
    const landing = s / 0.65;
    drawPicture(context, pictures[0], { x: middle, y, size: size * Math.max(0.01, spring(landing)) * (1 + 0.04 * Math.sin(s * 7)), turn: (1 - easeOut(landing)) * -5 + Math.sin(s * 5) * 0.06 });
}

/** Two hands swing up from the sides, stretch as they gather speed, clap in the middle and spring apart a little. */
function drawHighFive({ context, width, height, middle, size, pictures }, s) {
    const clapAt = 0.5;
    const y = height * 0.44;
    const since = s - clapAt;
    if (since > 0) {
        const above = y - size * 0.12;
        drawBurst(context, { x: middle, y: above, radius: size * 0.98, progress: since / 0.85, count: 18, colours: ["#f2a51d", "#e23b32", "#2f7fd6"], seed: 0.2 });
        drawBurst(context, { x: middle, y: above, radius: size * 1.25, progress: (since - 0.22) / 0.95, count: 22, colours: COLOURS, seed: 0.5 });
        drawRing(context, { x: middle, y: above, size, progress: since / 0.7 });
    }

    const away = 1 - within(s / clapAt) ** 2.4;
    const recoil = since > 0 ? Math.abs(Math.sin(since * 7)) * Math.exp(-since * 3.2) : 0;
    const squeeze = since > 0 ? 1 + 0.12 * Math.exp(-since * 9) : 1;
    [RIGHT_HAND, LEFT_HAND].forEach(side => {
        const direction = side === LEFT_HAND ? -1 : 1;
        drawPicture(context, pictures[side === LEFT_HAND ? 0 : 1], {
            x: middle + direction * (away * width * 0.6 + recoil * size * 0.09),
            y: y + away * height * 0.3,
            size: size * squeeze,
            turn: direction * (away * 1.1 + recoil * 0.14),
        });
    });
}

function drawBalloons({ context, width, height }, s) {
    const span = Math.min(width, height);
    const count = 20;
    for (let i = 0; i < count; i++) {
        const time = s - scatter(i + 30) * 0.7;
        if (time < 0)
            continue;

        const radius = span * (0.05 + 0.045 * scatter(i + 2));
        const x = width * ((i + 0.5) / count) + Math.sin(time * 2.2 + i) * span * 0.03;
        const y = height + radius * 3 - (height * 1.35 + radius * 5) * (time / 2.5) * (0.75 + 0.5 * scatter(i + 5));
        placed(context, { x, y }, () => {
            context.strokeStyle = "#8b949e";
            context.lineWidth = 1.5;
            context.beginPath();
            context.moveTo(0, radius * 1.25);
            context.quadraticCurveTo(Math.sin(time * 4 + i) * radius * 0.5, radius * 2.2, 0, radius * 3.2);
            context.stroke();
            context.fillStyle = COLOURS[(i * 5 + 1) % COLOURS.length];
            oval(context, { x: 0, y: 0, wide: radius, tall: radius * 1.22, turn: Math.sin(time * 2 + i) * 0.1 });
            context.beginPath();
            context.moveTo(-radius * 0.18, radius * 1.42);
            context.lineTo(radius * 0.18, radius * 1.42);
            context.lineTo(0, radius * 1.1);
            context.fill();
            context.fillStyle = "#fff8";
            oval(context, { x: -radius * 0.35, y: -radius * 0.5, wide: radius * 0.18, tall: radius * 0.3, turn: 0.4 });
        });
    }
}

function drawFlowers({ context, width, height, middle, size, pictures }, s) {
    for (let i = 0; i < 46; i++) {
        const time = s - 0.3 - scatter(i) * 1.1;
        if (time < 0)
            continue;

        const x = width * scatter(i + 20) + Math.sin(time * 3 + i) * 24;
        const y = -20 + height * 0.62 * time * (0.7 + 0.5 * scatter(i + 70));
        placed(context, { x, y, turn: time * 2.4 + i, tall: 0.55 + 0.4 * Math.cos(time * 5 + i) }, () => {
            context.fillStyle = PETALS[i % PETALS.length];
            oval(context, { x: 0, y: 0, wide: 9 + 5 * scatter(i + 3), tall: 6 + 3 * scatter(i + 3), turn: 0 });
        });
    }
    drawPicture(context, pictures[0], { x: middle, y: height * 0.45 + (1 - spring(s / 0.8)) * height * 0.7, size, turn: Math.sin(s * 3.2) * 0.05 });
}

/** Sparks flying out from a point, for a progress between 0 and 1, and falling as they fade. */
function drawBurst(context, { x, y, radius, progress, count, colours, seed }) {
    if (progress <= 0 || progress >= 1)
        return;

    const fallen = progress * progress * radius * 0.22;
    context.globalAlpha = within(1.6 * (1 - progress));
    for (let i = 0; i < count; i++) {
        const angle = i / count * FULL_TURN + seed;
        const far = radius * (0.75 + 0.35 * scatter(i + seed * 9)) * easeOut(progress);
        const near = far * (1 - 0.45 * (1 - progress));
        const at = reach => [x + reach * Math.cos(angle), y + reach * Math.sin(angle) + fallen];
        line(context, { colour: colours[i % colours.length], thickness: Math.max(2, radius * 0.022) }, at(near), at(far));
    }
    context.globalAlpha = 1;
}

/** A ring growing from a point and thinning out, for a progress between 0 and 1. */
function drawRing(context, { x, y, size, progress }) {
    if (progress <= 0 || progress >= 1)
        return;

    context.globalAlpha = 1 - progress;
    context.strokeStyle = "#f2a51d";
    context.lineWidth = size * 0.05 * (1 - progress) + 1;
    context.beginPath();
    context.arc(x, y, size * (0.37 + 0.78 * easeOut(progress)), 0, FULL_TURN);
    context.stroke();
    context.globalAlpha = 1;
}

function drawStar(context, { x, y, radius, turn, colour }) {
    placed(context, { x, y, turn }, () => {
        context.beginPath();
        for (let i = 0; i < 10; i++) {
            const angle = -Math.PI / 2 + i * Math.PI / 5;
            const reach = i % 2 ? radius * 0.47 : radius;
            context.lineTo(reach * Math.cos(angle), reach * Math.sin(angle));
        }
        context.closePath();
        context.fillStyle = colour;
        context.fill();
    });
}

function drawPicture(context, picture, { x, y, size, turn }) {
    placed(context, { x, y, turn }, () => context.drawImage(picture, -size / 2, -size / 2, size, size));
}

function line(context, { colour, thickness }, from, to) {
    context.strokeStyle = colour;
    context.lineWidth = thickness;
    context.lineCap = "round";
    context.beginPath();
    context.moveTo(...from);
    context.lineTo(...to);
    context.stroke();
}

function oval(context, { x, y, wide, tall, turn }) {
    context.beginPath();
    context.ellipse(x, y, wide, tall, turn, 0, FULL_TURN);
    context.fill();
}

/** Draws with the point as the origin, turned, and with heights scaled by tall. */
function placed(context, { x, y, turn = 0, tall = 1 }, draw) {
    context.save();
    context.translate(x, y);
    context.rotate(turn);
    context.scale(1, tall);
    draw();
    context.restore();
}

/** A number from 0 to 1 that looks random and is the same for the same seed, so a piece keeps its place from frame to frame. */
function scatter(seed) {
    const wave = Math.sin(seed * 127.1 + 11.7) * 43758.5453;
    return wave - Math.floor(wave);
}

function within(value, most = 1) {
    return Math.max(0, Math.min(most, value));
}

function easeOut(progress) {
    return 1 - (1 - within(progress)) ** 3;
}

/** Goes from 0 to 1 and a little past it before it settles. */
function spring(progress) {
    const left = within(progress) - 1;
    return 1 + 2.7 * left ** 3 + 1.7 * left ** 2;
}
