# The Microsoft Entra app users sign in to OSDU Delivery with, the Terraform mirror of
# osdu/deploy/bicep/entra-app.bicep, so the estate's single sign-on is managed as code instead of by hand:
#
#   application         an SPA registration with the GUI origin as its redirect URI, carrying the app roles a person is
#                       assigned: SqlFlow.Viewer, SqlFlow.Operator and SqlFlow.Admin, the product role the person works
#                       with, and SqlFlow.User, which signs a person in with the role the control plane gives one whose
#                       token names no product role. Single-tenant by default; multi-tenant when a second organization
#                       also needs to sign in (sign_in_audience).
#   service principal   the enterprise application, with app role assignment required: Entra then refuses to issue a
#                       token to anyone not assigned an app role, so "any tenant user" becomes "only assigned members".
#   role assignments    SqlFlow.User for one security group in THIS app's home tenant (allowed_group_object_id), and
#                       each product role for the groups role_group_object_ids names. Every member of a group (and only
#                       them) can sign in, and their token's roles claim lists the role of every group they are in.
#   delegated API       when asked for (delegated_api), the delegated scope of the API a person's reads of OSDU are made
#                       with on their own behalf (ADME's access_as_user), and, when asked for too, the tenant-wide
#                       consent to it (osdu/docs/reference/concepts/user-rights.md).
#
# SqlFlow.User stays, with the id it was created with: every estate signed people in through it before the product
# roles existed, and removing it (or changing its value or id) would revoke every assignment made to it. The deploying
# identity needs Microsoft Graph's Application.ReadWrite.OwnedBy (or a directory role that writes applications, such as
# Application Administrator): it is made an owner of the registration and of its service principal, which that
# permission requires before it may create or change them. Assigning a GROUP to a role needs Microsoft Entra ID P1. With
# assignment required and no group named, NO ONE can sign in until members are assigned: access is denied until a group
# is named, never open to the whole tenant.

locals {
  # A deterministic id for each app role, stable across applies, so a re-run updates the same role rather than churning
  # a new one. Roles are keyed by id inside the application, so an id must not change once members are assigned.
  app_role_id = uuidv5("url", "https://osdu-delivery.invalid/${var.unique_name}/app-roles/SqlFlow.User")

  # The product roles, by the key role_group_object_ids names them with: the value a token's roles claim carries, and
  # what a person holding it may do (the control plane's viewer, operator and admin roles).
  product_roles = {
    viewer = {
      value        = "SqlFlow.Viewer"
      display_name = "OSDU Delivery Viewer"
      description  = "Reads OSDU Delivery: pipelines, runs, lineage, the ledger and its records, mappings, templates, caches and the explorer. Starts, changes and removes nothing."
    }
    operator = {
      value        = "SqlFlow.Operator"
      display_name = "OSDU Delivery Operator"
      description  = "Reads and operates OSDU Delivery: starts and cancels runs, delivers, releases, redelivers, reverses and removes records in OSDU, decides cache changes, and authors pipelines and schedules. Administers no user, role or configuration."
    }
    admin = {
      value        = "SqlFlow.Admin"
      display_name = "OSDU Delivery Administrator"
      description  = "Everything an operator may do, and administers OSDU Delivery: its users and roles, the central configuration, the partitions, dimensions and cache retention."
    }
  }
  product_role_ids = { for key, role in local.product_roles : key => uuidv5("url", "https://osdu-delivery.invalid/${var.unique_name}/app-roles/${role.value}") }

  # One assignment per role and group, keyed by both so a group added or removed changes that one assignment alone.
  role_group_assignments = merge([
    for role, groups in var.role_group_object_ids : { for group in distinct([for g in groups : lower(g)]) : "${role}/${group}" => { role = role, group = group } }
  ]...)

  # Microsoft Graph's well-known app id, and the id of its User.Read delegated permission: the baseline consent a
  # sign-in SPA needs so the account can read its own profile.
  microsoft_graph_app_id = "00000003-0000-0000-c000-000000000000"
  user_read_scope_id     = "e1fe6dd8-ba31-4d61-89e7-88639da4683d"

  # Entra stores a redirect URI that has no path with a trailing slash, and treats the two spellings as one when MSAL
  # signs in from window.location.origin; the provider insists on the stored spelling, so an origin gets its slash.
  redirect_uri = can(regex("^https?://[^/]+$", var.redirect_uri)) ? "${var.redirect_uri}/" : var.redirect_uri
}

# Who is deploying: the owner of the registration and its service principal.
data "azuread_client_config" "current" {}

# The API a person's reads are made with on their own behalf (delegated_api), read from its service principal in this tenant
# only where something here needs it: the scope's id when none is given, or the service principal a consent grant names.
data "azuread_service_principal" "delegated_api" {
  count     = var.delegated_api == null ? 0 : (var.delegated_api.scope_id == "" || var.delegated_api.grant_admin_consent ? 1 : 0)
  client_id = var.delegated_api.application_id
}

locals {
  # The delegated scope's id: as given, or as the API's service principal lists it under its name.
  delegated_scope_id = var.delegated_api == null ? null : (
    var.delegated_api.scope_id != ""
    ? var.delegated_api.scope_id
    : lookup(data.azuread_service_principal.delegated_api[0].oauth2_permission_scope_ids, var.delegated_api.scope_name, null)
  )
}

resource "azuread_application" "this" {
  display_name     = var.display_name
  sign_in_audience = var.sign_in_audience
  owners           = [data.azuread_client_config.current.object_id]

  single_page_application {
    redirect_uris = [local.redirect_uri]
  }

  app_role {
    id                   = local.app_role_id
    allowed_member_types = ["User"]
    display_name         = "OSDU Delivery User"
    description          = "May sign in to OSDU Delivery, with the role the control plane gives a person whose token names no product role. Assignment is required, so only members of an app role reach the app."
    value                = "SqlFlow.User"
    enabled              = true
  }

  dynamic "app_role" {
    for_each = local.product_roles

    content {
      id                   = local.product_role_ids[app_role.key]
      allowed_member_types = ["User"]
      display_name         = app_role.value.display_name
      description          = app_role.value.description
      value                = app_role.value.value
      enabled              = true
    }
  }

  required_resource_access {
    resource_app_id = local.microsoft_graph_app_id

    resource_access {
      id   = local.user_read_scope_id
      type = "Scope"
    }
  }

  # The API a person's reads are made with on their own behalf: its delegated scope, which Entra issues the GUI a token for
  # once consent is given (osdu/docs/reference/concepts/user-rights.md).
  dynamic "required_resource_access" {
    for_each = var.delegated_api == null ? [] : [var.delegated_api]

    content {
      resource_app_id = required_resource_access.value.application_id

      resource_access {
        id   = local.delegated_scope_id
        type = "Scope"
      }
    }
  }

  lifecycle {
    precondition {
      condition     = var.delegated_api == null || local.delegated_scope_id != null
      error_message = "The API's service principal in this tenant lists no delegated scope named delegated_api.scope_name, so there is no permission to ask for: check the name, or give the scope's id as delegated_api.scope_id."
    }
  }
}

resource "azuread_service_principal" "this" {
  client_id = azuread_application.this.client_id
  owners    = [data.azuread_client_config.current.object_id]
  # The gate: Entra issues a token only to users assigned an app role on this enterprise application.
  app_role_assignment_required = true
}

# The tenant-wide consent to the delegated API's scope, given here when asked for (delegated_api.grant_admin_consent): without
# it, Entra issues no token for the scope until an administrator consents in the portal, or each person does where the
# tenant lets people consent for themselves.
resource "azuread_service_principal_delegated_permission_grant" "delegated_api" {
  count = var.delegated_api == null ? 0 : (var.delegated_api.grant_admin_consent ? 1 : 0)

  service_principal_object_id          = azuread_service_principal.this.object_id
  resource_service_principal_object_id = data.azuread_service_principal.delegated_api[0].object_id
  claim_values                         = [var.delegated_api.scope_name]
}

# Assign the whole group to the SqlFlow.User role in one grant. Entra expands group membership at sign-in, so adding
# or removing a person from the group changes their access with no apply.
resource "azuread_app_role_assignment" "group" {
  count = var.allowed_group_object_id != "" ? 1 : 0

  app_role_id         = local.app_role_id
  principal_object_id = var.allowed_group_object_id
  resource_object_id  = azuread_service_principal.this.object_id
}

# Each product role for each group named for it, one grant per group: a person's role follows the groups they are in.
resource "azuread_app_role_assignment" "role_group" {
  for_each = local.role_group_assignments

  app_role_id         = local.product_role_ids[each.value.role]
  principal_object_id = each.value.group
  resource_object_id  = azuread_service_principal.this.object_id
}
