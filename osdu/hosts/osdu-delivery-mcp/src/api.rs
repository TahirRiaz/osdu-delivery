//! How a delivery tool reaches the control plane: only through a route the route table gives that tool.
//!
//! `control-plane-routes.json`, beside `Cargo.toml`, lists every control-plane route each delivery tool calls, by the
//! name the control plane gives the endpoint. `build.rs` makes it [`routes`]: a module per tool, holding its routes as
//! constants typed by method ([`Get`], [`Post`]) and by how many path parameters they take, and the tool itself as
//! `TOOL`. [`Client`] holds the control-plane context and lends it out only as a tool's [`Calls`], so:
//!
//! - a tool calls no route the table does not hold, since there is no other way to the control plane;
//! - a route is called with the method it is mapped for and as many path values as its path names, or the tool does
//!   not build, and a blank value is refused before anything is sent;
//! - a route the table gives a tool that the tool never calls is dead code, which clippy refuses;
//! - a tool that calls another tool's route is refused as it calls, and `every_route_a_tool_names_is_its_own` refuses
//!   the source that names one.
//!
//! The control plane is held to the same table: `DeliveryAssistantAccessRoutesTests` (the unit tier) checks that what
//! an assistant run may reach is exactly what the reader tools call, and `DeliveryAssistantAccessTests` (the full tier)
//! that every route is an endpoint the control plane maps, for that method at that path. The server tests check every
//! request a delivery tool sends against the routes the table gives it.

use serde_json::Value;
use sqlflow_mcp::{done, encode, GuiLinks, McpContext};

/// The route table, one module per tool: `routes::delivery_flow_issues::LIST_DELIVERY_ISSUES` and
/// `routes::delivery_flow_issues::TOOL`.
pub(crate) mod routes {
    use super::{Get, Post};

    include!(concat!(env!("OUT_DIR"), "/delivery_routes.rs"));
}

use routes::Tool;

/// One control-plane route a tool calls: the tool the table gives it to, the endpoint's name, its method and its path,
/// whose `{name}` segments are the values a call fills in.
#[derive(Debug)]
pub(crate) struct Route {
    tool: Tool,
    name: &'static str,
    method: &'static str,
    path: &'static str,
}

/// A route mapped for GET, whose path takes `N` values.
#[derive(Debug)]
pub(crate) struct Get<const N: usize>(Route);

/// A route mapped for POST, whose path takes `N` values.
#[derive(Debug)]
pub(crate) struct Post<const N: usize>(Route);

impl<const N: usize> Get<N> {
    pub(crate) const fn new(tool: Tool, name: &'static str, path: &'static str) -> Self {
        Get(Route { tool, name, method: "GET", path })
    }
}

impl<const N: usize> Post<N> {
    pub(crate) const fn new(tool: Tool, name: &'static str, path: &'static str) -> Self {
        Post(Route { tool, name, method: "POST", path })
    }
}

impl Route {
    /// The path `tool` sends for this route: each `{name}` segment replaced by the next of `values`, percent-encoded,
    /// and `query` appended. Refused, naming the tool and the route, when the table gives the route to another tool or a
    /// value is blank, which would send a path of another route.
    fn path_for(&self, tool: Tool, values: &[&str], query: &[(&str, String)]) -> anyhow::Result<String> {
        if self.tool != tool {
            anyhow::bail!(
                "{} called {} {} ({}), a route control-plane-routes.json gives {} and not {}; a tool calls only its own routes",
                tool.name(),
                self.method,
                self.path,
                self.name,
                self.tool.name(),
                tool.name()
            );
        }
        let mut values = values.iter();
        let mut path = String::with_capacity(self.path.len() + 48);
        for (index, segment) in self.path.split('/').enumerate() {
            if index > 0 {
                path.push('/');
            }
            match segment.strip_prefix('{').and_then(|rest| rest.strip_suffix('}')) {
                Some(name) => {
                    let value = values.next().copied().unwrap_or_default();
                    if value.trim().is_empty() {
                        anyhow::bail!("{} needs {name} for {} {}, and it was given none", tool.name(), self.method, self.path);
                    }
                    path.push_str(&encode(value));
                }
                None => path.push_str(segment),
            }
        }
        if values.next().is_some() {
            anyhow::bail!("{} gave {} {} more values than its path names", tool.name(), self.method, self.path);
        }
        Ok(with_query(path, query))
    }
}

/// `path` with `query` appended, each value percent-encoded. A query with nothing in it leaves the path as it is.
pub(crate) fn with_query(path: String, query: &[(&str, String)]) -> String {
    if query.is_empty() {
        return path;
    }
    let pairs: Vec<String> = query.iter().map(|(name, value)| format!("{name}={}", encode(value))).collect();
    format!("{path}?{}", pairs.join("&"))
}

/// The control-plane context the delivery tools share, held here and nowhere else: a tool reaches the control plane
/// only through the [`Calls`] it is lent.
#[derive(Clone)]
pub(crate) struct Client {
    ctx: McpContext,
}

impl Client {
    pub(crate) fn new(ctx: McpContext) -> Self {
        Client { ctx }
    }

    /// The GUI routes results are linked with.
    pub(crate) fn links(&self) -> &GuiLinks {
        self.ctx.links()
    }

    /// The calls `tool` may make: the routes the table gives it, and no other.
    pub(crate) fn calls(&self, tool: Tool) -> Calls<'_> {
        Calls { ctx: &self.ctx, tool }
    }
}

/// The control plane as one tool may call it. Each method takes a route of the tool's, the values its path names, and
/// what it asks with; a refusal of the route itself is what the call answers, as a failed request is.
pub(crate) struct Calls<'a> {
    ctx: &'a McpContext,
    tool: Tool,
}

impl Calls<'_> {
    /// An authenticated GET, with links added to every row that names something the GUI can open.
    pub(crate) async fn read<const N: usize>(&self, route: &Get<N>, values: [&str; N], query: &[(&str, String)]) -> anyhow::Result<Value> {
        let path = route.0.path_for(self.tool, &values, &[])?;
        self.ctx.read(&path, query).await
    }

    /// The GET a read tool answers with: the payload, linked, as the text a tool returns, or `Error: ...`.
    pub(crate) async fn get<const N: usize>(&self, route: &Get<N>, values: [&str; N], query: &[(&str, String)]) -> String {
        match route.0.path_for(self.tool, &values, &[]) {
            Ok(path) => self.ctx.get(&path, query).await,
            Err(refused) => done(Err(refused)),
        }
    }

    /// The same, for a result about something the caller named: its links go on the envelope.
    pub(crate) async fn get_about<const N: usize>(
        &self,
        route: &Get<N>,
        values: [&str; N],
        query: &[(&str, String)],
        subject: (&str, &str),
        links: Value,
    ) -> String {
        match route.0.path_for(self.tool, &values, &[]) {
            Ok(path) => self.ctx.get_about(&path, query, subject, links).await,
            Err(refused) => done(Err(refused)),
        }
    }

    /// An authenticated POST of `body`, with `query` on its path, linked as a read is.
    pub(crate) async fn send<const N: usize>(
        &self,
        route: &Post<N>,
        values: [&str; N],
        query: &[(&str, String)],
        body: Value,
    ) -> anyhow::Result<Value> {
        let path = route.0.path_for(self.tool, &values, query)?;
        self.ctx.send(&path, body).await
    }

    /// The POST a tool answers with: the answer, linked, as the text a tool returns, or `Error: ...`.
    pub(crate) async fn post<const N: usize>(&self, route: &Post<N>, values: [&str; N], query: &[(&str, String)], body: Value) -> String {
        match route.0.path_for(self.tool, &values, query) {
            Ok(path) => self.ctx.post(&path, body).await,
            Err(refused) => done(Err(refused)),
        }
    }

    /// A POST whose answer is taken exactly as the control plane gave it, with nothing of this server's (a link on a
    /// row) added: for an answer the tool sends back in a later request.
    pub(crate) async fn send_as_is<const N: usize>(&self, route: &Post<N>, values: [&str; N], body: Value) -> anyhow::Result<Value> {
        let path = route.0.path_for(self.tool, &values, &[])?;
        self.ctx.control_plane().post(&path, body).await
    }

    /// Follows the compute task `accepted` names to a terminal state, reading it at `route`. SQLFlow's server reads the
    /// task itself; the server tests check the requests it makes against the routes the table gives the tool.
    pub(crate) async fn follow_task(&self, route: &Get<1>, label: &str, accepted: &Value, max_text: Option<usize>) -> anyhow::Result<Value> {
        let task = accepted["taskId"].as_str().unwrap_or_default();
        route.0.path_for(self.tool, &[task], &[])?;
        self.ctx.follow_task(label, accepted, max_text).await
    }
}

#[cfg(test)]
mod tests {
    use std::collections::BTreeSet;
    use std::path::Path;

    use super::routes::{delivery_dimensions, delivery_flow_issues, delivery_record, Tool};
    use super::*;
    use crate::tools::DeliveryTools;

    #[test]
    fn a_path_takes_its_values_in_order_and_encoded() {
        let route = &delivery_flow_issues::GET_DELIVERY_FINDING.0;
        let path = route.path_for(delivery_flow_issues::TOOL, &["5f0f8c1e-58a5-4d6f-9d1e-0a4b6f1c2d3e", "00ab"], &[]).unwrap();
        assert_eq!(path, "/api/v1/delivery/flows/5f0f8c1e-58a5-4d6f-9d1e-0a4b6f1c2d3e/findings/00ab");

        // A value is one segment, whatever it holds: a slash or a space cannot reach another route.
        let route = &delivery_dimensions::GET_DELIVERY_DIMENSION_BLUEPRINT.0;
        let path = route.path_for(delivery_dimensions::TOOL, &["p", "../stats x"], &[]).unwrap();
        assert_eq!(path, "/api/v1/delivery/flows/p/dimensions/..%2Fstats%20x/blueprint");
    }

    #[test]
    fn a_blank_value_is_refused_before_anything_is_sent() {
        let route = &delivery_record::GET_DELIVERY_RECORD.0;
        let refused = route.path_for(delivery_record::TOOL, &["5f0f8c1e-58a5-4d6f-9d1e-0a4b6f1c2d3e", "  "], &[]).unwrap_err();
        let message = format!("{refused:#}");
        assert!(message.contains("delivery_record needs key"), "{message}");
    }

    #[test]
    fn a_route_of_another_tool_is_refused_naming_both() {
        let route = &delivery_record::GET_DELIVERY_RECORD.0;
        let refused = route.path_for(delivery_flow_issues::TOOL, &["a", "b"], &[]).unwrap_err();
        let message = format!("{refused:#}");
        assert!(message.contains("delivery_flow_issues called GET /api/v1/delivery/records/{flowId}/{key} (GetDeliveryRecord)"), "{message}");
        assert!(message.contains("gives delivery_record and not delivery_flow_issues"), "{message}");
    }

    #[test]
    fn a_query_on_a_path_is_encoded() {
        let query = [("interface", "well logs".to_string()), ("partition", "dev&x=1".to_string())];
        assert_eq!(with_query("/api/v1/x".to_string(), &query), "/api/v1/x?interface=well%20logs&partition=dev%26x%3D1");
        assert_eq!(with_query("/api/v1/x".to_string(), &[]), "/api/v1/x");
    }

    #[test]
    fn every_tool_the_server_offers_is_in_the_route_table_and_no_other() {
        let served: BTreeSet<String> = DeliveryTools::router().list_all().into_iter().map(|tool| tool.name.to_string()).collect();
        let declared: BTreeSet<String> = Tool::ALL.iter().map(|tool| tool.name().to_string()).collect();
        assert_eq!(
            served, declared,
            "the delivery tools and control-plane-routes.json's tools differ: a new tool lists the routes it calls there"
        );
    }

    /// The tools' sources name a tool's routes only inside that tool: `routes::delivery_x` appears in the body of
    /// `delivery_x` and nowhere else, and no source names a `Tool` variant itself, so the calls a tool makes are the
    /// ones it is lent, and a helper is given its route by the tool that calls it.
    #[test]
    fn every_route_a_tool_names_is_its_own() {
        let folder = Path::new(env!("CARGO_MANIFEST_DIR")).join("src").join("tools");
        let mut files: Vec<_> = std::fs::read_dir(&folder)
            .expect("the tools' sources")
            .map(|entry| entry.expect("a source").path())
            .filter(|path| path.extension().is_some_and(|ext| ext == "rs"))
            .collect();
        files.sort();
        assert!(files.len() >= 8, "found {} tool sources in {}", files.len(), folder.display());

        let mut named = 0;
        let mut wrong = Vec::new();
        for file in &files {
            let source = std::fs::read_to_string(file).expect("a readable source");
            let mut current: Option<String> = None;
            for (number, line) in source.lines().enumerate() {
                let code = line.split("//").next().unwrap_or_default();
                if let Some(name) = declared_fn(code) {
                    current = Some(name);
                }
                if code.contains("Tool::") {
                    wrong.push(format!("{}:{}: names a Tool variant; take the tool's TOOL from its routes", file.display(), number + 1));
                }
                let mut rest = code;
                while let Some(at) = rest.find("routes::delivery_") {
                    let tail = &rest[at + "routes::".len()..];
                    let module: String = tail.chars().take_while(|c| c.is_ascii_alphanumeric() || *c == '_').collect();
                    named += 1;
                    if current.as_deref() != Some(module.as_str()) {
                        wrong.push(format!(
                            "{}:{}: names routes::{module} inside {}",
                            file.display(),
                            number + 1,
                            current.as_deref().unwrap_or("no function")
                        ));
                    }
                    rest = &tail[module.len()..];
                }
            }
        }
        assert!(named >= Tool::ALL.len(), "only {named} uses of a tool's routes found; the reading is probably wrong");
        assert!(wrong.is_empty(), "{}", wrong.join("\n"));
    }

    /// The name of the function `line` declares, if it declares one.
    fn declared_fn(line: &str) -> Option<String> {
        let trimmed = line.trim_start();
        let after = ["pub(crate) async fn ", "pub(crate) fn ", "pub async fn ", "pub fn ", "async fn ", "fn "]
            .iter()
            .find_map(|prefix| trimmed.strip_prefix(prefix))?;
        let name: String = after.chars().take_while(|c| c.is_ascii_alphanumeric() || *c == '_').collect();
        (!name.is_empty()).then_some(name)
    }
}
