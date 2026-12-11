# The sign-in registration's permission for reads of OSDU with each person's own rights (modules/entra-app, delegated_api),
# run against a mocked azuread provider: nothing reaches Entra, so these run anywhere terraform init -backend=false has run.

mock_provider "azuread" {
  mock_resource "azuread_application" {
    defaults = {
      client_id = "44444444-4444-4444-4444-444444444444"
    }
  }

  mock_resource "azuread_service_principal" {
    defaults = {
      object_id = "88888888-8888-8888-8888-888888888888"
    }
  }

  mock_data "azuread_client_config" {
    defaults = {
      object_id = "55555555-5555-5555-5555-555555555555"
    }
  }

  # Microsoft's ADME application as a tenant holds it: its service principal and the delegated scope people consent to.
  mock_data "azuread_service_principal" {
    defaults = {
      object_id                   = "66666666-6666-6666-6666-666666666666"
      oauth2_permission_scope_ids = { access_as_user = "77777777-7777-7777-7777-777777777777" }
    }
  }
}

variables {
  redirect_uri = "https://osdu-delivery-gui.example.azurecontainerapps.io"
}

run "a_registration_asks_for_no_api_of_its_own_by_default" {
  command = apply

  module {
    source = "./modules/entra-app"
  }

  assert {
    condition     = length(azuread_application.this.required_resource_access) == 1 && one(azuread_application.this.required_resource_access).resource_app_id == "00000003-0000-0000-c000-000000000000"
    error_message = "Without a delegated API the registration lists Microsoft Graph's User.Read alone."
  }

  assert {
    condition     = length(data.azuread_service_principal.delegated_api) == 0 && length(azuread_service_principal_delegated_permission_grant.delegated_api) == 0
    error_message = "Nothing is read of another application and no consent is granted when no API is listed."
  }

  assert {
    condition     = output.delegated_api_consent_reminder == ""
    error_message = "There is nothing to consent to."
  }
}

run "a_given_scope_id_is_listed_without_reading_the_apis_service_principal" {
  command = apply

  module {
    source = "./modules/entra-app"
  }

  variables {
    delegated_api = {
      application_id = "bd0c9d90-89ad-4bb3-97bc-d787b9f69cdc"
      scope_name     = "access_as_user"
      scope_id       = "99999999-9999-9999-9999-999999999999"
    }
  }

  assert {
    condition = anytrue([
      for access in azuread_application.this.required_resource_access : access.resource_app_id == "bd0c9d90-89ad-4bb3-97bc-d787b9f69cdc" && anytrue([
        for scope in access.resource_access : scope.id == "99999999-9999-9999-9999-999999999999" && scope.type == "Scope"
      ])
    ])
    error_message = "The registration lists the API's delegated scope by the id given."
  }

  assert {
    condition     = length(azuread_application.this.required_resource_access) == 2
    error_message = "Microsoft Graph's User.Read stays beside it."
  }

  assert {
    condition     = length(data.azuread_service_principal.delegated_api) == 0 && length(azuread_service_principal_delegated_permission_grant.delegated_api) == 0
    error_message = "A scope given by its id needs no read of the API's service principal, and no consent is granted unless asked for."
  }

  assert {
    condition     = strcontains(output.delegated_api_consent_reminder, "Grant admin consent")
    error_message = "The reminder says an administrator must consent."
  }
}

run "a_scope_named_alone_is_read_from_the_api_and_consent_is_granted_when_asked" {
  command = apply

  module {
    source = "./modules/entra-app"
  }

  variables {
    delegated_api = {
      application_id      = "bd0c9d90-89ad-4bb3-97bc-d787b9f69cdc"
      scope_name          = "access_as_user"
      grant_admin_consent = true
    }
  }

  assert {
    condition = anytrue([
      for access in azuread_application.this.required_resource_access : anytrue([
        for scope in access.resource_access : scope.id == "77777777-7777-7777-7777-777777777777"
      ])
    ])
    error_message = "The scope's id is read from the API's service principal under its name."
  }

  assert {
    condition = (
      length(azuread_service_principal_delegated_permission_grant.delegated_api) == 1 &&
      azuread_service_principal_delegated_permission_grant.delegated_api[0].resource_service_principal_object_id == "66666666-6666-6666-6666-666666666666" &&
      azuread_service_principal_delegated_permission_grant.delegated_api[0].service_principal_object_id == azuread_service_principal.this.object_id &&
      tolist(azuread_service_principal_delegated_permission_grant.delegated_api[0].claim_values) == tolist(["access_as_user"])
    )
    error_message = "The tenant-wide consent names the registration, the API and the scope."
  }

  assert {
    condition     = output.delegated_api_consent_reminder == ""
    error_message = "Consent was granted here, so there is nothing left to remind of."
  }
}

run "a_scope_the_api_does_not_list_is_refused_before_anything_is_written" {
  command = plan

  module {
    source = "./modules/entra-app"
  }

  variables {
    delegated_api = {
      application_id = "bd0c9d90-89ad-4bb3-97bc-d787b9f69cdc"
      scope_name     = "user_impersonation"
    }
  }

  expect_failures = [azuread_application.this]
}

run "an_api_named_by_anything_but_its_application_id_is_refused" {
  command = plan

  module {
    source = "./modules/entra-app"
  }

  variables {
    delegated_api = {
      application_id = "https://energy.azure.com"
      scope_name     = "access_as_user"
    }
  }

  expect_failures = [var.delegated_api]
}

run "the_registration_carries_the_product_roles_beside_the_sign_in_role" {
  command = apply

  module {
    source = "./modules/entra-app"
  }

  variables {
    allowed_group_object_id = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"
    role_group_object_ids = {
      viewer = ["bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"]
      admin  = ["cccccccc-cccc-cccc-cccc-cccccccccccc", "dddddddd-dddd-dddd-dddd-dddddddddddd"]
    }
  }

  assert {
    condition     = toset([for role in azuread_application.this.app_role : role.value]) == toset(["SqlFlow.User", "SqlFlow.Viewer", "SqlFlow.Operator", "SqlFlow.Admin"])
    error_message = "The registration carries the sign-in role and the three product roles."
  }

  assert {
    condition     = one([for role in azuread_application.this.app_role : role.id if role.value == "SqlFlow.User"]) == uuidv5("url", "https://osdu-delivery.invalid/osdu-delivery/app-roles/SqlFlow.User")
    error_message = "The sign-in role keeps the id it was created with, so the assignments made to it hold."
  }

  assert {
    condition     = alltrue([for role in azuread_application.this.app_role : role.enabled && tolist(role.allowed_member_types) == tolist(["User"]) && role.id == uuidv5("url", "https://osdu-delivery.invalid/osdu-delivery/app-roles/${role.value}")])
    error_message = "Every role is enabled for users, with an id derived from its value alone."
  }

  assert {
    condition = (
      length(azuread_app_role_assignment.group) == 1 &&
      azuread_app_role_assignment.group[0].app_role_id == uuidv5("url", "https://osdu-delivery.invalid/osdu-delivery/app-roles/SqlFlow.User") &&
      keys(azuread_app_role_assignment.role_group) == ["admin/cccccccc-cccc-cccc-cccc-cccccccccccc", "admin/dddddddd-dddd-dddd-dddd-dddddddddddd", "viewer/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"] &&
      azuread_app_role_assignment.role_group["viewer/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"].app_role_id == uuidv5("url", "https://osdu-delivery.invalid/osdu-delivery/app-roles/SqlFlow.Viewer") &&
      azuread_app_role_assignment.role_group["admin/cccccccc-cccc-cccc-cccc-cccccccccccc"].app_role_id == uuidv5("url", "https://osdu-delivery.invalid/osdu-delivery/app-roles/SqlFlow.Admin")
    )
    error_message = "The sign-in group holds SqlFlow.User, and each group named for a product role holds that role."
  }

  assert {
    condition     = output.product_role_values == { viewer = "SqlFlow.Viewer", operator = "SqlFlow.Operator", admin = "SqlFlow.Admin" }
    error_message = "The product roles are reported by their keys."
  }
}

run "a_role_group_named_by_anything_but_its_object_id_is_refused" {
  command = plan

  module {
    source = "./modules/entra-app"
  }

  variables {
    role_group_object_ids = { operator = ["OSDU Delivery operators"] }
  }

  expect_failures = [var.role_group_object_ids]
}
