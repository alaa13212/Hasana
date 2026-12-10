# Provider sign-in runs through the HTTP API, with Hasana's own code flow

Hasana signs people in through its one OpenID Connect sign-in provider with its own authorization code flow with PKCE, not ASP.NET Core's OpenID Connect handler. The provider's settings live in the organisation's database and change while the server runs, and the person a provider account belongs to is Hasana's own join (the linked provider subject, else the verified email, else a new person), not a claims principal the handler builds. The browser starts and finishes the sign-in through two `ISignInService` calls on the HTTP API. The provider sends the browser back to a Blazor page, which passes the code and state to the API, so no endpoint besides the HTTP API signs anyone in. The state, nonce and PKCE verifier travel in a short-lived cookie sealed by Data Protection, and the callback address is built from the address the browser reaches Hasana at, so a TLS-terminating proxy needs no forwarded headers. The client secret is encrypted with AES-GCM under a key derived from `Hasana__SecretKey`, install configuration that a provider cannot be connected without. `Microsoft.IdentityModel` reads the provider's configuration and checks the ID token's signature, issuer, audience, lifetime and nonce, on Hasana's clock.

The cost is owning the flow's code where the handler would be configuration. The 30-minute re-check that may refresh tokens also becomes Hasana's own code.

## Considered Options

- **ASP.NET Core's OpenID Connect handler**: rejected; its options are fixed at start and need a reload hook for settings stored in the database, its callback is an endpoint outside the HTTP API, and its principal still has to be joined to Hasana's people.
- **A callback endpoint that redirects home**: rejected; refusals such as an email on another domain would need a second way back to the page that explains them.
- **The client secret stored unencrypted**: rejected; a database dump alone would then hand over the provider client.
