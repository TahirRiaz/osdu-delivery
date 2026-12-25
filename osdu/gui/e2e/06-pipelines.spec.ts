import { DELIVERY_FLOW } from "./global-setup";
import { stageWellLogRecords } from "./delivery-cli";
import { expect, expectRecordsWorkbook, test } from "./helpers";

// The pipeline catalog for a delivery flow: the module's Delivery tab and the platform's own read-only tabs beside
// it. A delivery flow opens on its Delivery tab, where the stats strip and the flow-level actions live. What kind of
// flow it is reads everywhere the flow is shown: its row in the tree, its page's header, and its workbench tab.

test.describe.serial("pipelines", () => {
  test("the lifecycle filter lists the flows that have come exactly that far", async ({ adminPage }) => {
    // The fixture's delivery flow names no lifecycle, so it is development, and a link to production leaves it out.
    const row = adminPage.getByTestId("repo-pipeline").filter({ hasText: DELIVERY_FLOW }).first();
    await adminPage.goto("/pipelines?lifecycle=development");
    await expect(adminPage.getByTestId("filter-lifecycle")).toHaveText("development");
    await expect(row).toBeVisible({ timeout: 30_000 });

    await adminPage.goto("/pipelines?lifecycle=production");
    await expect(adminPage.getByTestId("filter-lifecycle")).toHaveText("production");
    await expect(adminPage.getByTestId("pipelines-empty").or(adminPage.getByTestId("pipelines-repos"))).toBeVisible({ timeout: 30_000 });
    await expect(row).toHaveCount(0);

    // Picking one here drops the link's, so the address and the dropdown agree.
    await adminPage.getByTestId("filter-lifecycle").click();
    await adminPage.getByRole("option", { name: "all lifecycles" }).click();
    await expect(adminPage).not.toHaveURL(/[?&]lifecycle=/);
    await expect(adminPage.getByTestId("filter-lifecycle")).toHaveText("all lifecycles");
  });

  test("pipeline detail names its kind and shows the delivery, records, YAML, runs and schedules tabs", async ({ adminPage }) => {
    await adminPage.getByTestId("nav-pipelines").click();
    // The folder tree starts collapsed; a search expands it and surfaces the flow row.
    await adminPage.getByTestId("filter-name").fill(DELIVERY_FLOW);
    const row = adminPage.getByTestId("repo-pipeline").filter({ hasText: DELIVERY_FLOW }).first();
    // The row names its kind as the module describes it, not by the flowType value alone.
    await expect(row.getByTestId("repo-pipeline-kind")).toHaveText("Delivery");
    await expect(row.getByTestId("repo-pipeline-kind")).toHaveAttribute("data-kind", "delivery");
    await row.click();
    await expect(adminPage.getByTestId("page-pipeline-detail")).toBeVisible();

    // The kind leads the header: its tile before the flow's name and its name under it. The workbench tab wears the same
    // icon, so pipelines of several kinds open side by side read apart.
    await expect(adminPage.getByTestId("pipeline-kind")).toHaveAttribute("data-kind", "delivery");
    await expect(adminPage.getByTestId("pipeline-kind-label")).toHaveText("Delivery flow");
    await expect(adminPage.getByRole("tablist", { name: "Open pages" }).getByRole("tab", { selected: true })
      .locator("svg[data-kind='delivery']")).toBeVisible();

    const tabs = adminPage.getByTestId("pipeline-tabs");
    // A delivery flow opens on its Delivery tab: the stats strip and the flow-level actions.
    await expect(adminPage.getByTestId("delivery-stats")).toBeVisible({ timeout: 30_000 });
    await expect(adminPage.getByTestId("delivery-probe")).toBeVisible();

    await tabs.getByRole("tab", { name: /records/i }).click();
    await expect(adminPage.getByTestId("delivery-records-search")).toBeVisible();

    await tabs.getByRole("tab", { name: /yaml/i }).click();
    await expect(adminPage.getByTestId("pipeline-yaml")).toBeVisible();
    // Monaco renders the synced document: the flow name from the fixture YAML is on screen.
    await expect(adminPage.getByTestId("pipeline-yaml").getByText(DELIVERY_FLOW).first())
      .toBeVisible({ timeout: 30_000 });

    // The Definition tab would show the YAML tab's document again as JSON, so the kind hides it.
    await expect(tabs.getByRole("tab", { name: /definition/i })).toHaveCount(0);

    await tabs.getByRole("tab", { name: /runs/i }).click();
    await expect(adminPage.getByTestId("table-row").first()).toBeVisible({ timeout: 30_000 });

    await tabs.getByRole("tab", { name: /schedules/i }).click();
    await expect(adminPage.getByTestId("paged-table").first()).toBeVisible();
  });

  test("records are redelivered from the Records tab through one dialog, which asks first what bringing them up to date sends", async ({ adminPage }) => {
    // The flow's records are what the dialog acts on, and the earlier specs only plan, which stages none: the spec stages
    // them itself (an intake renders and stages every record of the scope, and sends nothing), so it holds on a first
    // run of the flow as on any later one.
    test.setTimeout(600_000);
    expect(stageWellLogRecords()).toContain("record(s)");

    await adminPage.getByTestId("nav-pipelines").click();
    await adminPage.getByTestId("filter-name").fill(DELIVERY_FLOW);
    await adminPage.getByTestId("repo-pipeline").filter({ hasText: DELIVERY_FLOW }).first().click();
    await expect(adminPage.getByTestId("page-pipeline-detail")).toBeVisible();

    // The overview offers it for every delivered record.
    await expect(adminPage.getByTestId("delivery-redeliver-all")).toBeVisible({ timeout: 30_000 });

    // A ticked record: the dialog opens over the Records tab and names it.
    await adminPage.getByTestId("pipeline-tabs").getByRole("tab", { name: /records/i }).click();
    await adminPage.getByTestId("delivery-records-table").getByTestId("row-select").first().check({ timeout: 30_000 });
    await adminPage.getByTestId("delivery-redeliver-selected").click();
    const dialog = adminPage.getByTestId("redeliver-dialog");
    await expect(dialog).toBeVisible();
    await expect(adminPage.getByTestId("redeliver-selection")).toContainText("One record");

    // Bringing it up to date is offered first, and its check says why there is nothing to check: OSDU holds none of it.
    await expect(adminPage.getByTestId("redeliver-mode-uptodate")).toHaveAttribute("aria-checked", "true");
    await expect(adminPage.getByTestId("redeliver-mode-again")).toHaveAttribute("aria-checked", "false");
    await expect(adminPage.getByTestId("redeliver-preview-error")).toContainText("nothing to bring up to date", { timeout: 30_000 });

    // Sending again offers the parts the flow's route sends: a ddms route sends the record and its bulk data.
    await adminPage.getByTestId("redeliver-mode-again").click();
    await expect(adminPage.getByTestId("redeliver-part-record")).toBeVisible({ timeout: 30_000 });
    await expect(adminPage.getByTestId("redeliver-part-bulk")).toBeVisible();
    await expect(adminPage.getByTestId("redeliver-part-files")).toHaveCount(0);
    await expect(adminPage.getByTestId("redeliver-confirm")).toHaveText(/Send again/);
    await expect(adminPage.getByTestId("redeliver-mode-again")).toHaveAttribute("aria-checked", "true");
    await expect(adminPage.getByTestId("redeliver-again-warning")).toContainText("whether it changed or not");

    await adminPage.getByTestId("redeliver-cancel").click();
    await expect(dialog).toHaveCount(0);

    // Every record matching no filter: the dialog asks for all of them by name, since the API acts on every record only
    // when told so. Its check answers what bringing them up to date would find (OSDU holds none of them here), where a
    // request naming no records would be refused.
    await adminPage.getByTestId("delivery-records-table").getByTestId("row-select").first().check();
    await adminPage.getByTestId("delivery-select-all-matching").click();
    await expect(adminPage.getByTestId("delivery-selection-count")).toContainText("matching records selected");
    const check = adminPage.waitForRequest((request) => request.method() === "POST" && request.url().includes("/rerender/preview"));
    await adminPage.getByTestId("delivery-redeliver-selected").click();
    expect((await check).postDataJSON()).toMatchObject({ all: true });
    await expect(dialog).toBeVisible();
    await expect(adminPage.getByTestId("redeliver-preview-error")).toContainText("nothing to bring up to date", { timeout: 30_000 });
    await adminPage.getByTestId("redeliver-cancel").click();
    await expect(dialog).toHaveCount(0);
  });

  test("the dialog asks once what bringing records up to date would send, and keeps the answer while the flow's runs move on", async ({ adminPage }) => {
    // The plan run the check queues is a run of the flow, and the page reads the flow's views again whenever one of its runs
    // moves on. The check is still asked once for each opening, and its answer stays. The flow's staged records are not
    // delivered, so the check and its plan run are stubbed, and the plan run moves on in the flow's listing, as a real one
    // would, only once the dialog is open.
    const plan = "0193f2a4-0000-7000-8000-00000000c0de";
    let previews = 0;
    let open = false;
    let listedOpen = 0;
    let template: string | null = null;
    await adminPage.route("**/api/v1/delivery/flows/*/rerender/preview**", (route) => {
      previews += 1;
      return route.fulfill({ status: 202, json: { runId: plan, checked: 1, selected: 1, selectedCapped: false } });
    });
    await adminPage.route(/\/api\/v1\/runs\?.*pipelineId=/, async (route) => {
      const response = await route.fetch();
      const body = await response.json() as { items: Record<string, unknown>[] };
      const real = body.items[0];
      if (real === undefined) {
        return route.fulfill({ response });
      }

      template = String(real.runId);
      if (open) {
        listedOpen += 1;
      }

      // Running until the dialog has been open for a listing, then done: a move the page follows.
      const status = open && listedOpen > 1 ? "succeeded" : "running";
      return route.fulfill({ response, json: { ...body, items: [{ ...real, runId: plan, status, success: status === "succeeded" }, ...body.items] } });
    });
    await adminPage.route(`**/api/v1/runs/${plan}`, async (route) => {
      const response = await route.fetch({ url: route.request().url().replace(plan, template ?? plan) });
      const detail = await response.json() as Record<string, unknown>;
      return route.fulfill({
        response,
        json: {
          ...detail,
          runId: plan,
          status: "succeeded",
          success: true,
          operation: "plan",
          error: null,
          resultJson: JSON.stringify({ operation: "plan", records: 1, deliveries: 1, metadata: 1, payload: 0, skips: 0, holds: 0, blocked: 0, sample: [] }),
        },
      });
    });

    await adminPage.getByTestId("nav-pipelines").click();
    await adminPage.getByTestId("filter-name").fill(DELIVERY_FLOW);
    await adminPage.getByTestId("repo-pipeline").filter({ hasText: DELIVERY_FLOW }).first().click();
    await adminPage.getByTestId("pipeline-tabs").getByRole("tab", { name: /records/i }).click();
    await expect.poll(() => template, { timeout: 30_000 }).not.toBeNull();
    await adminPage.getByTestId("delivery-records-table").getByTestId("row-select").first().check({ timeout: 30_000 });
    await adminPage.getByTestId("delivery-redeliver-selected").click();
    await expect(adminPage.getByTestId("redeliver-preview-sends")).toContainText("1", { timeout: 30_000 });
    open = true;

    // The plan run ends in the flow's listing, and the page reads the flow's views again; the dialog asks nothing again.
    await expect.poll(() => listedOpen, { timeout: 30_000 }).toBeGreaterThanOrEqual(3);
    await expect(adminPage.getByTestId("redeliver-preview")).toBeVisible();
    expect(previews).toBe(1);

    // Opened again, it asks again, once.
    await adminPage.getByTestId("redeliver-cancel").click();
    await expect(adminPage.getByTestId("redeliver-dialog")).toHaveCount(0);
    await adminPage.getByTestId("delivery-redeliver-selected").click();
    await expect(adminPage.getByTestId("redeliver-preview")).toBeVisible({ timeout: 30_000 });
    expect(previews).toBe(2);
    await adminPage.getByTestId("redeliver-cancel").click();
    await adminPage.unrouteAll({ behavior: "ignoreErrors" });
  });

  test("a run an action queues opens its trace at once, which leads to the run's page and stays open there", async ({ adminPage }) => {
    await adminPage.getByTestId("nav-pipelines").click();
    await adminPage.getByTestId("filter-name").fill(DELIVERY_FLOW);
    await adminPage.getByTestId("repo-pipeline").filter({ hasText: DELIVERY_FLOW }).first().click();
    await expect(adminPage.getByTestId("page-pipeline-detail")).toBeVisible();

    // A sync sends nothing to OSDU. Its run's trace opens in the bottom panel under the action and the flow, where the
    // action left only a toast before, with the way to the run's page.
    const sync = adminPage.getByTestId("delivery-sync-all");
    await expect(sync).toBeEnabled({ timeout: 30_000 });
    await sync.click();
    const panel = adminPage.locator("section[data-testid='bottom-panel']");
    await expect(panel).toBeVisible();
    // The trace is titled by the ledger it acts on, as every action of a flow is: the flow and the partition it delivers to.
    await expect(panel).toHaveAttribute("aria-label", `Sync timelines · ${DELIVERY_FLOW} in partition dev`);
    // Closed, it would stay behind the title bar's trace indicator, which holds it already.
    await expect(adminPage.getByTestId("trace-indicator")).toBeVisible();

    await panel.getByTestId("trace-open-run").click();
    await expect(adminPage.getByTestId("page-run-detail")).toBeVisible();
    await expect(adminPage.getByTestId("run-kind")).toBeVisible();
    // On the run's own page the panel keeps the trace, and no longer offers the way to the page it is on.
    await expect(panel).toBeVisible();
    await expect(panel.getByTestId("trace-open-run")).toHaveCount(0);
  });

  test("the Records tab downloads every record its filter matches as an Excel workbook, and says why when there is none", async ({ adminPage }) => {
    test.setTimeout(600_000);
    expect(stageWellLogRecords()).toContain("record(s)");

    await adminPage.getByTestId("nav-pipelines").click();
    await adminPage.getByTestId("filter-name").fill(DELIVERY_FLOW);
    await adminPage.getByTestId("repo-pipeline").filter({ hasText: DELIVERY_FLOW }).first().click();
    await expect(adminPage.getByTestId("page-pipeline-detail")).toBeVisible();
    await adminPage.getByTestId("pipeline-tabs").getByRole("tab", { name: /records/i }).click();
    const table = adminPage.getByTestId("delivery-records-table");
    await expect(table.getByTestId("table-row").first()).toBeVisible({ timeout: 30_000 });

    // Every record the filter matches, not the page in view, named after the flow.
    const exportButton = adminPage.getByTestId("delivery-records-export");
    await expect(exportButton).toBeEnabled();
    const [workbook] = await Promise.all([adminPage.waitForEvent("download"), exportButton.click()]);
    expect(workbook.suggestedFilename().startsWith(`${DELIVERY_FLOW}-`)).toBe(true);
    expect(workbook.suggestedFilename()).toMatch(/-records\.xlsx$/);
    expectRecordsWorkbook(await workbook.path());

    // A status no record is in leaves nothing to export, and the button says so on hover rather than offering an empty file.
    await adminPage.getByTestId("delivery-records-status").click();
    await adminPage.getByRole("option", { name: "deleted" }).click();
    await expect(table.getByText(/No records match/)).toBeVisible({ timeout: 30_000 });
    await expect(exportButton).toBeDisabled();
    await expect(adminPage.getByTestId("delivery-records-export-hint")).toHaveAttribute("title", /nothing to export/);
  });

  test("a run on the Runs tab leads to the records it touched, and the Records tab says what it is narrowed to", async ({ adminPage }) => {
    // The intake that stages the records is the flow's newest run: the earlier specs plan, and a plan touches no record.
    test.setTimeout(600_000);
    expect(stageWellLogRecords()).toContain("record(s)");

    await adminPage.getByTestId("nav-pipelines").click();
    await adminPage.getByTestId("filter-name").fill(DELIVERY_FLOW);
    await adminPage.getByTestId("repo-pipeline").filter({ hasText: DELIVERY_FLOW }).first().click();
    await expect(adminPage.getByTestId("page-pipeline-detail")).toBeVisible();
    const tabs = adminPage.getByTestId("pipeline-tabs");
    await tabs.getByRole("tab", { name: /runs/i }).click();

    // A delivery run counts records, not rows: its own counts stand where SQLFlow's row and file counts stand.
    const runs = adminPage.getByTestId("paged-table").filter({ has: adminPage.getByTestId("run-records-link") });
    for (const header of ["Delivered", "Unchanged", "Held", "Failed"]) {
      await expect(runs.getByRole("columnheader", { name: header, exact: true })).toBeVisible({ timeout: 30_000 });
    }
    for (const header of ["Rows loaded", "Inserted", "Updated", "Deleted", "Files"]) {
      await expect(runs.getByRole("columnheader", { name: header, exact: true })).toHaveCount(0);
    }

    // The intake that staged the records reports what it planned: rows it found unchanged and records it held, as
    // numbers; it delivers nothing itself, so Delivered is a dash.
    const newest = runs.getByTestId("table-row").first();
    await expect(newest.getByTestId("run-list-unchanged")).toHaveText(/^\d+$/, { timeout: 30_000 });
    await expect(newest.getByTestId("run-list-held")).toHaveText(/^\d+$/);
    await expect(newest.getByTestId("run-list-delivered")).toHaveCount(0);

    // A run's row opens the run; its Records icon opens the flow's Records tab narrowed to what the run touched.
    const link = adminPage.getByTestId("run-records-link").first();
    await expect(link).toBeVisible({ timeout: 30_000 });
    const runId = await link.getAttribute("data-run");
    expect(runId).toMatch(/^[0-9a-f-]{36}$/);
    await link.click();
    await expect(tabs.getByRole("tab", { name: /records/i })).toHaveAttribute("aria-selected", "true");
    expect(new URL(adminPage.url()).searchParams.get("run")).toBe(runId);

    // The list says what it is narrowed to, inside the list: the run, a link to it, and the cross that widens the list again.
    const chip = adminPage.getByTestId("delivery-records-narrowed-run");
    await expect(chip).toBeVisible();
    await expect(chip.locator(`a[href="/runs/${runId}"]`)).toBeVisible();
    const table = adminPage.getByTestId("delivery-records-table");
    await expect(table.getByTestId("table-row").first().or(table.getByText(/was touched by run/))).toBeVisible({ timeout: 30_000 });
    await adminPage.getByTestId("delivery-records-clear-run").click();
    await expect(chip).toHaveCount(0);
    expect(new URL(adminPage.url()).searchParams.get("run")).toBeNull();
    await expect(table.getByTestId("table-row").first()).toBeVisible({ timeout: 30_000 });
  });
});
