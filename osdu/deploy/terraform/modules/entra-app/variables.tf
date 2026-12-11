variable "display_name" {
  description = "Display name of the app registration as it appears in Entra and on the consent prompt."
  type        = string
  default     = "OSDU Delivery"
}

variable "unique_name" {
  description = "Stable name the app role id is derived from. Lowercase, no spaces."
  type        = string
  default     = "osdu-delivery"
}

variable "redirect_uri" {
  description = "The exact GUI origin to register as the SPA redirect URI, e.g. https://osdu-delivery-gui.<env>.azurecontainerapps.io. MSAL signs in against window.location.origin, so this is the origin with no trailing path."
  type        = string
}

variable "allowed_group_object_id" {
  description = "Object id of the Entra security group whose members may sign in; they are assigned the SqlFlow.User role. Empty leaves the app with assignment required but no members. Only reaches users in THIS app's home tenant."
  type        = string
  default     = ""
}

variable "role_group_object_ids" {
  description = "Object ids of the Entra security groups assigned each product role, by role: viewer (SqlFlow.Viewer), operator (SqlFlow.Operator) and admin (SqlFlow.Admin). A member of a group signs in with its role in the token's roles claim; a person in several groups holds each of their roles. Only reaches groups in THIS app's home tenant."
  type = object({
    viewer   = optional(list(string), [])
    operator = optional(list(string), [])
    admin    = optional(list(string), [])
  })
  default  = {}
  nullable = false

  validation {
    condition     = alltrue([for id in concat(var.role_group_object_ids.viewer, var.role_group_object_ids.operator, var.role_group_object_ids.admin) : can(regex("^[0-9a-fA-F]{8}-([0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}$", id))])
    error_message = "Each group in role_group_object_ids is named by its object id, a GUID."
  }
}

variable "sign_in_audience" {
  description = "AzureADMyOrg (default) restricts sign-in to this app's home tenant. AzureADMultipleOrgs also allows any tenant that has consented; the control plane's AllowedTenantIds is the actual gate on which of those are trusted."
  type        = string
  default     = "AzureADMyOrg"

  validation {
    condition     = contains(["AzureADMyOrg", "AzureADMultipleOrgs"], var.sign_in_audience)
    error_message = "sign_in_audience must be AzureADMyOrg or AzureADMultipleOrgs."
  }
}

variable "delegated_api" {
  description = <<-EOT
    An API the GUI asks Entra for a token for on the signed-in person's behalf, with the person's own rights (osdu/docs/reference/concepts/user-rights.md): the registration lists its delegated scope as a permission, so Entra issues the token once consent is given. Null lists none. For Azure Data Manager for Energy this is Microsoft's ADME resource application (bd0c9d90-89ad-4bb3-97bc-d787b9f69cdc, https://energy.azure.com) and its access_as_user scope.
      application_id      the API's application (client) id.
      scope_name          the delegated scope the registration asks for.
      scope_id            the scope's id; empty reads it from the API's service principal in this tenant, which needs the deploying identity to read service principals (Application.Read.All).
      grant_admin_consent grants the tenant-wide consent here, which needs DelegatedPermissionGrant.ReadWrite.All (or an Entra role that grants consent); off leaves it to an administrator's "Grant admin consent".
  EOT
  type = object({
    application_id      = string
    scope_name          = string
    scope_id            = optional(string, "")
    grant_admin_consent = optional(bool, false)
  })
  default = null

  validation {
    condition     = var.delegated_api == null ? true : can(regex("^[0-9a-fA-F]{8}-([0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}$", var.delegated_api.application_id))
    error_message = "delegated_api.application_id is the API's application (client) id, a GUID."
  }

  validation {
    condition     = var.delegated_api == null ? true : trimspace(var.delegated_api.scope_name) != ""
    error_message = "delegated_api.scope_name names the delegated scope the registration asks for, such as access_as_user."
  }

  validation {
    condition     = var.delegated_api == null ? true : (var.delegated_api.scope_id == "" || can(regex("^[0-9a-fA-F]{8}-([0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}$", var.delegated_api.scope_id)))
    error_message = "delegated_api.scope_id is the scope's id, a GUID, or empty to read it from the API's service principal."
  }
}
