import { E2E } from "../playwright.config";
import { DELIVERY_FLOW } from "./global-setup";
import { expect, test } from "./helpers";

// A flow's own check of its rows, from its Issues tab (osdu/docs/reference/concepts/gui.md, Issues): the path an operator
// walks from what is wrong to where it comes from. The Findings view offers a check of the rows; the Check view runs the
// mapping's dry run on the flow's rows, pinned to the flow, says what came of it, and an attribute it found failing says
// why and what to do. The check is the flow's address: a link naming an attribute opens the view on it and checks it.
//
// Nothing here reaches an OSDU, and nothing is delivered: the dry run reads the stand-in, which holds a schema of the kind
// for as long as the spec runs.

const LOG_KIND = "osdu:wks:work-product-component--WellLog:1.4.0";

/** What the stand-in's Schema service holds for the well log's kind: a name that starts with "WellDB ", which no sample log's does. */
const LOG_SCHEMA = {
  $schema: "http://json-schema.org/draft-07/schema#",
  "x-osdu-schema-source": LOG_KIND,
  type: "object",
  required: ["kind", "acl", "legal"],
  properties: {
    kind: { type: "string" },
    data: { type: "object", properties: { Name: { type: "string", pattern: "^WellDB " } } },
  },
};

test.describe.serial("a flow's check of its rows, from its Issues tab", () => {
  test.beforeAll(async ({ playwright }) => {
    const standIn = await playwright.request.newContext();
    try {
      expect((await standIn.put(`${E2E.osdu.OSDU_URL}/__e2e/schemas`, { data: { id: LOG_KIND, schema: LOG_SCHEMA } })).ok()).toBe(true);
    } finally {
      await standIn.dispose();
    }
  });

  test.afterAll(async ({ playwright }) => {
    const standIn = await playwright.request.newContext();
    try {
      await standIn.delete(`${E2E.osdu.OSDU_URL}/__e2e/schemas`);
    } finally {
      await standIn.dispose();
    }
  });

  test("Findings offers a check of the rows, which says by attribute what fails, why and what to do", async ({ adminPage }) => {
    test.setTimeout(300_000);
    await adminPage.getByTestId("nav-pipelines").click();
    await adminPage.getByTestId("filter-name").fill(DELIVERY_FLOW);
    await adminPage.getByTestId("repo-pipeline").filter({ hasText: DELIVERY_FLOW }).first().click();
    await expect(adminPage.getByTestId("page-pipeline-detail")).toBeVisible();
    await adminPage.getByTestId("pipeline-tabs").getByRole("tab", { name: /issues/i }).click();
    await expect(adminPage.getByTestId("issues-views")).toBeVisible({ timeout: 30_000 });

    // Findings is what the deliveries' checks found; whatever it lists, it offers the mapping's check of the rows as they are now.
    await adminPage.getByTestId("issues-view-findings").click();
    await expect(adminPage).toHaveURL(/view=findings/);
    const checkRows = adminPage.getByTestId("findings-check-rows").first();
    await expect(checkRows).toBeVisible({ timeout: 30_000 });
    await checkRows.click();

    // The Check view opens on the flow's own mapping and runs the dry run of its rows; the address forgets the request once it is made.
    await expect(adminPage).toHaveURL(/view=check/);
    const check = adminPage.getByTestId("flow-check");
    await expect(check).toBeVisible({ timeout: 30_000 });
    await expect(check.getByTestId("flow-check-mapping")).toContainText("WellLog@1.4.0");
    await expect(check.getByTestId("dry-run-verdict")).toContainText("Nothing was sent", { timeout: 240_000 });
    await expect(adminPage).not.toHaveURL(/check=/);
    // Pinned to the flow: there is no other flow's rows to pick.
    await expect(check.getByTestId("value-check-flow")).toHaveCount(0);

    // Attribute by attribute: the attributes the run found failing, and of one of them what is wrong and what to do.
    const properties = check.getByTestId("delivery-mapping-coverage");
    await expect(properties.getByTestId("value-check-summary")).toBeVisible({ timeout: 30_000 });
    await properties.getByTestId("templates-view-show-failing").click();
    const failing = properties.locator('[data-testid^="templates-view-variable-"]').last();
    const attribute = ((await failing.getAttribute("data-testid")) ?? "").replace("templates-view-variable-", "");
    expect(attribute).toMatch(/^osdu\./);
    await failing.click();
    await properties.getByTestId("templates-view-properties-tab-data").click();
    await expect(properties.getByTestId("value-check-finding").first().getByTestId("value-check-finding-explained-fixes")).toBeVisible({ timeout: 30_000 });

    // What the check found stays while the reader looks at the other views.
    await adminPage.getByTestId("issues-view-blocked").click();
    await expect(adminPage.getByTestId("flow-check")).toHaveCount(0);
    await adminPage.getByTestId("issues-view-check").click();
    await expect(adminPage.getByTestId("flow-check").getByTestId("dry-run-verdict")).toContainText("Nothing was sent");

    // A link naming an attribute, as a finding's Check it now makes, opens the view on it and checks it alone.
    const address = new URL(adminPage.url());
    address.searchParams.set("view", "check");
    address.searchParams.set("check", attribute);
    await adminPage.goto(address.toString());
    const linked = adminPage.getByTestId("flow-check");
    await expect(linked.getByTestId("templates-view-properties-path")).toContainText(attribute, { timeout: 60_000 });
    await expect(linked.getByTestId("templates-view-properties-tab-data")).toHaveAttribute("data-state", "active");
    await expect(linked.getByTestId("value-check-finding").first()).toBeVisible({ timeout: 240_000 });
    await expect(adminPage).not.toHaveURL(/check=/);
  });
});
