#!/usr/bin/env bash
# Runs the tests, in one of two tiers (CONTRIBUTING.md, Tests):
#
#   bash tools/test.sh                  the unit tier: the build with warnings as errors, every .NET test that needs no
#                                       SQL Server, host or other process, the GUI's build, lint and unit tests, and the
#                                       GitHub action's tests, and the VS Code extension's, and the MCP server's crates
#                                       when the branch changes them or the pages they carry. It is what CI's Build and
#                                       test runs on a pull request, and what the pre-push hook runs. It needs no database.
#   bash tools/test.sh --full           everything: the whole .NET suite against SQL Server (and a test GitHub App when
#                                       one is configured), the MCP server's crates and the GUI end-to-end suite, on a
#                                       fresh OsduDeliveryE2E unless SQLFLOW_E2E_CATALOG_DB names its database. Run it
#                                       before opening a pull request; CI runs it on a release tag, and on a pull request
#                                       labelled full-tests.
#   bash tools/test.sh --install-hook   makes git run the unit tier before every push (git config core.hooksPath).
#   bash tools/test.sh --suite NAME     one on-demand suite alone, against SQL Server as the full tier runs it: the tests
#                                       that carry [Trait("Suite", "NAME")], which both tiers leave out. The suites are
#                                       named in on_demand_suites below: DimensionEdgeCases, every edge of the dimension
#                                       engine's attributes, elements, lookups, incremental loads and views;
#                                       RunParameters, every rule of a flow's parameters and run settings for each kind, a
#                                       run's resolution checked against what a run form and a schedule's preview say; and
#                                       ExternalTriggers, every way a trigger request syncs, fires, follows its runs and
#                                       ends, through the API as a GitHub job calls it, and a real GitHub Actions token
#                                       checked against GitHub's keys when SQLFLOW_TEST_GITHUB_OIDC_REPOSITORY names a
#                                       repository to mint one in (sqlflow/docs/reference/concepts/external-triggers.md).
#                                       Enrichment, every rule of a mapping's enrich: enrichments: the documents and fragments, how a
#                                       fragment adds to the record, the chain's preflight, and one write for any change to the chain
#                                       (osdu/docs/reference/flow/enrich.md).
#
# A tier runs as stages (tools/lib/stages.sh): every stage runs whatever the ones before it did, so one failure never
# hides another, except a stage that needs one that did not pass (the build a suite tests, the install a GUI's checks
# read), which is reported as not run. The run ends with a summary of every stage, and exits 1 when a stage failed, 130
# when it was interrupted.
#
# The unit tier points the suites at a server that does not exist, so a test that needs SQL Server without carrying
# [Trait("Category", "Integration")] fails here, as it would in CI, rather than passing on this machine's database.
# The full tier uses SQLFLOW_TEST_DB: from the environment, else from .sqlflow/env, else (on Windows) the local default
# instance's OsduDeliveryTests under Windows authentication. Never point it at a database holding real data: the suites
# migrate and seed it. It reads an optional test GitHub App the same way (SQLFLOW_TEST_GITHUB_APP_ID, its key in
# SQLFLOW_TEST_GITHUB_APP_PRIVATE_KEY_PATH or SQLFLOW_TEST_GITHUB_APP_PRIVATE_KEY, and SQLFLOW_TEST_GITHUB_REPOSITORY;
# see sqlflow/docs/reference/guides/github-app.md): a read-only App the live suite writes nothing with. Without one,
# as on an estate that reads its repositories with a token, that suite is skipped.
#
# Written for the bash macOS ships (3.2), and for Git Bash on Windows.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"

# The suites a test opts into with [Trait("Suite", "<name>")]: run on demand alone, left out of both tiers.
on_demand_suites="DimensionEdgeCases RunParameters ExternalTriggers Enrichment"

if [ "$#" -gt 1 ] && [ "${1:-}" != --suite ]; then
  echo "tools/test.sh: takes one argument at most, or --suite and a suite's name, and was given $#." >&2
  exit 2
fi

mode=unit
suite=""
case "${1:-}" in
  "") ;;
  --full) mode=full ;;
  --install-hook) mode=install-hook ;;
  --suite)
    mode=suite
    suite="${2:-}"
    if [ "$#" -ne 2 ] || ! printf '%s\n' $on_demand_suites | grep -qx -- "$suite"; then
      echo "tools/test.sh: --suite takes the name of one on-demand suite: $(printf '%s ' $on_demand_suites)(for example --suite DimensionEdgeCases)." >&2
      exit 2
    fi
    ;;
  -h | --help)
    sed -n '2,30p' "$0" | sed 's/^# \{0,1\}//'
    exit 0
    ;;
  *)
    echo "tools/test.sh: '$1' is none of --full, --suite and --install-hook (no argument runs the unit tier)." >&2
    exit 2
    ;;
esac

# Both tiers leave out every on-demand suite.
leave_out=""
for name in $on_demand_suites; do
  leave_out="$leave_out&Suite!=$name"
done
leave_out="${leave_out#&}"

if [ "$mode" = install-hook ]; then
  current="$(git config --get core.hooksPath || true)"
  if [ -n "$current" ] && [ "$current" != tools/git-hooks ]; then
    echo "tools/test.sh: core.hooksPath is '$current' already; it is left as it is. Run the unit tier from that hook:" >&2
    echo "  bash tools/test.sh" >&2
    exit 1
  fi
  git config core.hooksPath tools/git-hooks
  echo "Installed: git runs the unit tier (bash tools/test.sh) before every push that carries commits."
  echo "git push --no-verify skips it once; git config --unset core.hooksPath removes it."
  exit 0
fi

# shellcheck source=lib/stages.sh
. "$root/tools/lib/stages.sh"

on_windows=false
case "$(uname -s)" in
  MINGW* | MSYS* | CYGWIN*) on_windows=true ;;
esac

# --- What the branch changes, against origin/main: the unit tier builds SQLFlow's GUI and the MCP server's crates only
# when it changes them. Without a merge base (no origin/main fetched) everything counts as changed. ---
base="$(git merge-base HEAD origin/main 2> /dev/null || true)"
changed_on_branch() {
  [ -z "$base" ] || [ -n "$(git diff --name-only "$base" -- "$@"; git status --porcelain -- "$@")" ]
}
# SQLFlow's MCP server library, and the product's server that composes it with the delivery tools and their route table.
sqlflow_mcp_changed=false
osdu_mcp_changed=false
if [ "$mode" = full ]; then
  sqlflow_mcp_changed=true
  osdu_mcp_changed=true
elif [ "$mode" = unit ]; then
  if changed_on_branch sqlflow/tools/sqlflow-mcp sqlflow/tools/Cargo.toml sqlflow/tools/Cargo.lock; then
    sqlflow_mcp_changed=true
    osdu_mcp_changed=true
  elif changed_on_branch osdu/hosts/osdu-delivery-mcp; then
    osdu_mcp_changed=true
  fi
  # The servers carry the reference pages and the key censuses, and their tests hold both to their rules (a page's size, what
  # it links and names, a census's count of its keys), so a page or a census is a change to them. A machine without Rust can
  # still push one: CI runs the tests.
  if command -v cargo > /dev/null 2>&1; then
    if changed_on_branch sqlflow/docs; then
      sqlflow_mcp_changed=true
      osdu_mcp_changed=true
    elif changed_on_branch osdu/docs; then
      osdu_mcp_changed=true
    fi
  fi
fi

# --- What each tier needs, named before anything runs, so a run never fails on it hours in ---
missing=""
command -v dotnet > /dev/null 2>&1 || missing="$missing .NET SDK (dotnet),"
if [ "$mode" != suite ]; then
  command -v npm > /dev/null 2>&1 || missing="$missing Node.js (npm),"
fi
if [ "$osdu_mcp_changed" = true ]; then
  command -v cargo > /dev/null 2>&1 || missing="$missing Rust (cargo, https://rustup.rs),"
fi
if [ -n "$missing" ]; then
  echo "tools/test.sh: the $mode tier needs${missing%,}, which this terminal cannot find." >&2
  exit 1
fi

# The end-to-end suite keeps its estate in a database of its own, which Windows finds on the local server by itself.
if [ "$mode" = full ] && [ "$on_windows" = false ] && [ -z "${SQLFLOW_E2E_CATALOG_DB:-}" ]; then
  echo "tools/test.sh: the end-to-end suite keeps its estate in a database of its own, and SQLFLOW_E2E_CATALOG_DB is not set." >&2
  echo "Point it at a disposable database on the same server, for example OsduDeliveryE2E." >&2
  exit 1
fi

# --- The test database ---
if [ "$mode" = unit ]; then
  # A server no test can reach: the unit tier proves it needs none. Port 1 refuses at once.
  test_db="Server=127.0.0.1,1;Database=UnitTierHasNoDatabase;Integrated Security=True;Connect Timeout=2;TrustServerCertificate=True"
else
  test_db="${SQLFLOW_TEST_DB:-}"
  if [ -z "$test_db" ] && [ -f .sqlflow/env ]; then
    # .sqlflow/env is NAME=value lines, not shell: read the one value, without its surrounding quotes.
    test_db="$(grep -m 1 '^SQLFLOW_TEST_DB=' .sqlflow/env | cut -d= -f2- | sed -e "s/^[\"']//" -e "s/[\"']\$//" || true)"
  fi
  if [ -z "$test_db" ]; then
    if [ "$on_windows" = true ]; then
      test_db="Server=localhost;Database=OsduDeliveryTests;Integrated Security=True;TrustServerCertificate=True"
    else
      echo "tools/test.sh: the $mode tier runs the SQL Server suites, and SQLFLOW_TEST_DB is not set (in the environment or" >&2
      echo "in .sqlflow/env). Point it at a disposable database, for example the SQL Server ./dev.sh starts in Docker:" >&2
      echo "  SQLFLOW_TEST_DB='Server=localhost,1433;Database=OsduDeliveryTests;User ID=sa;Password=...;TrustServerCertificate=True'" >&2
      exit 1
    fi
  fi
fi
export SQLFLOW_TEST_DB="$test_db"
# The database as a stage's name shows it: never its password.
shown_db="$(printf '%s' "$test_db" | sed -e 's/;[Pp]assword=[^;]*/;Password=***/')"

# The GitHub App live suite's test App: from the environment, else from .sqlflow/env (one line per value, so the key is
# its .pem file's path, or the base64 of the PEM). With none of them the suite is skipped; with only some of them it
# fails, naming the rest.
if [ "$mode" = full ] && [ -f .sqlflow/env ]; then
  for name in SQLFLOW_TEST_GITHUB_APP_ID SQLFLOW_TEST_GITHUB_APP_PRIVATE_KEY SQLFLOW_TEST_GITHUB_APP_PRIVATE_KEY_PATH \
    SQLFLOW_TEST_GITHUB_REPOSITORY; do
    if [ -z "${!name:-}" ]; then
      value="$(grep -m 1 "^$name=" .sqlflow/env | cut -d= -f2- | sed -e "s/^[\"']//" -e "s/[\"']\$//" || true)"
      if [ -n "$value" ]; then
        export "$name=$value"
      fi
    fi
  done
fi

# The live user rights suite (PersonReadLiveTests): a platform, its client, a member and an outsider, and the records an
# approved live test delivered, the same way. It only reads, and it is skipped without them.
if [ "$mode" = full ] && [ -f .sqlflow/env ]; then
  for name in OSDU_RIGHTS_LIVE_URL OSDU_RIGHTS_LIVE_PARTITION OSDU_RIGHTS_LIVE_TOKEN_URL OSDU_RIGHTS_LIVE_CLIENT_ID \
    OSDU_RIGHTS_LIVE_CLIENT_SECRET OSDU_RIGHTS_LIVE_MEMBER OSDU_RIGHTS_LIVE_MEMBER_SECRET OSDU_RIGHTS_LIVE_OUTSIDER \
    OSDU_RIGHTS_LIVE_OUTSIDER_SECRET OSDU_RIGHTS_LIVE_PERSON_CLIENT OSDU_RIGHTS_LIVE_OPEN_ID OSDU_RIGHTS_LIVE_HIDDEN_ID \
    OSDU_RIGHTS_LIVE_DDMS_ID OSDU_RIGHTS_LIVE_DDMS_ROOT OSDU_RIGHTS_LIVE_MARKER OSDU_RIGHTS_LIVE_INSECURE_TLS \
    OSDU_RIGHTS_LIVE_ETP_DATASPACE OSDU_RIGHTS_LIVE_ETP_URI OSDU_RIGHTS_LIVE_EXPIRY_WAIT_MINUTES; do
    if [ -z "${!name:-}" ]; then
      value="$(grep -m 1 "^$name=" .sqlflow/env | cut -d= -f2- | sed -e "s/^[\"']//" -e "s/[\"']\$//" || true)"
      if [ -n "$value" ]; then
        export "$name=$value"
      fi
    fi
  done
fi

# The ExternalTriggers suite's GitHub OIDC probe: the repository holding the probe workflow, from the environment, else
# from .sqlflow/env, and a token that may run it, else the GitHub CLI's own (gh auth token). Without the repository its
# live tests are skipped.
if [ "$mode" = suite ] && [ "$suite" = ExternalTriggers ]; then
  for name in SQLFLOW_TEST_GITHUB_OIDC_REPOSITORY SQLFLOW_TEST_GITHUB_OIDC_TOKEN; do
    if [ -z "${!name:-}" ] && [ -f .sqlflow/env ]; then
      value="$(grep -m 1 "^$name=" .sqlflow/env | cut -d= -f2- | sed -e "s/^[\"']//" -e "s/[\"']\$//" || true)"
      if [ -n "$value" ]; then
        export "$name=$value"
      fi
    fi
  done
  if [ -n "${SQLFLOW_TEST_GITHUB_OIDC_REPOSITORY:-}" ] && [ -z "${SQLFLOW_TEST_GITHUB_OIDC_TOKEN:-}" ] && command -v gh > /dev/null 2>&1; then
    SQLFLOW_TEST_GITHUB_OIDC_TOKEN="$(gh auth token 2> /dev/null || true)"
    export SQLFLOW_TEST_GITHUB_OIDC_TOKEN
  fi
fi

# The hosts the suites start never apply this checkout's .sqlflow/env: its credentials and its OSDU partition are not
# the suites' to use.
export SQLFLOW_LOCAL_ENV_FILE=false

# --- What the stages run. Each runs in a stage's own subshell, so a folder it enters stays the stage's. ---

# Runs a command in a folder.
in_dir() {
  cd "$1"
  shift
  "$@"
}

# Installs a GUI's packages when there is no install, or the lock file moved on since the last one.
gui_install() {
  if [ ! -f "$1/node_modules/.package-lock.json" ] || [ "$1/package-lock.json" -nt "$1/node_modules/.package-lock.json" ]; then
    in_dir "$1" npm ci --no-audit --no-fund
  fi
}

# A GUI's build, and its hosted build: the pages and the side bar its VS Code extension shows, a second build of the
# same sources.
gui_builds() {
  cd "$1"
  npm run build
  npm run build:hosted
}

# The GUI end-to-end suite. It starts the control plane on 5299 from the Release build and serves the GUI's production
# build on 5173; a dev GUI holds 5173 while it runs, so the suite takes 5174 then.
osdu_gui_e2e() {
  if [ -z "${SQLFLOW_E2E_GUI_PORT:-}" ] && { (echo > /dev/tcp/127.0.0.1/5173) > /dev/null 2>&1; }; then
    export SQLFLOW_E2E_GUI_PORT=5174
    echo "Port 5173 is taken (a dev GUI?), so the suite's GUI runs on 5174."
  fi
  export SQLFLOW_E2E_DOTNET_CONFIGURATION=Release
  cd osdu/gui
  npx playwright install chromium
  npm run e2e
}

# The end-to-end suite's estate, fresh for the full tier as it is in CI. A run otherwise brings OsduDeliveryE2E forward
# from whatever the runs before it left (playwright.config.ts), and an estate that old has failed specs that were not
# about the change under test: a flow's submissions past the first page of its tab, records left held, a source still
# registered to a deleted worktree's fixture. Only the suite's default local database is dropped, never one
# SQLFLOW_E2E_CATALOG_DB names, and never while anything is connected to it, since another run's host would lose its
# estate under it. The suite's host creates the database again (its bootstrap may create one) and the seed fills it.
osdu_gui_e2e_fresh_estate() {
  if [ -n "${SQLFLOW_E2E_CATALOG_DB:-}" ]; then
    echo "SQLFLOW_E2E_CATALOG_DB names the suite's database, so the suite brings that estate forward as it is."
    return 0
  fi
  local connected
  connected="$(sqlcmd -S localhost -E -C -b -h -1 -W -Q "SET NOCOUNT ON; SELECT CONCAT(program_name, N', process ', host_process_id, N', on ', host_name) FROM sys.dm_exec_sessions WHERE database_id = DB_ID(N'OsduDeliveryE2E');")"
  if [ -n "$connected" ]; then
    echo "OsduDeliveryE2E is in use, so the full tier does not drop it for a fresh estate. Stop what holds it and run again; connected now:" >&2
    echo "$connected" >&2
    return 1
  fi
  sqlcmd -S localhost -E -C -b -h -1 -Q "SET NOCOUNT ON; IF DB_ID(N'OsduDeliveryE2E') IS NULL PRINT N'There is no OsduDeliveryE2E yet: the suite''s host creates it and the seed fills it.'; ELSE BEGIN DROP DATABASE OsduDeliveryE2E; PRINT N'OsduDeliveryE2E dropped: the suite''s host creates it again and the seed fills it.'; END"
}

stages_begin

# --- .NET ---
# Built as CI builds it: there a compiled path of a source file is rewritten (/_/...), so a test that finds the repository by
# its own source path passes in a plain build and fails in CI.
build="Build (Release, warnings as errors)"
stage_run "$build" -- dotnet build OsduDelivery.sln -c Release -nologo -v q -warnaserror -warnnotaserror:NU1903 -p:ContinuousIntegrationBuild=true

case "$mode" in
  unit)
    stage_run "Unit tests (everything but Category=Integration and the on-demand suites)" --needs "$build" -- \
      dotnet test OsduDelivery.sln -c Release --no-build -nologo --filter "Category!=Integration&$leave_out"
    ;;
  suite)
    # One project at a time: the SQL Server suites share the test database.
    stage_run "The $suite suite, against $shown_db" --needs "$build" -- \
      dotnet test OsduDelivery.sln -c Release --no-build -nologo -m:1 --filter "Suite=$suite"
    status=0
    stages_end "The $suite suite" || status=$?
    exit "$status"
    ;;
  full)
    # One project at a time: the SQL Server suites share the test database.
    stage_run "Every .NET test but the on-demand suites, against $shown_db" --needs "$build" -- \
      dotnet test OsduDelivery.sln -c Release --no-build -nologo -m:1 --filter "$leave_out"
    ;;
esac

# --- The GUI ---
# osdu/gui compiles the vendored sqlflow/gui sources in place, so its build covers both trees' TypeScript. Its build,
# lint and unit tests are stages of their own: a failing build hides neither the lint nor the tests.
stage_run "OSDU GUI: install" -- gui_install osdu/gui
stage_run "OSDU GUI: build and the hosted build" --needs "OSDU GUI: install" -- gui_builds osdu/gui
stage_run "OSDU GUI: lint" --needs "OSDU GUI: install" -- in_dir osdu/gui npm run lint
stage_run "OSDU GUI: unit tests" --needs "OSDU GUI: install" -- in_dir osdu/gui npm run test:unit

# SQLFlow's GUI on its own, as CI builds it, when this branch changes it.
if [ "$mode" = full ] || changed_on_branch sqlflow/gui; then
  stage_run "SQLFlow GUI: install" -- gui_install sqlflow/gui
  stage_run "SQLFlow GUI: build and the hosted build" --needs "SQLFlow GUI: install" -- gui_builds sqlflow/gui
  stage_run "SQLFlow GUI: unit tests" --needs "SQLFlow GUI: install" -- in_dir sqlflow/gui npm run test:unit
else
  stage_skip "SQLFlow GUI" "unchanged on this branch, so not built"
fi

# The VS Code extension: both trees' type check and unit tests. The host compiles SQLFlow's sources in place, with its
# own packages; SQLFlow's extension tools' tests need none.
stage_run "VS Code extension: install" -- gui_install osdu/hosts/osdu-delivery-vscode
stage_run "VS Code extension: type check" --needs "VS Code extension: install" -- in_dir osdu/hosts/osdu-delivery-vscode npm run compile
stage_run "VS Code extension: unit tests" --needs "VS Code extension: install" -- in_dir osdu/hosts/osdu-delivery-vscode npm test
stage_run "SQLFlow's VS Code tools: unit tests" -- node --test "sqlflow/tools/sqlflow-vscode/test/*.test.ts"

stage_run "GitHub action: unit tests" -- node --test "sqlflow/integrations/github/test/*.test.mjs"
stage_run "Test tooling: unit tests" -- node --test "tools/lib/*.test.mjs"

# --- The MCP server ---
# SQLFlow's server as a library, and the product's host that composes it, each built as its committed lock file names.
# Clippy and the tests are stages of their own, and the tests run every target past a failing one, so a failing library
# test never hides the server's. The unit tier runs them when the branch changes them: the server's clippy refuses a
# route its table gives a tool that the tool never calls, and its tests hold every request a delivery tool sends to the
# table (osdu/hosts/osdu-delivery-mcp/src/api.rs).
export CARGO_TARGET_DIR="$root/.sqlflow/test/cargo-target"
if [ "$sqlflow_mcp_changed" = true ]; then
  stage_run "MCP server (SQLFlow): clippy" -- \
    cargo clippy --locked --manifest-path sqlflow/tools/Cargo.toml -p sqlflow-mcp --all-targets -- -D warnings
  stage_run "MCP server (SQLFlow): tests" -- \
    cargo test --locked --no-fail-fast --manifest-path sqlflow/tools/Cargo.toml -p sqlflow-lang -p sqlflow-lsp -p sqlflow-mcp
elif [ "$mode" = unit ]; then
  stage_skip "MCP server (SQLFlow)" "unchanged on this branch, so not built"
fi
if [ "$osdu_mcp_changed" = true ]; then
  stage_run "MCP server (OSDU Delivery): clippy" -- \
    cargo clippy --locked --manifest-path osdu/hosts/osdu-delivery-mcp/Cargo.toml --all-targets -- -D warnings
  stage_run "MCP server (OSDU Delivery): tests" -- \
    cargo test --locked --no-fail-fast --manifest-path osdu/hosts/osdu-delivery-mcp/Cargo.toml
elif [ "$mode" = unit ]; then
  stage_skip "MCP server (OSDU Delivery)" "unchanged on this branch, so not built"
fi

if [ "$mode" = full ]; then
  # --- The GUI end-to-end suite, on the Release build and a fresh estate ---
  stage_run "OSDU GUI end-to-end suite: a fresh estate" -- osdu_gui_e2e_fresh_estate
  stage_run "OSDU GUI end-to-end suite" --needs "$build" --needs "OSDU GUI: install"     --needs "OSDU GUI end-to-end suite: a fresh estate" -- osdu_gui_e2e
fi

status=0
stages_end "The $mode tier" || status=$?
exit "$status"
