# Hasana is the authorization server for MCP agents

Agents connecting to Hasana's MCP server register with, and get their tokens from, Hasana itself; when the organisation has a sign-in provider, Hasana sends the person to it only to sign in, and keeps the provider refresh token it re-checks every 30 minutes. This asks nothing of the provider beyond standard sign-in and refresh tokens, works the same for password sign-in (until that is turned off, which ends the agents allowed from a password session at their next refresh, or until the provider's groups become the team source, as ADR 0002 says), and lets Hasana own the connected-agents list, instant revoke and the admin block, at the cost of Hasana running its own OAuth endpoints (client registration, consent, token issue).

## Considered Options

- **Agents get tokens straight from the sign-in provider**: rejected; the provider would need automatic client registration and a Hasana audience, organisations without a provider would have no agent sign-in, and Hasana could list and revoke agents only through the provider. Switching later would force every connected agent to sign in again.
