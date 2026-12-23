// Step 2, on every deployment: network, database, file share and the two jobs that prepare the database.

param location string = resourceGroup().location

@description('Tag of the images that the workflow has just pushed.')
param imageTag string

param firstAdminEmail string

var suffix = uniqueString(resourceGroup().id)
var databaseServer = 'psql-${suffix}'
var databaseHost = '${databaseServer}.postgres.database.azure.com'

resource vault 'Microsoft.KeyVault/vaults@2023-07-01' existing = {
  name: 'kv-${suffix}'
}

resource registry 'Microsoft.ContainerRegistry/registries@2023-07-01' existing = {
  name: 'cr${suffix}'
}

resource releaseIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: 'id-release'
}

resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: 'log-policyhub'
  location: location
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
    // Logs are paid by size. A loop that writes errors must not become expensive.
    workspaceCapping: { dailyQuotaGb: json('0.2') }
  }
}

resource network 'Microsoft.Network/virtualNetworks@2024-01-01' = {
  name: 'vnet-policyhub'
  location: location
  properties: {
    addressSpace: { addressPrefixes: ['10.20.0.0/16'] }
    subnets: [
      {
        name: 'apps'
        properties: {
          addressPrefix: '10.20.0.0/24'
          delegations: [{ name: 'apps', properties: { serviceName: 'Microsoft.App/environments' } }]
          serviceEndpoints: [{ service: 'Microsoft.Storage' }]
        }
      }
      {
        name: 'database'
        properties: {
          addressPrefix: '10.20.1.0/28'
          delegations: [{ name: 'postgres', properties: { serviceName: 'Microsoft.DBforPostgreSQL/flexibleServers' } }]
        }
      }
    ]
  }

  resource appsSubnet 'subnets' existing = {
    name: 'apps'
  }

  resource databaseSubnet 'subnets' existing = {
    name: 'database'
  }
}

resource databaseZone 'Microsoft.Network/privateDnsZones@2020-06-01' = {
  name: 'policyhub.private.postgres.database.azure.com'
  location: 'global'

  resource link 'virtualNetworkLinks' = {
    name: 'policyhub'
    location: 'global'
    properties: {
      registrationEnabled: false
      virtualNetwork: { id: network.id }
    }
  }
}

module database 'database.bicep' = {
  name: 'database'
  params: {
    location: location
    name: databaseServer
    subnetId: network::databaseSubnet.id
    privateDnsZoneId: databaseZone.id
    administratorPassword: vault.getSecret('postgres-admin-password')
  }
  dependsOn: [databaseZone::link]
}

// Claim documents. Only the subnet of the containers can reach the share.
resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: 'st${suffix}'
  location: location
  sku: { name: 'Standard_LRS' }
  kind: 'StorageV2'
  properties: {
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
    allowBlobPublicAccess: false
    networkAcls: {
      defaultAction: 'Deny'
      bypass: 'None'
      virtualNetworkRules: [{ id: network::appsSubnet.id, action: 'Allow' }]
    }
  }

  resource files 'fileServices' = {
    name: 'default'

    resource documents 'shares' = {
      name: 'documents'
      properties: { shareQuota: 5 }
    }
  }
}

resource environment 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: 'cae-policyhub'
  location: location
  properties: {
    vnetConfiguration: { infrastructureSubnetId: network::appsSubnet.id }
    workloadProfiles: [{ name: 'Consumption', workloadProfileType: 'Consumption' }]
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logs.properties.customerId
        sharedKey: logs.listKeys().primarySharedKey
      }
    }
  }

  resource documents 'storages' = {
    name: 'documents'
    properties: {
      azureFile: {
        accountName: storage.name
        accountKey: storage.listKeys().keys[0].value
        shareName: storage::files::documents.name
        accessMode: 'ReadWrite'
      }
    }
  }
}

// Creates the database and its two roles with the same script as Docker Compose.
resource setupJob 'Microsoft.App/jobs@2024-03-01' = {
  name: 'database-setup'
  location: location
  identity: { type: 'UserAssigned', userAssignedIdentities: { '${releaseIdentity.id}': {} } }
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Manual'
      manualTriggerConfig: { parallelism: 1, replicaCompletionCount: 1 }
      replicaTimeout: 300
      replicaRetryLimit: 0
      secrets: [
        for name in ['postgres-admin-password', 'owner-password', 'app-password']: {
          name: name
          keyVaultUrl: '${vault.properties.vaultUri}secrets/${name}'
          identity: releaseIdentity.id
        }
      ]
    }
    template: {
      containers: [
        {
          name: 'setup'
          image: 'docker.io/library/postgres:18-alpine'
          command: ['bash', '-c', loadTextContent('../api/database/postgres-roles.sh')]
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          env: [
            { name: 'PGHOST', value: databaseHost }
            { name: 'PGSSLMODE', value: 'verify-full' }
            { name: 'PGSSLROOTCERT', value: 'system' }
            { name: 'POSTGRES_DB', value: 'policyhub' }
            { name: 'POSTGRES_USER', value: database.outputs.administrator }
            { name: 'PGPASSWORD', secretRef: 'postgres-admin-password' }
            { name: 'OWNER_DB_PASSWORD', secretRef: 'owner-password' }
            { name: 'APP_DB_PASSWORD', secretRef: 'app-password' }
          ]
        }
      ]
    }
  }
}

resource migrateJob 'Microsoft.App/jobs@2024-03-01' = {
  name: 'migrate'
  location: location
  identity: { type: 'UserAssigned', userAssignedIdentities: { '${releaseIdentity.id}': {} } }
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Manual'
      manualTriggerConfig: { parallelism: 1, replicaCompletionCount: 1 }
      replicaTimeout: 600
      replicaRetryLimit: 0
      registries: [{ server: registry.properties.loginServer, identity: releaseIdentity.id }]
      secrets: [
        for name in ['owner-connection', 'first-admin-password']: {
          name: name
          keyVaultUrl: '${vault.properties.vaultUri}secrets/${name}'
          identity: releaseIdentity.id
        }
      ]
    }
    template: {
      containers: [
        {
          name: 'migrate'
          image: '${registry.properties.loginServer}/migrate:${imageTag}'
          resources: { cpu: json('0.5'), memory: '1Gi' }
          env: [
            { name: 'ConnectionStrings__Database', secretRef: 'owner-connection' }
            { name: 'FirstAdmin__Email', value: firstAdminEmail }
            { name: 'FirstAdmin__Password', secretRef: 'first-admin-password' }
          ]
        }
      ]
    }
  }
}
