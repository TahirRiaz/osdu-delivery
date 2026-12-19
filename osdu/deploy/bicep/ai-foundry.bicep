// Deploys an Azure AI Foundry resource for OSDU Delivery's chat assistant: the Cognitive Services account kind that
// carries Foundry projects, plus one project, with the given principals granted access so they call the endpoint
// keylessly through Entra. Set modelName (and modelVersion) to deploy the model the assistant answers with; it must
// serve the Responses API, which the control plane calls with its MCP tool.
//
//   az deployment group create -g <rg> -f ai-foundry.bicep -p name=<globally-unique-name>
//
// The same template as SQLFlow's (sqlflow/deploy/bicep/ai-foundry.bicep), kept here so the estate deploys from this
// directory alone.

@description('Azure region. Defaults to the resource group location.')
param location string = resourceGroup().location

@description('Account name, which is also the endpoint subdomain (lowercase letters, digits, hyphens; globally unique).')
param name string

@description('Name of the Foundry project created under the account.')
param projectName string = 'osdu-delivery'

@description('Display name of the project. Defaults to the project name.')
param projectDisplayName string = projectName

@description('Principal (object) ids granted the Cognitive Services User role on the account, e.g. the managed identities of apps that will call models.')
param userPrincipalIds array = []

@description('Principal (object) ids granted the Cognitive Services OpenAI User role on the account: model inference, including the Responses API the chat assistant drives its MCP tool through. The control plane identity goes here when the assistant is on.')
param agentPrincipalIds array = []

@description('Model to deploy under the account, e.g. gpt-5.1 (pick one the region still accepts for new deployments). Empty deploys no model.')
param modelName string = ''

@description('Publisher format of the model, e.g. OpenAI.')
param modelFormat string = 'OpenAI'

@description('Model version to pin. Empty lets the service pick the current default version.')
param modelVersion string = ''

@description('Name of the model deployment. Defaults to the model name; the control plane references this name.')
param modelDeploymentName string = ''

@description('Deployment SKU: GlobalStandard suits chat workloads; use Standard for data-residency-bound regions.')
param modelSkuName string = 'GlobalStandard'

@description('Deployment capacity in thousands of tokens per minute.')
@minValue(1)
param modelCapacity int = 30

@description('Optional audio-transcription model deployed beside the chat model (e.g. gpt-4o-mini-transcribe or whisper), for the GUI chat assistant\'s voice input. Empty deploys none.')
param transcriptionModelName string = ''

@description('Version of the transcription model. Empty lets the service pick the current default version.')
param transcriptionModelVersion string = ''

@description('Capacity for the transcription deployment, in thousands of tokens per minute.')
@minValue(1)
param transcriptionModelCapacity int = 30

@description('Turn key-based auth off, so only Entra identities call the endpoint and the account has no keys to read. On by default: the control plane calls the account with its managed identity, so nothing in the estate uses a key.')
param disableLocalAuth bool = true

@description('Enabled (the default) lets the account answer on its public address; Disabled when the estate reaches it over a private endpoint alone (main.bicep\'s privateNetworking).')
@allowed([
  'Enabled'
  'Disabled'
])
param publicNetworkAccess string = 'Enabled'

@description('Tags set on the account and its project.')
param tags { *: string } = {}

// The Cognitive Services User built-in role: call the endpoint, read no keys.
var cognitiveServicesUserRoleId = 'a97b65f3-24c7-4388-baec-2e87135dc908'
// The Cognitive Services OpenAI User built-in role: call model inference, including the OpenAI Responses API the
// chat assistant drives its MCP tool through. Read-only over the data plane, no key access.
var cognitiveServicesOpenAIUserRoleId = '5e0bd9bd-7b93-4f28-af87-19fc36ad61bd'
var effectiveModelDeploymentName = empty(modelDeploymentName) ? modelName : modelDeploymentName

resource account 'Microsoft.CognitiveServices/accounts@2025-06-01' = {
  name: name
  location: location
  tags: tags
  kind: 'AIServices'
  sku: {
    name: 'S0'
  }
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    // The custom subdomain is what makes Entra (token) auth and project APIs addressable.
    customSubDomainName: name
    allowProjectManagement: true
    publicNetworkAccess: publicNetworkAccess
    disableLocalAuth: disableLocalAuth
  }
}

resource project 'Microsoft.CognitiveServices/accounts/projects@2025-06-01' = {
  parent: account
  name: projectName
  location: location
  tags: tags
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    displayName: projectDisplayName
  }
}

// Serialized behind the project (dependsOn) because Cognitive Services rejects concurrent control-plane
// operations on one account with a 409.
resource modelDeployment 'Microsoft.CognitiveServices/accounts/deployments@2025-06-01' = if (!empty(modelName)) {
  parent: account
  name: effectiveModelDeploymentName
  sku: {
    name: modelSkuName
    capacity: modelCapacity
  }
  properties: {
    model: union({
      format: modelFormat
      name: modelName
    }, empty(modelVersion) ? {} : {
      version: modelVersion
    })
  }
  dependsOn: [
    project
  ]
}

// Also serialized (behind the chat model deployment) for the same 409 reason; the account only accepts one
// control-plane operation at a time.
resource transcriptionDeployment 'Microsoft.CognitiveServices/accounts/deployments@2025-06-01' = if (!empty(transcriptionModelName)) {
  parent: account
  name: transcriptionModelName
  sku: {
    name: modelSkuName
    capacity: transcriptionModelCapacity
  }
  properties: {
    model: union({
      format: modelFormat
      name: transcriptionModelName
    }, empty(transcriptionModelVersion) ? {} : {
      version: transcriptionModelVersion
    })
  }
  dependsOn: [
    project
    modelDeployment
  ]
}

resource userAccess 'Microsoft.Authorization/roleAssignments@2022-04-01' = [for principalId in userPrincipalIds: {
  scope: account
  name: guid(account.id, principalId, cognitiveServicesUserRoleId)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', cognitiveServicesUserRoleId)
    principalId: principalId
    principalType: 'ServicePrincipal'
  }
}]

resource agentAccess 'Microsoft.Authorization/roleAssignments@2022-04-01' = [for principalId in agentPrincipalIds: {
  scope: account
  name: guid(account.id, principalId, cognitiveServicesOpenAIUserRoleId)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', cognitiveServicesOpenAIUserRoleId)
    principalId: principalId
    principalType: 'ServicePrincipal'
  }
}]

@description('The account endpoint callers use (token-authenticated when granted Cognitive Services User).')
output endpoint string = account.properties.endpoint

@description('The Foundry project endpoint, the address the control plane\'s assistant connects to.')
output projectEndpoint string = 'https://${name}.services.ai.azure.com/api/projects/${projectName}'

@description('The account name, for later model deployments or diagnostics.')
output accountName string = account.name

@description('The project name under the account.')
output projectName string = project.name

@description('The model deployment name the control plane references, or empty when no model was deployed.')
output modelDeploymentName string = empty(modelName) ? '' : effectiveModelDeploymentName

@description('The audio-transcription deployment name, or empty when none was deployed.')
output transcriptionDeploymentName string = transcriptionModelName
