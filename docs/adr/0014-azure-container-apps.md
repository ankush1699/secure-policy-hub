# 14. Azure Container Apps, deployed by hand

**Context.** The app consists of containers already. It should be cheap for a portfolio project and show common Azure practice.

**Options.**

1. App Service with Static Web Apps. Common, but it splits the app over two addresses and needs CORS.
2. Kubernetes (AKS). Too much to run for three containers.
3. Container Apps. Runs the same images, scales to zero and has jobs for migrations.

**Decision.** Option 3. nginx and the API run side by side in one app, so the browser still sees one address (ADR 5). PostgreSQL has no public address. The workflow runs only when a person starts it.

**Trade-off.** The database costs money around the clock. The app cannot grow beyond one copy until rate limits use a shared store. None of this has run in Azure yet.
