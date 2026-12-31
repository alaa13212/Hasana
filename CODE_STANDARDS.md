# Code Standards

**We follow the Microsoft [C# coding conventions](https://learn.microsoft.com/dotnet/csharp/fundamentals/coding-style/coding-conventions) and [.NET Framework design guidelines](https://learn.microsoft.com/dotnet/standard/design-guidelines/), except for the rules below.** Anything not listed here uses the .NET recommendation.

The build and the git hooks (the same checks CI runs) enforce whatever a tool can check, and fail on any breach:

- [`.editorconfig`](.editorconfig) sets naming, formatting, `var`, and unused and redundant code; the build checks them. [`Hasana.slnx.DotSettings`](Hasana.slnx.DotSettings) gives Rider the same rules.
- [`src/Hasana.Analyzers`](src/Hasana.Analyzers) reports `HSN` diagnostics, listed in [`Descriptors.cs`](src/Hasana.Analyzers/Descriptors.cs).
- [`scripts/unused-accessors.cs`](scripts/unused-accessors.cs) finds property accessors nothing calls, once the whole solution is built.
- [`BannedSymbols.txt`](BannedSymbols.txt) bans reading the system clock.
- [`scripts/check-glossary.sh`](scripts/check-glossary.sh) limits the length of a definition in `GLOSSARY.md`.

Review checks the rest.

## Access

- Start every member as `private` and widen access only when another type needs it.
- Treat every `public` member as a stable contract. Changing one later is a breaking change for its callers.
- Infrastructure's public surface is tracked in `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt`. A new public member fails the build until it is added there, so widen access on purpose. Everything else in Infrastructure stays `internal` and is reached through the interfaces Application declares.
- Use `protected` only inside inheritance hierarchies we own. Prefer composition.

## Naming

| Kind | Rule | Example |
|---|---|---|
| `const` and `static readonly` fields, any access | `SCREAMING_SNAKE_CASE` | `MIGRATION_LOCK_KEY` |
| Private static mutable fields | `_camelCase` with no `s_` prefix | `_instanceCount` |
| Abstract base classes | `Base` suffix | `NotificationChannelBase` |
| Booleans | `is`, `has`, `can`, `should` or `did` prefix | `IsLeadOnly`, `hasReviewers` |
| Enums, including `[Flags]` enums | Singular names | `TeamRole`, not `TeamRoles` |
| Domain concepts | The term in [`GLOSSARY.md`](GLOSSARY.md), never a synonym it lists under _Avoid_ | `Intake`, `Requester` |

## Explicit Types

Declare explicit types. Never use `var`. Target-typed `new()` is allowed.

```csharp
int[] dueDays = new int[4];
List<Team> teams = new();
```

## File Layout

- Keep each top-level class, interface, struct, record or enum in its own file, named after the type. A supporting definition may share the file only when it exists solely to serve the main definition, such as an enum that only that class uses. Place it after the main definition.
- Split a large class into smaller types, never into partial files or `#region`s. Use `partial` only when a source generator requires it.
- Use `using` directives and short type names. Use fully qualified names only to resolve ambiguity.
- Order members as follows:
  1. Constants
  2. Static fields and properties
  3. Events
  4. Instance fields
  5. Instance properties
  6. Constructors
  7. Public methods
  8. Non-public methods
  9. Nested types, sorted by name

## Layers

Each layer depends only on the layers below it: Domain, then Application, then Infrastructure and the server projects. The client and the CLI depend on Application.

| Layer | Holds | Never holds |
|---|---|---|
| `Hasana.Domain` | Entities (every type a `DbSet` holds), value objects, domain rules, and the interfaces domain logic calls | References to any other Hasana project |
| `Hasana.Application` | `[RemoteService]` interfaces with their forms and results, refusals, validation, and the interfaces for what lies outside: database work, email, jobs, sessions | Implementations of what lies outside |
| `Hasana.Infrastructure` | Implementations of Domain, Application and its own interfaces, the `DbContext`, `IEntityTypeConfiguration<T>`, migrations, email, outside HTTP | Entities |
| `Hasana.Server`, `Hasana.Server.Apis` | The host and HTTP glue, implementing interfaces from the layers below such as `ICurrentSession` | Entities |
| `Hasana.Server.Client` | Pages, components and the browser seams it implements itself | Entities' persistence and server work |
| `Hasana.Cli` | Signing in, and the commands made from the agents' tools | Features of its own |

- Change an existing task or project, in bulk too, only through `IWorkChanges` in `Hasana.Infrastructure/Changes`: it holds the row, reads it fresh, saves and tries again after a lost race. A service gives it the decision and saves nothing itself (HSN0021, HSN0022). Some of its methods leave the caller's rights to the decision: read the comment of the one you call. Every entity that is a task or project, or part of one, implements `IWorkRecord`.
- Register each service behind an interface from a layer the table below allows (HSN0019). Its constructor takes interfaces, not concrete classes (HSN0020).

  | Service declared in | Implements an interface from |
  |---|---|
  | `Hasana.Domain` | Domain |
  | `Hasana.Application` | Application or Domain |
  | `Hasana.Infrastructure` | Infrastructure, Application or Domain |
  | `Hasana.Server.Apis` | Infrastructure, Application or Domain |
  | `Hasana.Server` | Server.Apis, Infrastructure, Application or Domain |

  Hosted services (`AddHostedService`) implement the framework's `IHostedService` instead, and the `DbContext` is registered as itself. A constructor may also take an abstract class such as `TimeProvider`, a delegate, the `DbContext`, or a value registered as an instance, such as settings read from configuration (`AddSingleton(EmailSettings.Read(configuration))`).
- When Infrastructure needs a seam that Application or Domain calls, declare the interface there and implement it in Infrastructure.
- Put each entity in Domain beside the value objects it uses.
- Map an entity to the shape a caller needs with a factory on the target type, such as `SignedInPerson.From(person)`, not a method on the entity that reaches up a layer.

## Projects

- Each project has an `AssemblyMarker` type for assembly scanning (`typeof(AssemblyMarker).Assembly`), so scanning never depends on an unrelated type staying where it is.
- Each project that registers services does it in `DependencyInjection/ServiceCollectionExtensions.cs`, one `Add<Layer>` method the host calls. The host never registers a layer's internals itself.
- The HTTP API is declared as `[RemoteService]` interfaces in Application. The generator writes the client proxies and the `/api/app` endpoints; nobody writes either by hand. Only what cannot be a remote service call is mapped by hand, in the `Map…` methods of `Hasana.Server.Apis/Extensions`: the bytes of files, logos and Person pictures, live updates, and protocols others define, such as OAuth, MCP and GitHub's webhooks.

## Agents' Tools and the CLI

The MCP server and the CLI have the same features, because both are made from `IAgentToolSets` in `Hasana.Application/Agents/Tools` (ADR 0018).

- Add a feature as a method marked `[AgentTool]` and `[Description]` on an interface that `IAgentToolSets` names, and implement it in `Hasana.Server.Apis/Agents`. The build fails until it is implemented; the MCP tool and the CLI command, with its help, come by themselves.
- Never declare an MCP tool elsewhere (HSN0032) or leave a method of a set unmarked (HSN0033). In the CLI, only `OAuthRequests` and `ToolCaller` send requests (HSN0034).

## Generics

Generics are the design tool against duplication. When two types, members or components differ only in the type they handle, write one generic and pass the type. Search `Components/`, `Forms/` and the `Extensions/` folders before writing markup or a helper, and extend what exists.

- Write `<OptionField TValue="TeamRole">`, not `<TeamRoleField>` beside `<SettingField>`.
- Write `ToInvariantString<T>(this T value) where T : IFormattable`, not one overload for `int` and another for `long`.
- Constrain the type parameter to what the body needs (`IFormattable`, `INumber<T>`, `struct, Enum`), so the compiler checks every use.
- When the varying part is behaviour rather than a type, pass it in (a `Func<T, string>` for an option's text, a `RenderFragment<T>` for a row) instead of copying the component.

## Components

- Build screens from reusable components in `Components/` and `Forms/`. A page composes components and writes no raw `<button>`, `<input>`, `<select>`, `<textarea>`, `<label>`, `<form>`, `<table>`, `<ul>` or `<ol>`.
- Start with small components, such as `ActionButton` and `RefusalAlert`. Grow a bold one, such as `ItemList<TItem>` or `RefusalForm<TModel>`, when a shape will repeat across many screens: make it generic over the item type and take templates for what varies.

## Control Flow

- Use early returns (guard clauses) instead of nested conditions.
- Omit braces when the body is a single statement that fits on one line. Put that statement on its own line. Use braces for every other body.

```csharp
public void Pause(DateTimeOffset at)
{
    if (IsPaused)
        return;

    _pausedAt = at;
}
```

## Values and Parameters

- Give every number or string that controls behavior a named constant. Use enums for fixed sets of values instead of strings.
- Define each constant in the type or feature that owns it.
- A method with three or more data arguments takes one parameter object instead. Use a `readonly struct` for small, short-lived values passed by value. Use a class for long-lived or shared data. Injected constructor dependencies and the methods of agents' tools, whose parameters are the arguments agents send, are exempt.

```csharp
Forward(new ForwardRequest(task, toTeam, note: "Needs design input"));
```

## Forms

- Put each answer's rule on its property as a `RefusalAttributeBase` attribute from `Hasana.Application/Validation`. The client and the server both check the rules through `RefusalRules`, so a form never lists them by hand.
- Build forms from `RefusalForm` and the fields in `Hasana.Server.Client/Forms`, which bring the labels and refusal messages. A page only binds fields to its form model.

## Time

Read the time only from the injected `TimeProvider`, never `DateTime.Now` or `DateTimeOffset.UtcNow`, so tests can move the clock.

## EF Core Entities

Configure each entity mapping at the lowest tier that expresses it:

1. **Conventions.** The context maps names to snake_case, so table and column names come from the `DbSet` and property names. A navigation property beside its `<Navigation>Id` property defines the foreign key, and a required foreign key cascades on delete.
2. **Attributes** for what conventions miss: `[Key]` on a key not named `Id`, `[Column(TypeName = …)]` for a store type, `[StringLength]`, `[Index]`, and `[ForeignKey]` when the key property breaks the naming pattern or is also the primary key.
3. **`IEntityTypeConfiguration<T>`** for what attributes cannot express, such as default values, value conversions and query filters.

Configuration that restates a convention is dead code: delete it. `[Table]`, `[Column("name")]` and `HasForeignKey()` appear only where the name or key differs from the convention's result.

```csharp
[Index(nameof(TeamId), nameof(CompletedAt))]
public class TaskItem
{
    public long Id { get; set; }

    [StringLength(500)] public string Name { get; set; } = string.Empty;

    public long TeamId { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public Team Team { get; set; } = null!;
}
```

Generated migrations are `internal`; change the `public` that `dotnet ef migrations add` writes, or the public API check fails the build.

## Shared Helpers

- General-purpose helpers (conversions, parsing, date and time math, collections, strings, EF Core and query plumbing) live in an `Extensions/` folder of the lowest layer that needs them: `Hasana.Domain/Extensions/` when more than one layer uses them, otherwise that project's own `Extensions/`.
- Entities, models, endpoints and services hold no private general-purpose helpers.

## Events

- Pair every event subscription with an unsubscription. For components and services, unsubscribe in `Dispose`.
- Subscribe with named methods instead of anonymous delegates, so that the handler can be removed.
- Avoid static events, because they keep every subscriber alive.

## Comments

- A comment says **what** a symbol is or does, and nothing else. It never says:
  - why it exists or was chosen;
  - how it works;
  - plans or plan phases;
  - requirement documents, issues or tickets;
  - the history of a decision;
  - what the name already says (no comment explaining `AddStorageService()`).
- Comment symbols (types and members), never statements.
- Keep a comment short. A single line of code never carries paragraphs of comment.
- No `ponytail:` comments.

## Code Smells

Review treats the smells of Fowler's _Refactoring_ (ch. 3) as judgement calls: Mysterious Name, Duplicated Code, Feature Envy, Data Clumps, Primitive Obsession, Repeated Switches, Shotgun Surgery, Divergent Change, Speculative Generality, Message Chains, Middle Man and Refused Bequest. A rule above overrides any of them.

`scripts/check-duplicates.sh` (jscpd, in `scripts/check.sh` and CI) fails on any block of C# or Razor of 10 lines or more that appears twice. Fix it by extracting the shared shape; there is no list of known duplicates.

## Where Reviews Find Mistakes

Reviews keep finding these, and no tool catches them. Check each against the change:

- **Near copies.** A second dialog, form or predicate beside one that exists. Extend the existing one.
- **Read, decide, save.** A write that reads, decides and then saves lets a concurrent change slip between. Outside `IWorkChanges`, a write that decides on what it read uses `ChangeHoldingAsync` or `ChangeResolvingConflictsAsync` in `DbContextExtensions`. Test the race.
- **Text left untrue.** A new kind or state makes glossary entries, XML comments and lists of kinds elsewhere false. Update them all.
- **A control that hides what is set.** A picker that shows "Any", or nothing, while a filter or value it cannot name is in force. Show that something is set, and let the person clear it.
- **Layers that take the clicks.** A change of position or stacking that lets a backdrop or header cover a menu. A test in code still passes: try it with a real click.
- **Default settings only.** Test a rule with project settings off and on, statuses set by hand, optional and Required items, and later rounds.
- **Words to avoid.** Types, members and form fields named with a word `GLOSSARY.md` lists under _Avoid_.
- **Glossary entries that are no domain terms.** Check each new entry against [Write an entry](docs/agents/domain.md#write-an-entry).
- **Data nobody can see.** Anything stored, such as an earlier round, an option or a file, can be seen again on a screen.
- **Interrupted work.** A killed process leaves partial files and half-done jobs, and removing the last of something leaves an empty state. Handle both.
- **Going on after a wait.** What runs after an `await` acts though the person meanwhile left the page, typed on, moved the highlight or pressed again. Check after the wait that the component is alive and the thing acted on is still the current one, and test it.
- **Unsaved words lost.** Words a person typed leave the page without them: a live update, a new day, a refused save or a setting that somebody else changed replaces the form. Keep the words, say why they cannot be saved, and let the person copy or discard them.
- **Texts left untrue.** A new feature makes an exception to what an older hint, summary, refusal, glossary entry or `docs/` page says, such as "only what you choose is sent". Search for the texts about what changed, in both languages, and correct them in the same change.
- **Built inline.** A record that a service returns comes whole from a factory in its own file, such as `From`, `ListOf` or `None`, not from a service's own mapping or a `with` that fills in what the factory left out. A factory that needs more than its source takes a readout, such as `RecordedDecisionReadout`; one the database runs is an expression in the record's file, such as `TagSummary.FROM_TAG`. HSN0023 misses the results of services that are not remote, such as `AgentProject`, and records of the Domain. Tests may build any record themselves; a record without an `Id` whose every value the compiler demands, such as `SearchGroup`, may be built anywhere.
- **False empty states.** "Nothing yet" shows only when there is nothing, not when items are hidden, filtered or cut off.
- **Comments that explain why.** Look for "so that", "because" and "as".
- **Notices.** Nobody is told twice of one action, or told of a task they can no longer read.
- **Visibility.** Names, counts, mentions and live updates reveal only what the reader may read. So does what was set up earlier, such as a Rule on a field of a project its person has left since: check again when it runs or shows. The live update of a list, such as an Intake or the project list, may tell everyone who watches it that something in it changed, never what.
- **Helpers that fail or hang.** File storage, the live connection, the scanner or a database read that only dresses a page throws or never answers, and takes the main action down with it. Limit the wait, finish the action without the helper and log it. An answer that comes after the limit changes nothing, such as putting a file in the next draft. Test a helper that fails, one that never answers and one that answers late.
- **Tests that race the server.** A test that moves the clock, runs jobs or changes a database setting while the server's own worker or other tests use them, or that asserts on the first thing it reads, passes on a quiet computer and fails on a busy one. Leave the work to one side only, wait for the outcome itself, and read it again before calling it missing.
- **Rights.** A right is exactly as wide as the user story's actor: "As an assignee" means every assignee.
- **Screen and service ask different rules.** A service rule such as "may change either task" while the screen gates only on the open task's right, or a choice the screen offers or keeps that the service then refuses. Both ask one rule in the Domain.
- **Outcomes nobody gave.** An outcome worked out from what is left, such as a review approved once the part somebody objected to is removed or made optional. Dropping something never approves, completes or returns by itself unless the ticket says so.
- **Following too early or twice.** A status, completion, notice or Rule worked out before the whole change is in place, or again for each step of it. Make the whole change first, then follow it once, and test the steps in another order.
- **Actions that lead nowhere.** A button, link or advice that some who see it cannot finish: a lead of a team above, a guest, an admin with no team, someone whose teams come from the sign-in provider. Follow it to its end as each of them, and see the result show on the page it was begun on.
- **Unbounded loads.** A query that loads every row of a kind (every readable review, every crawled item) into memory to filter or count in C#, or sends a list of ids back to SQL, grows with the workspace. Filter, count and delete in SQL, and page or batch what must be read. A query run once for each item of a list grows the same way: read them in one.
- **Unnamed or doubled names.** An icon, dot or button that only its look explains has no name for a screen reader, and two of the same kind on one page share an id or a name. Name each by what it acts on, and make its id from the item's.

## Flaky Tests

A test that fails and then passes on a rerun is flaky, and its failure is a bug in the test or the code. Find out why it failed from the failure the test run or CI prints, fix the cause, and never retry, skip or loosen the test to get past it. If the fix is not yours to make, open an issue with the failure and say so in your report.

## Logging

Write actionable log messages. Include the subsystem, the identifying context and what went wrong.

```csharp
_logger.LogError("Review round missing for TaskId={TaskId} Round={Round}", taskId, round);
```

## Interface Language

Every screen ships in English and Arabic and works at phone width from its first commit.

- Put every word Hasana shows in `Localisation/Strings.resx` and `Strings.ar.resx`, and read it through `IStringLocalizer<Strings>`. The brand name "Hasana" is never translated. A missing Arabic string shows its English one; a language is listed only while it translates at least 80 percent of the English strings, which `LanguageTests` checks.
- Show an enum value with `Localizer.Name(value)`, whose key is the enum's name then the value's, such as `RefusalShortPassword` or `TeamRoleLead`. Never write a per-enum lookup.
- Render text a person typed (task names, descriptions, comments, team, field and tag names) with `<UserText>`: inline for a name, `IsBlock` for a description or comment. Never look it up in `Strings`.
- Isolate a typed name set among interface words, whose direction may differ from the name's. In markup, use `Localizer.WithUserText("SubtaskOf", name)`, and for several names `<UserTextList Texts="names"/>` or `new ListedText(names)` among the arguments of `WithUserText`. In plain text, such as an `aria-label`, a dialog title or an email, use `Localizer["EditNamed", name.Isolated()]`, `Localizer.ListOf(names)` for several, and `Localizer.OptionText` for an `<option>`, which must start with the name as typed for the keyboard to find it. HSN0024 misses names joined with `+`, interpolated outside the arguments of `Localizer[…]`, or set into an email with `string.Format`. Never store, search, send to an agent or put in an editor a text with isolates.
- Style with Tailwind and daisyUI classes (ADR 0009). Use logical utilities only (`ms-`, `me-`, `ps-`, `pe-`, `start-`, `end-`, `text-start`, `text-end`, `rounded-s-`); `scripts/check-logical-css.sh` fails CI and pre-commit on physical ones (`ml-`, `pr-`, `left-`, `text-right`, `rounded-l-`...) and on physical properties in `.razor` files and `Styles/`.
- After `:has()`, end a selector in a class, or put `:has()` on the styled element itself: `.row > .name:has(~ .mark)`, not `.row:has(> .mark) > a`. Otherwise browsers restyle every such element on the page whenever one is added or removed. `scripts/check-has-css.sh` fails CI and pre-commit on the plain cases.
- Format dates and numbers with the current culture. `Language` keeps the calendar Gregorian, digits Western, and numbers, percentages and currency written with a decimal point and a comma between thousands (`1,000.4`) for every language, because browsers and servers disagree on them.
- Test each screen with bUnit through `LocalisedContextBase`, rendering it in every listed language. Await every click, or other event, on an element the test waited for: `await page.WaitForElement("#save").ClickAsync()`, not `.Click()`. HSN0035 finds a click on what a `WaitFor…` call returned or inside one, and a dropped task. While the server's answer is held, keep the task and await it after answering.
