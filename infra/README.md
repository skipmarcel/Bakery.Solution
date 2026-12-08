# Azure deployment

[`main.bicep`](main.bicep) describes the whole Azure environment:

| Resource | Purpose | Cost |
|---|---|---|
| Container Apps environment | Runs `bakery-api` (public), `coin-api` and `mock-pim` (internal only) | Consumption plan with a monthly free grant; apps scale to zero when idle |
| Azure SQL Database (free offer) | Bakery's database | Free: 100,000 vCore-seconds + 32 GB per month; **auto-pauses** at the limit instead of billing |
| Log Analytics workspace | Container logs | First 5 GB/month free |

Images come from GitHub Container Registry (`ghcr.io/skipmarcel/*`), built by each repository's CI workflow.

**Cold starts:** with scale-to-zero, the first request after an idle period takes a few seconds. If the database has auto-paused, it can take up to a minute. Later requests are fast.

## First deployment

Requires the [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) and images published by CI (merge to `main` in both repos).

```bash
az login
az group create --name bakery-demo --location eastus2

az deployment group create \
  --resource-group bakery-demo \
  --template-file infra/main.bicep \
  --parameters sqlAdminPassword='<strong password>' adminApiKey='<random key>' sqlLocation=centralus \
  --query properties.outputs.bakeryApiUrl.value -o tsv
```

**`sqlLocation`:** Azure sometimes stops accepting new SQL servers in busy regions, especially for free-trial subscriptions. The error is `RegionDoesNotAllowProvisioning`. The live demo runs its apps in East US 2 and its database in Central US for this reason. Leave `sqlLocation` out to keep everything in one region.

The command prints the public URL. Open `<url>/scalar` for the interactive API docs, then run `POST /api/admin/pim-sync?full=true` to load the catalog.

## Continuous deployment from GitHub Actions

The `deploy` job in each repository's workflow signs in to Azure with **OpenID Connect**: GitHub and Azure trust each other directly, so no password or key is stored in GitHub. One-time setup:

```bash
SUB=$(az account show --query id -o tsv)
TENANT=$(az account show --query tenantId -o tsv)
APP=$(az ad app create --display-name bakery-github-deploy --query appId -o tsv)
az ad sp create --id "$APP"
az role assignment create --assignee "$APP" --role Contributor \
  --scope "/subscriptions/$SUB/resourceGroups/bakery-demo"

# Trust each repo's "production" environment. Note the braces in ${repo}: without them,
# zsh (the macOS default shell) reads "$repo:e..." as a modifier and mangles the subject.
for repo in Bakery.Solution Coin.Solution; do
  az ad app federated-credential create --id "$APP" --parameters "{
    \"name\": \"${repo%%.*}-production\",
    \"issuer\": \"https://token.actions.githubusercontent.com\",
    \"subject\": \"repo:skipmarcel/${repo}:environment:production\",
    \"audiences\": [\"api://AzureADTokenExchange\"]
  }"
  gh variable set AZURE_CLIENT_ID       --repo skipmarcel/$repo --body "$APP"
  gh variable set AZURE_TENANT_ID       --repo skipmarcel/$repo --body "$TENANT"
  gh variable set AZURE_SUBSCRIPTION_ID --repo skipmarcel/$repo --body "$SUB"
  gh variable set AZURE_RESOURCE_GROUP  --repo skipmarcel/$repo --body bakery-demo
done
```

Finally, in each repo's **Settings → Environments**, create `production` and limit it to the `main` branch. Azure only trusts tokens for that environment, so no other branch can deploy.

After that, every merge to `main` builds new images and rolls them out automatically.

## Tearing down

Everything lives in one resource group, so one command removes it all and stops any charges:

```bash
az group delete --name bakery-demo
```

## Possible improvements

- **Passwordless database access:** use a managed identity with Microsoft Entra authentication instead of a SQL password.
- **Migrations:** run them as a pipeline step (an EF Core migration bundle), not at app startup.
- **Secrets:** move them to Azure Key Vault, referenced from Container Apps.
