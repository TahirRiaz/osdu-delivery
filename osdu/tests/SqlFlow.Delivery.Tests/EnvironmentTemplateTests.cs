using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// The estate's environments (dev, test and prod, each a deployment of its own) reach each control plane from the
/// deployment templates, so the GUI's title bar names the environment and opens the others
/// (sqlflow/docs/reference/concepts/environments.md). This test reads the Bicep template as committed: it takes them and
/// its compiled form, which a deployment sends, carries them too. The Terraform estate's own tests
/// (osdu/deploy/terraform/tests) check what it writes; Radix, compose and Kubernetes carry them as a comment to uncomment.
/// The git hosts a credential may be sent to reach the control plane and the worker from the same templates.
/// </summary>
public sealed class EnvironmentTemplateTests
{
    [Fact]
    public void TheBicepTemplate_TakesTheEnvironments_AndItsCompiledFormCarriesThem()
    {
        var bicep = Template("bicep", "main.bicep");
        Assert.Contains("param environments environmentsOptions?", bicep, StringComparison.Ordinal);
        Assert.Contains("  environmentSettings,", bicep, StringComparison.Ordinal);

        var json = Template("bicep", "main.json");
        Assert.Contains("\"environments\": {", json, StringComparison.Ordinal);
        foreach (var setting in new[]
        {
            "ControlPlane__Environments__Current",
            "ControlPlane__Environments__Lifecycle",
            "ControlPlane__Environments__Links__{0}__Name",
            "ControlPlane__Environments__Links__{0}__Url",
            "ControlPlane__Environments__Links__{0}__Description",
        })
        {
            Assert.Contains(setting, json, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheTemplates_TakeTheReadsWithEachPersonsOwnRights_OffUntilAsked_AndTheirCompiledFormsCarryThem()
    {
        // Terraform and Bicep name the same setting and the same permission, and neither turns anything on by default.
        var variables = Template("terraform", "variables.tf");
        Assert.Contains("variable \"osdu_user_rights\"", variables, StringComparison.Ordinal);
        Assert.Contains("enabled              = optional(bool, false)", variables, StringComparison.Ordinal);
        Assert.Contains("\"Osdu__UserRights__Enabled\" = \"true\"", Template("terraform", "main.tf"), StringComparison.Ordinal);
        Assert.Contains("azuread_service_principal_delegated_permission_grant", Template("terraform", "modules", "entra-app", "main.tf"), StringComparison.Ordinal);

        var bicep = Template("bicep", "main.bicep");
        Assert.Contains("param osduUserRights osduUserRightsOptions = {}", bicep, StringComparison.Ordinal);
        Assert.Contains("Osdu__UserRights__Enabled: 'true'", bicep, StringComparison.Ordinal);

        // The compiled templates are rebuilt from the Bicep, so a deployment from them carries the same.
        var json = Template("bicep", "main.json");
        Assert.Contains("\"osduUserRights\": {", json, StringComparison.Ordinal);
        Assert.Contains("Osdu__UserRights__Enabled", json, StringComparison.Ordinal);
        Assert.Contains("Microsoft.Graph/oauth2PermissionGrants@v1.0", json, StringComparison.Ordinal);
        Assert.Contains("Microsoft.Graph/oauth2PermissionGrants@v1.0", Template("bicep", "entra-app.json"), StringComparison.Ordinal);
    }

    [Fact]
    public void TheTemplates_ListTheHostsOfTheRepositoriesReadWithACredential_ForTheControlPlaneAndTheWorker()
    {
        // Terraform and Bicep compute the hosts from the configured repositories and set nothing when all are on github.com;
        // the Terraform estate's own tests check the value it writes.
        var terraform = Template("terraform", "main.tf");
        Assert.Contains("\"SQLFLOW_GIT_CREDENTIAL_HOSTS\" = local.git_credential_hosts", terraform, StringComparison.Ordinal);
        Assert.Contains("git_credential_hosts         = local.git_credential_hosts", terraform, StringComparison.Ordinal);
        Assert.Contains("name = \"SQLFLOW_GIT_CREDENTIAL_HOSTS\"", Template("terraform", "modules", "worker", "main.tf"), StringComparison.Ordinal);

        var bicep = Template("bicep", "main.bicep");
        Assert.Contains("empty(gitCredentialHosts) ? {} : { SQLFLOW_GIT_CREDENTIAL_HOSTS: gitCredentialHosts }", bicep, StringComparison.Ordinal);
        Assert.Contains("    gitCredentialHosts: gitCredentialHosts", bicep, StringComparison.Ordinal);
        Assert.Contains("param gitCredentialHosts string = ''", Template("bicep", "worker.bicep"), StringComparison.Ordinal);

        // The compiled templates are rebuilt from the Bicep, so a deployment from them carries the same.
        Assert.Contains("SQLFLOW_GIT_CREDENTIAL_HOSTS", Template("bicep", "main.json"), StringComparison.Ordinal);
        Assert.Contains("\"gitCredentialHosts\": {", Template("bicep", "main.json"), StringComparison.Ordinal);
        Assert.Contains("'SQLFLOW_GIT_CREDENTIAL_HOSTS'", Template("bicep", "worker.json"), StringComparison.Ordinal);

        // Compose and Kubernetes pass the operator's value to both tiers, empty by default.
        var compose = Template("compose", "docker-compose.yml");
        Assert.Equal(2, compose.Split("SQLFLOW_GIT_CREDENTIAL_HOSTS: ${SQLFLOW_GIT_CREDENTIAL_HOSTS:-}").Length - 1);
        Assert.Contains("- name: SQLFLOW_GIT_CREDENTIAL_HOSTS", Template("k8s", "controlplane.yaml"), StringComparison.Ordinal);
        Assert.Contains("- name: SQLFLOW_GIT_CREDENTIAL_HOSTS", Template("k8s", "worker-pool.yaml"), StringComparison.Ordinal);
    }

    private static string Template(params string[] path)
        => File.ReadAllText(RepositoryRoot.Combine(["osdu", "deploy", .. path]));
}
