# Sessions are sealed cookies with their keys in PostgreSQL

A Hasana session is an ASP.NET Core authentication cookie, not a row in a sessions table. The cookie is persistent, `HttpOnly` and `SameSite=Strict`. ASP.NET Core Data Protection seals it, and the install's PostgreSQL database stores the keys, so every web container of an install reads the cookies the others seal and sessions survive a restart (ADR 0008). A password session ends after 30 days without use. Any use more than a minute after the cookie was sealed seals a fresh one. ASP.NET Core's own sliding renewal waits for half the lifetime, which would end a session only 15 days after its last use. Every container uses the same Data Protection application name, so each one reads the cookies the others seal. The API refuses calls not sent as JSON. With `SameSite=Strict`, that stops a page on another site from posting a form to the API with a person's cookie. Passwords are hashed with ASP.NET Core Identity's `PasswordHasher` (PBKDF2), without the rest of Identity. A sign-in with an unknown email still checks the password against a stand-in hash. A wrong email then takes as long as a wrong password, and the refusal never says which was wrong. Hasana's people are its own table, which a sign-in provider will join later.

This costs no database write per request. The cost is that Hasana cannot list or end one session by itself. Ending a person's sessions has to wait for the 30-minute re-check of their account state, which already bounds how fast deactivation takes effect. The keys are stored unencrypted, so anyone who can read the database can forge a session. They could already read everything else.

## Considered Options

- **A sessions table checked on every request**: rejected; it adds a write per request for a "sign out everywhere" that no story asks for. Moving to it later only means everyone signs in once more.
- **Full ASP.NET Core Identity with its EF stores**: rejected; its user, role and claim tables would compete with Hasana's people and the provider join.
- **Data Protection keys on disk**: rejected; a key ring on a container's file system is lost on redeploy and differs between web containers.
