# 9. Coverage is reserved when a claim is filed

**Context.** The claims on a policy must never exceed its coverage, even if many arrive at the same moment.

**Options.**

1. Add up the existing claims, compare, insert. Two parallel requests both see enough room.
2. The same in a serializable transaction. Correct, but conflicts must be retried.
3. Lock the policy row first. Correct, but everyone has to remember the lock.
4. Keep a running total on the policy and raise it with one conditional `UPDATE`.

**Decision.** Option 4, with a `CHECK` constraint as a second line. The total is raised when the claim is filed and lowered when it is rejected.

**Trade-off.** The total repeats information that is also in the claims, so both must change in one transaction. A claim that waits for review also blocks coverage. The alternative, reserving at approval, would let customers file claims that can never be paid.
