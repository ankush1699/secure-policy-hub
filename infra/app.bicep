// Step 3, after the database is ready: the app itself.

param location string = resourceGroup().location
param imageTag string

var suffix = uniqueString(resourceGroup().id)
var appName = 'policyhub'

resource vault 'Microsoft.KeyVault/vaults@2023-07-01' existing = {
  name: 'kv-${suffix}'
}

resource registry 'Microsoft.ContainerRegistry/registries@2023-07-01' existing = {
  name: 'cr${suffix}'
}

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: 'id-app'
}

resource environment 'Microsoft.App/managedEnvironments@2024-03-01' existing = {
  name: 'cae-policyhub'
}

resource app 'Microsoft.App/containerApps@2024-03-01' = {
  name: appName
  location: location
  identity: { type: 'UserAssigned', userAssignedIdentities: { '${identity.id}': {} } }
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: { external: true, targetPort: 8080, allowInsecure: false }
      registries: [{ server: registry.properties.loginServer, identity: identity.id }]
      secrets: [
        for name in ['app-connection', 'jwt-signing-key', 'mfa-encryption-key']: {
          name: name
          keyVaultUrl: '${vault.properties.vaultUri}secrets/${name}'
          identity: identity.id
        }
      ]
    }
    template: {
      // Both containers share one network address, so the API needs no address of its own. The ingress
      // leads to nginx only.
      containers: [
        {
          name: 'web'
          image: '${registry.properties.loginServer}/web:${imageTag}'
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          env: [
            { name: 'API_ADDRESS', value: 'localhost:8081' }
            // Nothing but the ingress of Container Apps can open a connection to this container.
            { name: 'TRUSTED_PROXY', value: '0.0.0.0/0' }
          ]
        }
        {
          name: 'api'
          image: '${registry.properties.loginServer}/api:${imageTag}'
          resources: { cpu: json('0.5'), memory: '1Gi' }
          env: [
            { name: 'ASPNETCORE_HTTP_PORTS', value: '8081' }
            { name: 'ConnectionStrings__Database', secretRef: 'app-connection' }
            { name: 'Jwt__SigningKey', secretRef: 'jwt-signing-key' }
            { name: 'Mfa__EncryptionKey', secretRef: 'mfa-encryption-key' }
            { name: 'Cors__AllowedOrigins__0', value: 'https://${appName}.${environment.properties.defaultDomain}' }
            { name: 'Documents__Directory', value: '/data/documents' }
          ]
          volumeMounts: [{ volumeName: 'documents', mountPath: '/data/documents' }]
          probes: [
            { type: 'Startup', httpGet: { path: '/health/live', port: 8081 }, periodSeconds: 3, failureThreshold: 30 }
            { type: 'Liveness', httpGet: { path: '/health/live', port: 8081 }, periodSeconds: 30 }
            { type: 'Readiness', httpGet: { path: '/health/ready', port: 8081 }, periodSeconds: 10 }
          ]
        }
      ]
      // One at most, because each copy would count the rate limits separately. None when nobody
      // visits, which costs nothing but makes the first visitor wait.
      scale: { minReplicas: 0, maxReplicas: 1 }
      volumes: [
        {
          name: 'documents'
          storageType: 'AzureFile'
          storageName: 'documents'
          // 1654 is the unprivileged user of the .NET image.
          mountOptions: 'uid=1654,gid=1654,dir_mode=0700,file_mode=0600'
        }
      ]
    }
  }
}

output url string = 'https://${app.properties.configuration.ingress.fqdn}'
