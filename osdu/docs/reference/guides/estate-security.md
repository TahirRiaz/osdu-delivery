---
id: delivery-guide-estate-security
title: "Securing an Azure estate: its audit logs, its secrets and its landing storage"
type: guide
summary: "What an Azure estate records and keeps: audit logs in Log Analytics, the SQL audit guarding the ledger, purge protection and soft delete."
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
---

# Securing an Azure estate: its audit logs, its secrets and its landing storage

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

## What an earlier estate gains

An estate made by an earlier version gains every control above on its next deployment, with these things to know:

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
