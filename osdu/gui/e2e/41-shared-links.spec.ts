import type { Page } from "@playwright/test";
import { E2E } from "../playwright.config";
import { DELIVERY_FLOW } from "./global-setup";
import { expect, FIRST_PAGE_MS, test } from "./helpers";

// A link someone sends: what the page is called where the link is pasted, that it opens the page as the sender saw it (the
// tab, the partition, the card), and that signing in on the way loses none of it.

/** Opens the fixture's delivery flow from the pipelines list, and answers its page's path. */
async function openFlow(page: Page): Promise<string> {
  await page.getByTestId("nav-pipelines").click();
  await page.getByTestId("filter-name").fill(DELIVERY_FLOW);
  await page.getByTestId("repo-pipeline").filter({ hasText: DELIVERY_FLOW }).first().click();
  await expect(page.getByTestId("page-pipeline-detail")).toBeVisible({ timeout: FIRST_PAGE_MS });
  return new URL(page.url()).pathname;
}

/** What `copy` puts on the clipboard, in both forms. The browser writes the machine's own, so what it held is put back. */
async function copied(page: Page, copy: () => Promise<void>): Promise<{ html: string; text: string }> {
  await page.context().grantPermissions(["clipboard-read", "clipboard-write"]);
  const held = await page.evaluate(() => navigator.clipboard.readText().catch(() => ""));
  try {
    await copy();
    await expect(page.getByText("Link copied.")).toBeVisible();
    return await page.evaluate(async () => {
      const [item] = await navigator.clipboard.read();
      const read = async (type: string) => (await item.getType(type)).text();
      return { html: await read("text/html"), text: await read("text/plain") };
    });
  } finally {
    await page.evaluate((text) => navigator.clipboard.writeText(text), held);
  }
}

test.describe("shared links", () => {
  test("a page is called what it shows, the open tab included, and its copied link opens it so", async ({ adminPage, context }) => {
    const path = await openFlow(adminPage);
    await expect(adminPage).toHaveTitle(`${DELIVERY_FLOW} \u00b7 OSDU Delivery`);

    await adminPage.getByTestId("pipeline-tabs").getByRole("tab", { name: "Runs" }).click();
    await expect(adminPage).toHaveTitle(`${DELIVERY_FLOW} \u00b7 Runs \u00b7 OSDU Delivery`);
    await expect(adminPage).toHaveURL(/[?&]tab=runs(&|$)/);

    // A chat or a mail takes the link with its name, and an address bar the address.
    const link = await copied(adminPage, () => adminPage.getByTestId("copy-page-link").click());
    expect(new URL(link.text).pathname).toBe(path);
    expect(new URL(link.text).searchParams.get("tab")).toBe("runs");
    expect(link.html).toContain(`>${DELIVERY_FLOW} \u00b7 Runs \u00b7 OSDU Delivery</a>`);

    const opened = await context.newPage();
    await opened.addInitScript((session) => window.sessionStorage.setItem("sqlflow.session", session),
      await adminPage.evaluate(() => window.sessionStorage.getItem("sqlflow.session") ?? ""));
    await opened.goto(link.text);
    await expect(opened.getByTestId("pipeline-tabs").getByRole("tab", { name: "Runs" })).toHaveAttribute("aria-selected", "true", { timeout: FIRST_PAGE_MS });
    await expect(opened).toHaveTitle(`${DELIVERY_FLOW} \u00b7 Runs \u00b7 OSDU Delivery`);
  });

  test("a card's own link opens the page on the card, lit up", async ({ adminPage }) => {
    const card = adminPage.getByTestId("runs-by-state-card");
    await card.hover();
    const link = await copied(adminPage, () => adminPage.getByTestId("section-link-runs-by-state").click());
    expect(link.text).toBe(`${E2E.guiBaseUrl}/#runs-by-state`);
    expect(link.html).toContain(">Runs by state \u00b7 ");

    // A short window, so the card is out of view until the link brings it in.
    await adminPage.setViewportSize({ width: 1100, height: 520 });
    await adminPage.goto("/insights");
    await expect(adminPage.getByTestId("page-insights")).toBeVisible({ timeout: FIRST_PAGE_MS });
    await adminPage.goto(link.text);
    await expect(card).toHaveAttribute("data-section-arrived", "", { timeout: FIRST_PAGE_MS });
    await expect(card).toBeInViewport({ ratio: 0.5 });
    await expect(card).not.toHaveAttribute("data-section-arrived", "");
    // What loads above it afterwards does not push it out again.
    await expect(card).toBeInViewport({ ratio: 0.5 });
  });

  test("signing in on the way keeps the tab and the card", async ({ page }) => {
    await page.goto("/settings/notifications?from=mail#recent-deliveries");
    await expect(page).toHaveURL(/\/login\?returnTo=/, { timeout: FIRST_PAGE_MS });
    await expect(page).toHaveTitle("Sign in \u00b7 OSDU Delivery");
    await page.getByLabel("Username").fill(E2E.adminUsername);
    await page.getByLabel("Password").fill(E2E.adminPassword);
    await page.getByRole("button", { name: /sign in/i }).click();
    await expect(page).toHaveURL(`${E2E.guiBaseUrl}/settings/notifications?from=mail#recent-deliveries`, { timeout: FIRST_PAGE_MS });
    await expect(page.locator("[data-section-arrived]")).toContainText("Recent deliveries", { timeout: FIRST_PAGE_MS });
  });

  test("a link opens in the partition it was copied in, and the title bar's choice goes into every open page's address", async ({ adminPage }) => {
    // A second partition beside the estate's own, so there is another one to be in.
    await adminPage.route(/\/api\/v1\/delivery\/partitions(\?|$)/, async (route) => {
      const response = await route.fetch();
      const body: unknown = await response.json();
      const rows = Array.isArray(body) ? body as Record<string, unknown>[] : (body as { partitions: Record<string, unknown>[] }).partitions;
      const own = rows.find((row) => row.name === E2E.osdu.OSDU_DATA_PARTITION);
      rows.push({ ...own, name: "elsewhere", isDefault: false });
      await route.fulfill({ response, json: body });
    });

    const current = adminPage.getByTestId("osdu-partition-current");
    await adminPage.goto("/delivery/records?partition=elsewhere");
    await expect(current).toHaveText("elsewhere", { timeout: FIRST_PAGE_MS });

    // A page opened from the menu names the partition in view, so what is copied from it does.
    await adminPage.getByTestId("nav-delivery-activity").click();
    await expect(adminPage).toHaveURL(/\/delivery\/activity\?partition=elsewhere$/);

    // Another one picked goes into this page's address, and into the one the page left open goes back to.
    await adminPage.getByTestId("osdu-partition-switcher").click();
    await adminPage.getByTestId(`osdu-partition-option-${E2E.osdu.OSDU_DATA_PARTITION}`).click();
    await expect(adminPage).toHaveURL(/\/delivery\/activity\?partition=dev$/);
    await adminPage.getByRole("tablist", { name: "Open pages" }).getByRole("tab", { name: "Records" }).click();
    await expect(adminPage).toHaveURL(/\/delivery\/records\?partition=dev$/);
    await expect(current).toHaveText("dev");

    // A partition the catalog does not know is no one's to work in: the page opens in the default and says so.
    await adminPage.goto("/delivery/records?q=welldb&partition=gone");
    await expect(adminPage).toHaveURL(/\/delivery\/records\?q=welldb&partition=dev$/, { timeout: FIRST_PAGE_MS });
    await expect(current).toHaveText("dev");
  });

  test("the page a crawler reads names the product and its picture without signing in", async ({ request }) => {
    const answer = await request.get(`${E2E.guiBaseUrl}/pipelines`);
    const html = await answer.text();
    expect(html).toContain('<meta property="og:title" content="OSDU Delivery"');
    const image = /<meta property="og:image" content="([^"]+)"/.exec(html)?.[1];
    expect(image).toBe("/brand/link-preview.png");
    const picture = await request.get(`${E2E.guiBaseUrl}${image}`);
    expect(picture.headers()["content-type"]).toContain("image/png");
  });
});
