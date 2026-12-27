# Tailwind CSS and daisyUI, built by the standalone CLI

Hasana's interface is styled with Tailwind CSS v4 and daisyUI 5, compiled by Tailwind's standalone CLI from an MSBuild target in the Blazor client, so `dotnet build` produces the stylesheet with no Node.js. The rich text editor's script is the one exception that may need Node.js in a build (ADR 0016). Tailwind's logical utilities (`ms-`, `pe-`, `start-`, `text-end`) let one stylesheet serve English and Arabic, and a check in CI and pre-commit rejects the physical ones. daisyUI supplies the component classes (navbar, drawer, dropdown, modal, toast) and light and dark themes as CSS variables, which organisation branding overrides at runtime. Interactive parts (pickers, dialogs, menus) are Hasana's own Blazor components on daisyUI classes, so they cost us code a component library would have given us, but every one is ours to test with bUnit and to make right to left. The CLI and daisyUI are pinned versions, downloaded on first build and checked against the checksums in `src/Hasana.Server.Client/Build/checksums.txt`, so CI, the Docker build and every developer produce the same CSS.

## Considered Options

- **MudBlazor**: rejected; Material styling and its own right-to-left handling fight Hasana's logical-CSS rule and runtime brand colour, and its components would be hard to restyle.
- **Fluent UI Blazor**: rejected; for the same reasons, tied to Microsoft's design language.
- **Bootstrap 5.3**: rejected; right to left comes from a separately flipped stylesheet of physical properties, and its interactive parts need its JavaScript.
- **Tailwind through npm**: rejected; a Node.js toolchain on every machine and in the Docker build for one stylesheet.
