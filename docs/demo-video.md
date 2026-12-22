# Demo video script

About four minutes. The point: this app is attacked in front of the viewer, and the attack fails.

## Prepare

Start with an empty database. **`down -v` deletes the local data of this project.**

```bash
./scripts/init-env.sh
```

```bash
docker compose down -v
```

```bash
docker compose -f docker-compose.yml -f docker-compose.demo.yml up --build --wait
```

```bash
grep -E 'DEMO_PASSWORD|FIRST_ADMIN' .env
```

- All demo accounts share `DEMO_PASSWORD`: `carla@`, `chris@`, `chen@` (customers), `anna@`, `alex@` (agents), `ada@`, `amir@` (adjusters), all at `demo.example.test`.
- Sign in as the administrator and set up two-step sign-in before recording.
- Use four separate browser profiles: Carla, Chris, Amir, administrator. Zoom to 125%. Hide bookmarks and notifications.
- Never show `.env`, the QR code or the recovery codes.

## Script

| Time | Show | Say |
|---|---|---|
| 0:00 | Sign-in page | "This is an insurance claims platform I built with ASP.NET Core and Angular. The features are ordinary. What I want to show is what happens when someone attacks it." |
| 0:20 | Carla: **Policies**, then **Claims**, open the $14,500 claim | "Carla has three policies and three claims. This one is for $14,500, and it waits for a second approval." |
| 0:45 | Copy the claim's address. Chris: paste it | "Chris is also a customer, with a valid account. He has the exact address of Carla's claim. The app says it does not exist, so he does not even learn that it is real. This is broken object level authorization, number one on the OWASP API list." |
| 1:15 | Administrator: **Audit log**, filter **Denied** | "The attempt left a trace: who, when and which record. The application cannot delete it, because its database role has no permission to." |
| 1:40 | Amir: open the same claim, **Approve as second person** | "Above $10,000, two different adjusters must approve. Ada already did, so she has no button any more. Amir can. If she sends the request by hand, the server refuses, and a unique index in the database is the last line." |
| 2:10 | Editor: `RowLevelSecurityTests.cs`, the first test | "What if I make a mistake and forget the ownership check? This test removes it on purpose. PostgreSQL still hides the record, because the rule is in the database as well." |
| 2:40 | Terminal: run the test | "It tries the attack twice, with and without row-level security, to prove that the database is what stops it." |
| 3:05 | GitHub Actions, the last run on `main` | "All of this runs on every change, on PostgreSQL and on SQL Server." |
| 3:25 | `docs/security-controls.md` | "Every control has a row here: the risk, the code and the test that attacks it. Below is what I know is missing." |
| 3:45 | Architecture diagram | "Thanks for watching. The link to the code is below." |

The command for 2:40. Run it once before recording, so the images are there:

```bash
dotnet test api/tests/SecurePolicyHub.SecurityTests --filter Without_the_application_checks
```

## If something goes wrong

- **Too many attempts:** ten sign-ins per minute are allowed. Wait a minute.
- **Amir has no button:** the claim is already approved. Start again with an empty database.
