import { useQuery } from "@tanstack/react-query";
import { isApiError } from "../../api/client";
import { environmentApi, repoApi } from "../../api/endpoints";
import type { IgnoredPipeline } from "../../api/types";
import { CorrelationError } from "../../components/CorrelationError";
import { DataTable, type Column } from "../../components/DataTable";
import { FlowKindBadge } from "../../components/FlowKindBadge";
import { RelativeTime } from "../../components/RelativeTime";
import { TablePager } from "../../components/TablePager";
import { TruncatedText } from "../../components/TruncatedText";
import { SectionLink } from "../../components/SectionLink";
import { usePagedRows } from "../../hooks/useTablePaging";
import { fetchEveryPage } from "../../lib/fetchEveryPage";
import { flowKindIdentity } from "../../modules/flowKinds";
import { ignoredMatches, ignoredReason } from "./pipelineMaturity";
import { useRepoFileWindow } from "./RepoFileWindow";

/** The most ignored pipelines the page pulls to search through, as many as its project outline pulls of the others. */
const FETCH_CAP = 5000;

const PAGE_SIZE = 25;

const columns: Column<IgnoredPipeline>[] = [
  { id: "name", header: "Pipeline", render: (p) => <TruncatedText text={p.name} mono maxWidth={300} className="font-medium" /> },
  { id: "kind", header: "Kind", width: 150, render: (p) => <FlowKindBadge kind={p.kind} testId="repo-ignored-kind" /> },
  { id: "lifecycle", header: "Lifecycle", width: 120, render: (p) => p.lifecycle },
  { id: "path", header: "File", fill: true, floor: 120, render: (p) => <TruncatedText text={p.relativePath} mono maxWidth={900} className="text-muted-foreground" /> },
  { id: "since", header: "Ignored since", width: 140, render: (p) => <RelativeTime value={p.sinceUtc} /> },
];

/**
 * The pipelines of the repository this environment ignores, because their lifecycle has not reached the one it asks for:
 * what each is, the lifecycle its file declares and where that file is, which a click shows. Rendered only for a repository
 * that has any; the page's search narrows it with the projects above it.
 */
export function IgnoredPipelines({ repoId, required, filter }: {
  repoId: string;
  /** The lifecycle this environment asks for. */
  required: string;
  filter: string;
}) {
  const codeWindow = useRepoFileWindow();
  const query = useQuery({
    queryKey: ["repos", "ignored-pipelines", repoId],
    queryFn: () => fetchEveryPage((page, pageSize) => repoApi.ignoredPipelines(repoId, { page, pageSize }), FETCH_CAP),
  });
  const environments = useQuery({
    queryKey: ["environments"],
    queryFn: environmentApi.get,
    staleTime: Infinity,
    refetchOnWindowFocus: false,
  });

  const needle = filter.trim().toLowerCase();
  const rows = query.data?.items.filter((p) => ignoredMatches(p, needle, flowKindIdentity(p.kind).label));
  const paged = usePagedRows(rows, needle, PAGE_SIZE);
  if (rows?.length === 0) {
    return null;
  }

  return (
    <section className="flex flex-col gap-3" data-testid="repo-ignored-pipelines">
      <div className="flex flex-col gap-1">
        <SectionLink id="ignored-pipelines" name="Ignored pipelines"><h2 className="text-base font-medium">Ignored pipelines</h2></SectionLink>
        <p className="text-[13px] text-muted-foreground" data-testid="repo-ignored-reason">
          {ignoredReason(required, environments.data)}
        </p>
      </div>
      {query.isError ? (
        isApiError(query.error)
          ? <CorrelationError error={query.error} />
          : <p className="text-[13px] text-destructive">{String(query.error)}</p>
      ) : (
        <DataTable
          columns={columns}
          rows={paged.rows}
          rowKey={(p) => p.name}
          onRowClick={(p) => codeWindow.open({ repoId, path: p.relativePath, pipeline: null })}
          emptyMessage="No ignored pipelines."
          footer={rows !== undefined && rows.length > PAGE_SIZE ? <TablePager {...paged.pager} testId="repo-ignored-pager" /> : undefined}
          data-testid="repo-ignored-table"
        />
      )}
      {query.data?.capped === true && (
        <p className="text-xs text-warning">
          {`Listing the first ${query.data.items.length.toLocaleString("en-US")} of ${query.data.total.toLocaleString("en-US")} ignored pipelines.`}
        </p>
      )}
    </section>
  );
}
