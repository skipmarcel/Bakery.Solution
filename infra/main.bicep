// Azure infrastructure for the Bakery demo, as code (Bicep).
// Deploy:  see infra/README.md
//
// Creates:
//   - Log Analytics workspace (container logs)
//   - Container Apps environment (serverless containers, scale to zero)
//   - Container apps: bakery-api (public), coin-api and mock-pim (internal only)
//   - Azure SQL logical server + database on the free offer (auto-pauses at the free limit)

@description('Azure region for all resources.')
param location string = resourceGroup().location

@description('Region for the SQL server and database. Defaults to the main region; set it separately when that region isn\'t accepting new SQL servers (common for free-trial subscriptions).')
param sqlLocation string = location

@description('Owner of the GitHub Container Registry images (ghcr.io/<owner>/...).')
param imageOwner string = 'skipmarcel'

@description('Image tag to deploy. CI deploys exact commit SHAs; "latest" is fine for the first deployment.')
param imageTag string = 'latest'

@description('SQL Server administrator login.')
param sqlAdminLogin string = 'bakeryadmin'

@description('SQL Server administrator password. Passed in at deploy time; never stored in the repo.')
@secure()
param sqlAdminPassword string

@description('Admin API key (X-Api-Key header) for product changes and PIM sync. Passed in at deploy time.')
@secure()
param adminApiKey string

// Names: SQL server names must be globally unique, so add a short hash of the resource group.
var suffix = uniqueString(resourceGroup().id)
// The SQL server's region is part of its hash: a failed create can reserve a name in one region for a while.
var sqlServerName = 'bakery-sql-${uniqueString(resourceGroup().id, sqlLocation)}'
var databaseName = 'bakery'

// ---------------- Logging ----------------

resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: 'bakery-logs-${suffix}'
  location: location
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
  }
}

// ---------------- Container Apps environment ----------------

resource environment 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: 'bakery-env'
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logs.properties.customerId
        sharedKey: logs.listKeys().primarySharedKey
      }
    }
  }
}

// ---------------- Azure SQL (free offer) ----------------

resource sqlServer 'Microsoft.Sql/servers@2023-08-01' = {
  name: sqlServerName
  location: sqlLocation
  properties: {
    administratorLogin: sqlAdminLogin
    administratorLoginPassword: sqlAdminPassword
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
  }
}

// Lets other Azure services (our container apps) reach the server. Your own IP is not allowed in.
resource allowAzureServices 'Microsoft.Sql/servers/firewallRules@2023-08-01' = {
  parent: sqlServer
  name: 'AllowAllWindowsAzureIps'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

resource database 'Microsoft.Sql/servers/databases@2023-08-01' = {
  parent: sqlServer
  name: databaseName
  location: sqlLocation
  sku: {
    name: 'GP_S_Gen5_2'   // serverless General Purpose: the SKU the free offer uses
    tier: 'GeneralPurpose'
  }
  properties: {
    useFreeLimit: true
    freeLimitExhaustionBehavior: 'AutoPause' // pause for the rest of the month instead of billing
    autoPauseDelay: 60                       // minutes idle before pausing
    maxSizeBytes: 34359738368                // 32 GB, the free storage limit
  }
}

var sqlConnectionString = 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${databaseName};User ID=${sqlAdminLogin};Password=${sqlAdminPassword};Encrypt=True;TrustServerCertificate=False;Connection Timeout=60;'

// ---------------- Container apps ----------------

// Internal-only services: reachable from inside the environment at http://<app-name>, not from the internet.
resource coinApi 'Microsoft.App/containerApps@2024-03-01' = {
  name: 'coin-api'
  location: location
  properties: {
    managedEnvironmentId: environment.id
    configuration: {
      ingress: {
        external: false
        targetPort: 8080
        allowInsecure: true // plain HTTP is fine inside the private environment network
      }
    }
    template: {
      containers: [
        {
          name: 'coin-api'
          image: 'ghcr.io/${imageOwner}/coin-api:${imageTag}'
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          probes: [
            { type: 'Liveness', httpGet: { path: '/health', port: 8080 }, periodSeconds: 30 }
          ]
        }
      ]
      scale: { minReplicas: 0, maxReplicas: 1 }
    }
  }
}

resource mockPim 'Microsoft.App/containerApps@2024-03-01' = {
  name: 'mock-pim'
  location: location
  properties: {
    managedEnvironmentId: environment.id
    configuration: {
      ingress: {
        external: false
        targetPort: 8080
        allowInsecure: true
      }
    }
    template: {
      containers: [
        {
          name: 'mock-pim'
          image: 'ghcr.io/${imageOwner}/mock-pim:${imageTag}'
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          probes: [
            { type: 'Liveness', httpGet: { path: '/health', port: 8080 }, periodSeconds: 30 }
          ]
        }
      ]
      scale: { minReplicas: 0, maxReplicas: 1 }
    }
  }
}

// The public API.
resource bakeryApi 'Microsoft.App/containerApps@2024-03-01' = {
  name: 'bakery-api'
  location: location
  properties: {
    managedEnvironmentId: environment.id
    configuration: {
      ingress: {
        external: true      // public HTTPS endpoint with a managed certificate
        targetPort: 8080
      }
      secrets: [
        { name: 'sql-connection-string', value: sqlConnectionString }
        { name: 'admin-api-key', value: adminApiKey }
      ]
    }
    template: {
      containers: [
        {
          name: 'bakery-api'
          image: 'ghcr.io/${imageOwner}/bakery-api:${imageTag}'
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          env: [
            { name: 'Database__Provider', value: 'SqlServer' }
            { name: 'Database__MigrateOnStartup', value: 'true' }
            { name: 'ConnectionStrings__Bakery', secretRef: 'sql-connection-string' }
            { name: 'ApiDocs__Enabled', value: 'true' }
            { name: 'AdminApi__Key', secretRef: 'admin-api-key' }
            { name: 'ASPNETCORE_FORWARDEDHEADERS_ENABLED', value: 'true' } // trust Azure's HTTPS front end
            { name: 'Services__Coin__BaseUrl', value: 'http://coin-api' }
            { name: 'Pim__BaseUrl', value: 'http://mock-pim' }
            { name: 'Pim__ClientSecret', value: 'local-dev-secret' } // the mock PIM's demo credential, not a real secret
            { name: 'Dam__BaseUrl', value: 'http://mock-pim' }
            { name: 'Dam__ApiKey', value: 'local-dam-key' }
          ]
          probes: [
            // Startup: allow up to 2 minutes for a cold start, which may include waking the
            // paused database and applying migrations, before liveness checks begin.
            { type: 'Startup', httpGet: { path: '/health/live', port: 8080 }, periodSeconds: 10, failureThreshold: 12 }
            // Liveness doesn't touch the database, so probes never keep the free-tier DB awake.
            { type: 'Liveness', httpGet: { path: '/health/live', port: 8080 }, periodSeconds: 30 }
          ]
        }
      ]
      scale: { minReplicas: 0, maxReplicas: 1 }
    }
  }
}

output bakeryApiUrl string = 'https://${bakeryApi.properties.configuration.ingress.fqdn}'
output sqlServerName string = sqlServer.name
