# The CLI is made from the MCP server's tools

Everything an agent can do is declared once, as methods marked `[AgentTool]` on the interfaces that `IAgentToolSets` names in `Hasana.Application/Agents/Tools`. The MCP server implements those interfaces and publishes each method as a tool; the CLI (`src/Hasana.Cli`) makes a command of each and calls it over the MCP endpoint, signed in as any other client of ADR 0005. A method without an implementation does not compile, and analyzers fail the build on a tool declared outside the sets (HSN0032), a method of a set that is no tool (HSN0033) and a request the CLI sends other than to sign in or call a tool (HSN0034). So neither can gain a feature the other lacks.

The price is that commands follow the tools' names and arguments, answers are JSON, and what a person does with the CLI is marked "[bot]" like an agent's work. Only signing in and out is the CLI's own.

## Considered Options

- **Commands built at run time from the server's tool list**: rejected; nothing would be checked until a command ran, and help would need a sign-in.
- **A CLI on the HTTP API that the browser uses**: rejected; it needs a second kind of token, and its features would differ from the MCP server's from the first day.
- **Commands written by hand beside each tool, with a test that compares names**: rejected; a test is not a compile error, and arguments would drift.
