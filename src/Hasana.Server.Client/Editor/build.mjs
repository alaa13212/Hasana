/**
 * Joins the editor's script and Milkdown's packages into wwwroot/js/editor.js. With --notices, writes nothing and prints a row of
 * THIRD-PARTY-NOTICES.md for each package that is in it.
 */
import { build } from "esbuild";
import { readdir, readFile } from "node:fs/promises";
import { fileURLToPath } from "node:url";

const folder = fileURLToPath(new URL(".", import.meta.url));
const isForNotices = process.argv.includes("--notices");
const { metafile } = await build({
    absWorkingDir: folder,
    entryPoints: ["src/editor.js"],
    outfile: "../wwwroot/js/editor.js",
    bundle: true,
    minify: true,
    format: "esm",
    target: ["chrome111", "firefox128", "safari16.4"],
    legalComments: "none",
    metafile: true,
    write: !isForNotices,
    logLevel: "warning",
});

if (isForNotices) {
    const [output] = Object.values(metafile.outputs);
    const packages = new Set(Object.entries(output.inputs).filter(([, { bytesInOutput }]) => bytesInOutput > 0).map(([path]) => /^.*node_modules\/(?:@[^/]+\/)?[^/]+/.exec(path)?.[0]).filter(Boolean));
    const rows = await Promise.all([...packages].map(rowOf));
    console.log(rows.sort().join("\n"));
}

async function rowOf(path) {
    const { name, version, license, author, repository } = JSON.parse(await readFile(`${folder}${path}/package.json`, "utf8"));
    const file = (await readdir(`${folder}${path}`)).find(entry => /^licen[cs]e/i.test(entry));
    const text = file ? await readFile(`${folder}${path}/${file}`, "utf8") : "";
    const copyright = /^\s*(copyright.*\d.*)$/im.exec(text)?.[1].trim() ?? `Copyright (c) ${author?.name ?? author ?? name}`;
    const address = (repository?.url ?? repository ?? "").replace(/^git\+|^git(?=:)/, "").replace(/^:/, "https:").replace(/\.git$/, "").replace(/^(?=[\w-]+\/[\w.-]+$)/, "https://github.com/");
    return `| ${name} | ${version} | ${license} | ${copyright.replaceAll("|", "\\|")} | ${address} |`;
}
