// What a repository's page says of the flows this environment ignores: which pipelines it takes, why the listed ones are
// not among them, and what the page's search finds them by. An older control plane says nothing of it.

import assert from "node:assert/strict";
import { describe, it } from "node:test";
import type { EstateEnvironments, IgnoredPipeline, Repo } from "../src/api/types.ts";
import { ignoredMatches, ignoredReason, lifecycleText } from "../src/features/repos/pipelineMaturity.ts";

const prod: EstateEnvironments = { current: "prod", environments: [] };

function repo(overrides: Partial<Repo> = {}): Repo {
  return {
    id: "r1", name: "estate", remoteUrl: null, rootPath: null,
    firstSeenUtc: "2026-12-01T06:00:00Z", lastSyncUtc: "2026-12-01T06:00:00Z", ...overrides,
  };
}

const early: IgnoredPipeline = {
  name: "orders-early", kind: "ing", batch: null, relativePath: "lab/first.flow.yaml", lifecycle: "development", sinceUtc: "2026-12-01T06:00:00Z",
};

describe("which pipelines an environment takes", () => {
  it("says nothing when it takes every one, or the control plane does not say", () => {
    assert.equal(lifecycleText(repo()), null);
    assert.equal(lifecycleText(repo({ requiredLifecycle: null, ignoredPipelines: 0 })), null);
  });

  it("names the lifecycles it takes, and how many pipelines that leaves out", () => {
    assert.equal(lifecycleText(repo({ requiredLifecycle: "production", ignoredPipelines: 0 })), "only production pipelines");
    assert.equal(lifecycleText(repo({ requiredLifecycle: "production", ignoredPipelines: 3 })), "only production pipelines, 3 ignored");
    assert.equal(lifecycleText(repo({ requiredLifecycle: "test", ignoredPipelines: 1 })), "test and production pipelines, 1 ignored");
  });
});

describe("why a pipeline is ignored", () => {
  it("names the environment it is not mature enough for", () => {
    assert.equal(
      ignoredReason("production", prod),
      "Not yet mature enough for the prod environment, which takes only production pipelines. "
        + "A file that names no lifecycle is development. Each is taken by the first sync after the lifecycle in its file is raised.",
    );
  });

  it("speaks of this environment when its settings give it no name", () => {
    for (const environments of [undefined, { current: null, environments: [] }]) {
      assert.match(ignoredReason("test", environments), /^Not yet mature enough for this environment, which takes test and production pipelines\./);
    }
  });
});

describe("searching the ignored pipelines", () => {
  it("finds one by what its row shows", () => {
    for (const needle of ["", "orders", "lab/", "ing", "ingestion", "develop"]) {
      assert.equal(ignoredMatches(early, needle, "Ingestion"), true, needle);
    }

    assert.equal(ignoredMatches(early, "invoices", "Ingestion"), false);
  });
});
