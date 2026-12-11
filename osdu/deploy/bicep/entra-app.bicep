// Provisions the Microsoft Entra app users sign in to OSDU Delivery with, so the estate's single sign-on is
// managed as code instead of by hand. It creates these directory objects through the Microsoft Graph Bicep
// extension:
//
//   application       an SPA registration with the GUI origin as its redirect URI, carrying the app roles a person
//                     is assigned: SqlFlow.Viewer, SqlFlow.Operator and SqlFlow.Admin, the product role the person
//                     works with, and SqlFlow.User, which signs a person in with the role the control plane gives one
//                     whose token names no product role. Single-tenant by default; multi-tenant when a second
//                     organization also needs to sign in (see signInAudience below).
//   servicePrincipal  the enterprise application, with appRoleAssignmentRequired set: Entra then refuses to
//                     issue a token to anyone who is not assigned an app role, so "any tenant user" becomes
//                     "only assigned members".
//   appRoleAssignedTo SqlFlow.User for one security group in THIS app's home tenant (allowedGroupObjectId), and each
//                     product role for the groups roleGroupObjectIds names. Every member of a group (and only them)
//                     can sign in, and their token's roles claim lists the role of every group they are in.
//   delegated API     when delegatedApiAppId is given, the delegated scope of the API a person's reads of OSDU are
//                     made with on their own behalf (ADME's access_as_user), and, when grantDelegatedApiConsent is on,
//                     the tenant-wide consent to it (oauth2PermissionGrants; osdu/docs/reference/concepts/user-rights.md).
//
// SqlFlow.User stays, with the id it was created with: every estate signed people in through it before the product
// roles existed, and removing it (or changing its value or id) would revoke every assignment made to it. The role
// values keep SQLFlow's name, as the project's naming rule says.
//
// The deploying principal needs Microsoft Graph's Application.ReadWrite.OwnedBy (or a directory role that writes
// applications, such as Application Administrator): it is made an owner of the registration and of its service
// principal, which that permission requires before it may create or change them. Assigning a GROUP to a role needs
// Microsoft Entra ID P1. The extension is enabled in bicepconfig.json in this directory.
//
// With assignment required and no group id, NO ONE can sign in until members are assigned (here on the next
// deploy, or by hand in the enterprise application). That is the secure-by-default posture: access is denied
// until a group is named, never open to the whole tenant.
//
// When signInAudience is multi-tenant, appRoleAssignmentRequired still applies, but this template cannot grant
// role assignments in a FOREIGN tenant (the deploying principal has no directory write there). Each additional
// tenant's own admin must: (1) consent to the app once (creates their own local enterprise application object),
// then (2) assign the app's roles to their own users/groups on that local object, entirely within their own
// tenant. See main.bicep's entraForeignTenantReminder output for the exact next step.

extension microsoftGraphV1

@description('Display name of the app registration as it appears in Entra and on the consent prompt.')
param displayName string = 'OSDU Delivery'

@description('Stable unique name for the registration (the Graph identity key used to find and update it across deploys). Lowercase, no spaces.')
param uniqueName string = 'osdu-delivery'

@description('The exact GUI origin to register as the SPA redirect URI, e.g. https://osdu-delivery-gui.<env>.azurecontainerapps.io. MSAL signs in against window.location.origin, so this is the origin with no trailing path.')
param redirectUri string

@description('Object id of the Entra security group whose members may sign in. Its members are assigned the SqlFlow.User role. Empty leaves the app with assignment required but no members, so assign a group or users in the enterprise application before anyone can sign in. Only reaches users in THIS app\'s home tenant; a foreign tenant assigns its own users itself once it has consented (see redeploy notes above).')
param allowedGroupObjectId string = ''

@sealed()
@description('The Entra security groups assigned each product role, by object id.')
type roleGroups = {
  @description('Groups whose members read everything and change nothing: SqlFlow.Viewer.')
  viewer: string[]?

  @description('Groups whose members also run, deliver, release, reverse and remove records, and author pipelines: SqlFlow.Operator.')
  operator: string[]?

  @description('Groups whose members also administer users, roles, configuration and partitions: SqlFlow.Admin.')
  admin: string[]?
}

@description('Object ids of the Entra security groups assigned each product role: { viewer, operator, admin }. A member of a group signs in with its role in the token\'s roles claim; a person in several groups holds each of their roles. Only reaches groups in THIS app\'s home tenant.')
param roleGroupObjectIds roleGroups = {}

@description('AzureADMyOrg (default) restricts sign-in to this app\'s home tenant. AzureADMultipleOrgs additionally allows any tenant that has consented to the app; the control plane\'s own AllowedTenantIds is the actual gate on which of those tenants are trusted.')
@allowed(['AzureADMyOrg', 'AzureADMultipleOrgs'])
param signInAudience string = 'AzureADMyOrg'

@description('The application (client) id of an API the GUI asks Entra for a token for on the signed-in person\'s behalf, with their own rights (osdu/docs/reference/concepts/user-rights.md): the registration lists its delegated scope as a permission. Empty lists none. For Azure Data Manager for Energy, Microsoft\'s ADME resource application: bd0c9d90-89ad-4bb3-97bc-d787b9f69cdc (https://energy.azure.com).')
param delegatedApiAppId string = ''

@description('The delegated scope of delegatedApiAppId the registration asks for: access_as_user on ADME\'s.')
param delegatedApiScopeName string = 'access_as_user'

@description('The id of that scope; empty reads it from the API\'s service principal in this tenant, which needs the deploying principal to read service principals (Application.Read.All).')
param delegatedApiScopeId string = ''

@description('Grants the tenant-wide consent to that scope here (an oauth2PermissionGrant), which needs DelegatedPermissionGrant.ReadWrite.All. Off leaves it to an administrator\'s Grant admin consent: Entra issues no token for the scope until consent is given.')
param grantDelegatedApiConsent bool = false

// A deterministic id for each app role, stable across deploys so re-running the template updates the same role
// rather than churning a new one. Roles are keyed by id inside the application, so an id must not change once
// members are assigned against it.
var appRoleId = guid(uniqueName, 'SqlFlow.User')

// The product roles, by the key roleGroupObjectIds names them with: the value a token's roles claim carries, and what a
// person holding it may do (the control plane's viewer, operator and admin roles).
var productRoles = [
  {
    key: 'viewer'
    groups: roleGroupObjectIds.?viewer ?? []
    value: 'SqlFlow.Viewer'
    displayName: 'OSDU Delivery Viewer'
    description: 'Reads OSDU Delivery: pipelines, runs, lineage, the ledger and its records, mappings, templates, caches and the explorer. Starts, changes and removes nothing.'
  }
  {
    key: 'operator'
    groups: roleGroupObjectIds.?operator ?? []
    value: 'SqlFlow.Operator'
    displayName: 'OSDU Delivery Operator'
    description: 'Reads and operates OSDU Delivery: starts and cancels runs, delivers, releases, redelivers, reverses and removes records in OSDU, decides cache changes, and authors pipelines and schedules. Administers no user, role or configuration.'
  }
  {
    key: 'admin'
    groups: roleGroupObjectIds.?admin ?? []
    value: 'SqlFlow.Admin'
    displayName: 'OSDU Delivery Administrator'
    description: 'Everything an operator may do, and administers OSDU Delivery: its users and roles, the central configuration, the partitions, dimensions and cache retention.'
  }
]

// One assignment per role and group, each group once per role whatever its case.
var roleGroupAssignments = flatten(map(productRoles, role => map(
  union(map(role.groups, id => toLower(id)), []),
  group => { roleId: guid(uniqueName, role.value), group: group }
)))

// Microsoft Graph's well-known app id, and the id of its User.Read delegated permission: the baseline consent
// a sign-in SPA needs so the account can read its own profile.
var microsoftGraphAppId = '00000003-0000-0000-c000-000000000000'
var userReadScopeId = 'e1fe6dd8-ba31-4d61-89e7-88639da4683d'

// The API a person's reads are made with on their own behalf, read from its service principal in this tenant only where
// something here needs it: the scope's id when none is given, or the service principal a consent grant names.
var delegatedApiOn = !empty(delegatedApiAppId)
var readDelegatedApi = delegatedApiOn && (empty(delegatedApiScopeId) || grantDelegatedApiConsent)

resource delegatedApi 'Microsoft.Graph/servicePrincipals@v1.0' existing = if (readDelegatedApi) {
  appId: delegatedApiAppId
}

// The delegated scope's id: as given, or as the API's service principal lists it under its name.
var delegatedScopeId = !delegatedApiOn
  ? ''
  : !empty(delegatedApiScopeId)
      ? delegatedApiScopeId
      : (first(filter(delegatedApi!.oauth2PermissionScopes, scope => scope.value == delegatedApiScopeName)) ?? fail('The API\'s service principal in this tenant lists no delegated scope named ${delegatedApiScopeName}, so there is no permission to ask for: check delegatedApiScopeName, or give the scope\'s id as delegatedApiScopeId.')).id

resource application 'Microsoft.Graph/applications@v1.0' = {
  uniqueName: uniqueName
  displayName: displayName
  signInAudience: signInAudience
  // The deploying principal owns the registration, so a permission limited to owned applications can manage it.
  owners: {
    relationships: [
      deployer().objectId
    ]
  }
  spa: {
    redirectUris: [
      redirectUri
    ]
  }
  appRoles: concat(
    [
      {
        id: appRoleId
        allowedMemberTypes: [
          'User'
        ]
        displayName: 'OSDU Delivery User'
        description: 'May sign in to OSDU Delivery, with the role the control plane gives a person whose token names no product role. Assignment is required, so only members of an app role reach the app.'
        value: 'SqlFlow.User'
        isEnabled: true
      }
    ],
    map(productRoles, role => {
      id: guid(uniqueName, role.value)
      allowedMemberTypes: [
        'User'
      ]
      displayName: role.displayName
      description: role.description
      value: role.value
      isEnabled: true
    })
  )
  requiredResourceAccess: concat(
    [
      {
        resourceAppId: microsoftGraphAppId
        resourceAccess: [
          {
            id: userReadScopeId
            type: 'Scope'
          }
        ]
      }
    ],
    // The API a person's reads are made with on their own behalf: its delegated scope, which Entra issues the GUI a token
    // for once consent is given.
    delegatedApiOn
      ? [
          {
            resourceAppId: delegatedApiAppId
            resourceAccess: [
              {
                id: delegatedScopeId
                type: 'Scope'
              }
            ]
          }
        ]
      : []
  )
}

resource servicePrincipal 'Microsoft.Graph/servicePrincipals@v1.0' = {
  appId: application.appId
  owners: {
    relationships: [
      deployer().objectId
    ]
  }
  // The gate: Entra issues a token only to users assigned an app role on this enterprise application.
  appRoleAssignmentRequired: true
}

// The tenant-wide consent to the delegated API's scope, given here when asked for: without it, Entra issues no token for the
// scope until an administrator consents in the portal, or each person does where the tenant lets people consent.
resource delegatedApiConsent 'Microsoft.Graph/oauth2PermissionGrants@v1.0' = if (delegatedApiOn && grantDelegatedApiConsent) {
  clientId: servicePrincipal.id
  consentType: 'AllPrincipals'
  resourceId: delegatedApi!.id
  scope: delegatedApiScopeName
}

// Assign the whole group to the SqlFlow.User role in one grant. Entra expands group membership at sign-in, so
// adding or removing a person from the group changes their access with no redeploy.
resource groupAssignment 'Microsoft.Graph/appRoleAssignedTo@v1.0' = if (!empty(allowedGroupObjectId)) {
  appRoleId: appRoleId
  principalId: allowedGroupObjectId
  resourceId: servicePrincipal.id
}

// Each product role for each group named for it, one grant per group: a person's role follows the groups they are in.
resource roleGroupAssignment 'Microsoft.Graph/appRoleAssignedTo@v1.0' = [for assignment in roleGroupAssignments: {
  appRoleId: assignment.roleId
  principalId: assignment.group
  resourceId: servicePrincipal.id
}]

@description('Client (application) id of the registration: pass to the control plane as its AzureAd ClientId.')
output clientId string = application.appId

@description('Object id of the enterprise application (service principal).')
output servicePrincipalObjectId string = servicePrincipal.id

@description('Value of the app role that signs a person in with the control plane\'s default role; appears in the token roles claim for users assigned it.')
output appRoleValue string = 'SqlFlow.User'

@description('The value of each product role, by the key roleGroupObjectIds names it with, as a token\'s roles claim carries it.')
output productRoleValues object = toObject(productRoles, role => role.key, role => role.value)

@description('What is left to do for the delegated API\'s permission to work: an administrator\'s consent, unless it was granted here. Empty when no API is listed or consent was granted.')
output delegatedApiConsentReminder string = delegatedApiOn && !grantDelegatedApiConsent
  ? 'The registration lists ${delegatedApiScopeName} of the API ${delegatedApiAppId}, and Entra issues no token for it until consent is given: an Entra administrator opens App registrations, ${displayName}, API permissions, and uses Grant admin consent.'
  : ''
