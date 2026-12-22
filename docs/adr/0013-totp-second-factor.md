# 13. Authenticator codes as second factor

**Context.** An administrator can change anyone's role. A password alone should not be enough for that.

**Options.**

1. Codes by SMS or email. Needs a provider, and SIM swapping defeats SMS.
2. Authenticator app (TOTP). Works offline and without a provider.
3. Passkeys. The only option here that also resists phishing.

**Decision.** Option 2, with recovery codes. Required for administrators, optional for everyone else. Role changes need a code from the last 15 minutes.

**Trade-off.** A fake website can still pass on a code quickly. Passkeys are the next step. The browser tests must play an authenticator app.
