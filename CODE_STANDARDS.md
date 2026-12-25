# Code Standards

**We follow the Microsoft [C# coding conventions](https://learn.microsoft.com/dotnet/csharp/fundamentals/coding-style/coding-conventions) and [.NET Framework design guidelines](https://learn.microsoft.com/dotnet/standard/design-guidelines/), except for the rules below.** Anything not listed here uses the .NET recommendation.

The build and the git hooks (the same checks CI runs) enforce whatever a tool can check, and fail on any breach:

- [`Hasana.slnx.DotSettings`](Hasana.slnx.DotSettings) and [`.editorconfig`](.editorconfig) set naming, formatting, `var`, redundant braces and `#region`; inspectcode and the build check them.
- [`src/Hasana.Analyzers`](src/Hasana.Analyzers) reports `HSN` diagnostics for comments on statements, long and `ponytail:` comments, hand-written `partial`, file names, member order, Boolean and abstract class names, three or more data parameters, static events and anonymous handlers, missing `AssemblyMarker`, service registration and helper locations, multi-line bodies without braces, methods that repeat one body for different types, entities and entity configurations in the wrong layer, services registered without an interface from an allowed layer, services that take concrete classes, saves and bulk changes of tasks and projects outside the changes module, records that remote services return built outside their own file when they have an `Id` or their construction may leave out a value, `*View`, `*Row` and `*Summary` records built outside theirs, and typed names set into interface words without isolating them.
- [`BannedSymbols.txt`](BannedSymbols.txt) bans reading the system clock.
- [`scripts/no-ponytail.sh`](scripts/no-ponytail.sh) rejects `ponytail:` comments in files the analyzers don't read.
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
- Use `partial` only when a source generator requires it. Split a large class into smaller types instead of partial files.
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
- Never use `#region`. Split a large class instead.

## Layers

Each layer depends only on the layers below it: Domain, then Application, then Infrastructure and the server projects. The client depends on Application.

| Layer | Holds | Never holds |
|---|---|---|
| `Hasana.Domain` | Entities (every type a `DbSet` holds), value objects, domain rules, and the interfaces domain logic calls | References to any other Hasana project |
| `Hasana.Application` | `[RemoteService]` interfaces with their forms and results, refusals, validation, and the interfaces for what lies outside: database work, email, jobs, sessions | Implementations of what lies outside |
| `Hasana.Infrastructure` | Implementations of Domain, Application and its own interfaces, the `DbContext`, `IEntityTypeConfiguration<T>`, migrations, email, outside HTTP | Entities |
| `Hasana.Server`, `Hasana.Server.Apis` | The host and HTTP glue, implementing interfaces from the layers below such as `ICurrentSession` | Entities |
| `Hasana.Server.Client` | Pages, components and the browser seams it implements itself | Entities' persistence and server work |

- Change an existing task or project only through `IWorkChanges` in `Hasana.Infrastructure/Changes`: it holds the row, reads it fresh, saves and tries again after a lost race. `ChangeTaskAsync`, `ChangeTaskUnderParentsAsync` and `ChangeProjectAsync` also check that the caller may make the change. The `AsReader` methods and `ChangeTaskHomeAsync` check only that the caller may read, and `ChangeTasksAsync` and `ChangeProjectsAsync` check nothing, so their decision checks the right. A service gives it the decision and saves nothing itself (HSN0021). Change rows in bulk through it too (HSN0022). Every entity that is a task or project, or part of one, implements `IWorkRecord`.
- Register each service behind an interface from a layer the table below allows (HSN0019). Its constructor takes interfaces, not concrete classes (HSN0020).

  | Service declared in | Implements an interface from |
  |---|---|
  | `Hasana.Domain` | Domain |
  | `Hasana.Application` | Application or Domain |
  | `Hasana.Infrastructure` | Infrastructure, Application or Domain |
  | `Hasana.Server.Apis` | Infrastructure, Application or Domain |
  | `Hasana.Server` | Server.Apis, Infrastructure, Application or Domain |

  Hosted services (`AddHostedService`) implement the framework's `IHostedService` instead. A constructor may also take an abstract class such as `TimeProvider`, a delegate, the `DbContext`, or a value registered as an instance, such as settings read from configuration (`AddSingleton(EmailSettings.Read(configuration))`).
- When Infrastructure needs a seam that Application or Domain calls, declare the interface there and implement it in Infrastructure.
- Put each entity in Domain, beside the value objects it uses, and its `IEntityTypeConfiguration<T>` in Infrastructure.
- Map an entity to the shape a caller needs with a factory on the target type, such as `SignedInPerson.From(person)`, not a method on the entity that reaches up a layer.

## Projects

- Each project has an `AssemblyMarker` type for assembly scanning (`typeof(AssemblyMarker).Assembly`), so scanning never depends on an unrelated type staying where it is.
- Each project that registers services does it in `DependencyInjection/ServiceCollectionExtensions.cs`, one `Add<Layer>` method the host calls. The host never registers a layer's internals itself.
- The HTTP API is declared as `[RemoteService]` interfaces in Application. The generator writes the client proxies and the `/api/v1` endpoints; nobody writes either by hand. The bytes of an attached file are the exception: they are streamed to and from endpoints in `Hasana.Server.Apis`, which answer a download from object storage with a redirect to a signed link (an SVG shown as a picture is streamed, to keep its sandbox policy), with their addresses in `AttachmentRoutes`, and in `PublicFormRoutes` for the files of people without an account, and the client calls them from `BrowserFiles`. One of them, `links/{token}`, is anonymous: it gives one file to whoever holds the link, which Hasana made for an agent and which ends by itself. What an agent's client calls is the other: the OAuth metadata, registration and token endpoints and the MCP endpoint follow their own protocols and are mapped by `MapAgents`. What GitHub calls is one more: its signed webhook deliveries follow GitHub's protocol and are mapped by `MapGitHubWebhooks`. So are logos: browsers read them from the addresses in `BrandingRoutes`, mapped by `MapBrandLogos`.

## Generics

Generics are the design tool against duplication. When two types, members or components differ only in the type they handle, write one generic and pass the type.

- Write `<OptionField TValue="TeamRole">`, not `<TeamRoleField>` beside `<SettingField>`.
- Write `ToInvariantString<T>(this T value) where T : IFormattable`, not one overload for `int` and another for `long`.
- Constrain the type parameter to what the body needs (`IFormattable`, `INumber<T>`, `struct, Enum`), so the compiler checks every use.
- When the varying part is behaviour rather than a type, pass it in (a `Func<T, string>` for an option's text, a `RenderFragment<T>` for a row) instead of copying the component.

## Components

- Build screens from reusable components in `Components/` and `Forms/`. A page composes components and writes no raw `<button>`, `<input>`, `<select>`, `<textarea>`, `<label>`, `<form>`, `<table>`, `<ul>` or `<ol>`.
- Start with small components, such as `ActionButton` and `RefusalAlert`. Grow a bold one, such as `ItemList<TItem>` or `RefusalForm<TModel>`, when a shape will repeat across many screens: make it generic over the item type and take templates for what varies.
- Search `Components/` and `Forms/` before writing markup, and extend the component that exists instead of adding a near copy.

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
- Build forms from `RefusalForm` and the fields in `Hasana.Server.Client/Forms`. A page binds fields to its form model and writes no inputs, labels or refusal messages of its own.

## Time

Read the time only from the injected `TimeProvider`, never `DateTime.Now` or `DateTimeOffset.UtcNow`, so tests can move the clock.

## EF Core Entities

Entities live in `Hasana.Domain` (see [Layers](#layers)). Configure each entity mapping at the lowest tier that expresses it:

1. **Conventions.** The context maps names to snake_case, so table and column names come from the `DbSet` and property names. A navigation property beside its `<Navigation>Id` property defines the foreign key, and a required foreign key cascades on delete.
2. **Attributes** for what conventions miss: `[Key]` on a key not named `Id`, `[Column(TypeName = …)]` for a store type, `[StringLength]`, `[Index]`, and `[ForeignKey]` when the key property breaks the naming pattern or is also the primary key.
3. **`IEntityTypeConfiguration<T>`** in Infrastructure for what attributes cannot express, such as default values, value conversions and query filters.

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
- Search those folders before writing a helper, and call the one that exists.
- When none exists, add it there. Entities, models, endpoints and services hold no private general-purpose helpers.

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

Review treats these smells (Fowler, _Refactoring_, ch. 3) as judgement calls. A rule above overrides any of them.

`scripts/check-duplicates.sh` (jscpd, in `scripts/check.sh` and CI) fails on any block of C# or Razor of 10 lines or more that appears twice. Fix it by extracting the shared shape; there is no list of known duplicates.

| Smell | What it is | Fix |
|---|---|---|
| Mysterious Name | A name that does not reveal what the symbol does or holds | Rename it; if no honest name comes, rethink the design |
| Duplicated Code | The same logic shape in more than one place | Extract the shared shape and call it from both |
| Feature Envy | A method that uses another object's data more than its own | Move the method onto that data |
| Data Clumps | The same few fields or parameters that always travel together | Bundle them into one type |
| Primitive Obsession | A primitive or string standing in for a domain concept | Give the concept its own small type |
| Repeated Switches | The same `switch` or `if` cascade on the same value in several places | Use polymorphism, or one map every site shares |
| Shotgun Surgery | One logical change that needs edits scattered across many files | Gather what changes together into one module |
| Divergent Change | One module edited for several unrelated reasons | Split it so each module changes for one reason |
| Speculative Generality | Abstractions, parameters or hooks for needs nobody has yet | Delete them until a real need shows |
| Message Chains | Long `a.B().C().D()` navigation | Hide the walk behind one method on the first object |
| Middle Man | A type or method that mostly delegates onward | Remove it and call the real target |
| Refused Bequest | A subclass or implementation that ignores most of what it inherits | Replace inheritance with composition |

## Where Reviews Find Mistakes

Reviews keep finding these, and no tool catches them. Check each against the change:

- **Near copies.** A second dialog, form or predicate beside one that exists. Extend the existing one.
- **Read, decide, save.** A write that reads, decides and then saves lets a concurrent change slip between. A change to a task or project goes through `IWorkChanges` (HSN0021, HSN0022); another write that decides on what it read uses `ChangeHoldingAsync` or `ChangeResolvingConflictsAsync` in `DbContextExtensions`. Test the race.
- **Text left untrue.** A new kind or state makes glossary entries, XML comments and lists of kinds elsewhere false. Update them all.
- **A control that hides what is set.** A picker that shows "Any", or nothing, while a filter or value it cannot name is in force. Show that something is set, and let the person clear it.
- **Layers that take the clicks.** A change of position or stacking that lets a backdrop or header cover a menu. A test in code still passes: try it with a real click.
- **Default settings only.** Test a rule with project settings off and on, statuses set by hand, optional and Required items, and later rounds.
- **Words to avoid.** Types, members and form fields named with a word `GLOSSARY.md` lists under _Avoid_.
- **Glossary entries that are no domain terms.** A general programming concept, an implementation detail or a part of a screen, or an entry that tells how a feature behaves. [Write an entry](docs/agents/domain.md#write-an-entry) has the rules.
- **Data nobody can see.** Anything stored, such as an earlier round, an option or a file, can be seen again on a screen.
- **Interrupted work.** A killed process leaves partial files and half-done jobs, and removing the last of something leaves an empty state. Handle both.
- **Built inline.** A record that a service returns comes whole from a factory in its own file, such as `From`, `ListOf` or `None`, not from a service's own mapping or a `with` that fills in what the factory left out. A factory that needs more than its source takes a readout, such as `RecordedDecisionReadout`; one the database runs is an expression in the record's file, such as `TagSummary.FROM_TAG`. HSN0023 rejects one built with `new` or copied with `with` outside its own file, in production code and Razor components; tests may build one themselves. It checks every record that a `[RemoteService]` interface returns, itself or inside another type, and never takes as input, when the record has an `Id` or its construction may leave out a value: a settable property that is not `required`, or a constructor parameter with a default, as in `RuleChoices`. A record struct such as `ImportAdded` is checked where `new()` skips its own constructor. It also checks every `*View`, `*Row` and `*Summary` record. A record without an `Id` whose every value the compiler demands, such as `SearchGroup`, may be built anywhere. Review checks the results it does not see: those of services that are not remote, such as `AgentProject`, and records of the Domain.
- **False empty states.** "Nothing yet" shows only when there is nothing, not when items are hidden, filtered or cut off.
- **Comments that explain why.** Look for "so that", "because" and "as".
- **Notices.** Nobody is told twice of one action, or told of a task they can no longer read.
- **Visibility.** Names, counts, mentions and live updates reveal only what the reader may read.
- **Helpers that fail or hang.** File storage, the live connection, the scanner or a database read that only dresses a page throws or never answers, and takes the main action down with it. Limit the wait, finish the action without the helper and log it. Test a helper that fails and one that never answers.
- **Tests that race the server.** A test that moves the clock, runs jobs or changes a database setting while the server's own worker or other tests use them, or that asserts on the first thing it reads, passes on a quiet computer and fails on a busy one. Leave the work to one side only, wait for the outcome itself, and read it again before calling it missing.
- **Rights.** A right is exactly as wide as the user story's actor: "As an assignee" means every assignee.
- **Screen asks less than the service.** A service rule such as "may change either task" while the screen gates only on the open task's right: the screen asks the same rule as the service.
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
- Isolate a typed name set among interface words, whose direction may differ from the name's. In markup, use `Localizer.WithUserText("SubtaskOf", name)`, and for several names `<UserTextList Texts="names"/>` or `new ListedText(names)` among the arguments of `WithUserText`. In plain text, such as an `aria-label`, a dialog title or an email, use `Localizer["EditNamed", name.Isolated()]`, `Localizer.ListOf(names)` for several, and `Localizer.OptionText` for an `<option>`, which must start with the name as typed for the keyboard to find it. HSN0024 rejects a name on its own among the arguments of `Localizer[…]`, from a delegate or another type's method too; it does not see names joined with `+` or interpolation outside them, or set into an email with `string.Format`. Never store, search, send to an agent or put in an editor a text with isolates.
- Style with Tailwind and daisyUI classes (ADR 0009). Use logical utilities only (`ms-`, `me-`, `ps-`, `pe-`, `start-`, `end-`, `text-start`, `text-end`, `rounded-s-`); `scripts/check-logical-css.sh` fails CI and pre-commit on physical ones (`ml-`, `pr-`, `left-`, `text-right`, `rounded-l-`...) and on physical properties in `.razor` files and `Styles/`.
- Format dates and numbers with the current culture. `Language` keeps the calendar Gregorian, digits Western, and numbers, percentages and currency written with a decimal point and a comma between thousands (`1,000.4`) for every language, because browsers and servers disagree on them.
- Test each screen with bUnit through `LocalisedContextBase`, rendering it in every listed language.
