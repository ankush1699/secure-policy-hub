# 4. Angular types generated from the API

**Context.** Hand-written TypeScript models drift away from the C# ones.

**Options.** Hand-written models, a fully generated client, or generated types only.

**Decision.** Generate types only, with `openapi-typescript`, and call the API with Angular's own `HttpClient`.

**Trade-off.** URLs are still written by hand. In return the calls stay ordinary Angular code, with no generated services to learn.
