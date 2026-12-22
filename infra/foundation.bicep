// Step 1, run once by a person through bootstrap.sh: the vault with all secrets, the image registry,
// and who may use them. The deployment workflow cannot grant permissions, so everything that does is here.

param location string = resourceGroup().location

@description('The GitHub repository that may deploy, as owner/name.')
param githubRepository string

@description('Object ID of the person who runs this. They may read the first administrator password.')
param operatorId string

@description('New secrets by name. Empty when the vault already has them.')
@secure()
param newSecrets object = {}

var suffix = uniqueString(resourceGroup().id)

// Built-in Azure roles.
var roles = {
  contributor: 'b24988ac-6180-42a0-ab88-20f7382dd24c'
  acrPull: '7f951dda-4ed3-4680-a7ca-43fe172d538d'
  secretsUser: '4633458b-17de-408a-b874-0445c86b69e6'
  secretsOfficer: 'b86a8fe4-44ce-4948-aee5-eccb2c155cd7'
}

var appSecrets = ['app-connection', 'jwt-signing-key', 'mfa-encryption-key']
var releaseSecrets = [
  'postgres-admin-password'
  'owner-password'
  'app-password'
  'owner-connection'
  'first-admin-password'
]

resource vault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: 'kv-${suffix}'
  location: location
  properties: {
    tenantId: subscription().tenantId
    sku: { family: 'A', name: 'standard' }
    enableRbacAuthorization: true
    // Lets platform.bicep pass the database password to the server without showing it to the workflow.
    enabledForTemplateDeployment: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 7
  }
}

resource secrets 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = [
  for name in concat(appSecrets, releaseSecrets): if (contains(newSecrets, name)) {
    parent: vault
    name: name
    properties: { value: newSecrets[?name] ?? '' }
  }
]

resource registry 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name: 'cr${suffix}'
  location: location
  sku: { name: 'Basic' }
  properties: { adminUserEnabled: false }
}

// The running app. It can read its own three secrets and nothing else.
resource appIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-app'
  location: location
}

// The two jobs that prepare the database. They run for seconds per release and know the powerful passwords.
resource releaseIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-release'
  location: location
}

// GitHub signs in as this identity with a short-lived token, so no Azure password is stored there.
// Only workflows on the main branch of this one repository are accepted.
resource deployIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-deploy'
  location: location

  resource github 'federatedIdentityCredentials' = {
    name: 'github-main'
    properties: {
      issuer: 'https://token.actions.githubusercontent.com'
      subject: 'repo:${githubRepository}:ref:refs/heads/main'
      audiences: ['api://AzureADTokenExchange']
    }
  }
}

resource deployRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, deployIdentity.id, roles.contributor)
  properties: {
    principalId: deployIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.contributor)
  }
}

resource appPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(registry.id, appIdentity.id, roles.acrPull)
  scope: registry
  properties: {
    principalId: appIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.acrPull)
  }
}

resource releasePull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(registry.id, releaseIdentity.id, roles.acrPull)
  scope: registry
  properties: {
    principalId: releaseIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.acrPull)
  }
}

resource appSecretAccess 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for (name, i) in appSecrets: {
    name: guid(vault.id, name, appIdentity.id)
    scope: secrets[i]
    properties: {
      principalId: appIdentity.properties.principalId
      principalType: 'ServicePrincipal'
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.secretsUser)
    }
  }
]

resource releaseSecretAccess 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for (name, i) in releaseSecrets: {
    name: guid(vault.id, name, releaseIdentity.id)
    scope: secrets[length(appSecrets) + i]
    properties: {
      principalId: releaseIdentity.properties.principalId
      principalType: 'ServicePrincipal'
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.secretsUser)
    }
  }
]

resource operatorAccess 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(vault.id, operatorId, roles.secretsOfficer)
  scope: vault
  properties: {
    principalId: operatorId
    principalType: 'User'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.secretsOfficer)
  }
}

output vaultName string = vault.name
output deployClientId string = deployIdentity.properties.clientId
