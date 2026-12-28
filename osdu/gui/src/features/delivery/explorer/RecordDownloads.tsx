import { useMutation } from "@tanstack/react-query";
import { Download, FileDown, Loader2 } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { IconAction } from "@/components/IconAction";
import { downloadBlob, downloadFileName } from "@/lib/download";
import { explorerApi } from "../../../api/explorer";
import { failureText } from "../answers";
import { idParts } from "../osduRecordModel";
import { curvesOf, fileDatasetOf } from "./explorerDownloads";

/** Opens `url` beside this page, where the browser saves the file it answers with; this page never learns the outcome. */
function openBeside(url: string): void {
  const anchor = document.createElement("a");
  anchor.href = url;
  anchor.target = "_blank";
  anchor.rel = "noopener noreferrer";
  document.body.appendChild(anchor);
  anchor.click();
  anchor.remove();
}

/**
 * Asks for the link to a dataset's file and opens it. A browser opens a page only while it still counts the click as the
 * reader's, so where the link took longer than that, the toast holds it for a click of its own.
 */
function useFileDownload(partition: string | null, id: string) {
  return useMutation({
    mutationFn: () => explorerApi.file(partition, id),
    onSuccess: ({ answer }) => {
      if (navigator.userActivation?.isActive === false) {
        toast.success("The file is ready to download.", { action: { label: "Download", onClick: () => openBeside(answer.url) }, duration: 60_000 });
      } else {
        openBeside(answer.url);
      }
    },
    onError: (error) => toast.error(failureText(error)),
  });
}

/** Beside a value that names a dataset of one file: downloads the file. Nothing beside any other value. */
export function DownloadFileMark({ partition, value }: { partition: string | null; value: unknown }) {
  const id = fileDatasetOf(value);
  return id === null ? null : <DownloadFileIcon partition={partition} id={id} />;
}

function DownloadFileIcon({ partition, id }: { partition: string | null; id: string }) {
  const file = useFileDownload(partition, id);
  return (
    <IconAction
      label="Download the file"
      icon={file.isPending ? <Loader2 className="animate-spin" /> : <FileDown />}
      disabled={file.isPending}
      onClick={(event) => {
        // The value may sit on a row that opens something of its own.
        event.stopPropagation();
        file.mutate();
      }}
      data-testid="explorer-file-download"
    />
  );
}

/** What of a record in view downloads beside the record itself: a dataset's file, or the curves the DDMS holds for the version shown. */
export function RecordDownloads({ partition, id, version, record }: {
  partition: string | null;
  id: string;
  version: number | null;
  record: Record<string, unknown>;
}) {
  const dataset = fileDatasetOf(id);
  if (dataset !== null) {
    return <DownloadFileButton partition={partition} id={dataset} />;
  }

  const called = version === null ? null : curvesOf(id, record);
  return called === null || version === null ? null : <DownloadCurvesButton partition={partition} id={id} version={version} called={called} />;
}

function DownloadFileButton({ partition, id }: { partition: string | null; id: string }) {
  const file = useFileDownload(partition, id);
  return (
    <DownloadButton
      label="Download file"
      title="Download the file this record describes, straight from where OSDU keeps it"
      pending={file.isPending}
      onClick={() => file.mutate()}
      testId="explorer-record-file"
    />
  );
}

function DownloadCurvesButton({ partition, id, version, called }: { partition: string | null; id: string; version: number; called: string }) {
  const curves = useMutation({
    mutationFn: () => explorerApi.curves(partition, id, version),
    onSuccess: (file) => {
      const parts = idParts(id);
      downloadBlob(downloadFileName([parts.type, parts.unique, String(version)], "parquet"), file);
    },
    onError: (error) => toast.error(failureText(error)),
  });
  return (
    <DownloadButton
      label={`Download ${called}`}
      title={`Download the ${called} the Wellbore DDMS holds for this version, as a Parquet file`}
      pending={curves.isPending}
      onClick={() => curves.mutate()}
      testId="explorer-record-curves"
    />
  );
}

function DownloadButton({ label, title, pending, onClick, testId }: { label: string; title: string; pending: boolean; onClick: () => void; testId: string }) {
  return (
    <Button variant="outline" size="sm" className="h-7" title={title} disabled={pending} onClick={onClick} data-testid={testId}>
      {pending ? <Loader2 className="animate-spin" /> : <Download />}
      {label}
    </Button>
  );
}
