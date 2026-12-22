# 1. One repository for API and web

**Context.** The Angular app depends on the exact shape of the API.

**Options.** Two repositories, or one.

**Decision.** One repository. A change to an endpoint, its generated types and its screen lands together and is tested together.

**Trade-off.** Every pull request runs all CI jobs. At this size that costs little.
