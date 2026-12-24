import { headingSchema, codeBlockSchema, imageSchema, linkSchema } from "@milkdown/kit/preset/commonmark";
import { tableCellSchema, tableHeaderSchema } from "@milkdown/kit/preset/gfm";
import { $nodeSchema, $remark, $view } from "@milkdown/kit/utils";
import { gfmStrikethroughFromMarkdown, gfmStrikethroughToMarkdown } from "mdast-util-gfm-strikethrough";
import { gfmTableFromMarkdown, gfmTableToMarkdown } from "mdast-util-gfm-table";
import { gfmStrikethrough } from "micromark-extension-gfm-strikethrough";
import { gfmTable } from "micromark-extension-gfm-table";

const MENTION = /^hasana:(?:person|task|team|project|portfolio|attachment)\/[1-9]\d*(?:\?|$)/i;
const HASANA = /^hasana:/i;
const OPENED = /^(?:https?|mailto):/i;
const PICTURE_ID = /^hasana:attachment\/(\d+)/i;
const PICTURE_SIZE = /[?&]size=(small|medium|full)(?:&|$)/i;
const LANGUAGES = {
    bash: "Bash", c: "C", cpp: "C++", csharp: "C#", css: "CSS", dart: "Dart", go: "Go", html: "HTML", java: "Java", javascript: "JavaScript", json: "JSON",
    kotlin: "Kotlin", markdown: "Markdown", php: "PHP", powershell: "PowerShell", python: "Python", ruby: "Ruby", rust: "Rust", sql: "SQL", swift: "Swift",
    typescript: "TypeScript", xml: "XML", yaml: "YAML",
};

/** The Markdown the server reads: CommonMark with tables and strikethrough, raw HTML read as text, and Hasana links as mentions. */
export const hasanaMarkdown = $remark("hasanaMarkdown", () => function () {
    const data = this.data();
    (data.micromarkExtensions ??= []).push(gfmTable(), gfmStrikethrough({ singleTilde: false }), { disable: { null: ["htmlFlow", "htmlText"] } });
    (data.fromMarkdownExtensions ??= []).push(gfmTableFromMarkdown(), gfmStrikethroughFromMarkdown());
    (data.toMarkdownExtensions ??= []).push(gfmTableToMarkdown(), gfmStrikethroughToMarkdown());
    return replaceLinks;
});

/** Makes a mention of each Hasana link and a link of each picture from elsewhere. */
function replaceLinks(node) {
    node.children?.forEach((child, index) => {
        replaceLinks(child);
        if (child.type === "link" && MENTION.test(child.url))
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

/** Shows the name of a mention apart from the text around it, where a phone's keyboard does not select its letters. */
export const mentionView = $view(mention.node, () => ({ attrs }) => {
    const dom = document.createElement("span");
    dom.className = "mention";
    dom.contentEditable = "false";
    const name = document.createElement("bdi");
    name.textContent = attrs.name || attrs.address;
    dom.attachShadow({ mode: "open" }).append(name);
    return { dom, ignoreMutation: () => true };
});

/** A heading without the id the kit makes from its words, which another element of the page may have. */
export const heading = headingSchema.extendSchema(base => ctx => ({ ...base(ctx), toDOM: node => [`h${node.attrs.level}`, 0] }));

/** A link that opens only the addresses it opens for readers. */
export const link = linkSchema.extendSchema(base => ctx => {
    const kit = base(ctx);
    return {
        ...kit,
        parseDOM: [...kit.parseDOM, { tag: "a[data-address]", getAttrs: dom => ({ href: dom.dataset.address, title: dom.title || null }) }],
        toDOM: ({ attrs }) => ["a", OPENED.test(attrs.href) ? { href: attrs.href, title: attrs.title } : { "data-address": attrs.href, title: attrs.title }, 0],
    };
});

/** A picture whose Hasana address goes with it when it is copied. */
export const picture = imageSchema.extendSchema(base => ctx => ({
    ...base(ctx),
    parseDOM: [{ tag: "img[data-address]", getAttrs: dom => ({ src: dom.dataset.address, alt: dom.alt, title: "" }) }],
    toDOM: ({ attrs }) => ["img", { "data-address": attrs.src, alt: attrs.alt }],
}));

/** Cells that carry no alignment unless their column has one, so each follows its own words. */
export const cells = [tableCellSchema, tableHeaderSchema].flatMap(schema => schema.extendSchema(base => ctx => {
    const cell = base(ctx);
    const parseDOM = cell.parseDOM.map(rule => ({ ...rule, getAttrs: dom => ({ ...rule.getAttrs?.(dom), alignment: dom.style.textAlign || null }) }));
    return { ...cell, attrs: { ...cell.attrs, alignment: { default: null } }, parseDOM };
}));

/** Shows each picture of an attachment from filePath, and any other file by its name. */
export function pictureView({ filePath, pictureEndings }) {
    return $view(imageSchema.node, () => ({ attrs }) => {
        const dom = document.createElement("img");
        const isPicture = pictureEndings.some(ending => attrs.alt.toLowerCase().endsWith(ending));
        dom.alt = attrs.alt;
        dom.draggable = false;
        dom.dataset.size = PICTURE_SIZE.exec(attrs.src)?.[1].toLowerCase() ?? "medium";
        dom.addEventListener("error", () => dom.classList.add("is-missing"));
        dom.addEventListener("load", () => dom.classList.remove("is-missing"));
        const id = PICTURE_ID.exec(attrs.src)?.[1];
        if (isPicture && id)
            dom.src = filePath + id;
        else
            dom.classList.add("is-missing");

        return { dom };
    });
}

/** Shows a code block with a choice of its language. */
export function codeView({ language, noLanguage }) {
    return $view(codeBlockSchema.node, () => (node, view, getPos) => {
        const dom = document.createElement("div");
        const choice = document.createElement("select");
        const block = document.createElement("pre");
        const code = document.createElement("code");
        dom.className = "editor-code";
        choice.contentEditable = "false";
        choice.ariaLabel = language;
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
