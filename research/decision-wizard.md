# Decision Wizard rounds on a Hasana task

Read on 22 December 2026 (issue 358). The wizard was read as text and never run, so nothing below is a browser test. Points marked "inferred" follow from the code or a spec but were not seen happening.

## Short answer

- **Draw rounds natively and keep answers in Hasana.** The file format is small, plain JSON and readable by our own code. The published page has no licence that lets us copy it, no way to report answers to a host page, and an English-only interface.
- **Offer the wizard as an export, not a frame.** A Hasana user can download the round file and open it in the wizard, then bring the answers file back.
- **Do not support brainstorm files at first.** They share the tool's name but are a different, larger format.
- **Permission is needed only to reuse the page or its text.** The author could grant it by adding a licence.

## Sources and versions

- Repository: [AbdurrahmanKh/decision-wizard](https://github.com/AbdurrahmanKh/decision-wizard), read at commit [44dea9a](https://github.com/AbdurrahmanKh/decision-wizard/tree/44dea9a6c34f2d91ed402caf465d425684bc632c), 11 December 2026.
- The [hosted page](https://abdurrahmankh.github.io/decision-wizard/) has the same git blob hash as that commit's `index.html` (`c200d4f3...`), so the two are identical. It is one file of 1,063,349 bytes with its script in the open, wizard [1.1.3][ver].
- The public [skill file][skill] (1.1.1) is identical to the installed one. The skill says what a round should be; the page says what is really accepted. Where they differ, this note says so.

## Licence

- The repository has [no licence file][tree], GitHub's [licence lookup](https://api.github.com/repos/AbdurrahmanKh/decision-wizard/license) returns 404, and a search of the README, changelog and page for "license", "licence", "copyright" and "MIT" finds nothing.
- With no licence, others generally have no permission to use, modify or share the software; a public GitHub repository only lets people view and fork it ([choosealicense.com](https://choosealicense.com/no-permission/), [GitHub terms, D.5](https://docs.github.com/en/site-policy/github-terms/github-terms-of-service#5-license-grant-to-other-users)).
- So Hasana should not ship, vendor or alter the page, its scripts, artwork or skill text. That also clashes with Hasana's [MIT for the whole repository](https://github.com/alaa13212/Hasana/blob/development/docs/adr/0007-mit-licence-nothing-held-back.md).
- Reading and writing the JSON with our own code copies none of the page. That is a reading of the situation, not legal advice; no source states terms for the format.

## The round file

An object with `config` and `questions` ([skill][skill]). The page also takes [a bare array of questions][ingest].

| Part | What the page needs | Source |
|---|---|---|
| `config` | Optional. Known fields: `title`, `tagline`, `product`, `project`, `folder`, `needs_wizard`, and for brainstorms `kind` and `round`. Others are dropped | [normConfig][cfg] |
| Each question | `id`, `section`, `title` as text, and `options` as a list (a number question needs none) | [validateQuestions][val] |
| Recommended by the skill, not enforced | `question` ending in "?", `project`, `needs_wizard` | [skill][skill], [checker script][check] |
| Optional per question | `context`, `detail`, `links`, `extra`, `customLabel`, `custom`, `skip`, `recommend`, `because`, `followups`, `type`, `items` | [skill][skill] |

- `detail` blocks are `quote`, `note`, `code` and `stake`. `extra` popups add `text` and `table`. All text is escaped plain text, not Markdown ([rendering][ctx]).
- Ids are unique across questions and follow-ups; row ids are unique in their batch. Labels are unique in a question. Bad files are [refused whole][val].

### How versions are marked

- There is **no schema version field**. `config.needs_wizard` gives the oldest wizard the round is for, such as `0.3.0`, or `0.4.0` for ranking, number and bracket questions ([skill][skill]).
- Answers carry [`meta.wizard_version`][export], the version that wrote them. The skill's sample leaves this field out, but the code always writes it.
- **The skill and page differ:** the skill says an older wizard warns about a newer round. In 1.1.3 the check [`needsNewer`][needs] is defined but nothing calls it; the page only [refuses a malformed version][verp]. An unknown question `type` is refused.
- The project moves fast: from [wizard 0.2.0 on 5 October to 1.1.3 on 12 December 2026][log]. Its author has already [dropped one brainstorm format][log] (0.8.0). Hasana should store the original file unchanged and refuse types it does not know.

### A round's identity

- There is no round id. A [title within a project][skill] is its identity, and a file with the same title replaces the earlier one.
- Answers carry over only for questions with the same id, title, question, type and options, or row id and label ([carryAnswers][carry]).
- Hasana can use its own ids. If it accepts corrected files, it should follow the same carry-over rule.

## Recognising a file

There is no media type, special extension or marker on an unanswered round. The skill suggests the name `<date>-<topic>-round<N>.json`, but says to recognise answers [by `meta.tool`, never by file name][skill].

| What is in the JSON | What it is |
|---|---|
| `meta.tool` is `decision-wizard` and `round.questions` is a list | Saved round with its answers |
| `meta.tool` is `decision-wizard` and only `answers` is a list | Answers alone; the round is needed too |
| `meta.kind` is `backup` with `rounds` | Backup of many rounds; do not treat as one round |
| `meta.kind` or `config.kind` is `brainstorm`, or it has `hold` or `ideas` and no `questions` | Brainstorm |
| No `meta`, `questions` is a list | Unanswered round |
| A bare list | The page tries it as a round; too loose for Hasana to detect by itself |

Source: [ingestParsed][ingest] and [bsIs][bsis]. Suggested Hasana rule: for a `.json` attachment under a size limit, parse on the server, need `config.title` and a valid `questions` list, and offer "Answer this round" only if the whole file validates. The page itself skips folder files [over 8,000,000 bytes][size]. A person's action to turn the file into a round is safer than guessing from any JSON with `questions`.

## Question types

There are five, plus follow-ups. A missing `type` means a single question ([validator][val], [export][export]).

| Type | Shape | Answer that comes back |
|---|---|---|
| Single (no `type`) | Text options, or up to 3 cards (`label`, `text`) | `picked` with the label, or `custom` with typed text |
| `batch` | `items` rows sharing plain text `options`; no cards | `batch`, with `items` holding each row's `answer` and `comment`, and `answered_items`, `total_items`. No typed answer per row |
| `rank` | 2 to 10 options; `recommend` is the full order | `ranked`, with all labels best first, or `custom` |
| `number` | `min`, `max`, optional `step` (1 by default) and `unit` | `picked` with a number, plus `unit`, or `custom` text |
| `bracket` | 4 to 32 options, met in pairs | `picked` winner and every `matches` entry (`round`, `pair`, `winner`), or `custom` |

- **Follow-ups** sit only on single questions. They are single questions themselves, open on any answer or on labels listed in `when`, and cannot nest. A typed main answer opens only those without `when` ([code][fup]). An unused one returns `not_needed`.
- Every question, follow-up and row can carry a `comment`. `custom: false` removes typed answers; `skip: false` removes Skip ([skill][skill]).
- Recommendations use `recommend` and `because`. In a batch they sit on rows.
- Text labels, not option ids, link an answer to an option. Hasana may add ids inside, but exports must use the exact labels.

**Brainstorms** are separate. Round 1 has `topic`, `hold`, `sparks` and `suggest`; round 2 has `aims`, `extras`, `ideas` and `order`. Answers have status `brainstorm` with written, removed, changed and ordered ideas ([format][brain]). They need their own chat-like screens.

## The answers file

`{ "meta": {...}, "answers": [...] }`. A saved file adds `round`, the exact round answered ([export][export], [save][save]).

- `meta` holds `tool`, `wizard_version`, `wizard_title`, `exported_at`, `total`, `answered`, `open`.
- An answer holds `id`, `section`, `issue` (the title), `question` if present, `status`, `answer`, and optional `comment`, `unit`, `matches`, `followups`.
- There is **no person, no time per answer and no signature**. The format holds one set of answers. Hasana must record who answered and when, and settle whether several people share one set or each has their own.

## Partly answered rounds

- Every question is exported, including open ones: status `open`, empty `answer`, and any comment. A batch lists every row; an unfinished bracket keeps the matches played ([export][export]).
- A batch counts as answered only when all rows are, and a question only when its open follow-ups are too ([count][fup]). Follow-ups are not counted in `total`.
- "Open" cannot tell "skipped on purpose" from "not reached yet". There is no submitted or finished flag in the file. The wizard's own "marked as answered" state [never goes into the file][readme]. **Hasana needs its own "Finished answering" step.**
- The page saves answers in [browser local storage][store]. With a connected folder, it also writes into the round's file [after each answer][readme]. An unrecorded ranking or number is only a [draft in memory][draft]. Clearing site data [erases the list][readme].
- Loading a saved file brings partial answers back ([import][import]).

## Embedding and capturing answers

**Can it be framed?** The page's response on 22 December had no `X-Frame-Options` or `Content-Security-Policy` header, and its script has no code to block framing, so a frame should show it (inferred). GitHub or the author could change this. Hasana's own `frame-ancestors 'none'` stops others framing Hasana, not Hasana framing them ([code](https://github.com/alaa13212/Hasana/blob/development/src/Hasana.Server.Apis/Extensions/FramingProtectionExtensions.cs)).

**Can a round be sent in?** Yes. The page supports [`#open=` followed by base64url JSON][open]: `{ "file", "round", "answers" }`. It is for another app to open rounds. A fragment is not part of the web request, so the round does not go to GitHub's server. But sent answers are used [only if the browser does not already have that round][opensent]; an older local copy wins over newer answers held by Hasana.

**Can answers be sent out?** Not automatically to a host.

- The page has no `window.postMessage`, `message` listener, callback address or upload call. Its one `postMessage` is a [`BroadcastChannel`][bc] between the wizard's own tabs.
- It keeps the current answers in a hidden [`#wiz-export`][node] element, [updated on each save][updnode]. A host could read this only on the **same origin**: [scripts cannot read a cross-origin frame](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/iframe). It is not a documented feature.
- Hosting a copy on Hasana's origin would allow that, but needs permission. It would also let 13,500 lines of outside script act with the signed-in person's rights. A `javascript:` address in a round's `links` is [escaped but not refused][ctx], which adds risk there.
- A sandbox without `allow-same-origin` blocks storage. The page [stores a round before it opens it][commit], so loading should fail with a "storage is full" message (inferred).
- In a third-party frame, storage is [kept apart per top-level site](https://developer.mozilla.org/en-US/docs/Web/Privacy/Guides/State_Partitioning), so the person's usual rounds would not show. Folder and file pickers [are refused in cross-origin frames](https://wicg.github.io/file-system-access/), so automatic file saving would not work.

That leaves copy and paste, or a downloaded file. The clean fix would be the author adding a documented `postMessage` exchange with an origin check, plus a licence.

## Outside services

- The README says answers are [not sent anywhere and only Google Fonts is loaded][readme]. The code agrees: no `fetch`, `XMLHttpRequest`, `WebSocket` or `sendBeacon` in the page, and the only outside loads are [`fonts.googleapis.com` and `fonts.gstatic.com`][fonts].
- The [service worker][sw] fetches the page's own files and those fonts. Links in a round open the site they name when clicked.
- Opening the hosted page still contacts GitHub Pages and Google. Hasana has already [rejected loading a script from a CDN](https://github.com/alaa13212/Hasana/blob/development/docs/adr/0013-the-board-drags-with-vendored-sortablejs.md) because an install should not call a third party to open a page. The hosted page would also fail on a closed network unless already cached.

## Arabic and phones

**Arabic**

- Round content works: each piece gets [`rtl` or `ltr` from its words][dir], typed boxes use `dir="auto"`, code stays left to right, and an [Arabic font][fonts] is loaded.
- The interface does not: the page is [`lang="en"`][head], with fixed English buttons such as [Skip and Finish now][buttons], English month names, and no language setting found. Arabic questions sit in an English, left-to-right frame. The skill says [right-to-left text is safe in every field][skill].
- Hasana needs [English and Arabic on every screen](https://github.com/alaa13212/Hasana/blob/development/CODE_STANDARDS.md#interface-language).

**Phones**

- The page has a mobile viewport and [narrow layouts][phone]: the question list turns into a strip and batch rows stack. Ranking works by drag or arrows ([skill][skill]). It [installs on Android and iPhone][readme].
- Folder saving is not a phone feature: the README limits it to Chrome and Edge on a computer. A phone user copies or downloads answers.
- No phone or screen-reader test was done here.

## Embed or draw natively

| | Frame the hosted page | Host a copy | Draw natively |
|---|---|---|---|
| Permission | Page stays at its source; no stated terms | Needed, none given | Own code; none taken from the page |
| Answers reach Hasana | By hand only | Possible through an undocumented element | Directly, after each answer |
| Partial answers | Per browser; can disagree with Hasana | Per browser unless changed | On the server, on any device |
| Who may answer, history, live updates | None | Must be built around it | Can use Hasana's rules |
| Outside calls | GitHub and Google | Google, unless changed | None |
| Arabic interface | No | No, unless changed | Yes |
| Look | Its own, with companions | Its own | Hasana's |
| Agent use | Agent cannot see frame answers | Extra work | Same service can export answers JSON |
| Cost | Small, but weak result | Medium, with security and upkeep | Largest first build; one form per type |
| New question types | Come for free, can also break | Update each time | Must be added |

## What Hasana would need for the native route

1. A strict parser and validator for the five types, with size limits, unknown types refused and links limited to `http` and `https`. The size limits are our choice: the page sets few.
2. The original round kept unchanged with a content hash, tied to the task and attachment.
3. Answers saved on the server per question, follow-up and row, with person and time, and a check for two people answering at once.
4. A finished step apart from the counts of answered and open.
5. Screens for single, batch, ranking, number, bracket, follow-ups, notes, evidence and popups. Ranking can reuse the SortableJS that Hasana already ships, with arrows for keyboards. A bracket is the most special and could come later, but its rounds must then be refused, not half shown.
6. Export in the wizard's saved-file shape, and import of an answered file. Match on ids and check labels. Treat claims in an imported file as unsigned: record who imported it.
7. The same read and answer rights for an agent, so it can collect answers without a pasted file.

**Fit with Decision requests.** Hasana already has a [Decision request](https://github.com/alaa13212/Hasana/blob/development/GLOSSARY.md): one question, one decider, [options with trade-offs](https://github.com/alaa13212/Hasana/blob/development/src/Hasana.Application/Decisions/DecisionRequestForm.cs) and one answer. A plain question with cards maps well. Batch, ranking, number, bracket, follow-ups, partial saves and evidence blocks do not. Hasana's "Round" also already means one asking of a review or decision. So a wizard round looks like its own thing that may feed Decisions, with a different name. This is advice, not a source's claim.

**Choices left to the owner:** who may answer; one shared set or one per person; whether finishing changes the task's status; whether answers also show as Decisions; whether brackets ship first.

## Where sources are silent

- Any licence, terms of use, or permission to frame or link to the page.
- Any promise to keep the format stable. No JSON Schema or schema version was found.
- Any supported way to embed the page or receive answers from it.
- Who answered, answers from several people, conflicts, and a "finished" signal in the file.
- Upper limits for questions, options on a single question, rows, or text length.
- Plans for an Arabic interface, and any accessibility conformance level.
- How the page behaves in a real frame or on real phones: not documented, and not tested here.
- What Google logs for font requests: its [FAQ page](https://fonts.google.com/faq#privacy) could not be read as text, so nothing is claimed.

[ver]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L1721
[tree]: https://github.com/AbdurrahmanKh/decision-wizard/tree/44dea9a6c34f2d91ed402caf465d425684bc632c
[skill]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/d-wizard/SKILL.md
[check]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/d-wizard/scripts/validate_round.py
[brain]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/d-wizard/references/brainstorms.md
[readme]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/README.md
[log]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/CHANGELOG.md
[sw]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/sw.js
[head]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L2
[fonts]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L12-L14
[phone]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L896-L921
[node]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L1577
[cfg]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L1754-L1768
[needs]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L1797
[store]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L1920-L1928
[updnode]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L1937-L1942
[fup]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L2275-L2303
[buttons]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L2607-L2609
[dir]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L2663-L2674
[ctx]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L2807-L2832
[draft]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L2906
[export]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L3329-L3386
[verp]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L3982-L3986
[val]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L3987-L4046
[import]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L4070-L4116
[carry]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L4155-L4201
[commit]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L4222-L4234
[ingest]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L4257-L4279
[save]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L4447-L4451
[size]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L4739-L4741
[bc]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L6100-L6124
[open]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/README.md#opened-from-another-app
[opensent]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L6212-L6227
[bsis]: https://github.com/AbdurrahmanKh/decision-wizard/blob/44dea9a6c34f2d91ed402caf465d425684bc632c/index.html#L11059-L11064
