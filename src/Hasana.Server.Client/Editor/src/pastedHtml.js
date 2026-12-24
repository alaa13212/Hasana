import { openedAddresses } from "./links.js";
import { wordPictures } from "./wordPictures.js";

/** Marks the HTML that this editor puts on the clipboard. */
const OWN = "data-hasana-text";
/** The least bytes of a picture written inside a page that is more than a spacer. */
const LEAST_PICTURE_BYTES = 256;
const ENDINGS = {
    "image/png": "png", "image/jpeg": "jpg", "image/gif": "gif", "image/webp": "webp", "image/bmp": "bmp", "image/avif": "avif", "image/svg+xml": "svg",
};
/** What a page holds beside its text; the picture of a tick box stands in the list items of Google Docs. */
const NO_TEXT = "style, script, meta, link, title, xml, input, select, textarea, button, svg, canvas, iframe, object, video, audio, noscript, template, colgroup, li[role=checkbox] img";
const HEADINGS = "h1, h2, h3, h4, h5, h6";
const BLOCKS = `p, div, li, ul, ol, dl, dt, dd, blockquote, pre, table, ${HEADINGS}`;
const FORMATTED = `${HEADINGS}, strong, em, del, a, ul, ol, table, blockquote, img, pre, code, hr`;
/** The attributes that carry meaning, by the tag they stand on. */
const KEPT = { A: ["href"], OL: ["start"], PRE: ["data-language"], IMG: ["data-address", "alt"] };
const LANGUAGE = /(?:^|\s)(?:language-|lang-|highlight-source-)([\w+#-]+)/;
const LIST_LEVEL = /mso-list:\s*\S+\s+level(\d+)/i;
const LIST_MARK = /mso-list:\s*ignore/i;
const NUMBERED = /^[\p{L}\p{N}]+[.)]/u;
const LOCAL_FILE = /^(?:file|cid|blob|webkit-fake-url):/i;
const PICTURE_DATA = /^data:image\//i;
/** The pictures and files in HTML copied from this editor. */
const OWN_FILES = 'img, [data-mention^="hasana:attachment/" i]';

/** Marks HTML as copied from this editor. */
export function markOwn(element) {
    element.setAttribute(OWN, "");
}

/**
 * The HTML that Word, Google Docs, Asana or a web page put on the clipboard, with only what Rich text can say, whether that is more than words, and
 * whether it is one table; HTML copied from this editor as it is. A picture whose bytes came along, in the HTML or in rtf, is given to keepPicture,
 * which answers its address; one that is only an address elsewhere becomes a link, and nothing is fetched. leaveOut runs for each picture that
 * cannot be read, and for each picture or file of a text that does not take them.
 */
export function cleanHtml(html, { rtf, linkSchemes, filePath, canTakeFiles, keepPicture, leaveOut }) {
    const page = new DOMParser().parseFromString(html, "text/html");
    const { body } = page;
    const all = selector => [...body.querySelectorAll(selector)];
    if (body.querySelector(`[${OWN}]`)) {
        const isTable = isOneTable(body);
        const left = canTakeFiles ? [] : all(OWN_FILES);
        left.forEach(file => {
            file.remove();
            leaveOut();
        });
        return { html: left.length > 0 ? body.innerHTML : html, isFormatted: true, isTable };
    }

    all(NO_TEXT).forEach(element => element.remove());
    removeComments(page);
    all("*").filter(element => element.tagName.includes(":")).forEach(unwrap);
    all("[role=heading]").forEach(element => rename(element, `h${Math.min(6, Number(element.ariaLevel) || 1)}`));
    makeWordLists(page);
    makeWordQuotes(page);
    all(":is(ul, ol) > :is(ul, ol)").forEach(putInItem);
    readStyles(all);
    all("pre").forEach(makeCodeBlock);
    all("tt, kbd, samp").forEach(element => rename(element, "code"));
    readPictures(all("img"), { rtf, filePath, canTakeFiles, keepPicture, leaveOut });
    const opened = openedAddresses(linkSchemes);
    all("a").filter(link => !opened.test(link.getAttribute("href") ?? "") || link.querySelector("img")).forEach(unwrap);
    all("table").reverse().forEach(makePlainTable);
    all(`:is(p, ${HEADINGS})`).filter(isEmpty).forEach(element => element.remove());
    all(":scope > br").filter(standsBetweenBlocks).forEach(element => element.remove());
    all("*").forEach(removeAttributes);
    joinSpaces(page);
    return { html: body.innerHTML, isFormatted: body.querySelector(FORMATTED) !== null, isTable: isOneTable(body) };
}

function isOneTable(body) {
    const table = body.querySelector("table");
    return table !== null && table.textContent.trim() === body.textContent.trim();
}

function unwrap(element) {
    element.replaceWith(...element.childNodes);
}

function rename(element, tag) {
    const renamed = element.ownerDocument.createElement(tag);
    renamed.append(...element.childNodes);
    element.replaceWith(renamed);
    return renamed;
}

function wrap(element, tag) {
    const wrapper = element.ownerDocument.createElement(tag);
    element.replaceWith(wrapper);
    wrapper.append(element);
}

function wrapContent(element, tag) {
    const wrapper = element.ownerDocument.createElement(tag);
    wrapper.append(...element.childNodes);
    element.append(wrapper);
}

function removeComments(page) {
    const walker = page.createTreeWalker(page.body, NodeFilter.SHOW_COMMENT);
    const comments = [];
    while (walker.nextNode())
        comments.push(walker.currentNode);

    comments.forEach(comment => comment.remove());
}

/** Makes lists of the paragraphs that Word marks as list items by their style, with the bullet or number of each as its first words. */
function makeWordLists(page) {
    let lists = [];
    let last = null;
    for (const paragraph of page.body.querySelectorAll(`p, ${HEADINGS}`)) {
        const level = Number(LIST_LEVEL.exec(paragraph.getAttribute("style") ?? "")?.[1]);
        if (!level)
            continue;

        if (last === null || last.nextElementSibling !== paragraph)
            lists = [];

        const mark = [...paragraph.querySelectorAll("span")].find(span => LIST_MARK.test(span.getAttribute("style") ?? ""));
        const tag = NUMBERED.test(mark?.textContent.trim() ?? "") ? "OL" : "UL";
        mark?.remove();
        lists.length = Math.min(lists.length, level);
        if (lists.length === level && lists[level - 1].tagName !== tag)
            lists.length = level - 1;

        while (lists.length < level) {
            const list = page.createElement(tag);
            const parent = lists.at(-1);
            if (parent)
                (parent.lastElementChild ?? parent.appendChild(page.createElement("li"))).append(list);
            else
                paragraph.before(list);

            lists.push(list);
        }

        const item = page.createElement("li");
        item.append(...paragraph.childNodes);
        lists.at(-1).append(item);
        paragraph.remove();
        last = lists[0];
    }
}

/** Makes one quote of the paragraphs in Word's quote styles that follow each other. */
function makeWordQuotes(page) {
    let last = null;
    for (const paragraph of page.body.querySelectorAll("p.MsoQuote, p.MsoIntenseQuote")) {
        if (last === null || last.nextElementSibling !== paragraph) {
            last = page.createElement("blockquote");
            paragraph.before(last);
        }

        last.append(paragraph);
    }
}

/** Puts a list that stands right in another list, as Google Docs writes them, in the item before it. */
function putInItem(list) {
    const before = list.previousElementSibling;
    if (before?.tagName === "LI")
        before.append(list);
    else
        wrap(list, "li");
}

/** Writes bold, italic and strikethrough, which may stand in styles, as tags, without the bold that a heading has already. */
function readStyles(all) {
    all("b, i, s, strike").forEach(element => {
        const { style } = element;
        const isPlain = element.tagName === "B" ? style.fontWeight !== "" && !isBold(style) : element.tagName === "I" && style.fontStyle === "normal";
        if (isPlain)
            rename(element, "span").style.cssText = style.cssText;
        else
            rename(element, { B: "strong", I: "em" }[element.tagName] ?? "del");
    });
    all("span, font, a").forEach(element => {
        const { style } = element;
        if (isBold(style))
            wrapContent(element, "strong");

        if (style.fontStyle === "italic")
            wrapContent(element, "em");

        if (style.textDecorationLine.includes("line-through") || style.textDecoration.includes("line-through"))
            wrapContent(element, "del");
    });
    all(`:is(${HEADINGS}, th) strong, span, font`).forEach(unwrap);
    all("strong, em, del").filter(isEmpty).forEach(unwrap);
}

function isBold({ fontWeight }) {
    return fontWeight === "bold" || fontWeight === "bolder" || Number(fontWeight) >= 600;
}

function makeCodeBlock(block) {
    const language = [block, block.querySelector("code"), block.parentElement].map(element => LANGUAGE.exec(element?.className ?? "")?.[1]).find(Boolean);
    block.querySelectorAll("br").forEach(line => line.replaceWith("\n"));
    block.querySelectorAll("div, p").forEach(line => line.after("\n"));
    block.textContent = block.textContent.replace(/\n$/, "");
    if (language)
        block.dataset.language = language.toLowerCase();
}

/** Puts in place of each picture its address in this workspace, the address of its bytes once kept, or a link to where it stands. */
function readPictures(pictures, { rtf, filePath, canTakeFiles, keepPicture, leaveOut }) {
    const own = `${location.origin}${filePath}`;
    const files = pictures.filter(picture => LOCAL_FILE.test(sourceOf(picture)));
    const word = files.length > 0 ? wordPictures(rtf) : [];
    for (const picture of pictures) {
        const source = sourceOf(picture);
        const id = source.startsWith(own) ? /^\d+/.exec(source.slice(own.length))?.[0] : null;
        const bytes = word.length === files.length ? word[files.indexOf(picture)] : null;
        const size = picture.dataset.size ? `?size=${picture.dataset.size}` : "";
        const address = id ? ownAddress(`hasana:attachment/${id}${size}`) : keep(source, bytes ?? bytesIn(source));
        if (address)
            picture.dataset.address = address;
        else if (id)
            picture.remove();
        else
            putLink(picture, source);
    }

    function ownAddress(address) {
        return canTakeFiles ? address : leaveOut();
    }

    function keep(source, found) {
        const ending = ENDINGS[found?.type];
        if (found ? found.bytes.length < LEAST_PICTURE_BYTES : !(LOCAL_FILE.test(source) || PICTURE_DATA.test(source)))
            return null;

        return ending && canTakeFiles ? keepPicture(new File([found.bytes], `image.${ending}`, { type: found.type })) : leaveOut();
    }
}

function sourceOf(picture) {
    return picture.getAttribute("src") ?? "";
}

/** The type and bytes of the picture that a data: address holds; null for any other address. */
function bytesIn(address) {
    const [, type, isEncoded, data] = /^data:([^;,]+)[^,]*?(;base64)?,(.*)$/is.exec(address) ?? [];
    if (!type)
        return null;

    try {
        const bytes = isEncoded ? Uint8Array.from(atob(data), letter => letter.charCodeAt(0)) : new TextEncoder().encode(decodeURIComponent(data));
        return { type: type.toLowerCase(), bytes };
    } catch {
        return null;
    }
}

function putLink(picture, address) {
    const words = picture.alt.trim();
    if (!/^https?:/i.test(address)) {
        picture.replaceWith(words);
        return;
    }

    const link = picture.closest("a") ? null : picture.ownerDocument.createElement("a");
    if (link)
        link.href = address;

    link?.append(words || address);
    picture.replaceWith(link ?? (words || address));
}

/** Writes a table with its first row as heading, a cell for each place that a merged one covered and one line in each; one that holds a single cell is only its content. */
function makePlainTable(table) {
    const page = table.ownerDocument;
    const rows = [...table.rows];
    if (table.caption)
        table.before(rename(table.caption, "p"));

    if (rows.length === 0) {
        table.remove();
        return;
    }

    if (rows.length === 1 && rows[0].cells.length === 1) {
        table.replaceWith(...rows[0].cells[0].childNodes);
        return;
    }

    const grid = rows.map(() => []);
    rows.forEach((row, index) => [...row.cells].forEach(cell => {
        let column = 0;
        while (grid[index][column])
            column++;

        for (let down = 0; down < Math.min(cell.rowSpan || rows.length, rows.length - index); down++) {
            for (let across = 0; across < Math.min(cell.colSpan, 100); across++)
                grid[index + down][column + across] = down === 0 && across === 0 ? cell : page.createElement("td");
        }
    }));
    const width = Math.max(...grid.map(row => row.length));
    const plain = page.createElement("table");
    grid.concat(rows.length === 1 ? [[]] : []).forEach((cells, index) => {
        const row = plain.insertRow();
        for (let column = 0; column < width; column++)
            row.append(plainCell(page, cells[column], index === 0 ? "th" : "td"));
    });
    table.replaceWith(plain);
}

function plainCell(page, cell, tag) {
    const plain = page.createElement(tag);
    if (!cell)
        return plain;

    cell.querySelectorAll("br, hr").forEach(line => line.replaceWith(" "));
    cell.querySelectorAll("pre").forEach(block => rename(block, "code"));
    const blocks = [...cell.querySelectorAll(BLOCKS)];
    blocks.forEach(block => block.after(" "));
    blocks.forEach(unwrap);
    plain.append(...cell.childNodes);
    plain.normalize();
    if (plain.lastChild?.nodeType === Node.TEXT_NODE)
        plain.lastChild.data = plain.lastChild.data.trimEnd();

    return plain;
}

function isEmpty(element) {
    return element.textContent.trim() === "" && !element.querySelector("img");
}

/** Whether a line break ends no line of words. */
function standsBetweenBlocks({ previousSibling, nextSibling }) {
    return [previousSibling, nextSibling].some(beside => beside === null || (beside.nodeType === Node.ELEMENT_NODE && beside.matches(`br, hr, ${BLOCKS}`)));
}

function removeAttributes(element) {
    const kept = KEPT[element.tagName] ?? [];
    for (const { name } of [...element.attributes]) {
        if (!kept.includes(name))
            element.removeAttribute(name);
    }
}

/** Makes ordinary spaces of those that never break a line. */
function joinSpaces(page) {
    const walker = page.createTreeWalker(page.body, NodeFilter.SHOW_TEXT);
    while (walker.nextNode())
        walker.currentNode.data = walker.currentNode.data.replaceAll("\u00a0", " ");
}
