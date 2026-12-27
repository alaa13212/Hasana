/** Scrolls a pressed tab of a page, or a pressed filter over its tasks, sideways until it is wholly in sight. */
document.addEventListener("click", event => {
    const behavior = matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth";
    event.target.closest?.('[role="tab"], .quick-filter')?.scrollIntoView({ block: "nearest", inline: "nearest", behavior });
});
