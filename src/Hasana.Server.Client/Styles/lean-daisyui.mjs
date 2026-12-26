// daisyUI with the few rules rewritten that made the browser restyle the whole page whenever an element was added or removed. Each looked for a part
// inside a label with :has() and then styled any element, or a placeholder, in that label. Written from the part's own side they look the same and cost nothing.
import daisyui from "./daisyui.mjs";

const PLACEHOLDER = "&::placeholder, ::placeholder";
const DISABLED_IN_LABEL = /^&:has\(> (\w+\[disabled\])\)/;
const REWRITTEN_RULES = 4;

/** The rules that stand in for one, as selector and declarations; null to keep it as it is. */
function rewrite(selector, rules) {
    // The icons after the checkbox of a toggle that is a label.
    if (selector === "&:has(:checked)" && "> :nth-child(2)" in rules)
        return [["& > :checked", Object.fromEntries(Object.entries(rules).map(([icon, look]) => [icon.replace(">", "~"), look]))]];

    // The placeholder of a disabled field, whether the class is on the field or on the label around it.
    if (DISABLED_IN_LABEL.test(selector) && PLACEHOLDER in rules) {
        const { [PLACEHOLDER]: placeholder, ...others } = rules;
        return [[selector, others], [selector.replace(DISABLED_IN_LABEL, "& > $1"), { [PLACEHOLDER]: placeholder }]];
    }

    return null;
}

export default Object.assign(options => {
    const plugin = daisyui(options);
    return {
        ...plugin,
        handler: api => {
            let rewritten = 0;

            function lean(styles) {
                if (Array.isArray(styles))
                    return styles.map(lean);
                if (typeof styles !== "object" || styles === null)
                    return styles;

                return Object.fromEntries(Object.entries(styles).flatMap(([selector, rules]) => {
                    const instead = rewrite(selector, rules);
                    if (instead)
                        rewritten++;
                    return instead ?? [[selector, lean(rules)]];
                }));
            }

            plugin.handler({ ...api, addComponents: styles => api.addComponents(lean(styles)) });
            if (rewritten !== REWRITTEN_RULES)
                throw new Error(`lean-daisyui: rewrote ${rewritten} rules of daisyUI instead of ${REWRITTEN_RULES}. Compare them with this version of daisyUI.`);
        },
    };
}, { __isOptionsFunction: true });
