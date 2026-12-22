# Threat model

What could go wrong, what is done about it, and what is left. The controls themselves, with code and tests, are in [security-controls.md](security-controls.md).

## What is worth protecting

| Asset | Damage if it leaks or changes |
|---|---|
| Policies, claims and uploaded documents | Personal and financial data of customers |
| Claim decisions and payments | Direct loss of money |
| Accounts and roles | Access to everything above |
| Audit log | Fraud can no longer be proven |
| Signing key, encryption key, database passwords | Full control |

## Who might attack

| Attacker | Starts with |
|---|---|
| Stranger | The public address |
| Customer | A valid account and curiosity about other IDs |
| Dishonest agent or adjuster | A role with real permissions |
| Thief of a password or session | Someone else's account |
| Compromised dependency | Code inside the build or the running app |

## Where trust changes

```mermaid
flowchart LR
  subgraph Internet
    B[Browser]
  end
  subgraph Host
    W[nginx]
    subgraph Internal network
      A[API]
      M[migrate]
      D[(Database)]
      V[(Documents)]
    end
  end
  B -->|1: everything from here is untrusted| W
  W -->|2: client address is believed only from here| A
  A -->|3: limited role, user ID per connection| D
  A -->|4: checked files, random names| V
  M -->|5: owner role, runs once| D
```

## Threats by category

| STRIDE | Example here | Answer | Left over |
|---|---|---|---|
| **S**poofing | Sign in as an administrator with a stolen password | Second factor, lockout, rate limits | Phished codes; the first administrator's first sign-in |
| | Forge an access token | ES256 with fixed algorithm, type, issuer and audience | Theft of the signing key |
| | Use a stolen refresh token | One use only; reuse ends the session | The thief's access until the owner's next refresh |
| **T**ampering | Change someone else's policy | Ownership checked in the query, on the record and in PostgreSQL | SQL Server has the first two only |
| | Approve a large claim alone | Two different adjusters, enforced by a unique index | Two people working together |
| | Upload a disguised file | Type by content, download only | No virus scan |
| **R**epudiation | "I never approved that" | Audit event in the same transaction, no permission to change it | The table owner could |
| **I**nformation disclosure | Try other IDs | `404` for both missing and forbidden, and an audit event | None known |
| | Learn who has an account | Same answer and same work at sign-in | Registration shows it |
| | Read secrets in logs | Logs and audit events hold IDs only | New log lines need the same care |
| **D**enial of service | Flood sign-in or uploads | Rate limits, size limits, page size limit | No protection against a distributed flood |
| | Lock a victim's account | Lock ends after 15 minutes, open sessions continue | It can be repeated |
| **E**levation of privilege | Call an administration endpoint as a customer | Every endpoint is closed unless a policy opens it, tested for every role | None known |
| | Make yourself administrator through a hidden field | Unknown fields are refused | None known |
| | Use a weakness in the API to change the database | The API's role owns nothing and cannot alter tables | It can still act as any user, see below |

## The worst realistic case

Someone can run their own code inside the API container, for example through a compromised package.

- They hold the signing key, the encryption key and the database password of the limited role.
- They can read and change business data as any user, and issue valid tokens.
- They cannot change tables, turn row-level security off, edit the audit log, or write to the container's file system outside `/tmp` and the documents.
- To recover: replace all three secrets, end all sessions, set up second factors again and compare the data with the audit log.

What makes this less likely: few dependencies, a build that fails on known vulnerable ones, actions pinned to commit hashes, and weekly image scans.

## Not covered

Physical access, the user's own infected computer, attacks on GitHub or the hosting provider, and legal requirements such as data deletion.
