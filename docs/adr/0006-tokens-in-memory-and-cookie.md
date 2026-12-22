# 6. Access token in memory, refresh token in a cookie

**Context.** A browser app needs to stay signed in without giving an injected script something worth stealing.

**Options.**

1. Both tokens in `localStorage`. Simple, but any script on the page can copy them.
2. A session cookie for everything. Scripts cannot read it, but the browser attaches it to every request, so every endpoint needs protection against cross-site request forgery.
3. Access token in memory, refresh token in an `HttpOnly` cookie limited to `/api/v1/auth`.

**Decision.** Option 3, with rotation. Each refresh token works once, and a second use ends the session.

**Trade-off.** A page reload costs one extra request. Only two endpoints read the cookie, so only those need the origin check. A script injected into the page could still act as the user while the page is open. The Content Security Policy is there to prevent that.
