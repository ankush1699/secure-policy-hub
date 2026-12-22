# 8. Ownership is checked in the query and again on the record

**Context.** Being signed in with the right role is not enough. A customer may open only their own policies, an agent only those of their customers.

**Options.**

1. Load by ID, then compare the owner. Lists need a different solution, and one forgotten comparison is a leak.
2. Limit every query to the caller. Works for lists too, but everything depends on that one filter.
3. Both.

**Decision.** Both. `PolicyService.VisibleTo` is the only starting point for policy queries, and `PolicyAccessHandler` checks the loaded record without relying on it. Either one failing gives `404`.

**Trade-off.** A few more lines and one more query per change. The two checks must agree, which the tests cover.
