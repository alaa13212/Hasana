import assert from "node:assert/strict";
import { test } from "node:test";
import { wordPictures } from "../src/wordPictures.js";

const HEAD = "{\\rtf1\\ansi words ";

test("the bytes of each picture come in the order they stand, without the properties around them", () => {
    const rtf = `${HEAD}{\\*\\shppict{\\pict{\\*\\picprop\\shplid1025{\\sp{\\sn fLine}{\\sv 0}}}\\picw10\\pich10\\pngblip\\bliptag-1202{\\*\\blipuid 89504e47}89504e47\r\n0d0a}} more `
        + "{\\pict\\jpegblip ffd8\nffe0}}";

    const pictures = wordPictures(rtf);

    assert.deepEqual(pictures, [
        { type: "image/png", bytes: Uint8Array.of(0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a) },
        { type: "image/jpeg", bytes: Uint8Array.of(0xff, 0xd8, 0xff, 0xe0) },
    ]);
});

test("a copy for older readers does not count, and a drawing no browser shows keeps its place", () => {
    const rtf = `${HEAD}{\\*\\shppict{\\pict\\pngblip 8950}}{\\nonshppict{\\pict\\wmetafile8 0100}}{\\pict\\emfblip 0200}}`;

    assert.deepEqual(wordPictures(rtf), [{ type: "image/png", bytes: Uint8Array.of(0x89, 0x50) }, null]);
});

test("a text without pictures, and none, have none", () => {
    assert.deepEqual(wordPictures(`${HEAD}}`), []);
    assert.deepEqual(wordPictures(""), []);
});
