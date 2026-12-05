# The Microsoft Entra app users sign in to OSDU Delivery with, the Terraform mirror of
# osdu/deploy/bicep/entra-app.bicep, so the estate's single sign-on is managed as code instead of by hand:
#
#   application         an SPA registration with the GUI origin as its redirect URI, carrying one app role,
#                       SqlFlow.User, that gates who may sign in. Single-tenant by default; multi-tenant when a second
#                       organization also needs to sign in (sign_in_audience).
#   service principal   the enterprise application, with app role assignment required: Entra then refuses to issue a
#                       token to anyone not assigned the app role, so "any tenant user" becomes "only assigned members".
#   role assignment     the SqlFlow.User role for one security group in THIS app's home tenant, when its object id is
#                       given. Every member of that group (and only them) can sign in.
#   delegated API       when asked for (delegated_api), the delegated scope of the API a person's reads of OSDU are made
#                       with on their own behalf (ADME's access_as_user), and, when asked for too, the tenant-wide
#                       consent to it (osdu/docs/reference/concepts/user-rights.md).
#
# The role value stays SqlFlow.User: changing it on a live registration would revoke every existing assignment. The
# deploying identity needs Microsoft Graph's Application.ReadWrite.OwnedBy (or a directory role that writes
# applications, such as Application Administrator): it is made an owner of the registration and of its service
# principal, which that permission requires before it may create or change them. Assigning a GROUP to the role needs
# Microsoft Entra ID P1. With assignment required and no group id, NO ONE can sign in until members are assigned:
# access is denied until a group is named, never open to the whole tenant.

locals {
  # A deterministic id for the app role, stable across applies, so a re-run updates the same role rather than churning
  # a new one. Roles are keyed by id inside the application, so this must not change once members are assigned.
  app_role_id = uuidv5("url", "https://osdu-delivery.invalid/${var.unique_name}/app-roles/SqlFlow.User")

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
    description          = "May sign in to OSDU Delivery. Assignment is required, so only members of this role reach the app."
    value                = "SqlFlow.User"
    enabled              = true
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
