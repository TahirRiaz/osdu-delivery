---
id: delivery-guide-mcp-tool-routes
title: "The delivery tools' route table: what each MCP tool may call, and what an assistant run may reach"
type: guide
summary: "control-plane-routes.json: every route each delivery_* tool calls. The MCP server is built from it, and the assistant's fence is checked against it."
keywords:
  - route table
  - control-plane-routes.json
  - delivery tool routes
  - add a delivery tool
  - assistant run
  - delegated token
  - DeliveryAssistantAccess
  - reader tool
  - operator action
  - closed to an assistant run
related:
  - delivery-guide-mcp
  - delivery-concept-authentication-and-identity
  - delivery-concept-ai-features
sourceRefs:
  - osdu/hosts/osdu-delivery-mcp/control-plane-routes.json
  - osdu/hosts/osdu-delivery-mcp/build.rs
  - osdu/hosts/osdu-delivery-mcp/src/api.rs
  - osdu/hosts/osdu-delivery-mcp/src/tools/mod.rs
  - osdu/hosts/osdu-delivery-mcp/tests/server.rs
  - osdu/src/SqlFlow.Delivery.ControlPlane/Configuration/DeliveryAssistantAccess.cs
  - osdu/tests/SqlFlow.Delivery.ControlPlane.Tests/DeliveryAssistantAccessRoutesTests.cs
  - osdu/tests/SqlFlow.Delivery.ControlPlane.Tests/DeliveryAssistantAccessTests.cs
  - tools/test.sh
  - .github/workflows/ci.yml
---

# The delivery tools' route table

Every `delivery_*` tool of the [MCP server](mcp.md) is a proxy over the control plane's endpoints, and a chat run reaches
only the endpoints the delivery module opens to its delegated token (`DeliveryAssistantAccess`,
[authentication and identity](../concepts/authentication-and-identity.md)). The two sides are written in two languages,
so what keeps them together is one file both read: `osdu/hosts/osdu-delivery-mcp/control-plane-routes.json`, the route
table. It lists every control-plane route each tool calls, by the name the control plane gives the endpoint
(`WithName`), with its method and its path.

```json
"routes": {
  "ListDeliveryFindings": { "method": "GET", "path": "/api/v1/delivery/flows/{pipelineId}/findings" }
},
"tools": {
  "delivery_flow_issues": ["ListDeliveryIssues", "GetDeliveryIssue", "ListDeliveryFindings", "GetDeliveryFinding"]
}
```

## What holds a tool to the table

The server is built from the table (`build.rs`), and a tool reaches the control plane through nothing else
(`src/api.rs`):

| What | How it fails |
| --- | --- |
| A tool calls a route the table does not hold | It cannot: the context is lent only as a tool's routes, so the call does not build. |
| A route is called with another method, or with too few or too many path values | The call does not build: each route is a `Get` or a `Post` typed by how many values its path names. |
| A path value is blank | The call is refused before anything is sent, naming the tool and the route. |
| A tool calls another tool's route | The call is refused naming both, and a unit test refuses the source that names it. |
| The table gives a tool a route it never calls | Clippy refuses it as dead code, so the table never lists more than the tools call. |
| A request a tool sends, SQLFlow's server following a task for it included, is not one of its routes | The server tests fail: every request a delivery tool sends to their control plane is checked against the table. |
| A malformed table (a path with a constraint, a query or a blank segment, a route no tool calls) | The build fails, naming the entry. |

## What holds the control plane to the table

| Test | Tier | What it checks |
| --- | --- | --- |
| `DeliveryAssistantAccessRoutesTests` | Unit, on every pull request | Every tool is a reader or an operator action; `Reads` and `Previews` are exactly the module's routes the readers call; nothing an operator action posts to is open; `SqlFlowRoutes` is what the readers call of SQLFlow's. |
| `DeliveryAssistantAccessTests` | Full | Every route of the table is the endpoint the control plane maps under its name, for that method at that path; the module's routes the readers call are open to an assistant run and no other is; SQLFlow's routes the readers call are open by SQLFlow's own fence. |

SQLFlow decides its own routes. `delivery_column_types` queues its value profile as a SQLFlow compute task and follows
it; SQLFlow opens both to an assistant run and queues a task for one only over the columns an approved AI context opens,
so in the chat a column outside them carries that refusal as its profile.

## Adding a tool or a route

1. List the route under `routes` by its endpoint name, method and path (each parameter `{name}`, no constraint), and give
   it to the tool under `tools`.
2. In the tool's body, take its routes (`use routes::delivery_x as route;`) and call through `self.calls(route::TOOL)`.
3. Decide whether the tool is a reader or an operator action (`DeliveryAssistantAccess.ReaderTools` or `ActionTools`;
   an action says "(operator action)" in its description), and open a reader's new route in `Reads`, or in `Previews`
   for a POST that stores nothing.
4. Run the unit tier. It runs the server's clippy and tests when the branch changes the crate, and CI's **Build and test**
   does the same on a pull request; the full tier checks the table against the control plane's endpoints.

```bash
bash tools/test.sh
```

## See also

- [The MCP server](mcp.md)
- [Authentication and identity](../concepts/authentication-and-identity.md)
- [AI in OSDU Delivery](../concepts/ai-features.md)
