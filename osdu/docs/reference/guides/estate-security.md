---
id: delivery-guide-estate-security
title: "Securing an Azure estate: audit logs, secrets, storage, private networking and the GUI's headers"
type: guide
summary: "An Azure estate's controls: audit logs and the SQL audit on the ledger, the vault, per-secret access, private endpoints, the GUI's security headers."
keywords:
  - security
  - audit
  - sql auditing
  - ledger tampering
  - diagnostic settings
  - log analytics retention
  - key vault purge protection
  - soft delete
  - landing storage
  - private networking
  - private endpoints
  - content security policy
  - security headers
related:
  - delivery-guide-deployment
  - delivery-c4-deployment-azure
  - delivery-concept-ledger
  - delivery-concept-authentication-and-identity
  - delivery-guide-radix-setup
sourceRefs:
  - osdu/deploy/terraform/main.tf
  - osdu/deploy/terraform/variables.tf
  - osdu/deploy/bicep/main.bicep
  - osdu/deploy/docker/nginx.conf
  - osdu/deploy/docker/40-runtime-config.sh
---

# Securing an Azure estate: audit logs, secrets, storage, private networking and the GUI's headers

The Terraform configuration (`osdu/deploy/terraform`) and the Bicep templates (`osdu/deploy/bicep`) build the same
estate with the same controls. This page says what each control records or keeps, which variable sets it, and what an
estate made by an earlier version gains on its next deployment. The variables are named as the Terraform names them;
the Bicep parameter is the same name in camel case.

## The audit logs

Every resource the deployment creates sends its audit logs to the estate's Log Analytics workspace
(`log_analytics_name`), through a diagnostic setting named `osdu-delivery-audit`:

| Resource | What reaches the workspace | Table |
| --- | --- | --- |
| Key Vault | Every read, write and delete of a secret, and who made it (`AuditEvent`) | `AzureDiagnostics`, `ResourceProvider == "MICROSOFT.KEYVAULT"` |
| Landing storage, when created here | Every read, write and delete of a file, over the blob and dfs endpoints alike (`StorageRead`, `StorageWrite`, `StorageDelete`) | `StorageBlobLogs` |
| SQL server, when created here | The server audit, below (`SQLSecurityAuditEvents`, through the master database) | `AzureDiagnostics`, `Category == "SQLSecurityAuditEvents"` |
| AI Foundry account, when `ai_foundry_name` is set | Its audit and request logs (`allLogs`): who called which deployment, from where, and how many tokens; never a prompt | `AzureDiagnostics`, `ResourceProvider == "MICROSOFT.COGNITIVESERVICES"` |

The apps write their own logs there too, through the Container Apps environment. An adopted landing account
(`existing_account_id`) and an existing SQL server (`existing_sql_server`) are their owners' to log.

The workspace keeps everything for `log_analytics_retention_in_days`, 30 by default and at most 730: set it to the
retention the estate's owner must meet for its audit. No app identity has any right on the workspace, so nothing an app
does can read or remove what is recorded there.

## The SQL audit: the control on the ledger

The ledger is the product, so a change made to it outside OSDU Delivery has to be visible. The nodes legitimately update
and delete ledger rows and hold `ALTER` on the `osdu` schema, so denying those rights was not an option; instead the
server audits every database on it, and writes the audit to the workspace, out of reach of the apps' identities: a
`db_owner` can neither read the audit nor turn it off, since server auditing is set through Azure Resource Manager alone.

The audit records these action groups:

| Action groups | What they record |
| --- | --- |
| `SUCCESSFUL_DATABASE_AUTHENTICATION_GROUP`, `FAILED_DATABASE_AUTHENTICATION_GROUP` | Every sign-in, and every refused one |
| `SCHEMA_OBJECT_ACCESS_GROUP` | Every use of a table's permission: each `SELECT`, `INSERT`, `UPDATE`, `DELETE` and `EXECUTE`, so every `UPDATE` or `DELETE` on a ledger table in the `osdu` schema, with the identity, the statement and the time |
| `SCHEMA_OBJECT_CHANGE_GROUP`, `DATABASE_OBJECT_CHANGE_GROUP` | Every `CREATE`, `ALTER` and `DROP` of a table, view, schema or other object |
| `DATABASE_PERMISSION_CHANGE_GROUP`, `DATABASE_OBJECT_PERMISSION_CHANGE_GROUP`, `SCHEMA_OBJECT_PERMISSION_CHANGE_GROUP` | Every `GRANT`, `REVOKE` and `DENY` |
| `DATABASE_ROLE_MEMBER_CHANGE_GROUP`, `DATABASE_PRINCIPAL_CHANGE_GROUP`, `DATABASE_PRINCIPAL_IMPERSONATION_GROUP` | Users created or dropped, role membership, and `EXECUTE AS` |
| `DATABASE_OBJECT_OWNERSHIP_CHANGE_GROUP`, `SCHEMA_OBJECT_OWNERSHIP_CHANGE_GROUP` | Every change of an object's owner |

The changes to the ledger, newest first:

```kusto
AzureDiagnostics
| where Category == "SQLSecurityAuditEvents" and database_name_s == "OsduDelivery" and schema_name_s == "osdu"
| where action_name_s in ("UPDATE", "DELETE")
| project TimeGenerated, server_principal_name_s, client_ip_s, application_name_s, object_name_s, statement_s
| order by TimeGenerated desc
```

`SCHEMA_OBJECT_ACCESS_GROUP` records reads too, in every database of the server, the data databases' loads included,
so the workspace's ingestion grows with the estate's activity. Count what each action adds before setting a long
retention:

```kusto
AzureDiagnostics
| where Category == "SQLSecurityAuditEvents" and TimeGenerated > ago(1d)
| summarize events = count() by database_name_s, action_name_s
| order by events desc
```

## The vault

The estate's Key Vault keeps every secret soft-deleted for `key_vault_soft_delete_retention_days` (90 by default, 7 to
90) after it is deleted. Azure takes the retention when the vault is created and never changes it, so a vault keeps
the value it was created with.

`key_vault_purge_protection_enabled` (on by default) keeps a deleted secret, or the deleted vault, recoverable for that
whole retention: nobody can purge it sooner, not even an owner, so a secret deleted by mistake or by an attacker comes
back with `az keyvault secret recover`. Once on, Azure never lets it be turned off, and a vault deleted with it on keeps
its name taken until its retention ends. An environment that is torn down and created again under the same names, as
the shipped dev environment is (`environments/dev.tfvars`), turns it off.

## Who reads which secret

Each app's identity is granted Key Vault Secrets User on each secret it reads, one by one, and on nothing else of the
vault. The deployment knows every secret the estate's configuration names, so it grants them itself:

| Secret | Control plane | Worker |
| --- | --- | --- |
| `osdu-delivery-catalog-db`, `osdu-delivery-node-token` | yes | yes |
| Each SQL connection's (`osdu-delivery-conn-<name>`, or the `secret_name` of one elsewhere) | yes | yes |
| Each partition's client secret (`osdu-<id>-client-secret`, or its `client_secret_name`) | yes | yes |
| Each repository's token (`credential_secret_name`) and the GitHub App's key (`github_app`) | yes | yes: a worker checks out the commit a run is pinned to |
| A secret of this vault a property names (`${keyvault:<this vault>/<secret>}` in `properties` or a partition's `properties`) | yes | yes |
| `osdu-delivery-jwt-signing-key`, `osdu-delivery-admin-password` | yes | never |
| Each external trigger's key (`key_secret_name`) | yes | never |
| Each of `flow_vault_secrets` | yes | yes |

So a worker, which runs the flows, can never read the key that signs the control plane's tokens or the initial
admin's password. A secret put in the vault by hand is granted by name before it is there, and the app reads it once a
person puts it in. The `key_vault_access` output lists what each app may read.

A flow, a mapping or a cache document may also name a secret of the vault directly
(`${keyvault:<vault>/<secret>}`, rather than through a property the configuration names), as may a property set at run
time with `sqlflow config`. The deployment cannot see those, so list them in `flow_vault_secrets`; an app asked for a
secret it is not granted is refused by the vault, and the run or the start-up step that asked says which secret. An
estate whose flows name secrets nobody lists sets `flow_vault_secrets = ["*"]`, which grants both apps the whole vault,
as earlier versions did. A secret in another vault is that vault's owner's to grant, to the identities the
`control_plane_identity_client_id` and `worker_identity_client_id` outputs name.

## The landing storage

A landing account created here keeps a deleted file, and a deleted container, for
`landing_storage.soft_delete_retention_days` (7 by default, 1 to 365): a flow or a person that deleted one can undelete
it in that time. Blob versioning would keep every overwritten version too, but Azure does not offer it on an account
with a hierarchical namespace, which the landing account needs for its `dfs` endpoint. An adopted account keeps what
its owner set.

## Private networking

`private_networking` (off by default) takes the estate's data services off the public internet. On, the vault, the SQL
server and the landing account created here (its `blob` and `dfs` endpoints) and the AI Foundry account each answer
only on a private endpoint in your virtual network, with their public access off, and the SQL server gets no
`AllowAllWindowsAzureIps` rule. The apps' own ingress stays public: people reach the GUI, the command line the control
plane, and AI Foundry the MCP server.

| Variable | What it names |
| --- | --- |
| `infrastructure_subnet_id` | The Container Apps environment's subnet: at least /27, delegated to `Microsoft.App/environments`. Required. |
| `private_networking.private_endpoint_subnet_id` | The subnet the private endpoints are placed in. Each app's `SQLFLOW_DELIVERY_PRIVATE_NETWORKS` takes its address ranges, beside `private_networks`, since the delivery engine refuses a private address it is not told about and the landing account resolves to one. |
| `private_networking.deployment_script_subnet_id` | The subnet the setup steps run in: delegated to `Microsoft.ContainerInstance/containerGroups`, with the `Microsoft.Storage` service endpoint, and outbound access to Microsoft Entra ID, Azure Resource Manager and the PowerShell Gallery. Their files live in a storage account the deployment creates (`osduscripts<suffix>`), which only this subnet reaches; it keeps shared keys on, since a container instance mounts its file share with the account's key. |
| `private_networking.private_dns_zone_ids` | Existing private DNS zones by name, for a network whose zones live in a hub. A zone not named is created in the estate's resource group and linked to the network: `privatelink.database.windows.net`, `privatelink.vaultcore.azure.net`, `privatelink.blob.core.windows.net`, `privatelink.dfs.core.windows.net`, and for AI Foundry `privatelink.cognitiveservices.azure.com`, `privatelink.openai.azure.com` and `privatelink.services.ai.azure.com`. |
| `private_networking.deployer_ip_ranges` | Public addresses the vault and the landing account still admit, each an address or a range up to /30. |

The three subnets are in one virtual network, which the zones are linked to; a plan that names them otherwise, or names
any of them with private networking off, is refused before anything is written. The deploying identity needs to join
the subnets and link the network (Network Contributor on the virtual network) and, for a zone in a hub, to add records
to it (Private DNS Zone Contributor).

**What has to reach in.** The apps run in the environment's subnet and the setup steps in theirs, so both resolve the
private zones. What runs outside the network does not:

- **Terraform itself** writes the connection strings to the vault through its data plane, and `deploy.ps1` reads the
  initial admin's password from it. Run the deployment from a runner inside the network (a self-hosted GitHub Actions
  runner, or an agent on a machine in a peered network), or name the runner's public address in `deployer_ip_ranges`.
  A GitHub-hosted runner's address changes from run to run, so an allowance for one is a range you accept for as long as
  it is listed. The Bicep deployment writes its secrets through Azure Resource Manager, which needs no network path; its
  `deploy.ps1` read needs one all the same.
- **A person putting a secret in the vault**, or a source file in the landing account, does so from inside the
  network, or from an address in `deployer_ip_ranges`.
- **An adopted landing account** and **an existing SQL server** are their owners' to reach privately; name their
  private endpoints' ranges in `private_networks`.

**Turning it on for an existing estate replaces the Container Apps environment**, since Azure cannot move an
environment into a subnet: Terraform creates a new one and every app in it, and each app's address changes with the
environment's domain. The Entra registration's redirect URI and the control plane's CORS origin follow in the same
apply, but the addresses kept elsewhere do not: the `environments` links of the other environments, a workflow that
asks GitHub's token for the control plane's address, and every command line's remote. The Bicep deployment cannot
change an environment's network at all: delete the environment and its apps first
(`az containerapp env delete`), then deploy, and delete the earlier `AllowAllWindowsAzureIps` rule, which public access
being off leaves inert (`az sql server firewall-rule delete`).

## The GUI's headers

The GUI image's nginx (`osdu/deploy/docker/nginx.conf`) sends these on every response, an error answer included, in
every layout (Container Apps, Kubernetes, Radix and compose alike):

| Header | Value | Why |
| --- | --- | --- |
| `Strict-Transport-Security` | `max-age=31536000; includeSubDomains` | The browser reaches the GUI over HTTPS alone once it has; the ingress in front of the image terminates TLS |
| `X-Content-Type-Options` | `nosniff` | A file is run only as what it is served as |
| `Referrer-Policy` | `strict-origin-when-cross-origin` | A link to another site carries the GUI's origin, never a page's address |
| `X-Frame-Options` | `SAMEORIGIN` | Only the GUI frames itself (MSAL's silent renewal); no other site can |
| `Content-Security-Policy` | Written at container start, below | What the page may load and run |

The policy is written by `40-runtime-config.sh` when the container starts, from the same settings as `config.json`:

| Directive | Sources | For |
| --- | --- | --- |
| `default-src` | `'self'` | Everything not named below |
| `script-src` | `'self'`, the hash of each inline script, `'wasm-unsafe-eval'` | The bundle, the theme script in `index.html` (hashed from the built file when the image is built), and the language server's WebAssembly |
| `worker-src` | `'self' blob:` | The editor's and the language server's workers |
| `style-src` | `'self' 'unsafe-inline'`, the design origins | The editor writes its own style elements; a design's stylesheet |
| `img-src`, `font-src` | `'self' data:` (and `blob:` for images), the design origins | Icons, charts, fonts, and a design's mark and typeface |
| `connect-src` | `'self'`, the control plane's origin (`SQLFLOW_API_BASE_URL`), the Entra authority (`SQLFLOW_ENTRA_AUTHORITY`) | The API, and the sign-in's token requests |
| `frame-src` | `'self'`, the Entra authority | MSAL's hidden frame, which loads the authority and returns to the GUI's origin |
| `frame-ancestors` | `'self'` | As `X-Frame-Options` |
| `base-uri`, `form-action` | `'self'` | |
| `object-src` | `'none'` | |

`SQLFLOW_ENTRA_AUTHORITY` is `https://login.microsoftonline.com` unless set: set it to the control plane's
`ControlPlane:AzureAd:Authority` where people sign in elsewhere. `SQLFLOW_GUI_DESIGN_ORIGINS` is, unless set, the
service the bundled design loads its typeface and logo from ([the designs](../concepts/gui-designs.md)).
A value that is not an http or https address stops the container, naming the variable, rather than reaching nginx. The
VS Code extension does not use this image: it loads its own build of the pages with its own policy.

nginx also writes two lines into the document it answers with, for the card a chat shows for a link: what the page is
called and what it shows. Both come from the request's own address (`title` and `about`), where the page wrote them;
nothing is looked up, so a request without a session learns nothing the link did not already say
([sharing a page](../../../../sqlflow/docs/reference/guides/share-a-page.md#the-card-a-chat-shows)). Two things follow:

- **Names travel in addresses.** The name of a flow, a table, a record or a search is in the address of its page, so it is
  in the link someone sends, in their browser's history, in the access log of nginx and in that of any proxy on the way.
  What the page writes there never holds a record's contents, a server, a connection, a path or a secret.
- **Anyone can write an address.** What one says is bounded (120 and 240 characters), rid of control, zero-width and
  direction-changing characters, refused when it holds a web address, and escaped before it is written into the document;
  only the pages of the list the image is built with are told so, and the sign-in page always reads as the product. A
  script in it stays text, and the policy above would not run it.

## Each caller's address

Every request reaches the control plane through the Container Apps ingress, which connects from addresses the platform
does not publish and writes the caller's address as the last entry of `X-Forwarded-For`. The Terraform and the Bicep
trust that header from any address (`proxy_known_networks`, `proxyKnownNetworks`, both `0.0.0.0/0` and `::/0` by
default) and the control plane reads only its last entry (`ControlPlane:Proxy:ForwardLimit` 1), so an entry a caller
writes itself is never read, as Microsoft's guide to .NET on Container Apps sets it. The access audit records each
caller's own address, the rate limiter gives each address its own window, and the sign-in throttle locks out an account
only from the address that failed. An empty list turns the trust off, and every caller then shares the ingress's
address.

## AI Foundry without keys

The AI Foundry account the deployment creates takes Entra tokens alone (`disable_local_auth`, `disableLocalAuth`, on by
default): it has no key that works. The control plane calls it with its managed identity, as Cognitive Services User, and
as Cognitive Services OpenAI User while the chat assistant is on. The worker runs no AI feature and holds no role on it.

## What an earlier estate gains

An estate made by an earlier version gains every control above on its next deployment, with these things to know:

- **AI Foundry stops taking keys.** Anything outside the estate that called the account with a key must call it with an
  Entra identity holding Cognitive Services OpenAI User instead. A Terraform apply removes the worker's role on the
  account; a Bicep deployment, being incremental, leaves it: remove it once with
  `az role assignment delete --assignee <worker identity principal id> --role "Cognitive Services User" --scope <account resource id>`.

- **Purge protection turns on** in an environment that does not set `key_vault_purge_protection_enabled = false`, and
  stays on for good. Set it to false first in any environment that is torn down and made again.
- **The vault's retention stays** what the vault was created with; the variable's default, 90, is Azure's default.
- **The SQL audit starts** recording at once, and the workspace's ingestion grows by what the queries above count.
- **Each app reads only its own secrets.** A Terraform apply replaces each app's grant on the whole vault with one per
  secret. A secret the flows name directly stops resolving until it is listed in `flow_vault_secrets`: list them before
  the apply, or set `["*"]` to keep the whole vault. A Bicep deployment adds the grants per secret and, being
  incremental, leaves the old grant on the whole vault in place: remove it once, for each app's identity, with
  `az role assignment delete --assignee <identity principal id> --role "Key Vault Secrets User" --scope <vault resource id>`.

## See also

- [Deploying OSDU Delivery](deployment.md): the images, the tiers and a first start.
- [The Azure deployment diagram](../architecture/deployment-azure.md): every resource and grant.
- [The ledger](../concepts/ledger.md): what the ledger holds and why it is the product.
- [Setting up a Radix environment](radix-setup.md): the same controls, set by hand.
- [The threat model](../../../../SECURITY.md#threat-model): what OSDU Delivery trusts, what it does not, and what counts as a vulnerability.
