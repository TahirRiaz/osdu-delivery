# The inputs of the estate, one for each parameter of osdu/deploy/bicep/main.bicep (snake_case here), plus the
# subscription and resource group Terraform needs to be told.

# ------------------------------------------------------------------------------------------------- where it goes ---

variable "subscription_id" {
  description = "Subscription to deploy into. Null reads ARM_SUBSCRIPTION_ID."
  type        = string
  default     = null
}

variable "resource_group_name" {
  description = "An existing resource group the whole estate is created in."
  type        = string
}

variable "location" {
  description = "Azure region. Null takes the resource group's."
  type        = string
  default     = null
}

variable "tags" {
  description = "Tags set on every resource this configuration creates."
  type        = map(string)
  default     = {}
}

# -------------------------------------------------------------------------------------------------------- images ---

variable "image_tag" {
  description = "The tag of this repository's images in the estate's registry: the commit they were built from, which deploy.ps1 passes (-Infrastructure). Each app's image is <registry>/osdu-delivery-<app>:<image_tag> unless its own image variable names one, as deploy.ps1 -Infrastructure names the digest it built for each app the plan creates. An image is set when its app is created; after that deploy.ps1 rolls the apps forward by digest and Terraform leaves the image they serve as it is."
  type        = string
  default     = ""
}

variable "control_plane_image" {
  description = "Container image reference for the control plane, by digest (myregistry.azurecr.io/osdu-delivery-control-plane@sha256:<digest>, as deploy.ps1 -Infrastructure passes it) or by tag. Empty: <registry>/osdu-delivery-control-plane:<image_tag>."
  type        = string
  default     = ""
}

variable "worker_image" {
  description = "Container image reference for the worker, by digest (myregistry.azurecr.io/osdu-delivery-worker@sha256:<digest>, as deploy.ps1 -Infrastructure passes it) or by tag. Empty: <registry>/osdu-delivery-worker:<image_tag>."
  type        = string
  default     = ""
}

variable "gui_image" {
  description = "Container image reference for the GUI, by digest (myregistry.azurecr.io/osdu-delivery-gui@sha256:<digest>, as deploy.ps1 -Infrastructure passes it) or by tag. Empty: <registry>/osdu-delivery-gui:<image_tag>."
  type        = string
  default     = ""
}

variable "mcp_enabled" {
  description = "Deploy the MCP server (built from osdu/deploy/docker/mcp.Dockerfile), and with an AI Foundry model, the chat assistant on it. Its image is <registry>/osdu-delivery-mcp:<image_tag> unless mcp_image names one."
  type        = bool
  default     = false
}

variable "mcp_image" {
  description = "Container image for the MCP server in HTTP mode, by digest (myregistry.azurecr.io/osdu-delivery-mcp@sha256:<digest>, as deploy.ps1 -Infrastructure passes it) or by tag. Naming one deploys the MCP server whatever mcp_enabled says; empty with mcp_enabled off skips it, and with it the chat assistant."
  type        = string
  default     = ""
}

variable "acr_name" {
  description = "Name of a container registry in THIS resource group holding the images: each app identity is granted AcrPull on it. Empty for a public registry, or one you authorize yourself via acr_login_server."
  type        = string
  default     = ""
}

variable "acr_login_server" {
  description = "Login server of a registry outside this resource group (grant AcrPull to the app identities yourself). Ignored when acr_name is set."
  type        = string
  default     = ""
}

# ------------------------------------------------------------------------------------------------------- network ---

variable "existing_sql_server" {
  description = "Address of an existing SQL Server or Azure SQL Managed Instance whose databases the estate uses, instead of creating a server here: host or host,port (a Managed Instance's private FQDN <mi>.<dns-zone>.database.windows.net, its public endpoint <mi>.public.<dns-zone>.database.windows.net,3342, or any reachable SQL Server). Set, nothing SQL is created: no server, firewall rule or database. The databases named by catalog_database_name and each of sql_connections must already exist there, the network path is yours to provide (for a VNet-only Managed Instance, set infrastructure_subnet_id so the apps reach its VNet), and an Entra administrator of the server runs the sql_setup_script output to grant the apps their access. Only their connection secrets are written here. Empty creates an Azure SQL logical server and the databases."
  type        = string
  default     = ""
}

variable "infrastructure_subnet_id" {
  description = "Resource id of a VNet subnet to integrate the Container Apps environment into: a workload-profiles environment needs a subnet of at least /27 delegated to Microsoft.App/environments. Empty deploys the environment without VNet integration. Required by private_networking; setting or changing it on an existing estate replaces the environment, and with it every app's address."
  type        = string
  default     = ""
}

variable "private_networking" {
  description = <<-EOT
    Private networking, off by default. On, the estate's data services are reached only over private endpoints in your virtual network, and their public access is off: the SQL server created here (and its AllowAllWindowsAzureIps rule is not made), the vault, a landing account created here (blob and dfs) and the AI Foundry account. The Container Apps environment runs in infrastructure_subnet_id, which must be set, and each app's SQLFLOW_DELIVERY_PRIVATE_NETWORKS takes the private endpoints' subnet. The apps' own ingress stays public: people reach the GUI, and AI Foundry the MCP server. Turning it on for an existing estate replaces the Container Apps environment, and with it every app's address.
      enabled                      turns it on.
      private_endpoint_subnet_id   the subnet the private endpoints are placed in, in the same virtual network as infrastructure_subnet_id.
      deployment_script_subnet_id  the subnet the setup steps run in (osdu/deploy/setup/Setup-Estate.ps1, as deployment scripts in container instances), in the same virtual network: delegated to Microsoft.ContainerInstance/containerGroups, with the Microsoft.Storage service endpoint, and outbound access to Microsoft Entra ID and Azure Resource Manager. Their files live in a storage account created here that only this subnet reaches.
      private_dns_zone_ids         existing private DNS zones by zone name (privatelink.database.windows.net, privatelink.vaultcore.azure.net, privatelink.blob.core.windows.net, privatelink.dfs.core.windows.net, privatelink.cognitiveservices.azure.com, privatelink.openai.azure.com, privatelink.services.ai.azure.com), for a network whose zones live in a hub; a zone not named is created here and linked to the virtual network.
      deployer_ip_ranges           public addresses (an address, or a range up to /30) the vault and the landing account still admit: the machine Terraform runs on, which writes the connection strings to the vault and deploy.ps1 reads the admin's password from, when it is not inside the network. Empty: deploy from a runner inside the network.
  EOT
  type = object({
    enabled                     = optional(bool, false)
    private_endpoint_subnet_id  = optional(string, "")
    deployment_script_subnet_id = optional(string, "")
    private_dns_zone_ids        = optional(map(string), {})
    deployer_ip_ranges          = optional(list(string), [])
  })
  default  = {}
  nullable = false

  validation {
    condition     = alltrue([for id in [var.private_networking.private_endpoint_subnet_id, var.private_networking.deployment_script_subnet_id] : id == "" || can(regex("^/subscriptions/[^/]+/resourceGroups/[^/]+/providers/Microsoft.Network/virtualNetworks/[^/]+/subnets/[^/]+$", id))])
    error_message = "private_networking.private_endpoint_subnet_id and deployment_script_subnet_id are subnets' resource ids: /subscriptions/<id>/resourceGroups/<group>/providers/Microsoft.Network/virtualNetworks/<network>/subnets/<subnet>."
  }

  validation {
    condition = alltrue([for name, id in var.private_networking.private_dns_zone_ids : contains([
      "privatelink.database.windows.net", "privatelink.vaultcore.azure.net", "privatelink.blob.core.windows.net",
      "privatelink.dfs.core.windows.net", "privatelink.cognitiveservices.azure.com", "privatelink.openai.azure.com",
      "privatelink.services.ai.azure.com",
    ], name) && can(regex("(?i)^/subscriptions/[^/]+/resourceGroups/[^/]+/providers/Microsoft.Network/privateDnsZones/[^/]+$", id)) && endswith(lower(id), "/${name}")])
    error_message = "private_networking.private_dns_zone_ids names each zone by its name (one of the privatelink zones the estate uses) and gives the resource id of the private DNS zone of that name."
  }

  validation {
    condition     = alltrue([for range in var.private_networking.deployer_ip_ranges : can(regex("^([0-9]{1,3}\\.){3}[0-9]{1,3}(/([0-9]|[12][0-9]|30))?$", range))])
    error_message = "private_networking.deployer_ip_ranges lists IPv4 addresses, or ranges up to /30 (the storage account takes no /31 or /32)."
  }
}

variable "private_networks" {
  description = "The private ranges (CIDR, comma separated) the apps may reach: with infrastructure_subnet_id set, the VNet ranges an OSDU, a storage account or a proxy behind a private endpoint resolves to. Empty reaches public addresses only."
  type        = string
  default     = ""
}

# ------------------------------------------------------------------------------------------------------- secrets ---

variable "sql_authentication" {
  description = "How the apps sign in to SQL. entra (the default): each app as its own managed identity (Authentication=Active Directory Default), so no connection carries a credential; a server created here gets Entra-only authentication, administered by the estate's setup identity, which creates the apps' database users inside every deployment (osdu/deploy/setup/Setup-Estate.ps1). With existing_sql_server, an Entra administrator of that server runs the sql_setup_script output instead. password: the SQL login below, its password in each connection string in the vault."
  type        = string
  default     = "entra"

  validation {
    condition     = contains(["entra", "password"], var.sql_authentication)
    error_message = "sql_authentication must be entra or password."
  }
}

variable "sql_admins" {
  description = "Entra authentication, server created here: the people (or groups) given db_owner in every database of the estate, inside every deployment: name as Entra shows it (a user's sign-in name, a group's display name), object_id, and type user or group. The server's own administrator is the estate's setup identity, so a deployment needs no person's rights to grant the apps their access."
  type = list(object({
    name      = string
    object_id = string
    type      = optional(string, "user")
  }))
  default = []

  validation {
    condition     = alltrue([for a in var.sql_admins : contains(["user", "group"], a.type) && can(regex("^[0-9a-fA-F-]{36}$", a.object_id))])
    error_message = "Each of sql_admins has type user or group and an object_id that is a GUID."
  }
}

variable "sql_admin_login" {
  description = "Password authentication only: the SQL login the apps sign in with, the admin of the server created here, or a login on the existing server or Managed Instance."
  type        = string
  default     = "osdudeliveryadmin"
}

variable "sql_admin_password" {
  description = "Password authentication only: the password of sql_admin_login (Azure SQL enforces complexity). Single quotes and semicolons are handled; the value is quoted into the connection strings."
  type        = string
  sensitive   = true
  default     = null
}

variable "admin_username" {
  description = "Username of the initial admin user bootstrap provisioning creates on first start. Its password is generated into the vault by the deployment (osdu-delivery-admin-password) the first time, and read from there."
  type        = string
  default     = "admin"
}

# ------------------------------------------------------------------------------------------------------- sign-in ---

variable "provision_entra_app" {
  description = "Create and own the Entra app registration users sign in with (an app role and assignment required, so only assigned members can sign in). On enables \"Sign in with Microsoft\" and ignores azure_ad_allowed_tenant_ids/azure_ad_client_id; the deploying identity then needs directory write (Application Administrator or Application.ReadWrite.All), and assigning a group needs Entra ID P1. Off for local-only sign-in, or to point at an externally managed registration."
  type        = bool
  default     = true
}

variable "azure_ad_allowed_group_object_id" {
  description = "Object id of the Entra security group whose members may sign in with the SqlFlow.User role when provision_entra_app is on: the role the control plane gives them is azure_ad_default_role. Name groups for the product roles in azure_ad_role_group_object_ids. With neither, assignment is still required, so no one signs in until a group or users are assigned in the enterprise application."
  type        = string
  default     = ""
}

variable "azure_ad_role_group_object_ids" {
  description = "Provisioned app mode only: the Entra security groups (object ids) assigned each product role on the registration, by role: viewer (SqlFlow.Viewer: reads everything, changes nothing), operator (SqlFlow.Operator: also runs, delivers, releases, reverses and removes records, and authors pipelines) and admin (SqlFlow.Admin: also users, roles, configuration and partitions). A member signs in with the role of each group they are in in the token's roles claim, and the control plane takes their role from it. azure_ad_allowed_group_object_id stays beside it: its members sign in with azure_ad_default_role. Groups in this deployment's own tenant only; assigning a group needs Entra ID P1."
  type = object({
    viewer   = optional(list(string), [])
    operator = optional(list(string), [])
    admin    = optional(list(string), [])
  })
  default  = {}
  nullable = false

  validation {
    condition     = alltrue([for id in concat(var.azure_ad_role_group_object_ids.viewer, var.azure_ad_role_group_object_ids.operator, var.azure_ad_role_group_object_ids.admin) : can(regex("^[0-9a-fA-F]{8}-([0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}$", id))])
    error_message = "Each group in azure_ad_role_group_object_ids is named by its object id, a GUID."
  }
}

variable "entra_app_display_name" {
  description = "Display name of the app registration created when provision_entra_app is on."
  type        = string
  default     = "OSDU Delivery"
}

variable "entra_app_unique_name" {
  description = "Stable name the registration's app role id is derived from, so a role stays the same across applies. Lowercase, no spaces."
  type        = string
  default     = "osdu-delivery"
}

variable "azure_ad_additional_allowed_tenant_ids" {
  description = "Provisioned app mode only: further Entra tenant ids, beyond this deployment's own (always trusted), whose users may also sign in. A non-empty list makes the registration multi-tenant; each named tenant's admin must still consent and assign the app's roles to their own users."
  type        = list(string)
  default     = []
}

variable "azure_ad_allowed_tenant_ids" {
  description = "External app mode only (provision_entra_app off): tenant ids allowed for single sign-on against a registration you manage yourself. Set with azure_ad_client_id; empty for local sign-in only."
  type        = list(string)
  default     = []
}

variable "azure_ad_client_id" {
  description = "External app mode only (provision_entra_app off): client id of the SPA app registration users sign in with."
  type        = string
  default     = ""
}

variable "azure_ad_default_role" {
  description = "Role a first-time SSO user is provisioned with (least privilege by default; an admin raises it afterwards in the GUI)."
  type        = string
  default     = "viewer"
}

variable "osdu_user_rights" {
  description = <<-EOT
    Reads of OSDU with each person's own rights (Osdu:UserRights, osdu/docs/reference/concepts/user-rights.md): what a person reads of OSDU in the GUI (the explorer, its builders' previews, a record page's view of the record in OSDU) is read with a token Microsoft Entra gives the GUI for them, so they see what their own ADME entitlements let them see. Writes, operator actions, runs and schedules keep each partition's client. Off by default; nothing here changes while it is.
      enabled              turns the reads with each person's own rights on, in the control plane (Osdu__UserRights__Enabled). It needs Microsoft sign-in, the permission below on the registration people sign in with, consent to it, and each person a member of the partition's entitlement groups.
      delegated_permission lists the platform's delegated scope on the registration this configuration provisions (provision_entra_app), so Entra can issue the token. It can be applied, and consented to, before enabled is turned on. An externally managed registration is given the permission by whoever manages it.
      api_application_id   the platform's resource application. The default is Microsoft's Azure Data Manager for Energy application, which owns https://energy.azure.com, the scope partitions name as https://energy.azure.com/.default.
      scope_name           its delegated scope: access_as_user on ADME's.
      scope_id             the scope's id; empty reads it from the application's service principal in this tenant, which needs the deploying identity to read service principals (Application.Read.All).
      grant_admin_consent  grants the tenant-wide consent in this deployment, which needs DelegatedPermissionGrant.ReadWrite.All; off leaves it to an administrator (the osdu_user_rights_consent_reminder output says how).
  EOT
  type = object({
    enabled              = optional(bool, false)
    delegated_permission = optional(bool, false)
    api_application_id   = optional(string, "bd0c9d90-89ad-4bb3-97bc-d787b9f69cdc")
    scope_name           = optional(string, "access_as_user")
    scope_id             = optional(string, "")
    grant_admin_consent  = optional(bool, false)
  })
  default  = {}
  nullable = false

  validation {
    condition     = !var.osdu_user_rights.grant_admin_consent || var.osdu_user_rights.delegated_permission
    error_message = "osdu_user_rights.grant_admin_consent consents to the permission delegated_permission lists, so it needs delegated_permission on."
  }
}

# ------------------------------------------------------------------------------------------- flows and the fleet ---

variable "osdu_partitions" {
  description = "The OSDU partitions this deployment delivers to, by data-partition-id: at least one, since OSDU Delivery works against a partition and the control plane is not ready without one, and with several, exactly one marked default (the one a run that names none runs in). Each gives the values its runs resolve their flows' $${env:...} references with: the platform (url as OSDU_URL, token_url as OSDU_TOKEN_URL, scope as OSDU_SCOPE), client_id as OSDU_CLIENT_ID, optionally acl_owner, acl_viewer and legal_tag (OSDU_ACL_OWNER, OSDU_ACL_VIEWER, OSDU_LEGAL_TAG), and any further name a flow spells under properties. The client secret is never given here: it is a secret put in this estate's vault by hand, named by client_secret_name (osdu-<partition>-client-secret when left out), and the partition reads it as OSDU_CLIENT_SECRET = $${keyvault:<vault>/<secret>}. The control plane registers them when it starts (Osdu:Partitions), reports a client secret it cannot read yet as a failed start-up step, and only this configuration changes them."
  type = map(object({
    default            = optional(bool, false)
    description        = optional(string)
    url                = string
    token_url          = string
    scope              = string
    client_id          = string
    client_secret_name = optional(string)
    acl_owner          = optional(string)
    acl_viewer         = optional(string)
    legal_tag          = optional(string)
    properties         = optional(map(string), {})
  }))

  validation {
    condition     = length(var.osdu_partitions) > 0
    error_message = "Name at least one OSDU partition: OSDU Delivery works against a partition, and the control plane is not ready without one."
  }

  validation {
    condition     = alltrue([for id in keys(var.osdu_partitions) : can(regex("^[A-Za-z0-9_.-]{1,200}$", id))])
    error_message = "A partition is named by its data-partition-id: letters, digits, underscore, hyphen and dot, at most 200 characters."
  }

  validation {
    condition     = length(var.osdu_partitions) <= 1 || length([for p in values(var.osdu_partitions) : p if p.default]) == 1
    error_message = "With several partitions, mark exactly one default = true: the partition a run that names none runs in."
  }

  validation {
    condition     = alltrue(flatten([for p in values(var.osdu_partitions) : [for name in keys(p.properties) : can(regex("^[A-Za-z_][A-Za-z0-9_]{0,63}$", name))]]))
    error_message = "A property is named as a flow spells it in $${env:NAME}: a letter or underscore, then letters, digits and underscores, at most 64 characters."
  }

  validation {
    condition = alltrue(flatten([for p in values(var.osdu_partitions) : [
      for name, value in p.properties : !can(regex("(?i)(SECRET|PASSWORD|TOKEN)$|API_?KEY", name)) || can(regex("^\\$\\{(env|keyvault):[^}]+\\}$", trimspace(value)))
    ]]))
    error_message = "A property whose name says it is a secret (ending in SECRET, PASSWORD or TOKEN, or naming an API key) takes a $${keyvault:<vault>/<secret>} reference, never the secret itself."
  }
}

variable "flow_vault_secrets" {
  description = "Further secrets of the estate's vault the flows name directly (a $${keyvault:<vault>/<secret>} reference in a flow, mapping or cache document, or in a property set with sqlflow config), which the control plane and the worker are each granted on its own. Every other secret either app reads is one this configuration names (the connections, each partition's client secret, the repositories' credentials, the GitHub App's key, a reference in properties), and each app is granted those it reads and nothing else of the vault: a worker never reads the JWT signing key or the initial admin's password. [\"*\"] grants both apps the whole vault instead, as before, for an estate whose flows name secrets nobody lists."
  type        = list(string)
  default     = []
  nullable    = false

  validation {
    condition     = contains(var.flow_vault_secrets, "*") ? length(var.flow_vault_secrets) == 1 : alltrue([for name in var.flow_vault_secrets : can(regex("^[0-9A-Za-z-]{1,127}$", name))])
    error_message = "flow_vault_secrets lists Key Vault secret names (letters, digits and hyphens, at most 127 characters), or is [\"*\"] alone for the whole vault."
  }
}

variable "properties" {
  description = "Further values set for no partition (Osdu:Properties:<NAME>), by the name a flow spells in $${env:NAME}: what every run of every kind resolves with, beside the SQL connections and the landing storage this configuration sets itself. A value is a setting or a $${keyvault:<vault>/<secret>} reference to a secret put in the vault by hand, never the secret itself."
  type        = map(string)
  default     = {}

  validation {
    condition     = alltrue([for name in keys(var.properties) : can(regex("^[A-Za-z_][A-Za-z0-9_]{0,63}$", name))])
    error_message = "A property is named as a flow spells it in $${env:NAME}: a letter or underscore, then letters, digits and underscores, at most 64 characters."
  }

  validation {
    condition = alltrue([
      for name, value in var.properties : !can(regex("(?i)(SECRET|PASSWORD|TOKEN)$|API_?KEY", name)) || can(regex("^\\$\\{(env|keyvault):[^}]+\\}$", trimspace(value)))
    ])
    error_message = "A property whose name says it is a secret (ending in SECRET, PASSWORD or TOKEN, or naming an API key) takes a $${keyvault:<vault>/<secret>} reference, never the secret itself."
  }
}

variable "sql_connections" {
  description = "The SQL databases the estate's flows read and write, by the name a flow spells in $${env:NAME} (OSDU_DATA_DB, OsduData by default, where the pre-ingestion flows land the files, the ingestion flows load the keyed tables and the delivery flows read them). Each is either a database on the estate's server (database: created here unless create is false; access write lets the worker create, load and read its tables, read lets it read them; the control plane always reads), its connection string built here with no credential (each app signs in as its own identity), its users granted inside the deployment; or a database elsewhere (secret_name: a vault secret put there by hand holding the whole connection string, its access yours to grant). Every run is given each as $${keyvault:<vault>/<secret>}, which a node resolves with its own identity."
  type = map(object({
    database    = optional(string)
    create      = optional(bool, true)
    access      = optional(string, "write")
    secret_name = optional(string)
  }))
  # The data database the shipped flows read as OSDU_DATA_DB, which every estate has had: an estate applied without
  # naming its connections (or naming them null) keeps it.
  nullable = false
  default = {
    OSDU_DATA_DB = { database = "OsduData" }
  }

  validation {
    condition     = alltrue([for name in keys(var.sql_connections) : can(regex("^[A-Za-z_][A-Za-z0-9_]{0,63}$", name))])
    error_message = "A connection is named as a flow spells it in $${env:NAME}: a letter or underscore, then letters, digits and underscores, at most 64 characters."
  }

  validation {
    condition     = alltrue([for name in keys(var.sql_connections) : upper(name) != "SQLFLOW_CATALOG_DB"])
    error_message = "SQLFLOW_CATALOG_DB is the estate's own database, set by this configuration; name the connection otherwise."
  }

  validation {
    condition     = alltrue([for c in values(var.sql_connections) : (c.database != null) != (c.secret_name != null)])
    error_message = "Each SQL connection names exactly one of database (on the estate's server) and secret_name (a vault secret holding the connection string of a database elsewhere)."
  }

  validation {
    condition     = alltrue([for c in values(var.sql_connections) : contains(["read", "write"], c.access)])
    error_message = "A SQL connection's access is read or write."
  }
}

variable "sql_connection_sku" {
  description = "SKU of each database sql_connections creates (ignored when existing_sql_server is set). They carry the record data, so they are sized apart from the metadata."
  type        = string
  default     = "S1"
}

variable "repositories" {
  description = "The flow repositories the control plane syncs, by name (ControlPlane:Bootstrap:Repositories): remote_url, branch, how often to sync, whether it syncs on its own (auto_sync: unset leaves it to an administrator on the External triggers page, false syncs it only when a trigger or a person asks, holding its commit until then, so a merge reaches this environment only when its own trigger reports it), and for a private remote either the estate's GitHub App (github_app, used for every repository on its GitHub unless use_github_app is false) or the vault secret holding the repository's own token (credential_secret_name, put there by hand: a GitHub fine-grained token with read access to the repository's contents, which wins over the App) with its username where the host needs one. The control plane registers them at start and keeps them as configured; nobody registers them by hand."
  type = map(object({
    remote_url             = string
    branch                 = optional(string, "main")
    sync_interval_seconds  = optional(number, 300)
    auto_sync              = optional(bool)
    credential_secret_name = optional(string)
    credential_username    = optional(string)
    use_github_app         = optional(bool, true)
    excluded_flow_paths    = optional(list(string), [])
  }))
  default = {}

  validation {
    condition     = alltrue([for name in keys(var.repositories) : can(regex("^[A-Za-z0-9][A-Za-z0-9_.-]{0,99}$", name))])
    error_message = "A repository is named with letters, digits, underscore, hyphen and dot, starting with a letter or digit, at most 100 characters."
  }

  validation {
    condition     = alltrue([for r in values(var.repositories) : can(regex("^https://", r.remote_url)) && r.sync_interval_seconds >= 30])
    error_message = "A repository's remote_url is an https:// URL, and it syncs at most every 30 seconds."
  }
}

variable "github_app" {
  description = "The GitHub App the estate's GitHub repositories are read with, in place of a token per repository (sqlflow/docs/reference/guides/github-app.md): its client ID or App ID (app_id), the vault secret holding its private key (private_key_secret_name: the .pem GitHub generated, put there by hand), and for GitHub Enterprise Server or GHE.com its API root (api_url). A repository on the App's GitHub that names no credential_secret_name and leaves use_github_app on is read with a short-lived token the App mints for that repository alone, by the control plane and by each worker with its own identity; no token is stored anywhere. Null reads each repository with its own token, or with none."
  type = object({
    app_id                  = string
    private_key_secret_name = string
    api_url                 = optional(string)
  })
  default = null

  validation {
    condition     = var.github_app == null ? true : can(regex("^[A-Za-z0-9][A-Za-z0-9._-]{0,99}$", var.github_app.app_id))
    error_message = "github_app.app_id is the App's client ID (like Iv23liAbCdEf) or its numeric App ID."
  }

  validation {
    condition     = var.github_app == null ? true : can(regex("^[0-9A-Za-z-]{1,127}$", var.github_app.private_key_secret_name))
    error_message = "github_app.private_key_secret_name is a Key Vault secret name: letters, digits and hyphens, at most 127 characters."
  }

  validation {
    condition     = var.github_app == null ? true : (var.github_app.api_url == null ? true : can(regex("^https://[^/?#@]+(/[^?#]*)?$", var.github_app.api_url)))
    error_message = "github_app.api_url is the https:// API root of GitHub Enterprise Server (https://<host>/api/v3) or GHE.com (https://api.<name>.ghe.com), with no user, query or fragment."
  }
}

variable "external_triggers" {
  description = "The external triggers the control plane trusts, by name (ControlPlane:Bootstrap:ExternalTriggers, sqlflow/docs/reference/concepts/external-triggers.md): each syncs one of repositories (repository, by its key) and may fire the schedules it names (schedules, or every schedule with all_schedules), for a GitHub Actions workflow after a merge (github: repository as owner/name, workflow, ref, environment, repository_id), which proves who it is with the token GitHub mints for its job so nothing secret is stored, or for a system holding a key (key_secret_name: the vault secret a person puts the key in, sqlft_ and at least 32 random letters, digits, - or _). The control plane writes them at start and disables one this configuration no longer names; a workflow asks GitHub's token for the control plane's address (the control_plane_base_url output) as its audience. Triggers an administrator creates on the External triggers page stay beside them."
  type = map(object({
    repository    = string
    description   = optional(string)
    schedules     = optional(list(string), [])
    all_schedules = optional(bool, false)
    github = optional(object({
      repository    = string
      repository_id = optional(string)
      ref           = optional(string)
      workflow      = optional(string)
      environment   = optional(string)
    }))
    key_secret_name = optional(string)
  }))
  default = {}

  validation {
    condition     = alltrue([for name in keys(var.external_triggers) : can(regex("^[A-Za-z0-9][A-Za-z0-9_.-]{0,99}$", name))])
    error_message = "An external trigger is named with letters, digits, underscore, hyphen and dot, starting with a letter or digit, at most 100 characters."
  }

  validation {
    condition     = alltrue([for t in values(var.external_triggers) : (t.github == null) != (t.key_secret_name == null)])
    error_message = "An external trigger names exactly one of github (the workflow it trusts) and key_secret_name (the vault secret holding its key)."
  }

  validation {
    condition     = alltrue([for t in values(var.external_triggers) : t.key_secret_name == null ? true : can(regex("^[0-9A-Za-z-]{1,127}$", t.key_secret_name))])
    error_message = "An external trigger's key_secret_name is a Key Vault secret name: letters, digits and hyphens, at most 127 characters."
  }
}

variable "environments" {
  description = "The environments of the estate this deployment is one of (dev, test and prod, each a deployment of its own), which the GUI's title bar names and opens (ControlPlane:Environments, sqlflow/docs/reference/concepts/environments.md): current names this deployment's, and links lists every environment, this one among them, in the order the title bar's menu shows them, each with the address of its GUI and an optional one-line description. Every environment's variables can carry the same links, differing only in current. The environment takes the flows that have reached its lifecycle (their lifecycle: development, test or production), which current says when it is dev, test or prod, and lifecycle says for any other name. Null (the default) names no environment: the title bar shows none, and every flow is taken."
  type = object({
    current   = string
    lifecycle = optional(string)
    links = optional(list(object({
      name        = string
      url         = string
      description = optional(string)
    })), [])
  })
  default = null

  validation {
    condition     = var.environments == null ? true : alltrue([for name in concat([var.environments.current], [for l in var.environments.links : l.name]) : can(regex("^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$", name))])
    error_message = "An environment is named with letters, digits, underscore, hyphen and dot, starting with a letter or digit, at most 64 characters."
  }

  validation {
    condition     = try(var.environments.lifecycle, null) == null ? true : contains(["development", "dev", "test", "production", "prod"], lower(var.environments.lifecycle))
    error_message = "environments.lifecycle is the lifecycle a flow has to have reached for this environment to take it: development (or dev), test, production (or prod)."
  }

  validation {
    condition     = var.environments == null ? true : length(distinct([for l in var.environments.links : lower(l.name)])) == length(var.environments.links) && length(var.environments.links) <= 20
    error_message = "environments.links lists each environment once (ignoring case), and at most 20."
  }

  validation {
    condition     = var.environments == null ? true : length(var.environments.links) == 0 || contains([for l in var.environments.links : lower(l.name)], lower(var.environments.current))
    error_message = "environments.current names this deployment's environment, one of those environments.links lists."
  }

  validation {
    condition     = var.environments == null ? true : alltrue([for l in var.environments.links : length(l.url) <= 2000 && can(regex("^https?://[^\\s/?#@]+(/[^\\s?#]*)?$", l.url))])
    error_message = "An environment's url is the http or https address of its GUI, at most 2000 characters, with no user name, password, query or fragment."
  }

  validation {
    condition     = var.environments == null ? true : alltrue([for l in var.environments.links : l.description == null ? true : length(l.description) <= 400 && !can(regex("[\\r\\n]", l.description))])
    error_message = "An environment's description is one line of at most 400 characters."
  }
}

variable "landing_storage" {
  description = "The storage account the estate's flows read their source files from: created here (account_name, derived from the resource group when left out) or adopted (existing_account_id), with a container. The worker's identity may read and write it and the control plane's read it, and every run is given its location as reference_name (LANDING_URL: abfss://<container>@<account>.dfs.core.windows.net), which a flow names in its source location ($${env:LANDING_URL}/<folder>). An account created here keeps a deleted file or container for soft_delete_retention_days (7 by default, 1 to 365) and sends its reads, writes and deletes to the Log Analytics workspace. Null gives the estate none."
  type = object({
    account_name               = optional(string)
    existing_account_id        = optional(string)
    container                  = optional(string, "landing")
    reference_name             = optional(string, "LANDING_URL")
    soft_delete_retention_days = optional(number, 7)
  })
  default = null

  validation {
    condition     = var.landing_storage == null ? true : can(regex("^[a-z0-9](?:[a-z0-9-]{1,61}[a-z0-9])$", var.landing_storage.container))
    error_message = "landing_storage.container is a container name: 3 to 63 lowercase letters, digits and hyphens."
  }

  validation {
    condition     = var.landing_storage == null ? true : can(regex("^[A-Za-z_][A-Za-z0-9_]{0,63}$", var.landing_storage.reference_name))
    error_message = "landing_storage.reference_name is named as a flow spells it in $${env:NAME}."
  }

  validation {
    condition     = var.landing_storage == null ? true : (var.landing_storage.soft_delete_retention_days >= 1 && var.landing_storage.soft_delete_retention_days <= 365 && floor(var.landing_storage.soft_delete_retention_days) == var.landing_storage.soft_delete_retention_days)
    error_message = "landing_storage.soft_delete_retention_days is a whole number of days from 1 to 365."
  }
}

variable "worker_pool" {
  description = "The pool the worker app serves. Empty takes untargeted runs only."
  type        = string
  default     = ""
}

variable "worker_max_replicas" {
  description = "Upper bound for worker scale out."
  type        = number
  default     = 10

  validation {
    condition     = var.worker_max_replicas >= 1
    error_message = "worker_max_replicas must be at least 1."
  }
}

variable "control_plane_min_replicas" {
  description = "Minimum control plane replicas. Keep at 1 so the API is warm."
  type        = number
  default     = 1

  validation {
    condition     = var.control_plane_min_replicas >= 1
    error_message = "control_plane_min_replicas must be at least 1."
  }
}

variable "control_plane_max_replicas" {
  description = "Maximum control plane replicas. Keep at 1: the run queue is owned by exactly one replica (the dispatch lease), so an extra replica adds no dispatch capacity and refuses every node call that lands on it."
  type        = number
  default     = 1

  validation {
    condition     = var.control_plane_max_replicas >= 1
    error_message = "control_plane_max_replicas must be at least 1."
  }
}

# ------------------------------------------------------------------------------------- AI Foundry and the assistant ---

variable "ai_foundry_name" {
  description = "Name for an Azure AI Foundry account (also its endpoint subdomain, globally unique) deployed alongside the estate, with the control plane and worker identities granted caller access. Empty skips AI Foundry, and with it the chat assistant."
  type        = string
  default     = ""
}

variable "ai_foundry_project_name" {
  description = "Name of the Foundry project created under the account."
  type        = string
  default     = "osdu-delivery"
}

variable "ai_foundry_model_name" {
  description = "Model deployed under the account for the chat assistant, e.g. gpt-5.1 (one that serves the Responses API, and that the region still accepts for new deployments). Empty deploys no model, and leaves the assistant off."
  type        = string
  default     = ""
}

variable "ai_foundry_model_version" {
  description = "Version of that model. Empty lets the service pick the current default version."
  type        = string
  default     = ""
}

variable "ai_foundry_model_capacity" {
  description = "Capacity for the model deployment, in thousands of tokens per minute."
  type        = number
  default     = 30

  validation {
    condition     = var.ai_foundry_model_capacity >= 1
    error_message = "ai_foundry_model_capacity must be at least 1."
  }
}

variable "ai_foundry_model_sku_name" {
  description = "Deployment type of the chat and transcription models, which decides where a prompt is processed: GlobalStandard (the default) in any Azure region the model is deployed in; DataZoneStandard within the data zone of the account's region (the EU or the US); Standard in the account's own region. An estate whose prompts must stay in the EU sets DataZoneStandard or Standard. Changing it on an estate replaces its model deployments."
  type        = string
  default     = "GlobalStandard"

  validation {
    condition     = contains(["GlobalStandard", "DataZoneStandard", "Standard"], var.ai_foundry_model_sku_name)
    error_message = "ai_foundry_model_sku_name must be GlobalStandard, DataZoneStandard or Standard."
  }
}

variable "ai_foundry_transcription_model_name" {
  description = "Optional audio-transcription model deployed beside the chat model (e.g. gpt-4o-mini-transcribe), enabling the GUI chat assistant's server-side voice input. Empty deploys none."
  type        = string
  default     = ""
}

variable "ai_foundry_transcription_model_version" {
  description = "Version of the transcription model. Empty lets the service pick the current default version."
  type        = string
  default     = ""
}

variable "ai_context_enabled" {
  description = "Turn AI context on: questions starting with ! run read-only queries over the approved AI contexts, on the worker pool, with the connections those contexts open given to every run (sql_connections, properties)."
  type        = bool
  default     = false
}

# --------------------------------------------------------------------------------------------------------- names ---

variable "control_plane_name" {
  description = "Name of the Container App running the control plane."
  type        = string
  default     = "osdu-delivery-control-plane"
}

variable "worker_name" {
  description = "Name of the Container App running the worker pool."
  type        = string
  default     = "osdu-delivery-worker"
}

variable "gui_name" {
  description = "Name of the Container App running the GUI."
  type        = string
  default     = "osdu-delivery-gui"
}

variable "mcp_name" {
  description = "Name of the Container App running the MCP server."
  type        = string
  default     = "osdu-delivery-mcp"
}

variable "environment_name" {
  description = "Name of the Container Apps managed environment."
  type        = string
  default     = "osdu-delivery-env"
}

variable "log_analytics_name" {
  description = "Name of the Log Analytics workspace receiving the apps' logs and the estate's audit logs: the vault's, the landing storage's, the SQL server's audit and the AI Foundry account's."
  type        = string
  default     = "osdu-delivery-logs"
}

variable "log_analytics_retention_in_days" {
  description = "How many days the Log Analytics workspace keeps what it receives, the SQL audit and the vault's audit events among it: 30 (the default) to 730. Set it to the audit retention the estate's owner must meet; a longer retention costs more per GB kept."
  type        = number
  default     = 30

  validation {
    condition     = var.log_analytics_retention_in_days >= 30 && var.log_analytics_retention_in_days <= 730 && floor(var.log_analytics_retention_in_days) == var.log_analytics_retention_in_days
    error_message = "log_analytics_retention_in_days is a whole number of days from 30 to 730."
  }
}

variable "key_vault_name" {
  description = "Key Vault name (globally unique, 3-24 alphanumerics and hyphens). Null derives one from the resource group."
  type        = string
  default     = null

  validation {
    condition     = var.key_vault_name == null || (length(coalesce(var.key_vault_name, "kv-")) >= 3 && length(coalesce(var.key_vault_name, "kv-")) <= 24)
    error_message = "key_vault_name must be 3 to 24 characters."
  }
}

variable "key_vault_purge_protection_enabled" {
  description = "Turn on the vault's purge protection (the default): a deleted vault or secret is kept for key_vault_soft_delete_retention_days and nobody can purge it before then, not even an owner. Once on, Azure never lets it be turned off again, and a vault deleted with it on keeps its name taken until its retention ends. Off only where an estate is torn down and created again under the same names, as a dev environment is."
  type        = bool
  default     = true
}

variable "key_vault_soft_delete_retention_days" {
  description = "How many days a deleted vault or secret is kept before it is gone for good: 7 to 90 (the default). Azure takes it when the vault is created and never changes it after, so an estate's vault keeps the value it was created with."
  type        = number
  default     = 90

  validation {
    condition     = var.key_vault_soft_delete_retention_days >= 7 && var.key_vault_soft_delete_retention_days <= 90 && floor(var.key_vault_soft_delete_retention_days) == var.key_vault_soft_delete_retention_days
    error_message = "key_vault_soft_delete_retention_days is a whole number of days from 7 to 90."
  }
}

variable "sql_server_name" {
  description = "Azure SQL logical server name (globally unique, lowercase). Null derives one from the resource group."
  type        = string
  default     = null
}

variable "catalog_database_name" {
  description = "The metadata database: SQLFlow's catalog (pipelines, runs, schedules, lineage, sources, users) and, beside it, the module's osdu schema. Every run is given it as $${env:SQLFLOW_CATALOG_DB}, through which the flows read the osdu schema's views, and the flows name it in three-part names, so keep the name they use."
  type        = string
  default     = "OsduDelivery"
}

variable "setup_identity_name" {
  description = "Name of the estate's setup identity: the managed identity the deployment's own steps run as (osdu/deploy/setup/Setup-Estate.ps1), the Entra administrator of the SQL server created here and a Key Vault Secrets Officer of the estate's vault. No app runs as it."
  type        = string
  default     = "osdu-delivery-setup"
}

variable "osdu_database_name" {
  description = "No longer read, and ignored when set: the module's `osdu` schema (the record ledger, mappings, templates and the OSDU cache) lives in the catalog's database, catalog_database_name. Kept so an environment file that still sets it applies unchanged."
  type        = string
  default     = null
}

variable "sql_database_sku" {
  description = "Catalog database SKU (ignored when existing_sql_server is set). It carries the metadata, the run journal and the delivery ledger: modest, but polled continuously, so avoid serverless auto-pause."
  type        = string
  default     = "S1"
}

