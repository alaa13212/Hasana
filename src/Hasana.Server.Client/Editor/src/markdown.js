import { parserCtx, remarkCtx } from "@milkdown/kit/core";
import { headingSchema, codeBlockSchema, imageSchema, linkSchema } from "@milkdown/kit/preset/commonmark";
import { tableCellSchema, tableHeaderSchema } from "@milkdown/kit/preset/gfm";
import { Transform } from "@milkdown/kit/prose/transform";
import { $nodeSchema, $remark, $view } from "@milkdown/kit/utils";
import { gfmStrikethroughFromMarkdown, gfmStrikethroughToMarkdown } from "mdast-util-gfm-strikethrough";
import { gfmTableFromMarkdown, gfmTableToMarkdown } from "mdast-util-gfm-table";
import { gfmStrikethrough } from "micromark-extension-gfm-strikethrough";
import { gfmTable } from "micromark-extension-gfm-table";
import { directionOfName } from "./directions.js";
import { openedAddresses } from "./links.js";
import { evenRows } from "./tables.js";

const HASANA = /^hasana:/i;
const FILE_ID = /^hasana:attachment\/(\d+)/i;
const MENTION_KIND = /^hasana:([a-z]+)\//i;
/** One box of a checklist. */
const BOX = "\\[[ \\txX]\\]";
/** The boxes that start an item of a checklist, as its Markdown has them. */
const BOXES = new RegExp(`^(?:${BOX}(?:[\\s>]+|$))+`);
/** Hides the kind of a mention from all but screen readers. */
const HIDDEN_KIND = new CSSStyleSheet();
HIDDEN_KIND.replaceSync(".kind { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }");
const LANGUAGES = {
    bash: "Bash", c: "C", cpp: "C++", csharp: "C#", css: "CSS", dart: "Dart", go: "Go", html: "HTML", java: "Java", javascript: "JavaScript", json: "JSON",
    kotlin: "Kotlin", markdown: "Markdown", php: "PHP", powershell: "PowerShell", python: "Python", ruby: "Ruby", rust: "Rust", sql: "SQL", swift: "Swift",
    typescript: "TypeScript", xml: "XML", yaml: "YAML",
};

/** The Markdown the server reads: CommonMark with tables and strikethrough, raw HTML read as text, and Hasana links to mentionKinds as mentions. */
export const hasanaMarkdown = ({ mentionKinds }) => $remark("hasanaMarkdown", () => function () {
    const data = this.data();
    (data.micromarkExtensions ??= []).push(gfmTable(), gfmStrikethrough({ singleTilde: false }), { disable: { null: ["htmlFlow", "htmlText"] } });
    (data.fromMarkdownExtensions ??= []).push(gfmTableFromMarkdown(), gfmStrikethroughFromMarkdown());
    (data.toMarkdownExtensions ??= []).push(gfmTableToMarkdown(), gfmStrikethroughToMarkdown());
    const mentioned = new RegExp(`^hasana:(?:${mentionKinds.join("|")})/[1-9]\\d*(?:\\?|$)`, "i");
    return tree => {
        replaceLinks(tree, mentioned);
        evenRows(tree);
    };
});

/** Makes a mention of each link whose address is mentioned and a link of each picture from elsewhere. */
function replaceLinks(node, mentioned) {
    node.children?.forEach((child, index) => {
        replaceLinks(child, mentioned);
        if (child.type === "link" && mentioned.test(child.url))
            node.children[index] = { type: "mention", url: child.url, name: textOf(child) };
        else if (child.type === "image" && !HASANA.test(child.url))
            node.children[index] = { type: "link", url: child.url, title: child.title, children: [{ type: "text", value: child.alt || child.url }] };
    });
}

function textOf(node) {
    return node.value ?? node.alt ?? node.name ?? node.children?.map(textOf).join("") ?? "";
}

/** A link to a person, a piece of work or a file, which is one piece in the text. */
export const mention = $nodeSchema("mention", () => ({
    inline: true,
    group: "inline",
    atom: true,
    attrs: { address: { default: "" }, name: { default: "" } },
    leafText: node => node.attrs.name,
    parseDOM: [{ tag: "[data-mention]", priority: 100, getAttrs: dom => ({ address: dom.dataset.mention, name: dom.dataset.name ?? "" }) }],
    toDOM: ({ attrs }) => ["span", { "data-mention": attrs.address, "data-name": attrs.name }, attrs.name],
    parseMarkdown: { match: node => node.type === "mention", runner: (state, node, type) => state.addNode(type, { address: node.url, name: node.name }) },
    toMarkdown: {
        match: node => node.type.name === "mention",
        runner: (state, { attrs }) => {
            state.openNode("link", undefined, { url: attrs.address });
            if (attrs.name)
                state.addNode("text", undefined, attrs.name);
            state.closeNode();
        },
    },
}));

/** Shows the name of a mention, a person's without its @, in a shadow tree, after the word for its kind, which only screen readers read. onMention runs with its address when it is pressed. */
export const mentionView = ({ mentionWords, onMention }) => $view(mention.node, () => ({ attrs }) => {
    const dom = document.createElement("span");
    dom.className = "mention";
    dom.contentEditable = "false";
    dom.dataset.kind = MENTION_KIND.exec(attrs.address)?.[1].toLowerCase() ?? "";
    const name = (dom.dataset.kind === "person" ? attrs.name.replace(/^@/, "") : attrs.name) || attrs.address;
    dom.dir = directionOfName(name);
    const kind = document.createElement("span");
    kind.className = "kind";
    kind.textContent = `${mentionWords[dom.dataset.kind] ?? ""} `;
    const shadow = dom.attachShadow({ mode: "open" });
    shadow.adoptedStyleSheets = [HIDDEN_KIND];
    shadow.append(kind, name);
    dom.addEventListener("click", () => onMention(attrs.address));
    return { dom, ignoreMutation: () => true };
});

/** A heading without the id the kit makes from its words, which another element of the page may have. */
export const heading = headingSchema.extendSchema(base => ctx => ({ ...base(ctx), toDOM: node => [`h${node.attrs.level}`, 0] }));

/** A link that opens only addresses of linkSchemes. */
export const linkView = ({ linkSchemes }) => linkSchema.extendSchema(base => ctx => {
    const kit = base(ctx);
    const opened = openedAddresses(linkSchemes);
    return {
        ...kit,
        parseDOM: [...kit.parseDOM, { tag: "a[data-address]", getAttrs: dom => ({ href: dom.dataset.address, title: dom.title || null }) }],
        toDOM: ({ attrs }) => ["a", opened.test(attrs.href) ? { href: attrs.href, title: attrs.title } : { "data-address": attrs.href, title: attrs.title }, 0],
    };
});

/** A picture whose Hasana address goes with it when it is copied. */
export const picture = imageSchema.extendSchema(base => ctx => ({
    ...base(ctx),
    parseDOM: [{ tag: "img[data-address]", getAttrs: dom => ({ src: dom.dataset.address, alt: dom.alt, title: "" }) }],
    toDOM: ({ attrs }) => ["img", { "data-address": attrs.src, alt: attrs.alt }],
}));

/** Cells that carry no alignment unless their column has one. */
export const cells = [tableCellSchema, tableHeaderSchema].flatMap(schema => schema.extendSchema(base => ctx => {
    const cell = base(ctx);
    const parseDOM = cell.parseDOM.map(rule => ({ ...rule, getAttrs: dom => ({ ...rule.getAttrs?.(dom), alignment: dom.style.textAlign || null }) }));
    return { ...cell, attrs: { ...cell.attrs, alignment: { default: null } }, parseDOM };
}));

/** How the pictures and audio files of a text show, by the settings of its editor. readFileState answers null for a file that is ready or that nothing is known of. */
export function filesOf({ filePath, pictureEndings, audioEndings, pictureSizes, defaultPictureSize, readFileState }) {
    const sized = new RegExp(`[?&]size=(${pictureSizes.join("|")})(?:&|$)`, "i");
    return { view: $view(imageSchema.node, () => showFile), sizeOf, addressIn, isShown: name => endsIn(name, [...pictureEndings, ...audioEndings]) };

    /** The size a picture shows in; null for a node that is no picture. */
    function sizeOf(node) {
        return node?.type.name === "image" && endsIn(node.attrs.alt, pictureEndings) ? sized.exec(node.attrs.src)?.[1].toLowerCase() ?? defaultPictureSize : null;
    }

    /** The address of the picture at address, shown in size. */
    function addressIn(address, size) {
        return address.split("?")[0] + (size === defaultPictureSize ? "" : `?size=${size}`);
    }

    function endsIn(name, endings) {
        return endings.some(ending => name.toLowerCase().endsWith(ending));
    }

    /** Shows a picture, or a player under the name of an audio file; a file that is not ready, or no such file, shows only its name and where it stands. */
    function showFile(node) {
        const dom = document.createElement("span");
        dom.className = "editor-file";
        dom.addEventListener("refresh", show);
        const id = FILE_ID.exec(node.attrs.src)?.[1];
        show();
        return {
            dom,
            update(next) {
                if (next.type !== node.type || next.attrs.alt !== node.attrs.alt || FILE_ID.exec(next.attrs.src)?.[1] !== id)
                    return false;

                node = next;
                dom.querySelector("img")?.setAttribute("data-size", sizeOf(node));
                return true;
            },
            stopEvent: event => event.target.tagName === "AUDIO",
            ignoreMutation: () => true,
        };

        function show() {
            if (id && sizeOf(node))
                showPicture();
            else
                showName(id && endsIn(node.attrs.alt, audioEndings));
        }

        function showPicture() {
            const picture = document.createElement("img");
            picture.alt = node.attrs.alt;
            picture.draggable = false;
            picture.dataset.size = sizeOf(node);
            picture.addEventListener("error", () => showName(false), { once: true });
            picture.src = filePath + id;
            fill(picture);
        }

        async function showName(isAudio) {
            const name = document.createElement("span");
            name.className = "editor-file-name";
            name.dataset.name = node.attrs.alt;
            name.role = "img";
            name.ariaLabel = node.attrs.alt;
            fill(name);
            const state = id ? await readFileState(Number(id)) : null;
            if (!name.isConnected)
                return;

            dom.classList.toggle("is-missing", !isAudio || state !== null);
            if (state) {
                const badge = document.createElement("span");
                badge.className = state.class;
                badge.dataset.name = state.words;
                name.ariaLabel = `\u2068${node.attrs.alt}\u2069 ${state.words}`;
                name.append(badge);
            } else if (isAudio) {
                const player = document.createElement("audio");
                Object.assign(player, { controls: true, preload: "none", src: filePath + id, ariaLabel: node.attrs.alt });
                dom.append(player);
            }
        }

        function fill(content) {
            dom.classList.remove("is-missing");
            dom.replaceChildren(content);
        }
    }
}

/** Shows a code block with a choice of its language. */
export function codeView({ noLanguage }) {
    return $view(codeBlockSchema.node, () => (node, view, getPos) => {
        const dom = document.createElement("div");
        const choice = document.createElement("select");
        const block = document.createElement("pre");
        const code = document.createElement("code");
        dom.className = "editor-code";
        choice.contentEditable = "false";
        choice.addEventListener("change", () => {
            view.dispatch(view.state.tr.setNodeAttribute(getPos(), "language", choice.value));
            view.focus();
        });
        block.append(code);
        dom.append(choice, block);
        show(node);

        function show({ attrs }) {
            choice.replaceChildren(new Option(noLanguage, ""), ...Object.entries(LANGUAGES).map(([value, name]) => new Option(name, value)));
            if (attrs.language && !(attrs.language in LANGUAGES))
                choice.add(new Option(attrs.language, attrs.language));

            choice.value = attrs.language;
        }

        function update(next) {
            if (next.type !== node.type)
                return false;

            if (next.attrs.language !== node.attrs.language)
                show(next);

            node = next;
            return true;
        }

        return { dom, contentDOM: code, update, stopEvent: event => event.target === choice, ignoreMutation: change => change.type !== "selection" && !code.contains(change.target) };
    });
}

/** What pasted Markdown says in the editor of ctx, its addresses whole, as keepWhole answers them, and its checklists as plain lists. */
export function readPasted(ctx, source, { keepWhole }) {
    const remark = ctx.get(remarkCtx);
    const markdown = keepWhole(source, remark.parse(source));
    return withoutBoxes(ctx.get(parserCtx)(markdown), { tree: remark.parse(markdown), markdown });
}

/** What markdown says, read as doc and by remark as tree, without the boxes of its checklists. */
function withoutBoxes(doc, { tree, markdown }) {
    const counts = boxCounts(tree, markdown);
    const change = new Transform(doc);
    let index = 0;
    doc.descendants((node, position) => {
        const count = node.type.name === "list_item" ? counts[index++] : 0;
        if (!count)
            return;

        const line = node.firstChild;
        const boxes = new RegExp(`^(?:${BOX}(?:\\s+|$)){1,${count}}`).exec(line.textBetween(0, line.content.size, null, "\n"));
        const start = change.mapping.map(position + 2);
        if (boxes)
            change.delete(start, start + boxes[0].length);
    });
    return change.doc;
}

/** How many boxes each list item under node starts with, in the order of the text. */
function boxCounts(node, markdown) {
    const counts = (node.children ?? []).flatMap(child => boxCounts(child, markdown));
    if (node.type !== "listItem")
        return counts;

    const line = node.children[0]?.type === "paragraph" ? node.children[0].position : null;
    const boxes = line ? BOXES.exec(markdown.slice(line.start.offset, line.end.offset)) : null;
    return [boxes ? boxes[0].split("[").length - 1 : 0, ...counts];
}

/** Whether two Markdown texts mean the same to remark, the bounds of their plain text and the space in their lists aside. */
export function meansTheSame(remark, one, other) {
    return meaningOf(remark, one) === meaningOf(remark, other);
}

function meaningOf(remark, markdown) {
    return JSON.stringify(simplify(remark.runSync(remark.parse(markdown), markdown)));
}

function simplify(node) {
    const { position, data, spread, checked, label, marker, isMark, children, ...kept } = node;
    if (data?.isInline)
        kept.isInline = true;

    for (const key of Object.keys(kept)) {
        if (kept[key] === null || kept[key] === "")
            delete kept[key];
    }

    if (!children)
        return kept;

    kept.children = [];
    for (const child of children.map(simplify)) {
        const last = kept.children.at(-1);
        if (child.type === "text" && last?.type === "text")
            last.value = `${last.value ?? ""}${child.value ?? ""}`;
        else
            kept.children.push(child);
    }

    return kept;
}
