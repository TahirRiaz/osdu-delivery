import { INTERFACES_FLOW } from "./global-setup";
import { expect, test } from "./helpers";

// A source that delivers several interfaces (osdu/docs/reference/concepts/gui.md, A delivery flow's page). Each
// interface has its own ledger, so its submissions and what acts on its records are one interface's: the source's page says
// which, lists them in the order a run takes them, and lets an operator switch. Its records are searched in every
// interface together until one is picked, as the Records page searches every flow's.

test.describe.serial("interfaces", () => {
  test("a source lists its interfaces, and its records are searched in all of them until one is picked", async ({ adminPage }) => {
    await adminPage.getByTestId("nav-pipelines").click();
    await adminPage.getByTestId("filter-name").fill(INTERFACES_FLOW);
    await adminPage.getByTestId("repo-pipeline").filter({ hasText: INTERFACES_FLOW }).first().click();
    await expect(adminPage.getByTestId("page-pipeline-detail")).toBeVisible();

    // The Delivery tab opens on the source: the counts of every interface, then the interfaces themselves.
    await expect(adminPage.getByTestId("delivery-stats")).toBeVisible({ timeout: 30_000 });
    const interfaces = adminPage.getByTestId("delivery-interfaces-table");
    await expect(interfaces).toBeVisible();
    // By row: an interface's name appears in its own row and in the rows of the interfaces that wait for it.
    await expect(interfaces.getByTestId("table-row").filter({ hasText: "wellbores" }).first()).toBeVisible();
    await expect(interfaces.getByTestId("table-row").filter({ hasText: "welllogs" }).first()).toBeVisible();
    // The third interface declares files, so its route follows from that and is shown as the file route.
    const documents = interfaces.getByTestId("table-row").filter({ hasText: "documents" });
    await expect(documents).toContainText("Document@1.0.0");
    await expect(documents).toContainText("file");
    // The well logs declare `after: [wellbores]`, so they run after them and the table says what each waits for.
    const logs = interfaces.getByTestId("table-row").filter({ hasText: "welllogs" });
    await expect(logs).toContainText("WellLog@1.4.0");
    await expect(logs).toContainText("wellbores");
    await expect(interfaces.getByTestId("table-row").filter({ hasText: "wellbores" }).first()).toContainText("Wellbore@1.0.0");

    // The picker names the interface every other view is about.
    const picker = adminPage.getByTestId("delivery-interface-picker");
    await expect(picker).toBeVisible();
    await expect(adminPage.getByTestId("delivery-interface-select")).toContainText("wellbores");

    // The Records tab opens on every interface's records, read through the Records page's own lookup narrowed to the source.
    const pipelineId = new URL(adminPage.url()).pathname.split("/").at(-1)!;
    const across = (url: URL) => url.pathname === "/api/v1/delivery/records" && url.searchParams.get("pipelineId") === pipelineId;
    const opened = adminPage.waitForResponse((response) => across(new URL(response.url())));
    await adminPage.getByTestId("pipeline-tabs").getByRole("tab", { name: /records/i }).click();
    expect((await opened).status()).toBe(200);
    await expect(adminPage.getByTestId("delivery-records-search")).toBeVisible();
    await expect(adminPage.getByTestId("delivery-records-table")).toBeVisible();
    await expect(adminPage.getByTestId("delivery-interface-select")).toContainText("All interfaces");

    // A term is searched in all of them, kept in the address, and an answer with none says how a term matches.
    const searched = adminPage.waitForResponse((response) => {
      const url = new URL(response.url());
      return across(url) && url.searchParams.get("search") === "NO-SUCH-LOG";
    });
    await adminPage.getByTestId("delivery-records-search").fill("NO-SUCH-LOG");
    expect((await searched).status()).toBe(200);
    await expect(adminPage).toHaveURL(/q=NO-SUCH-LOG/);
    await expect(adminPage.getByTestId("delivery-records-table")).toContainText(/No record starts with that/);

    // Picking an interface keeps the search and carries the choice in the URL, so the view is a link an operator can send on.
    const narrowed = adminPage.waitForResponse((response) => {
      const url = new URL(response.url());
      return url.pathname === `/api/v1/delivery/flows/${pipelineId}/records` && url.searchParams.get("interface") === "welllogs" && url.searchParams.get("search") === "NO-SUCH-LOG";
    });
    await adminPage.getByTestId("delivery-interface-select").click();
    await adminPage.getByRole("option", { name: "welllogs" }).click();
    expect((await narrowed).status()).toBe(200);
    await expect(adminPage).toHaveURL(/interface=welllogs/);
    await expect(adminPage.getByTestId("delivery-records-search")).toHaveValue("NO-SUCH-LOG");
    await expect(adminPage.getByTestId("delivery-records-table")).toBeVisible();

    // And back to all of them, then to one again for the views that are about one.
    await adminPage.getByTestId("delivery-interface-select").click();
    await adminPage.getByRole("option", { name: "All interfaces" }).click();
    await expect(adminPage).not.toHaveURL(/interface=/);
    await adminPage.getByTestId("delivery-interface-select").click();
    await adminPage.getByRole("option", { name: "welllogs" }).click();
    await expect(adminPage).toHaveURL(/interface=welllogs/);

    // The submissions of that interface answer the same way.
    await adminPage.getByTestId("pipeline-tabs").getByRole("tab", { name: /submissions/i }).click();
    await expect(adminPage.getByTestId("delivery-submissions-table")).toBeVisible();
  });
});
