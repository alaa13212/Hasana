# Agents get opaque tokens from hand-written OAuth endpoints

Hasana's authorization server for agents (ADR 0005) is a few endpoints of its own that hand out random tokens, stored as hashes and looked up on every call, with no signing keys or token format. Revoking, blocking and refresh reuse then take effect on the next call. The MCP endpoint itself is the official MCP C# SDK.

## Considered Options

- **OpenIddict**: rejected; it provides neither dynamic client registration nor client metadata documents, which are how MCP clients introduce themselves, so both would still be written by hand, around its own data model.
- **Signed (JWT) access tokens**: rejected; one server both issues and reads them, and revoking one before it expires would need a lookup anyway.
