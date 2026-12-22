# 5. One origin through nginx

**Context.** The browser has to load the app and call the API.

**Options.** Two origins with CORS, or one origin with nginx forwarding `/api`.

**Decision.** One origin. The API and database are not published at all. CORS stays configured, with exact origins, for setups that need it.

**Trade-off.** nginx is one more part to configure. In return, strict same-site cookies work and fewer ports are exposed.
