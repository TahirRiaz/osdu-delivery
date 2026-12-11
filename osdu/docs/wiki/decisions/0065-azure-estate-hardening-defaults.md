---
id: delivery-wiki-0065-azure-estate-hardening-defaults
title: "Decision 0065: an Azure estate gets purge protection and audit logs by default, private networking when it asks, and images run by digest rather than signed"
type: decision
summary: "Why purge protection is on except in dev, why private networking is opt-in, and why images run by digest and are scanned rather than signed."
keywords:
  - key vault purge protection
  - private networking
  - private endpoints
  - audit logs
  - sql auditing
  - per-secret grants
  - image signing
  - deploy by digest
  - sbom
  - trivy
updated: 2026-12-11
sourceRefs:
  - osdu/deploy/terraform/variables.tf
  - osdu/deploy/terraform/main.tf
  - osdu/deploy/terraform/modules/control-plane/main.tf
  - osdu/deploy/terraform/modules/worker/main.tf
  - osdu/deploy/terraform/environments/dev.tfvars
  - osdu/deploy/bicep/main.bicep
  - deploy.ps1
  - .github/workflows/ci.yml
referenceRefs:
  - delivery-guide-estate-security
  - delivery-guide-deployment
---
# 0065: An Azure estate gets purge protection and audit logs by default, private networking when it asks, and images run by digest rather than signed

Status: accepted. Documented in [securing an Azure estate](../../reference/guides/estate-security.md) and
[osdu/deploy/README.md](../../../deploy/README.md).

## Why

The threat model written for a customer's application security review asked, of an estate this repository deploys, who
can read or delete its secrets, what records a change to the ledger, whether its data services face the internet, and
whether what runs is what was built and scanned. Each answer is a control the Terraform configuration and the Bicep
template now set up. Most are on for every estate; two change something that cannot be undone or that moves an existing
estate, and for those the default was put to the human.

## On for every estate

- **Audit logs.** Every resource the deployment creates sends its audit to the estate's Log Analytics workspace: the
  vault's reads, writes and deletes of secrets, the landing account's blob operations, the AI Foundry account's logs,
  and the SQL server's audit through its master database. The server audit is the control on the ledger: it records
  sign-ins, every `UPDATE` and `DELETE` on the `osdu` schema, and every change to objects and permissions, where no app
  identity can read it or turn it off, since server auditing is set through Resource Manager alone. The workspace keeps
  it for `log_analytics_retention_in_days`, 30 by default, which the estate's owner sets to their audit retention.
- **Each app reads only the secrets it needs.** The control plane and the workers are granted the vault's secrets one
  by one, so a worker, which runs the flows, never reads the key that signs the control plane's tokens or the initial
  admin's password. A secret a flow names directly, which the deployment cannot see, is listed by the estate.
- **A deleted file comes back.** A landing account created here keeps deleted files and containers for 7 days by
  default (`landing_storage.soft_delete_retention_days`).

## Purge protection: on, off in dev

Purge protection keeps a deleted vault or secret recoverable for its whole soft-delete retention, 90 days by default,
and nobody can purge it sooner, not even an owner: a secret deleted by mistake or by an attacker comes back. It cannot be turned off once on, and
it stops a deleted vault's name being reused until the retention ends.

Three defaults were put to the human: purge protection on with private networking opt-in (chosen), both opt-in, or both
on. So `key_vault_purge_protection_enabled` is on by default, and the dev environment's file turns it off, because a
dev estate is torn down and created again under the same names, which purge protection would block for 90 days.

## Private networking: opt-in

`private_networking`, off by default, reaches the vault, the SQL server, the landing account and the AI Foundry account
over private endpoints in the estate's network, with their public access off. Turning it on for an existing estate
replaces its Container Apps environment and changes every app's address, so it could not become the default for estates
already running; a new estate turns it on in its own settings. "Both on by default" was rejected for that reason. "Both
opt-in" would have left a new estate without the vault's recovery unless it asked for it.

## Images: by digest and scanned, not signed

What runs is held to what was built and scanned without a signature:

- the base images are pinned by digest, and Dependabot moves the digests;
- the deploy rolls each app to the digest its build produced, so a tag moved afterwards changes nothing;
- CI keeps a CycloneDX SBOM of each image and fails on a high or critical vulnerability that has a fix, and a push to
  `main` whose images fail the scan is neither deployed to dev nor published;
- the workflows take every action at a pinned commit, and CodeQL and dependency review guard each pull request.

Signing the images was put to the human and left out. The images are built with `az acr build` when an estate deploys,
not in CI, so signing them needs a signing certificate in each estate's vault and a verification step in each
deployment. Deploying by digest already holds what runs to what was built; signing stays an option an estate can add.
