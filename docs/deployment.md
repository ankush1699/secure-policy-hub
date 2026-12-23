# Deployment to Azure

**Nothing has been deployed yet.** The Bicep files compile, and two parts were tried locally: the container layout, and the database setup with an administrator who is not a superuser, as in Azure. But no run against a real Azure subscription has happened. Expect to fix something on the first try.

## What it creates

```mermaid
flowchart LR
  B[Browser] -->|HTTPS| I[Container Apps ingress]
  subgraph Virtual network
    subgraph App
      W[nginx] -->|localhost| A[API]
    end
    J[Jobs: database-setup, migrate]
    P[(PostgreSQL, no public address)]
  end
  I --> W
  A -->|limited role| P
  J -->|owner role| P
  A --> F[(File share)]
  K[Key Vault] -.->|three secrets| A
  K -.->|the powerful passwords| J
  R[Container Registry] -.-> A
```

| File | Creates | Run by |
|---|---|---|
| `infra/foundation.bicep` | Key Vault, registry, three identities and their permissions | You, once, through `bootstrap.sh` |
| `infra/platform.bicep`, `database.bicep` | Network, PostgreSQL, file share, logs, two jobs | The workflow |
| `infra/app.bicep` | The app: nginx and the API side by side | The workflow |

## Before you start: cost

Azure charges for most of this **even when nobody visits**. PostgreSQL is the largest part: the smallest size (B1ms) was listed at about $12 a month plus storage in East US in mid 2026. The registry has a fixed daily price. The app scales to zero. Check your region in the [pricing calculator](https://azure.microsoft.com/pricing/calculator/) for these five items: Database for PostgreSQL flexible server B1ms with 32 GB, Container Registry Basic, Container Apps consumption, Log Analytics (capped at 0.2 GB a day), Files 5 GB.

Set a budget alert first: **Cost Management → Budgets → Add**, for example $20 a month with an email at 50%.

## Set up once

Use Azure Cloud Shell (<https://shell.azure.com>, Bash), so nothing is installed on your computer. You need the Owner role on the subscription.

1. Get the code. The repository is private, so sign in with `gh auth login` first.

```bash
gh repo clone ankush1699/secure-policy-hub && cd secure-policy-hub
```

2. Create the vault, the registry and the identities. The script shows the subscription and asks before it creates anything.

```bash
./infra/bootstrap.sh policyhub eastus2 ankush1699/secure-policy-hub
```

3. Add the five variables it prints under **Settings → Secrets and variables → Actions → Variables**. They are not secrets.

## Deploy

**Actions → Deploy to Azure → Run workflow**, branch `main`, type `deploy`. The workflow never starts by itself. It

1. signs in with a token that GitHub issues for this one run,
2. builds the three images and pushes them, tagged with the commit,
3. creates or updates the network, the database and the jobs,
4. runs `database-setup` (database and roles), then `migrate` (schema and first administrator),
5. updates the app, only if both jobs succeeded,
6. checks that page, API and database answer.

Then read the first administrator's password with the command that `bootstrap.sh` printed, sign in and set up two-step sign-in **right away**.

## Check after the first deployment

- Sign in with a wrong password 11 times. The answer must change to "Too many attempts". Then try from your phone without Wi-Fi: it must still get the normal answer. This proves that the rate limit sees real client addresses.
- Upload a document to a claim and download it again. This proves that the file share works.
- Look at the logs under **Container Apps → policyhub → Log stream**.

## Go back to an earlier version

Revert the commit on `main` and run the workflow again. Migrations are not undone by this, so a migration must always work with the previous version of the app too.

## Remove everything

This deletes all data and stops all costs:

```bash
az group delete --name policyhub
```

Key Vault keeps a deleted vault for seven days under the same name. To set up again before that, purge it with `az keyvault purge --name <vault name>`.

## Known limits

- **The deployment identity is powerful.** Whoever can change `main` can run a deployment that reads every secret. Protect the branch, and add a required reviewer once the plan allows it for private repositories.
- **The vault and the registry have public addresses.** They are protected by sign-in, not by the network. Private endpoints would close that and cost extra.
- **One copy of the app.** The rate limits are counted in memory, so a second copy would double them.
- **The API connects with a password.** Azure's PostgreSQL also accepts managed identities, which would remove two passwords.
- **Container Apps cannot set a read-only file system** or drop Linux capabilities, as Docker Compose does. The containers still run as unprivileged users.
