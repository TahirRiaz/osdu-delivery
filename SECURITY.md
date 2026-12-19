# Security Policy

## Supported Versions

OSDU Delivery is under active development. Security fixes are applied to the `main` branch.

## Reporting a Vulnerability

**Please do not report security vulnerabilities through public GitHub issues.**

Instead, report them privately through the repository's Security Advisories page, or by email to
**<tahir@sqlflow.io>**.

Please include:

- A description of the issue and its impact
- Steps to reproduce
- Affected commit
- Whether it is in the OSDU module (`osdu/`) or the vendored SQLFlow (`sqlflow/`), as far as you can tell

We aim to acknowledge reports within 3 business days and to provide a remediation timeline after triage.

## Threat model

What OSDU Delivery trusts, what it does not, and so what counts as a vulnerability. A full threat model, with every
threat, its control and the risk that remains, is shared privately with each customer's security team. The controls
are described in [authentication and identity](osdu/docs/reference/concepts/authentication-and-identity.md),
[securing an Azure estate](osdu/docs/reference/guides/estate-security.md) and
[environment variables](osdu/docs/reference/concepts/environment-variables.md).

### Trust boundaries

- People reach the GUI host, the control plane and the MCP server over HTTPS, signed in with Microsoft Entra ID, a
  personal access token or a device-grant session; the break-glass administrator alone signs in with a password.
- Compute nodes take no inbound traffic. They call the control plane with a node token.
- The apps reach storage and Key Vault with their managed identities, and Azure SQL with them too unless the deployment
  chooses SQL logins, whose connection strings stay in Key Vault.
- The apps reach an OSDU platform with each partition's service principal, and source systems with a managed identity
  or a credential referenced from Key Vault.

### What OSDU Delivery trusts

- **Microsoft Entra ID** decides who signs in and with which role: `SqlFlow.Viewer` reads, `SqlFlow.Operator` runs
  flows, removes records and approves cache changes, and `SqlFlow.Admin` administers users, configuration and
  repository sources. A browser session Entra stops confirming ends within one session token's lifetime (12 hours by
  default); deactivating the account in OSDU Delivery ends every session and token it holds at once.
- **Whoever can merge to a synced repository branch.** Flows, mappings and SQL from that branch run with the compute
  nodes' rights, as any pipeline deployed from a repository runs with its platform's.
- **Whoever holds an Azure role** on the deployment's subscription, resource group, Key Vault or Terraform state.
- **The OSDU platform** enforces its own entitlements, ACLs and legal tags. The partition's service principal bounds
  what any user of OSDU Delivery can do in OSDU.
- **The machines** that run the CLI, the VS Code extension and the local MCP server, which keep their tokens in the
  user's profile.
- **Partitions inside one deployment are not a security boundary.** An operator can act on any partition the
  deployment configures.

### What it does not trust

- **Requests.** Each request is authenticated, its role's scope is checked, and its account is checked as it stands:
  a deactivated or removed account is refused at once, and a demotion narrows its tokens at once.
- **Source data and files.** Archives are bounded, XML is read without DTDs or external resolution, copy targets refuse
  paths that leave the target, and YAML and JSON deserialize into fixed types.
- **Addresses a flow calls.** Link-local, metadata and wireserver addresses are refused; private ranges and loopback
  only when the deployment lists them; each redirect is checked.
- **AI clients.** The GUI's assistant and every client of the MCP server act with no more than their user's role and
  are refused every destructive run and route. The MCP server answers with metadata, and with rows only in data mode,
  from the columns an approved AI context opens. A schedule an AI client fires runs as the schedule defines it. A coding
  assistant that runs the `sqlflow` CLI acts as its user, as the user's own shell would.

### What counts as a vulnerability

A way to act beyond your role; to keep acting with the token of a deactivated, removed or demoted account; to read a
secret, a record or data your role does not allow; to make OSDU Delivery reach an address its network policy refuses;
to make an AI client start a destructive operation; or to get a secret into a log, an error message, a trace or the
ledger.

Not a vulnerability: something that needs one of the trusted parties above. For example, SQL merged to a synced branch
running with the compute nodes' rights, an operator acting on another configured partition, or someone with the
deployment's Azure rights reading its secrets.

## Handling of credentials

OSDU Delivery never stores secrets in flow, mapping or cache documents. Database connection strings, OSDU client
secrets and storage credentials are supplied by reference and resolved at run time, on every platform .NET runs
on. The canonical contract is
[osdu/docs/reference/concepts/environment-variables.md](osdu/docs/reference/concepts/environment-variables.md):

- Explicit references: `${env:NAME}` and `${keyvault:vault/secret}`.
- Local development values belong in the git-ignored `.sqlflow/env` file; the process environment (CI,
  Kubernetes, schedulers) always wins over it.
- `sqlflow validate` and `sqlflow run` warn loudly when a document embeds a `Password=`-style literal, without
  echoing the value. Resolved secrets are redacted before they reach any log, trace, error message, run artifact
  or ledger row, and the catalog stores redacted errors only.
- Credentials live on the tier that uses them. A compute node holds the OSDU credentials and the ingestion
  database connection its pool's flows need; nothing data-plane passes through the control plane.

Please follow this convention in any contribution and never commit real connection strings or credentials.

## Live OSDU platforms

Anything a test or a verification run creates in a live OSDU partition is logged when it is created and removed
when the work is done, at the reversible scope. Never open a pull request that adds a destructive OSDU call
(`DELETE /records/{id}`, a purge) to a test path.
