# Devices store what people read and type, not a second Hasana

Hasana opens, can be read and stores typed texts without a connection. A service worker stores the app's files, so it opens, and the client stores the server's answers for My Tasks, Private notes, the Inbox and the projects and tasks opened lately. A page without a connection reads those answers through the same services as always. Nothing is worked out again on the device: no rule, right or filter runs there, and every other action waits for the connection.

Descriptions and Private notes are the only things written without a connection. A description is sent with the version it was written over, and the server refuses it if somebody changed the text meanwhile, so the writer picks between the two texts. A Private note belongs to one person, so the last one sent replaces it. Every save carries its editor's id and a number, and the server records the last one it took from each editor for 90 days: a save whose answer was lost is sent again and changes nothing. Two different texts never share a number, and a text typed on after the page was opened again names the earlier editors it went on from, so a writer never conflicts with themselves.

Stored answers can be read for 3 days after the server last answered, and are deleted when the person signs out. With a connection the device asks which stored projects and tasks the person may still read, and deletes the others; lists that name several of them are read again or deleted. When the server says that the account is deactivated, everything on the device goes, unsent texts too; a session that merely ended leaves the unsent texts. A deactivated person's browser keeps its refused cookie, because the first call to be refused may be one the page never sees the answer of.

A read that takes more than 10 seconds shows the stored answer, which the late one replaces when it comes. Until Hasana has first answered an opened page, its reads share one wait of 2 seconds instead, counted from the first of them, so a connection that dies silently doesn't hold them up one after another. A late answer that nobody or somebody else is signed in removes the stored answers and opens the page anew. The stored answers also go when a call is refused because the session has ended, and when somebody signs in. The connection counts as lost once nothing was answered for 30 seconds. Answers stored by another version of Hasana are not read, while typed texts stay readable in every version.

Browsers allow a service worker only on an `https` address, or on `localhost`. On plain `http` Hasana works as before, but doesn't open without a connection.

## Considered Options

- **A copy of the data with every action offline, merged later**: rejected; each rule of tasks, statuses and rights would need a second home on the device and a way to settle conflicts.
- **Only opening, with nothing to read**: rejected; people look up a task or write a note exactly where the connection is poor.
- **Storing answers in the service worker**: rejected; it sees addresses, not who reads or how old an answer is, which the pages must show.
