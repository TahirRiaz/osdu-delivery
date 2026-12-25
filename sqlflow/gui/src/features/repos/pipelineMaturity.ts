import type { EstateEnvironments, IgnoredPipeline, Repo } from "../../api/types";

// The flows of a repository this environment ignores because their lifecycle has not reached the one it asks for, said
// the same way wherever the repository's page says it. Import-free (types only), so the unit suite runs it.

/** The environment in a sentence: "the prod environment", or "this environment" when its settings give it no name. */
export function environmentText(environments: EstateEnvironments | undefined): string {
  const current = environments?.current;
  return current ? `the ${current} environment` : "this environment";
}

/** Which pipelines an environment asking for `required` takes. */
export function takesText(required: string): string {
  return required === "production" ? "only production pipelines" : `${required} and production pipelines`;
}

/** What the header says of the lifecycle this environment asks for, or null when it takes every pipeline. A repository from
 * a server that predates the setting takes every one. */
export function lifecycleText(repo: Repo): string | null {
  const required = repo.requiredLifecycle;
  if (!required) {
    return null;
  }

  const ignored = repo.ignoredPipelines ?? 0;
  return ignored === 0 ? takesText(required) : `${takesText(required)}, ${ignored.toLocaleString("en-US")} ignored`;
}

/** Why the listed pipelines are not among the repository's, and what brings one in. */
export function ignoredReason(required: string, environments: EstateEnvironments | undefined): string {
  return `Not yet mature enough for ${environmentText(environments)}, which takes ${takesText(required)}. `
    + "A file that names no lifecycle is development. Each is taken by the first sync after the lifecycle in its file is raised.";
}

/** Whether an ignored pipeline matches the page's search, over what its row shows. `needle` is lower-cased and trimmed;
 * `kindLabel` is the name its kind's chip shows. */
export function ignoredMatches(pipeline: IgnoredPipeline, needle: string, kindLabel: string): boolean {
  return [pipeline.name, pipeline.relativePath, pipeline.kind, kindLabel, pipeline.lifecycle]
    .some((text) => text.toLowerCase().includes(needle));
}
