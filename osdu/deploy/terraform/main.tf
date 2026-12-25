# The full OSDU Delivery estate on Azure Container Apps in one resource group: Log Analytics and the Container Apps
# environment, a Key Vault holding every secret, the Azure SQL databases the estate has (OsduDelivery, the metadata:
# SQLFlow's catalog and the osdu schema; and each of sql_connections, the data the flows land, load and deliver from),
# a landing storage account for the files the flows read, and the apps composed from the modules beside this file:
#
#   modules/gui            the SPA, external ingress; calls the control plane cross-origin
#   modules/control-plane  the API (in-process worker OFF: the API replica does API work only), CORS'd to the GUI
#   modules/worker         one worker pool, no ingress, scaled 0..N on the control plane's replica target
#   modules/mcp            optional (mcp_image): the MCP server, external ingress, the chat assistant's tool source
#   modules/ai-foundry     optional (ai_foundry_name): an AI Foundry account, project and model for the assistant
#   modules/entra-app      optional (provision_entra_app): the Entra app registration users sign in with
#
# With both the MCP server and a Foundry model, the GUI chat assistant turns on by itself: the control plane calls the
# model keylessly with its own identity, and the model calls the MCP server with a token the control plane delegates
# to that one run.
#
# The configuration is the only description of the estate (osdu/docs/reference/guides/deployment.md). This file creates
# the resources and the identities, and gives the control plane its configuration: the partitions, the values every run
# resolves with (the SQL connections, the landing storage, any further property), the repositories to sync, and the node
# credential. The control plane applies it at every start (its start-up pass, GET /api/v1/bootstrap) and hands every run
# its values, so a worker carries its identity and nothing else.
#
# Secrets are never written here, so none sits in Terraform state: the deployment's setup identity generates the ones
# nobody provides (the JWT signing key, the initial admin's password, the node credential) into the vault when they are
# missing (osdu/deploy/setup/Setup-Estate.ps1), and the ones only a person has (an OSDU client secret, a git token) are
# put in the vault by hand and named here; the control plane reports one it cannot read as a failed start-up step. The
# same setup identity administers the SQL server created here and creates the apps' database users inside every
# deployment, so a deployment needs no step by hand. The vault uses RBAC: the deploying identity needs Key Vault Secrets
# Officer (or Administrator) on it and the right to create role assignments; the deployment scripts need Contributor on
# the resource group (a container instance and a storage account run each one).

data "azurerm_client_config" "current" {}

data "azurerm_resource_group" "this" {
  name = var.resource_group_name
}

locals {
  location = coalesce(var.location, data.azurerm_resource_group.this.location)

  # Stable per resource group, as Bicep's uniqueString(resourceGroup().id) is (the values differ).
  suffix          = substr(sha256(data.azurerm_resource_group.this.id), 0, 13)
  key_vault_name  = coalesce(var.key_vault_name, "osdu-kv-${local.suffix}")
  sql_server_name = coalesce(var.sql_server_name, "osdu-sql-${local.suffix}")

  create_sql          = var.existing_sql_server == ""
  sql_admin_password  = var.sql_admin_password == null ? "" : var.sql_admin_password
  has_sql_password    = nonsensitive(local.sql_admin_password != "")
  sql_entra_auth      = var.sql_authentication == "entra"
  grants_here         = local.sql_entra_auth && local.create_sql
  mcp_enabled         = var.mcp_enabled || var.mcp_image != ""
  ai_foundry_enabled  = var.ai_foundry_name != ""
  chat_assistant_on   = local.mcp_enabled && local.ai_foundry_enabled && var.ai_foundry_model_name != ""
  ai_foundry_endpoint = local.ai_foundry_enabled ? "https://${var.ai_foundry_name}.services.ai.azure.com/api/projects/${var.ai_foundry_project_name}" : ""

  # Secret names shared with the modules (their defaults match these).
  catalog_connection_secret_name = "osdu-delivery-catalog-db"
  jwt_signing_key_secret_name    = "osdu-delivery-jwt-signing-key"
  admin_password_secret_name     = "osdu-delivery-admin-password"
  node_token_secret_name         = "osdu-delivery-node-token"

  # A reference every run resolves on its node with the node's own identity.
  vault_reference = { for name in [local.catalog_connection_secret_name, local.node_token_secret_name] : name => "$${keyvault:${local.key_vault_name}/${name}}" }
}

# The apps' logs, and the audit logs of the resources this configuration creates (diagnostic logs, below): kept for
# log_analytics_retention_in_days, where no app identity has any right, so what they record stays out of the apps' reach.
resource "azurerm_log_analytics_workspace" "this" {
  name                = var.log_analytics_name
  location            = local.location
  resource_group_name = data.azurerm_resource_group.this.name
  sku                 = "PerGB2018"
  retention_in_days   = var.log_analytics_retention_in_days
  tags                = var.tags
}

resource "azurerm_container_app_environment" "this" {
  name                       = var.environment_name
  location                   = local.location
  resource_group_name        = data.azurerm_resource_group.this.name
  log_analytics_workspace_id = azurerm_log_analytics_workspace.this.id
  # Private networking runs the environment in this subnet, where the private endpoints' DNS zones resolve.
  infrastructure_subnet_id = var.infrastructure_subnet_id == "" ? null : var.infrastructure_subnet_id
  tags                     = var.tags

  # Azure creates every Container Apps environment with workload profiles and this built-in serverless one, which the
  # apps run on; declared, so a plan does not try to take it away.
  workload_profile {
    name                  = "Consumption"
    workload_profile_type = "Consumption"
  }
}

# Soft delete is always on in Azure; purge protection keeps a deleted secret (or the vault) recoverable for the whole
# retention, whoever deleted it. Purge protection, once on, cannot be turned off; the retention is fixed at creation.
resource "azurerm_key_vault" "this" {
  name                       = local.key_vault_name
  location                   = local.location
  resource_group_name        = data.azurerm_resource_group.this.name
  tenant_id                  = data.azurerm_client_config.current.tenant_id
  sku_name                   = "standard"
  rbac_authorization_enabled = true
  purge_protection_enabled   = var.key_vault_purge_protection_enabled
  soft_delete_retention_days = var.key_vault_soft_delete_retention_days
  tags                       = var.tags

  # With private networking the vault answers its private endpoint, and on its public address only the deployer's
  # addresses; Azure's trusted services keep their access.
  public_network_access_enabled = !local.private_on || length(var.private_networking.deployer_ip_ranges) > 0

  network_acls {
    default_action = local.private_on ? "Deny" : "Allow"
    bypass         = "AzureServices"
    ip_rules       = local.private_on ? var.private_networking.deployer_ip_ranges : []
  }
}

# ------------------------------------------------------------------------------------------------ setup identity ---

# The identity the deployment's own steps run as (osdu/deploy/setup/Setup-Estate.ps1): it generates the secrets nobody
# provides into the vault, and, as the Entra administrator of the SQL server created here, creates the apps' database
# users. No app runs as it.
resource "azurerm_user_assigned_identity" "setup" {
  name                = var.setup_identity_name
  location            = local.location
  resource_group_name = data.azurerm_resource_group.this.name
  tags                = var.tags
}

resource "azurerm_role_assignment" "setup_secrets_officer" {
  scope                = azurerm_key_vault.this.id
  role_definition_name = "Key Vault Secrets Officer"
  principal_id         = azurerm_user_assigned_identity.setup.principal_id
  principal_type       = "ServicePrincipal"
}

# The setup steps run as deployment scripts: Setup-Estate.ps1 in a container instance, as the setup identity, at every
# apply. With private networking the container instance runs in deployment_script_subnet_id, which reaches the vault and
# the SQL server over their private endpoints, and keeps its files in a storage account only that subnet reaches;
# azurerm cannot place a deployment script in a subnet, so they are written through azapi. The scripts an earlier
# version wrote through azurerm had other names and expire a day after their last run; the state forgets them.
locals {
  setup_script = {
    azPowerShellVersion = "11.0"
    scriptContent       = file("${path.module}/../setup/Setup-Estate.ps1")
    retentionInterval   = "P1D"
    cleanupPreference   = "OnSuccess"
    timeout             = "PT30M"
    # Runs at every apply, so a secret deleted from the vault is generated again and the grants are as this says.
    forceUpdateTag = plantimestamp()
  }
  # Encoded, since the two shapes are different object types that a conditional cannot choose between.
  setup_script_network = jsondecode(local.private_on ? jsonencode({
    containerSettings      = { subnetIds = [{ id = var.private_networking.deployment_script_subnet_id }] }
    storageAccountSettings = { storageAccountName = azurerm_storage_account.setup_scripts[0].name }
  }) : "{}")
}

removed {
  from = azurerm_resource_deployment_script_azure_power_shell.secrets
  lifecycle {
    destroy = false
  }
}

removed {
  from = azurerm_resource_deployment_script_azure_power_shell.grants
  lifecycle {
    destroy = false
  }
}

# The secrets the deployment generates, when the vault does not hold them yet; one it holds is never changed, so a value
# rotated by hand stays. Run before the apps, which read them when they are created.
resource "azapi_resource" "setup_secrets" {
  type      = "Microsoft.Resources/deploymentScripts@2023-08-01"
  name      = "osdu-delivery-estate-secrets"
  parent_id = data.azurerm_resource_group.this.id
  location  = local.location
  tags      = var.tags

  identity {
    type         = "UserAssigned"
    identity_ids = [azurerm_user_assigned_identity.setup.id]
  }

  body = {
    kind = "AzurePowerShell"
    properties = merge(local.setup_script, local.setup_script_network, {
      arguments = "-Step Secrets"
      environmentVariables = [{
        name = "SETUP_SPEC"
        value = jsonencode({
          vault = local.key_vault_name
          generated = [
            { name = local.jwt_signing_key_secret_name, kind = "signing-key" },
            { name = local.admin_password_secret_name, kind = "password" },
            { name = local.node_token_secret_name, kind = "node-token" },
          ]
          sql = null
        })
      }]
    })
  }

  depends_on = [
    azurerm_role_assignment.setup_secrets_officer,
    azurerm_role_assignment.setup_script_storage,
    azurerm_private_endpoint.this,
    azurerm_private_dns_zone_virtual_network_link.this,
  ]
}

# ---------------------------------------------------------------------------------------------------------- SQL ---

# Under Entra authentication (the default) the server is administered by the estate's setup identity and has no SQL
# logins at all; under password authentication, the SQL admin login the connection strings carry.
resource "azurerm_mssql_server" "this" {
  count = local.create_sql ? 1 : 0

  name                          = local.sql_server_name
  location                      = local.location
  resource_group_name           = data.azurerm_resource_group.this.name
  version                       = "12.0"
  administrator_login           = local.sql_entra_auth ? null : var.sql_admin_login
  administrator_login_password  = local.sql_entra_auth ? null : local.sql_admin_password
  minimum_tls_version           = "1.2"
  public_network_access_enabled = !local.private_on
  tags                          = var.tags

  dynamic "azuread_administrator" {
    for_each = local.sql_entra_auth ? [1] : []
    content {
      # An application administers the server by its client id (az sql server create: "Object Id for User or Group,
      # Client Id for Applications"), the id its tokens carry.
      login_username              = azurerm_user_assigned_identity.setup.name
      object_id                   = azurerm_user_assigned_identity.setup.client_id
      azuread_authentication_only = true
    }
  }

  lifecycle {
    precondition {
      condition     = local.sql_entra_auth || local.has_sql_password
      error_message = "A SQL server created here under password authentication needs sql_admin_password; or use the default Entra authentication, administered by the estate's setup identity."
    }
  }
}

# 0.0.0.0 is Azure's "allow Azure services" switch: the Container Apps consumption plan and the deployment scripts have
# no fixed outbound address for a narrower rule. With private networking the server takes no public traffic at all and
# the apps reach it over its private endpoint, so the rule is not made (and an earlier one is removed).
resource "azurerm_mssql_firewall_rule" "allow_azure_services" {
  count = local.create_sql && !local.private_on ? 1 : 0

  name             = "AllowAllWindowsAzureIps"
  server_id        = azurerm_mssql_server.this[0].id
  start_ip_address = "0.0.0.0"
  end_ip_address   = "0.0.0.0"
}

resource "azurerm_mssql_database" "catalog" {
  count = local.create_sql ? 1 : 0

  name      = var.catalog_database_name
  server_id = azurerm_mssql_server.this[0].id
  sku_name  = var.sql_database_sku
  collation = "SQL_Latin1_General_CP1_CI_AS"
  tags      = var.tags
}

# The delivery module's own database, which an estate could once keep apart from the catalog's. The osdu schema lives in
# the catalog's database (osdu_database_name is no longer read), so a state still holding one forgets it rather than
# destroying it: it holds a ledger, which belongs in the catalog's database.
removed {
  from = azurerm_mssql_database.osdu

  lifecycle {
    destroy = false
  }
}

locals {
  # The connections on the estate's server, and the databases this configuration creates for them: one per database
  # name, whichever connections name it, and never the catalog's, which holds the osdu schema too.
  server_connections = { for name, c in var.sql_connections : name => c if c.database != null }
  created_databases = toset([
    for name, c in local.server_connections : c.database
    if local.create_sql && c.create && c.database != var.catalog_database_name
  ])
}

# The data databases the flows work in: the pre-ingestion flows land the source files there, the ingestion flows load
# the keyed tables, and the delivery flows read them (each in a schema of its own). Created only with the server; on an
# existing server they are provisioned out of band.
resource "azurerm_mssql_database" "connection" {
  for_each = local.created_databases

  name      = each.value
  server_id = azurerm_mssql_server.this[0].id
  sku_name  = var.sql_connection_sku
  collation = "SQL_Latin1_General_CP1_CI_AS"
  tags      = var.tags
}

moved {
  from = azurerm_mssql_database.data[0]
  to   = azurerm_mssql_database.connection["OsduData"]
}

locals {
  # host,port for the connection strings: the created server on the standard port, or the existing address with its
  # own port when it carries one (a Managed Instance public endpoint is host,3342).
  sql_server_address = local.create_sql ? "${azurerm_mssql_server.this[0].fully_qualified_domain_name},1433" : (
    strcontains(var.existing_sql_server, ",") ? var.existing_sql_server : "${var.existing_sql_server},1433"
  )
  sql_server_host = local.create_sql ? azurerm_mssql_server.this[0].fully_qualified_domain_name : split(",", var.existing_sql_server)[0]

  # The one place each connection string exists; everything else references the vault secret. With password
  # authentication the SQL admin login signs in, its password quoted (embedded single quotes doubled) so any complex
  # value survives ADO.NET parsing. With Entra authentication each app signs in as its own managed identity (the
  # AZURE_CLIENT_ID it is given), so no connection carries a credential.
  quoted_sql_admin_password = "'${replace(local.sql_admin_password, "'", "''")}'"
  sql_credentials           = local.sql_entra_auth ? "Authentication=Active Directory Default" : "User ID=${var.sql_admin_login};Password=${local.quoted_sql_admin_password}"
  connection_string_tail    = "${local.sql_credentials};Encrypt=True;TrustServerCertificate=False;Connection Timeout=30"
  catalog_connection        = "Server=tcp:${local.sql_server_address};Initial Catalog=${var.catalog_database_name};${local.connection_string_tail}"

  # Each connection's vault secret: built here for one on the estate's server, put there by hand for one elsewhere.
  connection_secret_names = {
    for name, c in var.sql_connections : name => coalesce(c.secret_name, "osdu-delivery-conn-${replace(lower(name), "_", "-")}")
  }
  connection_strings = {
    for name, c in local.server_connections : name => "Server=tcp:${local.sql_server_address};Initial Catalog=${c.database};${local.connection_string_tail}"
  }
}

# Under Entra authentication, the users each database needs for the app identities and the people sql_admins names, and
# the roles each holds. The control plane owns the catalog and the osdu schema (it migrates both) and reads every data
# database; the worker reaches the osdu schema only (and creates the dimension tables and views there), and creates,
# loads and reads the flows' tables in each data database it writes. The osdu schema is created first if missing, so the
# worker's grants hold before the control plane's first migration; the migration creates it only when it is missing.
# The estate's setup identity runs them inside every deployment (the grants step of osdu/deploy/setup/Setup-Estate.ps1);
# with an existing server, an Entra administrator of that server runs the sql_setup_script output instead.
locals {
  control_plane_user = { name = module.control_plane.identity_name, id = module.control_plane.identity_client_id, type = "E" }
  worker_user        = { name = module.worker.identity_name, id = module.worker.identity_client_id, type = "E" }
  admin_users        = [for a in var.sql_admins : { name = a.name, id = a.object_id, type = a.type == "group" ? "X" : "E" }]

  admins_own = [for a in var.sql_admins : "ALTER ROLE db_owner ADD MEMBER [${replace(a.name, "]", "]]")}];"]
  control_plane_owns = [
    "ALTER ROLE db_owner ADD MEMBER [${local.control_plane_user.name}];",
  ]
  worker_reaches_osdu_schema = [
    "IF SCHEMA_ID(N'osdu') IS NULL EXEC(N'CREATE SCHEMA [osdu];');",
    "GRANT SELECT, INSERT, UPDATE, DELETE, EXECUTE, ALTER, REFERENCES ON SCHEMA::osdu TO [${local.worker_user.name}];",
    "GRANT CREATE TABLE, CREATE VIEW TO [${local.worker_user.name}];",
  ]
  control_plane_reads = [
    "ALTER ROLE db_datareader ADD MEMBER [${local.control_plane_user.name}];",
  ]
  worker_writes = [
    "ALTER ROLE db_ddladmin ADD MEMBER [${local.worker_user.name}];",
    "ALTER ROLE db_datareader ADD MEMBER [${local.worker_user.name}];",
    "ALTER ROLE db_datawriter ADD MEMBER [${local.worker_user.name}];",
  ]
  worker_reads = [
    "ALTER ROLE db_datareader ADD MEMBER [${local.worker_user.name}];",
  ]

  sql_setup_entries = concat(
    [{
      name       = var.catalog_database_name
      purpose    = "the catalog, and the osdu schema beside it"
      users      = concat([local.control_plane_user, local.worker_user], local.admin_users)
      statements = concat(local.control_plane_owns, local.worker_reaches_osdu_schema, local.admins_own)
    }],
    [for name, c in local.server_connections : {
      name       = c.database
      purpose    = "${name}, the data the flows ${c.access == "write" ? "land, load and deliver from" : "read"}"
      users      = concat([local.control_plane_user, local.worker_user], local.admin_users)
      statements = concat(local.control_plane_reads, c.access == "write" ? local.worker_writes : local.worker_reads, local.admins_own)
    }],
  )

  # One part per database, however many roles it plays.
  sql_setup_grouped = { for entry in local.sql_setup_entries : entry.name => entry... }
  sql_setup_databases = [for name, entries in local.sql_setup_grouped : {
    name       = name
    purpose    = join("; ", distinct([for entry in entries : entry.purpose]))
    users      = distinct(flatten([for entry in entries : entry.users]))
    statements = distinct(flatten([for entry in entries : entry.statements]))
  }]

  # For a server this configuration does not administer: the same users and roles, for its Entra administrator to run.
  sql_setup_script = local.sql_entra_auth && !local.create_sql ? templatefile("${path.module}/sql-setup.sql.tftpl", {
    server    = var.existing_sql_server
    databases = local.sql_setup_databases
  }) : ""
}

# The grants, inside every deployment, once the apps' identities exist: an app that starts before them retries its first
# connection until they hold.
resource "azapi_resource" "setup_grants" {
  count = local.grants_here ? 1 : 0

  type      = "Microsoft.Resources/deploymentScripts@2023-08-01"
  name      = "osdu-delivery-estate-grants"
  parent_id = data.azurerm_resource_group.this.id
  location  = local.location
  tags      = var.tags

  identity {
    type         = "UserAssigned"
    identity_ids = [azurerm_user_assigned_identity.setup.id]
  }

  body = {
    kind = "AzurePowerShell"
    properties = merge(local.setup_script, local.setup_script_network, {
      arguments = "-Step Grants"
      environmentVariables = [{
        name = "SETUP_SPEC"
        value = jsonencode({
          vault     = local.key_vault_name
          generated = []
          sql = {
            server    = local.sql_server_host
            databases = [for d in local.sql_setup_databases : { name = d.name, users = d.users, statements = d.statements }]
          }
        })
      }]
    })
  }

  depends_on = [
    azurerm_mssql_database.catalog,
    azurerm_mssql_database.connection,
    azurerm_mssql_firewall_rule.allow_azure_services,
    azurerm_role_assignment.setup_script_storage,
    azurerm_private_endpoint.this,
    azurerm_private_dns_zone_virtual_network_link.this,
  ]
}

# ------------------------------------------------------------------------------------------------- partitions ---

# The OSDU partitions, as the control plane's configuration names them (Osdu:Partitions): it registers them when it starts,
# with the values their runs resolve. Each client secret is put in this estate's vault by hand and travels as a reference
# to it, which the control plane and the nodes resolve with their own identities when a run needs it.
locals {
  partition_secret_names = {
    for id, p in var.osdu_partitions : id => coalesce(p.client_secret_name, "osdu-${replace(lower(id), "/[^a-z0-9]/", "-")}-client-secret")
  }
  partition_properties = {
    for id, p in var.osdu_partitions : id => merge(
      {
        OSDU_URL           = p.url
        OSDU_TOKEN_URL     = p.token_url
        OSDU_SCOPE         = p.scope
        OSDU_CLIENT_ID     = p.client_id
        OSDU_CLIENT_SECRET = "$${keyvault:${local.key_vault_name}/${local.partition_secret_names[id]}}"
      },
      p.acl_owner == null ? {} : { OSDU_ACL_OWNER = p.acl_owner },
      p.acl_viewer == null ? {} : { OSDU_ACL_VIEWER = p.acl_viewer },
      p.legal_tag == null ? {} : { OSDU_LEGAL_TAG = p.legal_tag },
      p.properties,
    )
  }

  # The settings the control plane reads them from, one environment variable per value. One partition alone is the
  # default without saying so.
  partition_settings = merge(
    { for id, p in var.osdu_partitions : "Osdu__Partitions__${id}__Default" => "true" if p.default || length(var.osdu_partitions) == 1 },
    { for id, p in var.osdu_partitions : "Osdu__Partitions__${id}__Description" => trimspace(p.description) if p.description != null ? trimspace(p.description) != "" : false },
    merge([for id, properties in local.partition_properties : { for name, value in properties : "Osdu__Partitions__${id}__Properties__${name}" => value }]...),
  )
}

# Reads of OSDU with each person's own rights need a Microsoft sign-in to give the person a token, and a registration
# provisioned here that lists the platform's scope, which no variable's own check sees together.
resource "terraform_data" "osdu_user_rights" {
  lifecycle {
    precondition {
      condition     = !var.osdu_user_rights.enabled || var.provision_entra_app || (length(var.azure_ad_allowed_tenant_ids) > 0 && var.azure_ad_client_id != "")
      error_message = "osdu_user_rights.enabled reads OSDU with each person's own rights, which come from their Microsoft sign-in: turn provision_entra_app on, or name an external registration with azure_ad_allowed_tenant_ids and azure_ad_client_id."
    }

    precondition {
      condition     = !var.osdu_user_rights.enabled || !var.provision_entra_app || var.osdu_user_rights.delegated_permission
      error_message = "osdu_user_rights.enabled needs the registration this configuration provisions to list the platform's scope: turn osdu_user_rights.delegated_permission on (and give consent) first."
    }

    precondition {
      condition     = !var.osdu_user_rights.delegated_permission || var.provision_entra_app
      error_message = "osdu_user_rights.delegated_permission lists the scope on the registration this configuration provisions, and provision_entra_app is off: give the permission on your own registration instead."
    }
  }
}

# Each external trigger syncs one of the repositories the configuration names, which a variable's own check cannot see.
resource "terraform_data" "external_triggers" {
  lifecycle {
    precondition {
      condition     = alltrue([for t in values(var.external_triggers) : contains(keys(var.repositories), t.repository)])
      error_message = "An external trigger syncs one of repositories, named by its key. Not so: ${join(", ", [for name, t in var.external_triggers : name if !contains(keys(var.repositories), t.repository)])}."
    }
  }
}

# An app whose image variable is empty takes this repository's image at image_tag, which needs both.
resource "terraform_data" "images" {
  lifecycle {
    precondition {
      condition     = !local.images_from_tag || (var.image_tag != "" && local.acr_login_server != "")
      error_message = "An app's image is named neither by its own variable nor by image_tag in a registry: set image_tag (deploy.ps1 -Infrastructure passes the commit) and acr_name or acr_login_server, or name every app's image."
    }
  }
}

# ------------------------------------------------------------------------------------------------------ secrets ---

# The connection strings, which carry no credential under Entra authentication: derived from the server and the
# databases, so this configuration writes them. The catalog's is the module's too: the osdu schema lives in its database.
resource "azurerm_key_vault_secret" "catalog_db" {
  name         = local.catalog_connection_secret_name
  value        = local.catalog_connection
  key_vault_id = azurerm_key_vault.this.id

  lifecycle {
    precondition {
      condition     = local.sql_entra_auth || local.has_sql_password
      error_message = "sql_admin_password is required with sql_authentication = \"password\"; set it, or use the default Entra authentication, where each app signs in as its own managed identity."
    }
  }
}

resource "azurerm_key_vault_secret" "connection" {
  for_each = local.connection_strings

  name         = local.connection_secret_names[each.key]
  value        = each.value
  key_vault_id = azurerm_key_vault.this.id
}

moved {
  from = azurerm_key_vault_secret.data_db
  to   = azurerm_key_vault_secret.connection["OSDU_DATA_DB"]
}

# The secrets an earlier version of this configuration wrote from variables now live in the vault alone: generated by the
# setup step when missing, or put there by hand. Forgetting them here keeps them in the vault.
removed {
  from = azurerm_key_vault_secret.jwt_signing_key
  lifecycle {
    destroy = false
  }
}

removed {
  from = azurerm_key_vault_secret.admin_password
  lifecycle {
    destroy = false
  }
}

removed {
  from = azurerm_key_vault_secret.node_token
  lifecycle {
    destroy = false
  }
}

removed {
  from = azurerm_key_vault_secret.git_token
  lifecycle {
    destroy = false
  }
}

removed {
  from = azurerm_key_vault_secret.osdu_client_secret
  lifecycle {
    destroy = false
  }
}

removed {
  from = terraform_data.osdu_partitions
  lifecycle {
    destroy = false
  }
}

# ------------------------------------------------------------------------------------------------ landing storage ---

# The storage account the flows read their source files from, created here or adopted: the worker's identity may read
# and write it (a flow that moves a file it has read), the control plane's read it (a person's preview of a flow).
locals {
  landing_created     = var.landing_storage != null ? var.landing_storage.existing_account_id == null : false
  landing_account_id  = var.landing_storage == null ? "" : (local.landing_created ? azurerm_storage_account.landing[0].id : var.landing_storage.existing_account_id)
  landing_account     = var.landing_storage == null ? "" : (local.landing_created ? azurerm_storage_account.landing[0].name : element(split("/", var.landing_storage.existing_account_id), 8))
  landing_url         = var.landing_storage == null ? "" : "abfss://${var.landing_storage.container}@${local.landing_account}.dfs.core.windows.net"
  landing_settings    = var.landing_storage == null ? {} : { "Osdu__Properties__${var.landing_storage.reference_name}" = local.landing_url }
  landing_account_raw = "osdulanding${substr(local.suffix, 0, 13)}"
}

resource "azurerm_storage_account" "landing" {
  count = local.landing_created ? 1 : 0

  name                            = coalesce(var.landing_storage.account_name, local.landing_account_raw)
  resource_group_name             = data.azurerm_resource_group.this.name
  location                        = local.location
  account_tier                    = "Standard"
  account_replication_type        = "LRS"
  account_kind                    = "StorageV2"
  is_hns_enabled                  = true
  min_tls_version                 = "TLS1_2"
  shared_access_key_enabled       = false
  allow_nested_items_to_be_public = false
  default_to_oauth_authentication = true
  tags                            = var.tags

  # With private networking the account answers its blob and dfs private endpoints, and on its public address only the
  # deployer's addresses (a person uploading source files from outside the network).
  public_network_access_enabled = !local.private_on || length(var.private_networking.deployer_ip_ranges) > 0

  network_rules {
    default_action = local.private_on ? "Deny" : "Allow"
    bypass         = ["AzureServices"]
    ip_rules       = local.private_on ? var.private_networking.deployer_ip_ranges : []
  }

  # A file or a container deleted by a flow or a person is kept, and can be undeleted, for the retention. Blob
  # versioning would keep every overwritten version too, but Azure does not offer it on an account with a hierarchical
  # namespace, which this one needs for its dfs endpoint; soft delete is what such an account has.
  blob_properties {
    delete_retention_policy {
      days = var.landing_storage.soft_delete_retention_days
    }

    container_delete_retention_policy {
      days = var.landing_storage.soft_delete_retention_days
    }
  }
}

resource "azurerm_storage_container" "landing" {
  count = local.landing_created ? 1 : 0

  name                  = var.landing_storage.container
  storage_account_id    = azurerm_storage_account.landing[0].id
  container_access_type = "private"
}

resource "azurerm_role_assignment" "landing_worker" {
  count = var.landing_storage == null ? 0 : 1

  scope                = local.landing_account_id
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = module.worker.identity_principal_id
  principal_type       = "ServicePrincipal"
}

resource "azurerm_role_assignment" "landing_control_plane" {
  count = var.landing_storage == null ? 0 : 1

  scope                = local.landing_account_id
  role_definition_name = "Storage Blob Data Reader"
  principal_id         = module.control_plane.identity_principal_id
  principal_type       = "ServicePrincipal"
}

# ------------------------------------------------------------------------------------------------ diagnostic logs ---

# The resources this configuration creates send their audit logs to the estate's Log Analytics workspace, where no app
# identity has any right: who read, wrote or deleted a secret (the vault's AuditEvent), a landing file (the blob service's
# reads, writes and deletes, over its blob and dfs endpoints alike), what the AI Foundry account was asked (its audit and
# request logs), and every change to the databases (the SQL server's audit, below). An adopted landing account and an
# existing SQL server are their owners' to log.
locals {
  diagnostic_setting_name = "osdu-delivery-audit"

  # The SQL server's audit, for every database on it: sign-ins that succeeded and failed, every use of a table's
  # permission (SCHEMA_OBJECT_ACCESS_GROUP: each SELECT, INSERT, UPDATE, DELETE and EXECUTE, so every UPDATE or DELETE on
  # the ledger in the osdu schema, whichever identity runs it), every change to a schema object or the database's objects,
  # and every change to permissions, role membership, principals and ownership. Written by the server to the workspace,
  # out of reach of the apps' identities: a db_owner can neither read the audit nor turn it off, since server auditing is
  # set through Azure Resource Manager alone. This is the estate's control against tampering with the ledger; a DENY was
  # not an option, since the nodes update and delete ledger rows and hold ALTER on the schema.
  sql_audit_action_groups = [
    "SUCCESSFUL_DATABASE_AUTHENTICATION_GROUP",
    "FAILED_DATABASE_AUTHENTICATION_GROUP",
    "SCHEMA_OBJECT_ACCESS_GROUP",
    "SCHEMA_OBJECT_CHANGE_GROUP",
    "DATABASE_OBJECT_CHANGE_GROUP",
    "DATABASE_PERMISSION_CHANGE_GROUP",
    "DATABASE_OBJECT_PERMISSION_CHANGE_GROUP",
    "SCHEMA_OBJECT_PERMISSION_CHANGE_GROUP",
    "DATABASE_ROLE_MEMBER_CHANGE_GROUP",
    "DATABASE_PRINCIPAL_CHANGE_GROUP",
    "DATABASE_PRINCIPAL_IMPERSONATION_GROUP",
    "DATABASE_OBJECT_OWNERSHIP_CHANGE_GROUP",
    "SCHEMA_OBJECT_OWNERSHIP_CHANGE_GROUP",
  ]
}

resource "azurerm_monitor_diagnostic_setting" "key_vault" {
  name                       = local.diagnostic_setting_name
  target_resource_id         = azurerm_key_vault.this.id
  log_analytics_workspace_id = azurerm_log_analytics_workspace.this.id

  enabled_log {
    category = "AuditEvent"
  }
}

resource "azurerm_monitor_diagnostic_setting" "landing" {
  count = local.landing_created ? 1 : 0

  name                       = local.diagnostic_setting_name
  target_resource_id         = "${azurerm_storage_account.landing[0].id}/blobServices/default"
  log_analytics_workspace_id = azurerm_log_analytics_workspace.this.id

  dynamic "enabled_log" {
    for_each = ["StorageRead", "StorageWrite", "StorageDelete"]
    content {
      category = enabled_log.value
    }
  }
}

resource "azurerm_monitor_diagnostic_setting" "ai_foundry" {
  count = local.ai_foundry_enabled ? 1 : 0

  name                       = local.diagnostic_setting_name
  target_resource_id         = module.ai_foundry[0].account_id
  log_analytics_workspace_id = azurerm_log_analytics_workspace.this.id

  enabled_log {
    category_group = "allLogs"
  }
}

# Server auditing reaches Log Analytics through the master database's diagnostic setting, which must exist before the
# policy that turns the Azure Monitor target on.
resource "azurerm_monitor_diagnostic_setting" "sql_audit" {
  count = local.create_sql ? 1 : 0

  name                       = local.diagnostic_setting_name
  target_resource_id         = "${azurerm_mssql_server.this[0].id}/databases/master"
  log_analytics_workspace_id = azurerm_log_analytics_workspace.this.id

  enabled_log {
    category = "SQLSecurityAuditEvents"
  }
}

resource "azurerm_mssql_server_extended_auditing_policy" "this" {
  count = local.create_sql ? 1 : 0

  server_id                = azurerm_mssql_server.this[0].id
  enabled                  = true
  log_monitoring_enabled   = true
  audit_actions_and_groups = local.sql_audit_action_groups

  depends_on = [azurerm_monitor_diagnostic_setting.sql_audit]
}

# ------------------------------------------------------------------------------------------- private networking ---

# With private_networking on, the vault, the SQL server and the landing account created here, and the AI Foundry account,
# answer only on private endpoints in private_endpoint_subnet_id, each with its private DNS zone (given, or created here
# and linked to that subnet's network), and the setup steps run in deployment_script_subnet_id. What a variable's own
# check cannot see is checked here, before anything is written.
locals {
  private_on = var.private_networking.enabled

  private_endpoint_subnet_id = var.private_networking.private_endpoint_subnet_id
  private_network_id         = local.private_on ? regex("^(.+)/subnets/[^/]+$", local.private_endpoint_subnet_id)[0] : ""
  subnet_network_ids         = [for id in [var.infrastructure_subnet_id, local.private_endpoint_subnet_id, var.private_networking.deployment_script_subnet_id] : lower(regex("^(.*?)(/subnets/[^/]+)?$", id)[0])]

  # The zones of the services the estate reaches privately, by the sub-resource each private endpoint connects to.
  private_dns_zones = {
    sql        = ["privatelink.database.windows.net"]
    vault      = ["privatelink.vaultcore.azure.net"]
    blob       = ["privatelink.blob.core.windows.net"]
    dfs        = ["privatelink.dfs.core.windows.net"]
    ai_foundry = ["privatelink.cognitiveservices.azure.com", "privatelink.openai.azure.com", "privatelink.services.ai.azure.com"]
  }
  private_endpoints = local.private_on ? merge(
    { vault = { resource_id = azurerm_key_vault.this.id, subresource = "vault" } },
    local.create_sql ? { sql = { resource_id = azurerm_mssql_server.this[0].id, subresource = "sqlServer" } } : {},
    local.landing_created ? {
      blob = { resource_id = azurerm_storage_account.landing[0].id, subresource = "blob" }
      dfs  = { resource_id = azurerm_storage_account.landing[0].id, subresource = "dfs" }
    } : {},
  ) : {}
  ai_foundry_private        = local.private_on && local.ai_foundry_enabled
  private_dns_zones_needed  = toset(flatten(concat([for name in keys(local.private_endpoints) : local.private_dns_zones[name]], local.ai_foundry_private ? [local.private_dns_zones.ai_foundry] : [])))
  private_dns_zones_created = setsubtract(local.private_dns_zones_needed, keys(var.private_networking.private_dns_zone_ids))
  private_dns_zone_ids = merge(
    { for zone in local.private_dns_zones_created : zone => azurerm_private_dns_zone.this[zone].id },
    var.private_networking.private_dns_zone_ids,
  )

  # The apps may reach the private endpoints' addresses: the delivery engine refuses a private address it is not told
  # about, and the landing account resolves to one of them.
  private_endpoint_subnet = local.private_on ? data.azapi_resource.private_endpoint_subnet[0].output.properties : null
  private_endpoint_ranges = local.private_on ? compact(concat(
    try(length(local.private_endpoint_subnet.addressPrefixes) > 0 ? tolist(local.private_endpoint_subnet.addressPrefixes) : [], []),
    try(local.private_endpoint_subnet.addressPrefix != null ? [local.private_endpoint_subnet.addressPrefix] : [], []),
  )) : []
  app_private_networks = join(",", distinct(compact(concat([for range in split(",", var.private_networks) : trimspace(range)], local.private_endpoint_ranges))))
}

resource "terraform_data" "private_networking" {
  lifecycle {
    precondition {
      condition     = !local.private_on || (var.infrastructure_subnet_id != "" && local.private_endpoint_subnet_id != "" && var.private_networking.deployment_script_subnet_id != "")
      error_message = "private_networking.enabled runs the estate in your virtual network: set infrastructure_subnet_id (the Container Apps environment's subnet), private_networking.private_endpoint_subnet_id (the private endpoints') and private_networking.deployment_script_subnet_id (the setup steps')."
    }

    precondition {
      condition     = !local.private_on || length(distinct(local.subnet_network_ids)) == 1
      error_message = "infrastructure_subnet_id, private_networking.private_endpoint_subnet_id and private_networking.deployment_script_subnet_id are subnets of one virtual network, which the private DNS zones are linked to."
    }

    precondition {
      condition     = local.private_on || (local.private_endpoint_subnet_id == "" && var.private_networking.deployment_script_subnet_id == "" && length(var.private_networking.private_dns_zone_ids) == 0 && length(var.private_networking.deployer_ip_ranges) == 0)
      error_message = "private_networking names subnets, zones or deployer addresses, and private_networking.enabled is off: turn it on, or leave them out."
    }
  }
}

# The private endpoints' subnet, read for its address ranges, in whichever subscription its network is.
data "azapi_resource" "private_endpoint_subnet" {
  count = local.private_on ? 1 : 0

  type                   = "Microsoft.Network/virtualNetworks/subnets@2024-05-01"
  resource_id            = local.private_endpoint_subnet_id
  response_export_values = ["properties.addressPrefix", "properties.addressPrefixes"]
}

resource "azurerm_private_dns_zone" "this" {
  for_each = local.private_dns_zones_created

  name                = each.value
  resource_group_name = data.azurerm_resource_group.this.name
  tags                = var.tags
}

resource "azurerm_private_dns_zone_virtual_network_link" "this" {
  for_each = local.private_dns_zones_created

  name                  = "osdu-delivery"
  resource_group_name   = data.azurerm_resource_group.this.name
  private_dns_zone_name = azurerm_private_dns_zone.this[each.value].name
  virtual_network_id    = local.private_network_id
  registration_enabled  = false
  tags                  = var.tags
}

resource "azurerm_private_endpoint" "this" {
  for_each = local.private_endpoints

  name                = "osdu-delivery-${replace(each.key, "_", "-")}-pe"
  location            = local.location
  resource_group_name = data.azurerm_resource_group.this.name
  subnet_id           = local.private_endpoint_subnet_id
  tags                = var.tags

  private_service_connection {
    name                           = "osdu-delivery-${replace(each.key, "_", "-")}"
    private_connection_resource_id = each.value.resource_id
    subresource_names              = [each.value.subresource]
    is_manual_connection           = false
  }

  private_dns_zone_group {
    name                 = "default"
    private_dns_zone_ids = [for zone in local.private_dns_zones[each.key] : local.private_dns_zone_ids[zone]]
  }

  depends_on = [terraform_data.private_networking]
}

# The AI Foundry account's private endpoint, apart from the others: the account is created after the apps' identities,
# which the setup steps come before, so the setup steps cannot wait on it.
resource "azurerm_private_endpoint" "ai_foundry" {
  count = local.ai_foundry_private ? 1 : 0

  name                = "osdu-delivery-ai-foundry-pe"
  location            = local.location
  resource_group_name = data.azurerm_resource_group.this.name
  subnet_id           = local.private_endpoint_subnet_id
  tags                = var.tags

  private_service_connection {
    name                           = "osdu-delivery-ai-foundry"
    private_connection_resource_id = module.ai_foundry[0].account_id
    subresource_names              = ["account"]
    is_manual_connection           = false
  }

  private_dns_zone_group {
    name                 = "default"
    private_dns_zone_ids = [for zone in local.private_dns_zones.ai_foundry : local.private_dns_zone_ids[zone]]
  }

  depends_on = [terraform_data.private_networking]
}

# The setup steps' files, with private networking: a deployment script mounts its file share in its container instance
# with the account's key, the only way Azure Container Instances mounts one, so this account keeps shared keys on and
# admits nothing but the setup steps' subnet (and Azure's trusted services). It holds no data of the estate.
resource "azurerm_storage_account" "setup_scripts" {
  count = local.private_on ? 1 : 0

  name                            = "osduscripts${substr(local.suffix, 0, 13)}"
  resource_group_name             = data.azurerm_resource_group.this.name
  location                        = local.location
  account_tier                    = "Standard"
  account_replication_type        = "LRS"
  account_kind                    = "StorageV2"
  min_tls_version                 = "TLS1_2"
  allow_nested_items_to_be_public = false
  tags                            = var.tags

  network_rules {
    default_action             = "Deny"
    bypass                     = ["AzureServices"]
    virtual_network_subnet_ids = [var.private_networking.deployment_script_subnet_id]
  }

  depends_on = [terraform_data.private_networking]
}

resource "azurerm_role_assignment" "setup_script_storage" {
  count = local.private_on ? 1 : 0

  scope                = azurerm_storage_account.setup_scripts[0].id
  role_definition_name = "Storage File Data Privileged Contributor"
  principal_id         = azurerm_user_assigned_identity.setup.principal_id
  principal_type       = "ServicePrincipal"
}

# --------------------------------------------------------------------------------------------------------- apps ---

# The registry the images are pulled from, read once here: a module reading it would defer the read, and every id
# derived from it, whenever anything it depends on changes.
data "azurerm_container_registry" "this" {
  count = var.acr_name != "" ? 1 : 0

  name                = var.acr_name
  resource_group_name = data.azurerm_resource_group.this.name
}

locals {
  acr_id           = var.acr_name != "" ? data.azurerm_container_registry.this[0].id : ""
  acr_login_server = var.acr_name != "" ? data.azurerm_container_registry.this[0].login_server : var.acr_login_server

  # Each app's image: its own variable, or this repository's image of it at image_tag in the estate's registry.
  repository_images = {
    for app in ["control-plane", "worker", "gui", "mcp"] : app => "${local.acr_login_server}/osdu-delivery-${app}:${var.image_tag}"
  }
  control_plane_image = var.control_plane_image != "" ? var.control_plane_image : local.repository_images["control-plane"]
  worker_image        = var.worker_image != "" ? var.worker_image : local.repository_images["worker"]
  gui_image           = var.gui_image != "" ? var.gui_image : local.repository_images["gui"]
  mcp_image           = var.mcp_image != "" ? var.mcp_image : local.repository_images["mcp"]
  images_from_tag = (
    var.control_plane_image == "" || var.worker_image == "" || var.gui_image == "" ||
    (local.mcp_enabled && var.mcp_image == "")
  )

  # Each app's FQDN is <app>.<environment default domain>, so the cross-origin wiring (GUI -> API base URL, control
  # plane -> CORS origin, MCP server -> its own host) is computed up front instead of creating a cycle between apps.
  default_domain    = azurerm_container_app_environment.this.default_domain
  control_plane_url = "https://${var.control_plane_name}.${local.default_domain}"
  gui_url           = "https://${var.gui_name}.${local.default_domain}"
  mcp_fqdn          = "${var.mcp_name}.${local.default_domain}"

  # The registration's own tenant is always trusted when it is provisioned here; in external mode the full allow-list
  # comes from the caller. An empty client id leaves SSO off (local sign-in only).
  entra_sign_in_audience = length(var.azure_ad_additional_allowed_tenant_ids) == 0 ? "AzureADMyOrg" : "AzureADMultipleOrgs"
  effective_tenant_ids   = var.provision_entra_app ? concat([data.azurerm_client_config.current.tenant_id], var.azure_ad_additional_allowed_tenant_ids) : var.azure_ad_allowed_tenant_ids
  effective_entra_client = var.provision_entra_app ? module.entra_app[0].client_id : var.azure_ad_client_id

  # The values set for no partition every run of every kind resolves with (Osdu:Properties): the metadata database under
  # the name the flows read the osdu schema's views by, each SQL connection, the landing storage, and the further
  # properties. A connection is a vault reference a node resolves with its own identity.
  property_settings = merge(
    { "Osdu__Properties__SQLFLOW_CATALOG_DB" = local.vault_reference[local.catalog_connection_secret_name] },
    { for name, secret in local.connection_secret_names : "Osdu__Properties__${name}" => "$${keyvault:${local.key_vault_name}/${secret}}" },
    local.landing_settings,
    { for name, value in var.properties : "Osdu__Properties__${name}" => value },
  )

  # The estate's GitHub App (var.github_app) as the credential reference of a repository on its GitHub: a sync, and a
  # worker checking out the commit a run is pinned to, each mint a token for that repository alone, reading the App's key
  # from the vault with their own identity (sqlflow/docs/reference/guides/github-app.md).
  github_app_api_root = var.github_app == null ? null : (var.github_app.api_url == null ? "https://api.github.com" : trimsuffix(var.github_app.api_url, "/"))
  github_app_web_host = local.github_app_api_root == null ? null : trimprefix(lower(regex("^https://([^/]+)", local.github_app_api_root)[0]), "api.")
  github_app_reference = var.github_app == null ? null : join("", [
    "$${githubapp:app=", var.github_app.app_id,
    ";key=keyvault:", local.key_vault_name, "/", var.github_app.private_key_secret_name,
    var.github_app.api_url == null ? "" : ";api=${local.github_app_api_root}",
    "}",
  ])

  # Each repository's credential: its own token when it names one, else the App when the repository is on the App's
  # GitHub and leaves use_github_app on, else none (a public remote).
  repository_credential = { for name, r in var.repositories : name => (
    r.credential_secret_name != null ? "$${keyvault:${local.key_vault_name}/${r.credential_secret_name}}" : (
      local.github_app_reference == null ? null : (
        r.use_github_app && contains([local.github_app_web_host, "www.${local.github_app_web_host}"], lower(regex("^https://(?:[^@/]+@)?([^/:]+)", r.remote_url)[0]))
        ? local.github_app_reference
        : null
      )
    )
  ) }

  # The hosts besides github.com a git credential may be sent to (SQLFLOW_GIT_CREDENTIAL_HOSTS, on the control plane and the
  # worker alike): each repository's read with a credential, and the GitHub an App's api_url names, since the App's signed
  # token goes to its API. A credential goes nowhere else, and to github.com without the setting, so an estate whose
  # credentialed repositories are all there sets nothing.
  git_credential_hosts = join(",", sort(distinct([
    for host in concat(
      [for name, r in var.repositories : lower(regex("^https://(?:[^@/]+@)?([^/:]+)", r.remote_url)[0]) if local.repository_credential[name] != null],
      local.github_app_reference == null || try(var.github_app.api_url, null) == null ? [] : [local.github_app_web_host],
    ) : host if !contains(["github.com", "www.github.com"], host)
  ])))

  # The repositories the control plane syncs, written at its start and kept as configured.
  repository_settings = merge([for name, r in var.repositories : merge(
    {
      "ControlPlane__Bootstrap__Repositories__${name}__RemoteUrl"           = r.remote_url
      "ControlPlane__Bootstrap__Repositories__${name}__Branch"              = r.branch
      "ControlPlane__Bootstrap__Repositories__${name}__SyncIntervalSeconds" = tostring(r.sync_interval_seconds)
    },
    r.auto_sync == null ? {} : { "ControlPlane__Bootstrap__Repositories__${name}__AutoSync" = tostring(r.auto_sync) },
    local.repository_credential[name] == null ? {} : { "ControlPlane__Bootstrap__Repositories__${name}__CredentialReference" = local.repository_credential[name] },
    r.credential_username == null ? {} : { "ControlPlane__Bootstrap__Repositories__${name}__CredentialUsername" = r.credential_username },
    { for i, path in r.excluded_flow_paths : "ControlPlane__Bootstrap__Repositories__${name}__ExcludedFlowPaths__${i}" => path },
  )]...)

  # The external triggers the control plane trusts, written at its start, and the audience a GitHub job asks its token
  # for: the control plane's own address, so a token minted for another deployment is refused here.
  external_trigger_settings = merge(
    { "ControlPlane__ExternalTriggers__GitHub__Audience" = local.control_plane_url },
    [for name, t in var.external_triggers : merge(
      {
        "ControlPlane__Bootstrap__ExternalTriggers__${name}__RepoSource"   = t.repository
        "ControlPlane__Bootstrap__ExternalTriggers__${name}__AllSchedules" = tostring(t.all_schedules)
      },
      t.description == null ? tomap({}) : tomap({ "ControlPlane__Bootstrap__ExternalTriggers__${name}__Description" = t.description }),
      { for i, schedule in t.schedules : "ControlPlane__Bootstrap__ExternalTriggers__${name}__Schedules__${i}" => schedule },
      t.github == null ? tomap({ "ControlPlane__Bootstrap__ExternalTriggers__${name}__KeyReference" = "$${keyvault:${local.key_vault_name}/${t.key_secret_name}}" }) : merge(
        {
          "ControlPlane__Bootstrap__ExternalTriggers__${name}__GitHub__Repository" = t.github.repository
          "ControlPlane__Bootstrap__ExternalTriggers__${name}__GitHub__Ref"        = coalesce(t.github.ref, "refs/heads/${try(var.repositories[t.repository].branch, "main")}")
        },
        t.github.repository_id == null ? tomap({}) : tomap({ "ControlPlane__Bootstrap__ExternalTriggers__${name}__GitHub__RepositoryId" = t.github.repository_id }),
        t.github.workflow == null ? tomap({}) : tomap({ "ControlPlane__Bootstrap__ExternalTriggers__${name}__GitHub__Workflow" = t.github.workflow }),
        t.github.environment == null ? tomap({}) : tomap({ "ControlPlane__Bootstrap__ExternalTriggers__${name}__GitHub__Environment" = t.github.environment }),
      ),
    )]...
  )

  # The estate's environments, which the title bar names and opens: this deployment's, and every one in order with the
  # address of its GUI. The deployment's own also says which flows it takes, by their lifecycle.
  environment_settings = var.environments == null ? tomap({}) : merge(
    { "ControlPlane__Environments__Current" = var.environments.current },
    var.environments.lifecycle == null ? tomap({}) : tomap({ "ControlPlane__Environments__Lifecycle" = var.environments.lifecycle }),
    [for i, l in var.environments.links : merge(
      {
        "ControlPlane__Environments__Links__${i}__Name" = l.name
        "ControlPlane__Environments__Links__${i}__Url"  = l.url
      },
      l.description == null ? tomap({}) : tomap({ "ControlPlane__Environments__Links__${i}__Description" = l.description }),
    )]...
  )

  control_plane_settings = merge(
    local.partition_settings,
    local.property_settings,
    local.repository_settings,
    local.external_trigger_settings,
    local.environment_settings,
    # The node credential the workers present, which the control plane makes the admin's one node-scope token at start.
    { "ControlPlane__Bootstrap__NodeTokenReference" = local.vault_reference[local.node_token_secret_name] },
    local.git_credential_hosts == "" ? {} : { "SQLFLOW_GIT_CREDENTIAL_HOSTS" = local.git_credential_hosts },
    # Reads of OSDU with each person's own rights, when turned on (osdu_user_rights).
    var.osdu_user_rights.enabled ? { "Osdu__UserRights__Enabled" = "true" } : {},
  )

  # A node holds its identity and the catalog's connection alone, which it reads and writes the ledger in the osdu schema
  # through: everything its runs read is handed to each run.
  worker_secret_env = [
    { name = "SQLFLOW_CATALOG_DB", secret_name = local.catalog_connection_secret_name },
  ]

  # The vault secrets each app reads, so each identity is granted those and nothing else of the vault (Key Vault Secrets
  # User on each secret). Both read the catalog's connection, the node credential, every SQL connection, each partition's
  # client secret, the repositories' credentials and the GitHub App's key (a worker checks out the commit a run is pinned
  # to), and every secret of this vault a property names; only the control plane reads the JWT signing key, the initial
  # admin's password and the external triggers' keys. A secret the flows name directly is listed in flow_vault_secrets,
  # and ["*"] there grants the whole vault, as before.
  vault_reference_pattern = "^\\$\\{keyvault:([^/}]+)/([^/}]+)\\}$"
  property_vault_secrets = distinct(compact([
    for value in concat(values(var.properties), flatten([for p in values(var.osdu_partitions) : values(p.properties)])) :
    can(regex(local.vault_reference_pattern, trimspace(value))) ? (
      lower(regex(local.vault_reference_pattern, trimspace(value))[0]) == lower(local.key_vault_name) ? regex(local.vault_reference_pattern, trimspace(value))[1] : ""
    ) : ""
  ]))
  shared_vault_secrets = concat(
    [local.catalog_connection_secret_name, local.node_token_secret_name],
    values(local.connection_secret_names),
    values(local.partition_secret_names),
    [for r in values(var.repositories) : r.credential_secret_name if r.credential_secret_name != null],
    var.github_app == null ? [] : [var.github_app.private_key_secret_name],
    local.property_vault_secrets,
    var.flow_vault_secrets,
  )
  vault_wide_access = contains(var.flow_vault_secrets, "*")
  control_plane_vault_secrets = local.vault_wide_access ? null : sort(distinct(concat(
    local.shared_vault_secrets,
    [local.jwt_signing_key_secret_name, local.admin_password_secret_name],
    [for t in values(var.external_triggers) : t.key_secret_name if t.key_secret_name != null],
  )))
  worker_vault_secrets = local.vault_wide_access ? null : sort(distinct(local.shared_vault_secrets))
}

module "entra_app" {
  source = "./modules/entra-app"
  count  = var.provision_entra_app ? 1 : 0

  display_name            = var.entra_app_display_name
  unique_name             = var.entra_app_unique_name
  redirect_uri            = local.gui_url
  allowed_group_object_id = var.azure_ad_allowed_group_object_id
  role_group_object_ids   = var.azure_ad_role_group_object_ids
  sign_in_audience        = local.entra_sign_in_audience

  # The platform's delegated scope, for reads of OSDU with each person's own rights (osdu_user_rights).
  delegated_api = var.osdu_user_rights.delegated_permission ? {
    application_id      = var.osdu_user_rights.api_application_id
    scope_name          = var.osdu_user_rights.scope_name
    scope_id            = var.osdu_user_rights.scope_id
    grant_admin_consent = var.osdu_user_rights.grant_admin_consent
  } : null
}

module "control_plane" {
  source = "./modules/control-plane"

  name                         = var.control_plane_name
  resource_group_name          = data.azurerm_resource_group.this.name
  location                     = local.location
  container_app_environment_id = azurerm_container_app_environment.this.id
  image                        = local.control_plane_image
  key_vault_id                 = azurerm_key_vault.this.id
  key_vault_uri                = azurerm_key_vault.this.vault_uri

  catalog_connection_secret_name = local.catalog_connection_secret_name
  jwt_signing_key_secret_name    = local.jwt_signing_key_secret_name
  key_vault_secret_names         = local.control_plane_vault_secrets

  # Compute belongs to the worker app; the API replica does API + scheduler + sync work only.
  worker_enabled = false
  # The GUI is a separate origin on Container Apps (one ingress FQDN per app).
  cors_allowed_origins = [local.gui_url]

  bootstrap_admin_username             = var.admin_username
  bootstrap_admin_password_secret_name = local.admin_password_secret_name

  azure_ad_allowed_tenant_ids = local.effective_tenant_ids
  azure_ad_client_id          = local.effective_entra_client
  azure_ad_default_role       = var.azure_ad_default_role

  # The GUI chat assistant, on the estate's own Foundry account and MCP server (see chat_assistant_on).
  assistant_enabled                               = local.chat_assistant_on
  assistant_foundry_project_endpoint              = local.chat_assistant_on ? local.ai_foundry_endpoint : ""
  assistant_foundry_model_deployment_name         = local.chat_assistant_on ? var.ai_foundry_model_name : ""
  assistant_foundry_transcription_deployment_name = local.chat_assistant_on ? var.ai_foundry_transcription_model_name : ""
  assistant_mcp_server_url                        = local.chat_assistant_on ? module.mcp[0].mcp_url : ""
  ai_context_enabled                              = var.ai_context_enabled

  acr_id           = local.acr_id
  acr_login_server = local.acr_login_server
  min_replicas     = var.control_plane_min_replicas
  max_replicas     = var.control_plane_max_replicas
  private_networks = local.app_private_networks
  # The estate's configuration: partitions, the values every run resolves with, repositories, the node credential.
  settings = local.control_plane_settings
  tags     = var.tags

  # The app reads the generated secrets and the connections at creation, and migrates the catalog and the OSDU module at
  # startup, retrying until the grants hold.
  depends_on = [
    azapi_resource.setup_secrets,
    azurerm_key_vault_secret.catalog_db,
    azurerm_key_vault_secret.connection,
    azurerm_mssql_database.catalog,
    azurerm_mssql_database.connection,
    azurerm_mssql_firewall_rule.allow_azure_services,
  ]
}

module "worker" {
  source = "./modules/worker"

  name                         = var.worker_name
  resource_group_name          = data.azurerm_resource_group.this.name
  location                     = local.location
  container_app_environment_id = azurerm_container_app_environment.this.id
  image                        = local.worker_image
  key_vault_id                 = azurerm_key_vault.this.id
  key_vault_uri                = azurerm_key_vault.this.vault_uri
  pool                         = var.worker_pool
  control_plane_url            = local.control_plane_url
  node_token_secret_name       = local.node_token_secret_name
  key_vault_secret_names       = local.worker_vault_secrets
  private_networks             = local.app_private_networks
  git_credential_hosts         = local.git_credential_hosts
  secret_env                   = local.worker_secret_env
  acr_id                       = local.acr_id
  acr_login_server             = local.acr_login_server
  max_replicas                 = var.worker_max_replicas
  tags                         = var.tags

  depends_on = [
    azapi_resource.setup_secrets,
    azurerm_key_vault_secret.catalog_db,
    azurerm_mssql_database.catalog,
    azurerm_mssql_firewall_rule.allow_azure_services,
  ]
}

module "gui" {
  source = "./modules/gui"

  name                         = var.gui_name
  resource_group_name          = data.azurerm_resource_group.this.name
  location                     = local.location
  container_app_environment_id = azurerm_container_app_environment.this.id
  image                        = local.gui_image
  api_base_url                 = local.control_plane_url
  acr_id                       = local.acr_id
  acr_login_server             = local.acr_login_server
  tags                         = var.tags
}

# The MCP server over streamable HTTP: the chat assistant's tool source, and any other remote MCP client's that
# presents a SQLFlow bearer token. It answers only on its own host name.
module "mcp" {
  source = "./modules/mcp"
  count  = local.mcp_enabled ? 1 : 0

  name                         = var.mcp_name
  resource_group_name          = data.azurerm_resource_group.this.name
  location                     = local.location
  container_app_environment_id = azurerm_container_app_environment.this.id
  image                        = local.mcp_image
  control_plane_url            = local.control_plane_url
  gui_url                      = local.gui_url
  allowed_hosts                = local.mcp_fqdn
  acr_id                       = local.acr_id
  acr_login_server             = local.acr_login_server
  tags                         = var.tags
}

# Optional: an AI Foundry account + project beside the estate, called through Entra alone (its keys are off). The control
# plane's identity is granted caller access (Cognitive Services User), and the OpenAI-inference role (Responses API +
# audio transcription) when the chat assistant is on. The worker runs no AI feature, so its identity gets neither.
module "ai_foundry" {
  source = "./modules/ai-foundry"
  count  = local.ai_foundry_enabled ? 1 : 0

  name                        = var.ai_foundry_name
  resource_group_name         = data.azurerm_resource_group.this.name
  location                    = local.location
  project_name                = var.ai_foundry_project_name
  model_name                  = var.ai_foundry_model_name
  model_version               = var.ai_foundry_model_version
  model_capacity              = var.ai_foundry_model_capacity
  model_sku_name              = var.ai_foundry_model_sku_name
  transcription_model_name    = var.ai_foundry_transcription_model_name
  transcription_model_version = var.ai_foundry_transcription_model_version
  public_network_access       = !local.private_on
  user_principal_ids          = [module.control_plane.identity_principal_id]
  agent_principal_ids         = local.chat_assistant_on ? [module.control_plane.identity_principal_id] : []
  tags                        = var.tags
}
