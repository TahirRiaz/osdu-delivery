output "client_id" {
  description = "Client (application) id of the registration: the control plane's AzureAd ClientId."
  value       = azuread_application.this.client_id
}

output "service_principal_object_id" {
  description = "Object id of the enterprise application (service principal)."
  value       = azuread_service_principal.this.object_id
}

output "app_role_value" {
  description = "Value of the app role that gates sign-in; appears in the token roles claim for assigned users."
  value       = "SqlFlow.User"
}

output "delegated_api_consent_reminder" {
  description = "What is left to do for the delegated API's permission to work: an administrator's consent, unless it was granted here. Empty when no API is listed or consent was granted."
  value = var.delegated_api == null ? "" : var.delegated_api.grant_admin_consent ? "" : join(" ", [
    "The registration lists ${var.delegated_api.scope_name} of the API ${var.delegated_api.application_id}, and Entra issues no token for it until consent is given:",
    "an Entra administrator opens App registrations, ${var.display_name}, API permissions, and uses Grant admin consent.",
  ])
}
