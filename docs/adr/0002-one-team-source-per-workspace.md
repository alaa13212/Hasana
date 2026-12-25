# One team source per workspace: Hasana or the provider's groups

Each workspace takes team memberships and roles (Lead, Dispatcher, Member, Guest) from one source. By default they are managed in Hasana by workspace admins and leads. A workspace with a sign-in provider may instead take them from the provider's standard `groups` claim, which workspace admins map to teams, roles and the workspace admin role; memberships then follow the provider at every sign-in and 30 minute re-check and are read-only in Hasana. A provider need not send the groups again when Hasana trades a session's refresh token, and may give no refresh token at all; a session then ends 24 hours after its groups were last read, and the person signs in through the provider again. Groups count as read when Hasana asked for them, or when the provider issued their ID token if that is earlier, so resending an old token gives no more time. An agent connection follows the same rule. A session whose groups were never read, such as one open when the source is switched to the groups, ends at its next re-check unless that reads them. The team tree, team names, policies and intakes stay in Hasana either way. This lets an organisation with no provider run Hasana while one with a directory keeps movers and leavers automatic, at the cost of two membership paths to build and a groups claim the provider must be set up to send.

## Considered Options

- **Provider custom claim only**: rejected; an organisation without a provider, or whose provider cannot send a custom claim, could not use teams.
- **Managed in Hasana only**: rejected; organisations with a directory would update movers by hand and membership would drift.
- **Custom claim as well as groups**: rejected; standard providers send groups, and one provider format is enough.
- **Source chosen per team**: rejected; one rule per workspace is easier to explain and check.
- **SCIM syncing**: deferred past Phase 1; sign-in and the 30 minute re-check, plus admin deactivation, cover movers and leavers.
