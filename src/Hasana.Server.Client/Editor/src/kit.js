import * as commonmark from "@milkdown/kit/preset/commonmark";
import * as gfm from "@milkdown/kit/preset/gfm";

const LEFT_OUT = new Set([
    commonmark.remarkPreserveEmptyLinePlugin, commonmark.syncHeadingIdPlugin, commonmark.inlineCodeKeymap, gfm.remarkGFMPlugin, gfm.extendListItemSchemaForTask, gfm.footnoteDefinitionSchema, gfm.footnoteReferenceSchema,
].flat());
/** The parts of Milkdown the editor is made of. */
export const KIT = [
    commonmark.schema, commonmark.commands, commonmark.keymap, commonmark.plugins, gfm.schema, gfm.commands, gfm.keymap, gfm.plugins, gfm.pasteRules,
].flat().filter(part => !LEFT_OUT.has(part));
