---
id: delivery-wiki-0063-reads-with-each-persons-own-rights
title: "Decision 0063: a person's reads of OSDU are made with their own Entra token, carried by the browser, behind a switch"
type: decision
summary: "Why the explorer and a record's OSDU view read with the person's own token from the GUI's Microsoft sign-in, and why not on-behalf-of or a filter."
keywords:
  - user rights
  - own rights
  - delegated token
  - on behalf of
  - adme user token
  - access_as_user
  - explorer integrity
  - entitlements
  - X-Osdu-Authorization
updated: 2026-12-05
sourceRefs:
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/OsduUserRights.cs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Api/DirectOperationRunner.cs
  - osdu/src/SqlFlow.Delivery/Http/HttpRuntime.cs
  - osdu/src/SqlFlow.Delivery/Engine/Operations/OsduPersonReads.cs
  - osdu/src/SqlFlow.Delivery/Engine/Operations/TargetClients.cs
  - osdu/gui/src/api/osduRights.ts
  - sqlflow/gui/src/auth/entraAccess.ts
  - osdu/deploy/terraform/modules/entra-app/main.tf
referenceRefs:
  - delivery-concept-user-rights
  - delivery-concept-explorer
  - delivery-concept-authentication-and-identity
  - delivery-guide-deployment
  - concept-authentication-and-identity
related:
  - delivery-wiki-0020-explorer-partition-connection
  - delivery-wiki-0060-vscode-shows-the-gui
---
# 0063: A person's reads of OSDU are made with their own Entra token, carried by the browser, behind a switch

Status: accepted, off by default until the deployment's registration can change. Amends
[decision 0020](0020-explorer-partition-connection.md): the explorer still reads through the partition's connection, with
the person's token in place of its client where the switch is on. Documented in
[reading OSDU with your own rights](../../reference/concepts/user-rights.md).

The human's words, reviewing the explorer: its reads should use the user's own rights rather than the service user, "to
ensure integrity with regards to OSDU preview", then "only USER read operation should be switched". Asked whether the
Azure sign-in could be reused: yes, with the registration's permission, which "we cant change at the moment", so the
code is built now and the Terraform declares the change, applied when the registration may change.

## What the platform allows

ADME accepts a token for the one application that owns its audience. Microsoft's own ADME application
(`bd0c9d90-89ad-4bb3-97bc-d787b9f69cdc`, `https://energy.azure.com`) now owns it and exposes a delegated scope,
`access_as_user`; a token any client application gets for it carries that audience and the client as `azp`, and ADME
takes it ([Microsoft's ADME samples](https://github.com/microsoft/adme-samples/tree/main/entra-id-groups-authorization),
read 2026-12-04). So the deployment's own sign-in registration can ask for it once it lists the scope and consent is
given; ADME's registration is not touched. A person's own entitlements then decide what OSDU answers, by their Entra
object id, or by an Entra group where the tenant enables that.

## The decision

- **The browser asks, with the sign-in it already holds.** The GUI's MSAL instance asks Entra for the partition's own
  `OSDU_SCOPE` from the tenant its `OSDU_TOKEN_URL` names, silently, and sends the token in `X-Osdu-Authorization` with
  the calls that read OSDU. When Microsoft wants the person, a button leaves for Microsoft and comes back to the page with
  the session untouched. The ask is SQLFlow's, generic (`entraAccess`): a module names the scopes, the GUI asks.
- **The control plane checks whose it is, OSDU the rest.** It lets the token through for a Microsoft account, when the
  token's `oid` is that account's, from the platform's tenant, with time left; OSDU checks the signature and the
  audience, so a forged token reads nothing. Every refusal is a typed problem, never a 401, so the GUI knows to ask
  Microsoft again rather than end the session.
- **Beside the payload, never in it.** The token rides on the request's own HTTP stack (`HttpRuntime.ForPerson`), which
  shares the kept connections and never their client, and is attached to the payload in memory only
  (`OsduPersonReads`), so it reaches no log, queue, answer or other person's read. A refusal is never retried with the
  partition's client.
- **Only a person's reads.** The explorer, its builders' previews, a record page's view of the record and its check.
  The partition's schema listing, kept for everyone and read in the background, stays the client's; so do writes,
  operator actions, runs and schedules, as the human asked.
- **A switch, and a permission apart from it.** `Osdu:UserRights:Enabled`, off by default, refused at start without
  Microsoft sign-in. The templates list the permission (`delegated_permission`) separately, so it can be consented to
  before the switch is turned on, and refuse the switch on a registration they provision without it.

## Rejected

- **On-behalf-of in the control plane.** The SPA would have to get an access token for an API of the deployment's own,
  the registration would need a secret or certificate and an exposed scope, and the control plane would keep refresh
  tokens per person for sessions that outlive Entra's tokens. More secrets, more state, the same consent; the browser
  already holds what OBO would rebuild.
- **Filtering the service principal's answers by the person's groups.** The control plane would read with the client and
  hide what the person's entitlements do not cover. That is OSDU's authorization done again outside OSDU, where one
  mistake shows too much, and it would still need each person in the entitlements.
- **Signing people in with ADME's own registration.** It would move the redirect URI and the sign-in gate onto a
  registration the platform team owns, whose secret is the instance's administrator.
- **Falling back to the client when the person has no token.** It would be the very leak the switch closes.

## What stays open

- A page in the VS Code extension has no Microsoft sign-in, so it says to open the page in a browser; VS Code's own
  Microsoft authentication could give it one.
- A person from another tenant than the platform's (a multi-tenant deployment's partner) has another object id there, so
  their token is refused as another account's.
