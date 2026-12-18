# How Gantt and timeline views lay out right to left

Research for issue #175 (child of map #170). Question: in right to left (RTL) interfaces, does time run right to left on timeline and Gantt views, and how do bars, dependency arrows, the today line and scrolling behave?

This file records what primary sources say. It makes no recommendation.

Sources were read on 2026-12-18.

## Design system guidance

### Material Design (Google)

The Material bidirectionality guide ([m1.material.io/usability/bidirectionality](https://m1.material.io/usability/bidirectionality.html)) is the most explicit source found on time:

- "In general, the passage of time is depicted as left to right for LTR languages, and right to left for RTL languages."
- "An illustrated sequence of events progresses right to left." "Days in a calendar appear from right to left."
- "In a RTL layout, forward points to the left, and backwards points to the right."
- "While the linear representation of time is mirrored in RTL, the circular direction of time is not." Clock icons and clockwise refresh or progress indicators are not mirrored.
- "A progress bar shows 0% on the right, and 100% on the left, and gets filled in from right to left."
- Media playback controls and media progress bars are not mirrored: "The direction of these elements represents the direction of the tape, not the direction of time."
- Under "These items are not mirrored" the guide lists "Charts and graphs" and numbers such as clocks and phone numbers.

The guide therefore says linear time mirrors, but also lists charts and graphs as not mirrored. It does not say which rule governs a Gantt chart, which is both a chart and a linear depiction of time. Sources are silent on resolving that.

The Material 2 and Material 3 pages ([m2](https://m2.material.io/design/usability/bidirectionality.html), [m3](https://m3.material.io/foundations/layout/understanding-layout/bidirectionality-rtl)) render client side and could not be read for this note; a search summary of the newer page repeated the tape reasoning for media controls. Whether M3 keeps the "charts and graphs are not mirrored" line was not verified.

### Apple Human Interface Guidelines

[Right to left](https://developer.apple.com/design/human-interface-guidelines/right-to-left):

- "Flip controls that show progress from one value to another. Because people tend to view forward progress as moving in the same direction as the language they read, it makes sense to flip controls like sliders and progress indicators in the RTL context."
- "Reverse the order of numerals that show progress or a counting direction; never flip the numerals themselves."
- "Flip an interface icon that shows forward or backward motion."
- "If you display multiple images in a specific order like chronological ... reverse their positions to preserve the order's meaning in the RTL context."
- Clocks are not flipped: "clocks work the same everywhere."
- "Preserve the direction of a control that refers to an actual direction or points to an onscreen area."

Apple does not mention timelines, Gantt charts, charts or graphs.

### W3C internationalization

- W3C Arabic layout material states that when the main script is Arabic, "the layout and structure of pages and documents are also set from right to left" ([Text Layout Requirements for the Arabic Script](https://www.w3.org/TR/2018/WD-alreq-20180222), now superseded by [Arabic Script Resources](https://www.w3.org/TR/2026/DNOTE-arab-lreq-20260319/)). It does not discuss charts, timelines or UI components.
- [w3c/alreq#259](https://github.com/w3c/alreq/issues/259) (open, no resolution) asks whether HTML `progress`, `meter` and range inputs should mirror in RTL. Browsers currently mirror them. Participants disagree: one cites the Persian HIG saying "mathematical direction (like a progress bar) ... is universally left-to-right"; an Arabic speaker argues "RTL is a writing direction not a UI direction"; another notes "the number line in Arabic math textbooks always goes left to right"; others point to Material's "everything except a few should be flipped." This is the clearest recorded disagreement on whether quantity or time axes mirror.

## Gantt component libraries

### DHTMLX Gantt

[RTL mode guide](https://docs.dhtmlx.com/gantt/guides/rtl-mode/), [`rtl` config](https://docs.dhtmlx.com/gantt/api/config/rtl/):

- `gantt.config.rtl = true` "will change the direction of the time scale in the timeline and the order of rows in the grid to right-to-left." Time runs right to left.
- "Enabling the rtl mode won't affect the gantt.config.layout", so the grid and timeline positions must be swapped by redefining the layout. The documented example puts the timeline first and the grid after it (grid on the right), with the vertical scrollbar as the first (leftmost) column and the horizontal scrollbar in its own row.
- Label text direction is set separately with CSS `direction`.
- The guide does not describe dependency links, markers (today line) or initial scroll position in RTL.

DHTMLX Scheduler has a matching `rtl` option ([docs](https://docs.dhtmlx.com/scheduler/api/config/rtl/)).

### Syncfusion Gantt

[Globalization and RTL](https://help.syncfusion.com/gantt-sdk/typescript/gantt-chart/global-local): `enableRtl: true`; "Content flows from right to left" and "Interface elements mirror horizontally." The page does not state timeline direction, grid position, arrows or scroll explicitly.

### Telerik / Kendo UI Gantt

- RadGantt (ASP.NET AJAX): set `dir="rtl"` on the control ([docs](https://www.telerik.com/products/aspnet-ajax/documentation/controls/gantt/accessibility-and-internationalization/rtl-support)). Only a screenshot shows the result; the text does not describe timeline direction.
- Kendo UI Gantt: wrap in a container with the `k-rtl` class ([docs](https://cdn.jsdelivr.net/npm/@progress/kendo-gantt-vue-wrapper@2024.3.806/docs/rtl-support.md)). The [design system page](https://www.telerik.com/design-system/docs/components/gantt/globalization) says it can "render its content and set its position from right to left." No detail on the time axis.

### Oracle JET Gantt (`oj-gantt`)

[API reference](https://docs.oracle.com/en/middleware/developer-tools/jet/19/reference-api/oj.ojGantt.html) documents RTL only through keyboard behavior:

- Shift+PageUp/PageDown: "Pan left/right (RTL: Pan right/left)."
- On a dependency line, LeftArrow moves to the predecessor task "(RTL: successor task)" and RightArrow to the successor "(RTL: predecessor task)".
- Left/Right arrow between tasks across row ends is reversed in RTL.

That predecessor and successor swap sides is consistent with a mirrored time axis, but the page read does not state the axis direction in words (inference).

### Bryntum Gantt

Bryntum's documentation site renders client side; no Bryntum page stating RTL behavior could be read, and searches returned no Bryntum RTL documentation. Unverified.

## Products named in the question

- **Redmine** ([feature #43678](https://www.redmine.org/issues/43678), closed for 7.0.0): in RTL locales the subject column moved right "but the timeline in the chart itself still progresses from left to right." The reporter's position is that "the time axis should follow the writing direction." Because relation arrows, the progress line and column resizing broke in RTL, the fix forces the Gantt table to render LTR even in RTL locales; the author states "the Gantt chart is not practically usable in RTL environments at the moment." This is the one primary source that names arrows and progress line as RTL failure points.
- **Microsoft Project**: no Microsoft page found that states whether the Gantt timescale runs right to left. Microsoft's [timescale article](https://support.microsoft.com/id-ID/project/change-the-timescale-in-a-project-view-in-project-desktop) does not mention direction; the general [Office RTL page](https://support.microsoft.com/en-US/office/languages/using-right-to-left-languages-in-office) only says menus, dialogs and wizards become right to left. Silent.
- **monday.com**: no documentation of RTL in Timeline or Gantt views; community threads request native RTL for boards ([example](https://community.monday.com/feature-requests/post/native-right-to-left-rtl-support-for-boards-and-main-tables-OhQqmiUQPq79XP7)). Silent, with user reports of missing support.
- **Odoo**: no official documentation of Gantt RTL behavior found. A third party module ([yt_gantt_view](https://apps.odoo.com/apps/modules/19.0/yt_gantt_view)) advertises RTL support and is built on DHTMLX. Silent.
- **Jira**: Atlassian does not ship an Arabic or Hebrew interface ([I18N-4520](https://jira.atlassian.com/browse/I18N-4520), [JSDSERVER-16429](https://jira.atlassian.com/browse/JSDSERVER-16429)); RTL comes from marketplace apps. No RTL timeline exists to document.
- **ClickUp** and **Google Calendar**: no first party documentation found on RTL time direction in timeline or week views. Silent.

## Summary of where sources agree, disagree or are silent

- **Agree:** Material and Apple both say linear progress and chronological order mirror in RTL; both keep clocks and circular time unmirrored. DHTMLX (explicit) and Redmine's issue author both treat right to left time as the correct RTL timeline.
- **Disagree:** Material lists "charts and graphs" as not mirrored while saying linear time mirrors. W3C alreq#259 records Arabic and Persian speakers arguing number lines and progress stay left to right, against current browser behavior and Material.
- **Silent:** No source read documents the today line, initial scroll position (whether a mirrored timeline opens scrolled to the right edge), or dependency arrow routing in RTL. Product vendors (Microsoft Project, monday.com, Odoo, ClickUp, Google Calendar) publish nothing on timeline direction; Jira has no RTL interface. Bryntum could not be checked.
- **Implementation pitfalls on record:** DHTMLX requires manual layout swap; Redmine found arrows, progress line and column resizing broke under RTL and fell back to LTR.
