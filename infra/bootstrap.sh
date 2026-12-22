#!/usr/bin/env bash
# Step 1 of docs/deployment.md, run once in Azure Cloud Shell:
#
#   ./infra/bootstrap.sh <resource group> <region> <owner/repository>
#
# Creates the resource group, the secrets, the image registry and the identity that GitHub uses. The
# secrets are generated here and go straight into the vault. Safe to run again: existing secrets stay.
set -euo pipefail
cd "$(dirname "$0")"

group="${1:?resource group}"
region="${2:?region, for example eastus2}"
repository="${3:?GitHub repository, for example owner/name}"

echo "Subscription: $(az account show --query name --output tsv)"
echo "This creates resources that cost money, also while nobody uses them. See docs/deployment.md."
read -r -p "Type yes to continue: " answer
[[ "$answer" == yes ]] || exit 1

for provider in App ContainerRegistry DBforPostgreSQL KeyVault ManagedIdentity Network OperationalInsights Storage; do
  az provider register --namespace "Microsoft.$provider" --wait
done
az group create --name "$group" --location "$region" --output none

umask 077
parameters="$(mktemp)"
trap 'rm -f "$parameters"' EXIT

# Counted, because an earlier run may have failed between the vault and its secrets.
vault_id="$(az keyvault list --resource-group "$group" --query '[0].id' --output tsv)"
existing=0
if [[ -n "$vault_id" ]]; then
  existing="$(az rest --method get --query 'length(value)' --output tsv \
    --url "https://management.azure.com$vault_id/secrets?api-version=2023-07-01")"
fi

if (( existing >= 8 )); then
  echo "The secrets exist already and are kept."
  secrets='{}'
else
  # Must match uniqueString(resourceGroup().id) in the Bicep files, so Bicep calculates it.
  suffix="$(az deployment group create --resource-group "$group" --name suffix \
    --template-file suffix.bicep --query properties.outputs.suffix.value --output tsv)"
  owner="$(openssl rand -hex 24)"
  app="$(openssl rand -hex 24)"
  server="Host=psql-$suffix.postgres.database.azure.com;Database=policyhub;SSL Mode=VerifyFull"
  signing_key="$(openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 \
    | openssl pkcs8 -topk8 -nocrypt -outform DER | base64 | tr -d '\n')"
  secrets="$(cat <<JSON
{
  "postgres-admin-password": "Aa1-$(openssl rand -hex 24)",
  "owner-password": "$owner",
  "app-password": "$app",
  "owner-connection": "$server;Username=policyhub_owner;Password=$owner",
  "app-connection": "$server;Username=policyhub_app;Password=$app",
  "jwt-signing-key": "$signing_key",
  "mfa-encryption-key": "$(openssl rand -base64 32)",
  "first-admin-password": "$(openssl rand -hex 12)"
}
JSON
)"
fi

# In a file, because other users of a machine can see the arguments of a command.
cat > "$parameters" <<JSON
{
  "newSecrets": { "value": $secrets },
  "githubRepository": { "value": "$repository" },
  "operatorId": { "value": "$(az ad signed-in-user show --query id --output tsv)" }
}
JSON

outputs="$(az deployment group create --resource-group "$group" --name foundation \
  --template-file foundation.bicep --parameters "@$parameters" --query properties.outputs --output json)"

cat <<TEXT

Done. In GitHub, open Settings > Secrets and variables > Actions > Variables and add:

  AZURE_CLIENT_ID        $(jq -r .deployClientId.value <<< "$outputs")
  AZURE_TENANT_ID        $(az account show --query tenantId --output tsv)
  AZURE_SUBSCRIPTION_ID  $(az account show --query id --output tsv)
  AZURE_RESOURCE_GROUP   $group
  FIRST_ADMIN_EMAIL      the address of the first administrator

None of these is a secret. After the first deployment, read the administrator's password with:

  az keyvault secret show --vault-name $(jq -r .vaultName.value <<< "$outputs") --name first-admin-password --query value --output tsv
TEXT
