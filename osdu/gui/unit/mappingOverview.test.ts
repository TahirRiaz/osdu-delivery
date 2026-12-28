// A mapping's overview (osdu/docs/reference/concepts/mapping-overview.md): which rows stand open, how a value's marks fall
// around the tables it passes through, why the lines run side by side, and what a reader's pointing lights.

import assert from "node:assert/strict";
import { describe, it } from "node:test";
import type { DeliverySourceTable, MappingOutline, MappingOutlineFlow, MappingOutlineNode, MappingOutlineRedirect, MappingOutlineSource } from "../src/api/mappingOutline.ts";
import {
  cardsOf, countsOf, defaultOpen, dotId, everyFolding, fieldId, foundOf, lightOfCard, lightOfField, lightOfRows, lookupOrigin, marksFor, nodeAtLine, opensTo, pathsOfHow, pathsOfSearch, propertiesOf,
  lastStepOf, readersOf, rowShowing, rowsOf, tableName, valueAt, wayOf,
} from "../src/features/delivery/overview/outlineModel.ts";
import { boundsOf, fitText, fitValue, framingOf, layoutOf, MEASURE, ZOOM } from "../src/features/delivery/overview/outlineLayout.ts";
import { linesOfPart } from "../src/features/delivery/overview/partLines.ts";

function flow(origin: string, reads: [string, string][], steps: { kind: string; lookups?: { source: string; field: string; matches?: { field: string; value: string }[] }[] }[] = []): MappingOutlineFlow {
  return {
    origin,
    summary: reads.map(([source, field]) => `${source}.${field}`).join(", "),
    literal: origin === "literal" ? "\"MD\"" : null,
    reads: reads.map(([source, field]) => ({ source, field, role: "value" })),
    steps: steps.map((step) => ({ kind: step.kind, label: step.kind, detail: "", text: step.kind, lookups: (step.lookups ?? []).map((lookup) => ({ matches: [], ...lookup })) })),
    unverified: false,
  };
}

function node(path: string, shape: MappingOutlineNode["shape"], how: MappingOutlineNode["how"], extra: Partial<MappingOutlineNode> = {}): MappingOutlineNode {
  return { path, name: path.split(".").pop()!, shape, how, required: true, assertions: [], children: [], ...extra };
}

/** A well log: an id, the access list, a copied name, a value split then looked up, and repeated curves. */
const OUTLINE: MappingOutline = {
  reference: "WellLog@1.4.0",
  kind: "osdu:wks:work-product-component--WellLog:1.4.0",
  enrichment: false,
  dataset: { system: "welldb", key: ["log_id"], identity: [], idFrom: "deliveryKey" },
  enrichments: [],
  sources: [
    { id: "dataset", kind: "record", name: "welldb", fields: [
      { name: "log_id", key: true, display: false, match: false, reads: 1 },
      { name: "elev", key: false, display: false, match: false, reads: 1 },
      { name: "label_only", key: false, display: true, match: false, reads: 0 },
      { name: "log_name", key: false, display: false, match: false, reads: 1 },
    ] },
    { id: "dataset.curves", kind: "child", name: "curves", fields: [{ name: "curve_id", key: false, display: false, match: false, reads: 1 }] },
    { id: "parameters", kind: "parameters", name: "Parameters", fields: [{ name: "aclOwner", key: false, display: false, match: false, reads: 1 }] },
    { id: "cache.Units", kind: "cache", name: "Units", fields: [] },
  ],
  record: [
    node("id", "value", "key", { flow: flow("key", [["dataset", "log_id"]], [{ kind: "key" }]) }),
    node("acl", "group", "", { children: [node("acl.owners", "value", "fixed", { flow: flow("parameter", [["parameters", "aclOwner"]]) })] }),
    node("data", "group", "", { children: [
      node("data.Name", "value", "copied", { line: 10, endLine: 10, flow: flow("column", [["dataset", "log_name"]]) }),
      node("data.Unit", "value", "lookedUp", { line: 11, endLine: 14, flow: flow("column", [["dataset", "elev"]], [{ kind: "split" }, { kind: "replace", lookups: [{ source: "cache.Units", field: "code" }] }, { kind: "ref" }]) }),
      node("data.Curves", "repeat", "", { dataset: "curves", line: 15, endLine: 20, children: [
        node("data.Curves[].CurveID", "value", "copied", { line: 17, endLine: 17, flow: flow("column", [["dataset.curves", "curve_id"]]) }),
        node("data.Curves[].Family", "choice", "lookedUp", { children: [
          node("data.Curves[].Family|1", "value", "copied", { flow: flow("column", [["dataset.curves", "curve_id"]]) }),
          node("data.Curves[].Family|2", "value", "fixed", { flow: flow("literal", []) }),
        ] }),
      ] }),
    ] }),
  ],
};

const TABLES: DeliverySourceTable[] = [
  { dataset: null, table: "OsduData.silver.WellLog", objectKey: "${env:osdu_data_db}|osdudata|silver|welllog", key: ["log_id"], join: null, columns: ["log_id", "elev", "log_name", "unused"].map((name) => ({ name, dataType: "nvarchar(50)", nullable: true })), lookups: [] },
  { dataset: "curves", table: "OsduData.silver.WellLogCurve", objectKey: "${env:osdu_data_db}|osdudata|silver|welllogcurve", key: ["log_id"], join: { log_id: "log_id" }, columns: [], lookups: [] },
];

describe("what opens", () => {
  it("starts on the record's data, one level down, each thing it nests one line", () => {
    const rows = rowsOf(OUTLINE, defaultOpen(OUTLINE));
    assert.deepEqual(rows.map((row) => row.path), ["id", "acl", "data", "data.Name", "data.Unit", "data.Curves"]);
    const curves = rows.find((row) => row.path === "data.Curves")!;
    assert.equal(curves.open, false);
    assert.equal(curves.folded, 2);
  });

  it("gives a closed row everything under it: what enters it, the tables, and the marks, counted", () => {
    const rows = rowsOf(OUTLINE, new Set());
    const data = rows.find((row) => row.path === "data")!;
    assert.deepEqual(data.reads.map((read) => read.field).sort(), ["curve_id", "elev", "log_name"]);
    assert.deepEqual(data.lookups.map((lookup) => lookup.source), ["cache.Units"]);
    assert.deepEqual(data.after.map((pill) => pill.label), ["split", "ref"]);
  });

  it("opens every level of what holds others", () => {
    assert.deepEqual([...everyFolding(OUTLINE)].sort(), ["acl", "data", "data.Curves", "data.Curves[].Family"]);
  });
});

describe("a value's marks", () => {
  const row = (path: string) => rowsOf(OUTLINE, everyFolding(OUTLINE)).find((candidate) => candidate.path === path)!;

  it("stand where a render does them: what comes before the table it passes through, then what comes after", () => {
    const unit = row("data.Unit");
    assert.deepEqual(unit.before.map((pill) => pill.label), ["split"]);
    assert.deepEqual(unit.after.map((pill) => pill.label), ["ref"]);
  });

  it("leave a table a step does the whole of to its dot", () => {
    assert.deepEqual(row("data.Unit").lookups.map((lookup) => lookup.source), ["cache.Units"]);
    assert.equal([...row("data.Unit").before, ...row("data.Unit").after].some((pill) => pill.label === "replace"), false);
  });

  it("say a closed $coalesce is the first of its alternatives", () => {
    const family = rowsOf(OUTLINE, new Set(["data", "data.Curves"])).find((candidate) => candidate.path === "data.Curves[].Family")!;
    assert.deepEqual(family.after.map((pill) => pill.label), ["first of 2"]);
    assert.equal(family.folded, 1);
  });

  it("put a condition on the line, marked as one", () => {
    const outline = { ...OUTLINE, record: [node("data.When", "value", "copied", { when: "flag = \"Y\"", flow: flow("column", [["dataset", "flag"]]) })] };
    const [when] = rowsOf(outline, new Set());
    assert.equal(when.after[0].label, "when");
    assert.equal(when.after[0].gate, true);
  });
});

/** Curves filed under a curve type found by their alias, whose entry for it may name another curve type to use; one more read by its code. */
const ALIAS = "NameAlias.AliasName";
const SET = "NameAlias.AliasNameTypeID";
const found = (field: string, redirect: MappingOutlineRedirect): MappingOutlineFlow => ({
  ...flow("cache", [["dataset.curves", "curve_id"]]),
  steps: [{ kind: "find", label: "cache", detail: "", text: "", lookups: [{ source: "cache.LogCurveType", field, matches: [{ field: ALIAS, value: "dataset.curves.curve_id" }, { field: SET, value: "'Image'", and: true }], redirect }] }],
});
const BY_ENTRY: MappingOutlineRedirect = {
  list: "NameAliasRedirect",
  entry: [{ field: "AliasName", value: ALIAS }, { field: "AliasNameType", value: SET, and: true }],
  to: [{ field: ALIAS, value: "RedirectAliasName" }, { field: SET, value: "RedirectAliasNameType", and: true }],
  detail: "The entry names the record to use.",
  text: "$redirect: { $entry: ..., $to: ... }",
};
const BY_FIELD: MappingOutlineRedirect = { entry: [], to: [{ field: "Code", value: "RedirectTo" }], detail: "", text: "$redirect: Code = RedirectTo" };
const cacheField = (name: string, extra: Partial<MappingOutlineSource["fields"][number]>) => ({ name, key: false, display: false, match: false, reads: 0, ...extra });
const REDIRECTED: MappingOutline = {
  ...OUTLINE,
  sources: [
    OUTLINE.sources[1],
    { id: "cache.LogCurveType", kind: "cache", name: "LogCurveType", fields: [
      cacheField(ALIAS, { match: true }), cacheField(SET, { match: true }), cacheField("NameAliasRedirect", { redirects: true }), cacheField("Code", { match: true }), cacheField("RedirectTo", { redirects: true }),
      cacheField("id", { reads: 1 }), cacheField("Family", { reads: 1 }),
    ] },
  ],
  record: [node("data.Curves", "repeat", "", { dataset: "curves", children: [
    node("data.Curves[].TypeID", "value", "lookedUp", { line: 2, endLine: 4, flow: found("id", BY_ENTRY) }),
    node("data.Curves[].FamilyID", "value", "lookedUp", { line: 5, endLine: 7, flow: found("Family", BY_FIELD) }),
    node("data.Curves[].CurveID", "value", "copied", { line: 8, endLine: 8, flow: flow("column", [["dataset.curves", "curve_id"]]) }),
  ] })],
};

describe("a record found that names another to use in its place", () => {
  const rows = rowsOf(REDIRECTED, everyFolding(REDIRECTED));
  const type = rows.find((row) => row.path === "data.Curves[].TypeID")!;

  it("is marked after the dot, in the words the mapping writes, and counted where the section is closed", () => {
    assert.deepEqual([type.before.length, type.after.map((pill) => [pill.label, pill.text, pill.detail])], [0, [["redirect", BY_ENTRY.text, BY_ENTRY.detail]]]);
    const [closed] = rowsOf(REDIRECTED, new Set());
    assert.deepEqual(closed.after.map((pill) => [pill.label, pill.count]), [["redirect", 2]]);
  });

  it("loops its dot back into the table, open or closed, and no other dot", () => {
    const dotsOf = (open: ReadonlySet<string>, outline: MappingOutline) => {
      const shown = rowsOf(outline, open);
      return layoutOf(shown, cardsOf(outline, open, null), shown).dots.map((dot) => [dot.row, dot.redirected]);
    };

    assert.deepEqual(dotsOf(everyFolding(REDIRECTED), REDIRECTED), [["data.Curves[].TypeID", true], ["data.Curves[].FamilyID", true]]);
    assert.deepEqual(dotsOf(new Set(), REDIRECTED), [["data.Curves", true]]);
    assert.equal(dotsOf(everyFolding(OUTLINE), OUTLINE).some(([, redirected]) => redirected), false);
  });

  it("says on its table which field names the record to use, the list an entry is read from once", () => {
    const card = cardsOf(REDIRECTED, new Set(), null).find((candidate) => candidate.id === "cache.LogCurveType")!;
    assert.deepEqual(card.fields.filter((field) => field.redirects).map((field) => field.name), ["NameAliasRedirect", "RedirectTo"]);
  });

  it("is lit from what names it, and lights it", () => {
    assert.equal(lightOfField(rows, "cache.LogCurveType", "NameAliasRedirect").rows.has("data.Curves[].TypeID"), true);
    assert.equal(lightOfField(rows, "cache.LogCurveType", "NameAliasRedirect").rows.has("data.Curves[].FamilyID"), false);
    assert.equal(lightOfField(rows, "cache.LogCurveType", "RedirectTo").rows.has("data.Curves[].FamilyID"), true);
    const light = lightOfRows(rows, new Set(["data.Curves[].TypeID"]));
    assert.deepEqual([ALIAS, SET, "NameAliasRedirect", "id", "RedirectTo"].map((field) => light.fields.has(fieldId("cache.LogCurveType", field))), [true, true, true, true, false]);
    assert.deepEqual(readersOf(REDIRECTED, "cache.LogCurveType", "NameAliasRedirect").map((reader) => reader.path), ["data.Curves[].TypeID"]);
  });

  it("is a stage of the value's way, between what is compared and what is fetched", () => {
    assert.deepEqual(wayOf(type.node.flow!).map((stage) => stage.kind), ["input", "compared", "redirected", "fetched", "written"]);
  });

  it("lights the lines of the document that write it from the field naming it", () => {
    const lines = ["Curves:", "  TypeID:", "    $findBy: ...", "    $redirect: { $entry: NameAliasRedirect.AliasName = ... }", "  FamilyID:", "    $findBy: ...", "    $redirect: Code = RedirectTo", "  CurveID: ..."];
    const part = linesOfPart(REDIRECTED, lines, { source: "cache.LogCurveType", field: "NameAliasRedirect" });
    assert.deepEqual([[...part.lit], part.first], [[2, 3, 4], 4]);
  });
});

describe("a property a redirect may give another value", () => {
  const curves = REDIRECTED.record[0];
  const also: MappingOutlineRedirect = { ...BY_ENTRY, alsoSet: [{ property: "CurveID", path: "data.Curves[].CurveID", field: "RedirectCurveID" }] };
  const outline: MappingOutline = {
    ...REDIRECTED,
    record: [{ ...curves, children: [
      { ...curves.children[0], flow: found("id", also) },
      curves.children[1],
      { ...curves.children[2], replacedBy: { path: "data.Curves[].TypeID|2", field: "RedirectCurveID" } },
    ] }],
  };
  const row = (path: string) => rowsOf(outline, everyFolding(outline)).find((candidate) => candidate.path === path)!;

  it("says so on its own line, naming the property whose redirect it is", () => {
    const { before, after } = row("data.Curves[].CurveID");
    assert.deepEqual([before, after], [[], [{
      label: "set by redirect",
      detail: "Where the redirect of TypeID follows an entry holding RedirectCurveID, that is written in place of this value.",
      text: "$alsoSet: { CurveID: RedirectCurveID }",
      count: 1,
      gate: false,
    }]]);
  });

  it("changes nothing on a line no redirect writes to, and is no redirect of its own where the section is closed", () => {
    assert.deepEqual(row("data.Curves[].FamilyID").after.map((pill) => pill.label), ["redirect"]);
    assert.deepEqual(rowsOf(outline, new Set())[0].after.map((pill) => [pill.label, pill.count]), [["redirect", 2]]);
  });

  it("is named as the item writes it", () => {
    assert.deepEqual(["data.Curves[].LogCurveTypeID|2", "data.Curves[].Inner.Name", "id", "tags['a.b']"].map(lastStepOf), ["LogCurveTypeID", "Name", "id", "['a.b']"]);
  });
});

describe("the tables", () => {
  const cards = (open: ReadonlySet<string>) => cardsOf(OUTLINE, open, TABLES);

  it("name a table as a flow does, and say what a row of it is", () => {
    const [record, curves] = cards(new Set());
    assert.deepEqual([record.title, record.subtitle, record.role], ["silver.WellLog", "OsduData", "One row, one record"]);
    assert.deepEqual([curves.title, curves.role], ["silver.WellLogCurve", "One row, one item of Curves"]);
  });

  it("read a table's name however a flow quotes it", () => {
    assert.deepEqual(tableName("[OsduData].[silver].[WellLog]"), { title: "silver.WellLog", subtitle: "OsduData" });
    assert.deepEqual(tableName("OsduData.silver.WellLog"), { title: "silver.WellLog", subtitle: "OsduData" });
    assert.deepEqual(tableName("[Osdu.Data].[silver].[Well Log]"), { title: "silver.Well Log", subtitle: "Osdu.Data" });
    assert.deepEqual(tableName("silver.WellLog"), { title: "silver.WellLog", subtitle: null });
  });

  it("fall back on what the document calls them when no flow tells", () => {
    assert.equal(cardsOf(OUTLINE, new Set(), null)[0].title, "The record table");
  });

  it("keep the key first and the rest in the order the record reads them, so the lines run side by side", () => {
    const names = cards(new Set())[0].fields.map((field) => field.name);
    assert.deepEqual(names, ["log_id", "log_name", "elev", "label_only"]);
  });

  it("hold that order whatever is open", () => {
    const names = (open: ReadonlySet<string>) => cards(open)[0].fields.map((field) => field.name);
    assert.deepEqual(names(new Set()), names(everyFolding(OUTLINE)));
  });

  it("mark what only names a record to a person, and count what the catalog holds that nothing reads", () => {
    const [record] = cards(new Set());
    assert.equal(record.fields.find((field) => field.name === "label_only")!.displayOnly, true);
    assert.deepEqual(record.unread.map((column) => column.name), ["unused"]);
  });

  it("say how many properties they reach, a $coalesce's alternatives counted as the one property", () => {
    const [record, curves, parameters, units] = cards(new Set());
    assert.equal(record.readers, 3);
    assert.equal(curves.readers, 2);
    assert.equal(parameters.readers, 1);
    assert.equal(units.readers, 1);
  });

  it("fold a child table with its repeater", () => {
    assert.equal(cards(new Set())[1].folded, true);
    assert.equal(cards(new Set(["data", "data.Curves"]))[1].folded, false);
  });

  it("give a row the columns its lookups join in, after its own, each saying where it comes from", () => {
    const lookup = {
      name: "WellCode",
      table: "OsduData.silver.WellCode",
      objectKey: "${env:osdu_data_db}|osdudata|silver|wellcode",
      join: { code: "elev" },
      columns: [
        { name: "WellCode_region", dataType: "nvarchar(50)", nullable: true },
        { name: "WellCode_UpdatedDate_DW", dataType: "datetime2", nullable: true },
      ],
    };
    const joined: DeliverySourceTable[] = [{ ...TABLES[0], columns: [...TABLES[0].columns, ...lookup.columns], lookups: [lookup] }, TABLES[1]];
    const outline: MappingOutline = {
      ...OUTLINE,
      sources: OUTLINE.sources.map((source) => (source.id === "dataset"
        ? { ...source, fields: [{ name: "WellCode_region", key: false, display: false, match: false, reads: 1 }, ...source.fields] }
        : source)),
    };
    const [record] = cardsOf(outline, new Set(), joined);
    assert.deepEqual(record.fields.map((field) => [field.name, field.lookup?.name ?? null]), [
      ["log_id", null], ["log_name", null], ["elev", null], ["label_only", null], ["WellCode_region", "WellCode"],
    ]);
    assert.equal(record.fields.at(-1)!.type, "nvarchar(50)");
    assert.deepEqual(record.lookups.map((given) => given.name), ["WellCode"]);
    assert.deepEqual(record.unread.map((column) => column.name), ["unused", "WellCode_UpdatedDate_DW"]);
    assert.equal(
      lookupOrigin(lookup),
      "Joined from silver.WellCode by lookup WellCode: the row whose code is this row's elev, or nothing when none is.",
    );
    assert.equal(
      lookupOrigin({ ...lookup, join: { region: "region_code", code: "elev" } }),
      "Joined from silver.WellCode by lookup WellCode: the row whose region is this row's region_code and whose code is this row's elev, or nothing when none is.",
    );
  });

  it("give a table of pairs, which the document names no field of, what the cache knows of it", () => {
    const named = cardsOf(OUTLINE, new Set(), TABLES, [{ name: "Units", fields: ["partition_code"], key: "source_unit" }]);
    assert.deepEqual(named[3].fields.map((field) => [field.name, field.match]), [["source_unit", true], ["partition_code", false]]);
    assert.deepEqual(cards(new Set())[3].fields.map((field) => field.name), ["key", "value"]);
  });
});

describe("the counts", () => {
  it("count a property once, however many alternatives it has, and leave out the id", () => {
    assert.deepEqual(countsOf(OUTLINE), { properties: 5, copied: 2, changed: 0, lookedUp: 2, fixed: 1, linked: 0 });
    assert.equal(propertiesOf(OUTLINE.record).some((property) => property.path.includes("|")), false);
  });
});

describe("what lights", () => {
  const rows = rowsOf(OUTLINE, everyFolding(OUTLINE));

  it("a property lights what enters it, the tables on its line, and the rows it opens under", () => {
    const light = lightOfRows(rows, new Set(["data.Unit"]));
    assert.equal(light.rows.has("data"), true);
    assert.equal(light.fields.has(fieldId("dataset", "elev")), true);
    assert.equal(light.cards.has("cache.Units"), true);
    assert.equal(light.dots.has(dotId("data.Unit", "cache.Units")), true);
    assert.equal(light.rows.has("data.Name"), false);
  });

  it("a column lights where it goes, with the tables it is looked up in on the way", () => {
    const light = lightOfField(rows, "dataset", "elev");
    assert.equal(light.rows.has("data.Unit"), true);
    assert.equal(light.dots.has(dotId("data.Unit", "cache.Units")), true);
    assert.equal(light.cards.has("cache.Units"), true);
    assert.equal(light.rows.has("data.Name"), false);
  });

  it("a table on the shelf lights the whole way: the columns looked up in it, the dot, and the property", () => {
    const light = lightOfCard(rows, "cache.Units");
    assert.equal(light.rows.has("data.Unit"), true);
    assert.equal(light.dots.has(dotId("data.Unit", "cache.Units")), true);
    assert.equal(light.fields.has(fieldId("dataset", "elev")), true);
    assert.equal(light.cards.has("dataset"), true);
    assert.equal(light.rows.has("data.Name"), false);
  });

  it("a field of a table on the shelf lights the columns looked up for it", () => {
    const light = lightOfField(rows, "cache.Units", "code");
    assert.equal(light.rows.has("data.Unit"), true);
    assert.equal(light.fields.has(fieldId("dataset", "elev")), true);
  });

  it("a table on the left lights the tables its values are looked up in", () => {
    const light = lightOfCard(rows, "dataset");
    assert.equal(light.rows.has("data.Name"), true);
    assert.equal(light.cards.has("cache.Units"), true);
    assert.equal(light.dots.has(dotId("data.Unit", "cache.Units")), true);
  });

  it("a way of filling lights its properties and opens what holds them", () => {
    const { paths, opens } = pathsOfHow(OUTLINE, "lookedUp");
    assert.deepEqual([...paths].sort(), ["data.Curves[].Family", "data.Unit"]);
    assert.deepEqual([...opens].sort(), ["data", "data.Curves"]);
  });

  it("a search finds a property by its name or by what it reads", () => {
    assert.deepEqual([...pathsOfSearch(OUTLINE, "curveid").paths], ["data.Curves[].CurveID"]);
    assert.deepEqual([...pathsOfSearch(OUTLINE, "log_name").paths], ["data.Name"]);
  });

  it("what a search found is its rows, every column they read, and the columns it found by name", () => {
    const shown = rowsOf(OUTLINE, defaultOpen(OUTLINE));
    const found = foundOf(shown, pathsOfSearch(OUTLINE, "log_name").paths, "log_name");
    assert.deepEqual([...found.rows], ["data.Name"]);
    assert.deepEqual([...found.reads], [fieldId("dataset", "log_name")]);
    assert.deepEqual([...found.fields], [fieldId("dataset", "log_name")]);
  });

  it("a property a search found under a closed row is found at that row, and a property found by its name names no column", () => {
    const shown = rowsOf(OUTLINE, defaultOpen(OUTLINE));
    const found = foundOf(shown, pathsOfSearch(OUTLINE, "curveid").paths, "curveid");
    assert.deepEqual([...found.rows], ["data.Curves"]);
    assert.equal(found.reads.has(fieldId("dataset.curves", "curve_id")), true);
    assert.equal(found.fields.size, 0);
  });
});

describe("what is wrong", () => {
  it("shows at the row that holds it, so it is seen with everything closed", () => {
    const rows = rowsOf(OUTLINE, new Set(["data"]));
    const marks = marksFor(rows, [{ path: "data.Curves[].CurveID", tone: "warning", text: "A rule" }, { path: "data.Curves[].Family", tone: "error", text: "Another" }]);
    assert.deepEqual([...marks.keys()], ["data.Curves"]);
    assert.equal(marks.get("data.Curves")!.tone, "error");
    assert.equal(marks.get("data.Curves")!.text, "A rule\nAnother");
  });

  it("takes the row's own place once that row is shown", () => {
    const rows = rowsOf(OUTLINE, everyFolding(OUTLINE));
    assert.deepEqual([...marksFor(rows, [{ path: "data.Curves[].CurveID", tone: "error", text: "A rule" }]).keys()], ["data.Curves[].CurveID"]);
  });
});

describe("what is folded", () => {
  it("is stood for by the row folding it", () => {
    const rows = rowsOf(OUTLINE, new Set(["data"]));
    assert.equal(rowShowing(rows, "data.Curves[].Family|2")?.path, "data.Curves");
    assert.equal(rowShowing(rows, "data.Name")?.path, "data.Name");
    assert.equal(rowShowing(rows, "nowhere"), null);
  });

  it("opens along the way to what is picked", () => {
    assert.deepEqual([...opensTo(OUTLINE, "data.Curves[].Family|2")], ["data", "data.Curves", "data.Curves[].Family"]);
    assert.deepEqual([...opensTo(OUTLINE, "id")], []);
  });
});

describe("the document and a record", () => {
  it("find the narrowest property a line writes", () => {
    assert.equal(nodeAtLine(OUTLINE, 17)?.path, "data.Curves[].CurveID");
    assert.equal(nodeAtLine(OUTLINE, 16)?.path, "data.Curves");
    assert.equal(nodeAtLine(OUTLINE, 3), null);
  });

  it("read a repeated value from the first item, and an alternative's from the property", () => {
    const record = { data: { Name: "A", Curves: [{ CurveID: "GR" }, { CurveID: "MD" }] } };
    assert.equal(valueAt(record, "data.Name"), "A");
    assert.equal(valueAt(record, "data.Curves[].CurveID"), "GR");
    assert.equal(valueAt(record, "data.Curves[].CurveID|2"), "GR");
    assert.equal(valueAt(record, "data.Missing.Deep"), undefined);
    assert.equal(valueAt(null, "data.Name"), undefined);
  });
});

describe("a value's way", () => {
  /** A wellbore found by its UWI, else by an alias, its id fetched and made a reference. */
  const found: MappingOutlineFlow = {
    origin: "find",
    summary: "lookup.wellbore.id",
    reads: [
      { source: "dataset", field: "wellbore_uwi", role: "match" },
      { source: "dataset", field: "status", role: "condition" },
    ],
    steps: [
      { kind: "find", label: "cache", detail: "Each line is tried in turn.", text: "lookup.wellbore.id", lookups: [{ source: "cache.Wellbore", field: "id", matches: [
        { field: "FacilityName", value: "dataset.wellbore_uwi" },
        { field: "NameAliases.AliasName", value: "dataset.wellbore_uwi" },
        { field: "Kind", value: "'wellbore'" },
      ] }] },
      { kind: "ref", label: "ref", detail: "", text: "ref", lookups: [] },
    ],
    unverified: false,
  };

  it("goes from what enters, through what a lookup compares and fetches, to the property", () => {
    const stages = wayOf(found);
    assert.deepEqual(stages.map((stage) => stage.kind), ["input", "compared", "fetched", "changed", "written"]);
    const input = stages[0];
    assert.ok(input.kind === "input");
    assert.deepEqual(input.reads.map((read) => read.field), ["wellbore_uwi"], "a condition decides whether the value is written, and is no input");
  });

  it("pairs each line's field with the column it compares, or the text the document writes", () => {
    const compared = wayOf(found)[1];
    assert.ok(compared.kind === "compared");
    assert.equal(compared.lookup.source, "cache.Wellbore");
    assert.deepEqual(compared.lines.map((line) => [line.field, line.operand.text, line.operand.read?.source ?? null]), [
      ["FacilityName", "wellbore_uwi", "dataset"],
      ["NameAliases.AliasName", "wellbore_uwi", "dataset"],
      ["Kind", "'wellbore'", null],
    ]);
    assert.equal(compared.changed, false, "nothing changed the column first, so its value in the row is what is compared");
    assert.deepEqual(compared.lines.map((line) => line.and), [false, false, false], "each comparison is a line of its own, tried in turn");
  });

  it("marks a comparison that joins the one before it on a line written with and", () => {
    const together: MappingOutlineFlow = {
      ...found,
      steps: [{ kind: "find", label: "cache", detail: "", text: "cache.CurveMap.curve_type", lookups: [{ source: "cache.CurveMap", field: "curve_type", matches: [
        { field: "well", value: "dataset.well" },
        { field: "mnemonic", value: "dataset.mnemonic", and: true },
        { field: "mnemonic", value: "dataset.mnemonic" },
      ] }] }],
    };
    const compared = wayOf(together)[1];
    assert.ok(compared.kind === "compared");
    assert.deepEqual(compared.lines.map((line) => [line.field, line.and]), [["well", false], ["mnemonic", true], ["mnemonic", false]]);
  });

  it("says a value a step changed is compared as that step leaves it, and finds a child table's column", () => {
    const stages = wayOf(flow("column", [["dataset.curves", "unit"]], [
      { kind: "split" },
      { kind: "trim" },
      { kind: "replace", lookups: [{ source: "cache.UnitAlias", field: "osdu_unit", matches: [{ field: "source_unit", value: "the value" }] }] },
    ]));
    assert.deepEqual(stages.map((stage) => stage.kind), ["input", "changed", "compared", "fetched", "written"]);
    const changed = stages[1];
    assert.ok(changed.kind === "changed");
    assert.deepEqual(changed.steps.map((step) => step.kind), ["split", "trim"], "steps in a row are one stage");
    const compared = stages[2];
    assert.ok(compared.kind === "compared");
    assert.equal(compared.changed, true);
    assert.deepEqual(compared.lines.map((line) => [line.operand.text, line.operand.read]), [["the value", null]]);

    const child = wayOf(flow("find", [["dataset.curves", "mnemonic"]], [{ kind: "find", lookups: [{ source: "cache.Curves", field: "id", matches: [{ field: "Code", value: "dataset.curves.mnemonic" }] }] }]))[1];
    assert.ok(child.kind === "compared");
    assert.deepEqual(child.lines[0].operand.read, { source: "dataset.curves", field: "mnemonic", role: "value" });
  });

  it("keeps a step that reads a table without comparing anything, an id's template, a change", () => {
    const stages = wayOf(flow("column", [["dataset", "log_id"]], [{ kind: "id", lookups: [{ source: "cache.Units", field: "code" }] }]));
    assert.deepEqual(stages.map((stage) => stage.kind), ["input", "changed", "written"]);
  });

  it("starts a literal at what it writes, and a value with nothing to read at its lookup", () => {
    assert.deepEqual(wayOf(flow("literal", [])).map((stage) => stage.kind), ["input", "written"]);
    const fixed = wayOf(flow("find", [], [{ kind: "find", lookups: [{ source: "cache.Units", field: "id", matches: [{ field: "Code", value: "'m'" }] }] }]));
    assert.deepEqual(fixed.map((stage) => stage.kind), ["compared", "fetched", "written"]);
  });
});

describe("the layout", () => {
  const layout = (open: ReadonlySet<string>) => layoutOf(rowsOf(OUTLINE, open), cardsOf(OUTLINE, open, TABLES), rowsOf(OUTLINE, everyFolding(OUTLINE)));

  it("runs every row's line level, one pitch apart", () => {
    const { rows } = layout(everyFolding(OUTLINE));
    rows.slice(1).forEach((row, index) => assert.equal(row.y - rows[index].y, MEASURE.row));
  });

  it("moves things down and never sideways when a row opens", () => {
    const closed = layout(new Set());
    const opened = layout(everyFolding(OUTLINE));
    assert.equal(closed.record.x, opened.record.x);
    assert.equal(closed.width, opened.width);
    assert.ok(opened.height > closed.height);
  });

  it("gives each table on the shelf a column, and a dot where a line crosses one it reads", () => {
    const placed = layout(everyFolding(OUTLINE));
    const units = placed.cards.find((card) => card.card.id === "cache.Units")!;
    assert.equal(units.shelf, true);
    const dot = placed.dots.find((candidate) => candidate.id === dotId("data.Unit", "cache.Units"))!;
    assert.equal(dot.x, units.column);
    assert.equal(dot.y, placed.rows.find((row) => row.row.path === "data.Unit")!.y);
  });

  it("orders the shelf with the parameters first, then by the first row reading each", () => {
    const shelf = layout(new Set()).cards.filter((card) => card.shelf).map((card) => card.card.id);
    assert.deepEqual(shelf, ["parameters", "cache.Units"]);
  });

  it("draws a parameter as a dot on its row, with no line from the left", () => {
    const placed = layout(everyFolding(OUTLINE));
    assert.equal(placed.dots.some((dot) => dot.id === dotId("acl.owners", "parameters")), true);
    assert.equal(placed.wires.some((wire) => wire.row === "acl.owners"), false);
  });

  it("reaches a closed repeater with one heavy line, whatever the table holds", () => {
    const wires = layout(new Set(["data"])).wires.filter((wire) => wire.source === "dataset.curves");
    assert.equal(wires.length, 1);
    assert.equal(wires[0].heavy, true);
  });

  it("starts a child table level with what it feeds, or under the table above it where that is further down", () => {
    const placed = layout(new Set(["data"]));
    const record = placed.cards.find((card) => card.card.id === "dataset")!;
    const curves = placed.cards.find((card) => card.card.id === "dataset.curves")!;
    const repeater = placed.rows.find((row) => row.row.path === "data.Curves")!;
    assert.equal(curves.y, Math.max(record.y + record.height + MEASURE.cardGap, repeater.y - MEASURE.head / 2));
  });

  it("gives a row every mark it has room for, before counting the rest", () => {
    const unit = layout(everyFolding(OUTLINE)).rows.find((row) => row.row.path === "data.Unit")!;
    assert.deepEqual(unit.pills.map((pill) => pill.pill.label).sort(), ["ref", "split"]);
  });

  it("bounds what a search found from the column it reads to the record's edge, leaving the shelf out", () => {
    const open = everyFolding(OUTLINE);
    const placed = layout(open);
    const found = foundOf(rowsOf(OUTLINE, open), pathsOfSearch(OUTLINE, "elev").paths, "elev");
    const box = boundsOf(placed, found.rows, found.reads)!;
    const row = placed.rows.find((candidate) => candidate.row.path === "data.Unit")!;
    const column = placed.cards.find((card) => card.card.id === "dataset")!.fields.find((field) => field.field.name === "elev")!;
    assert.equal(box.x, 0);
    assert.equal(box.x + box.width, placed.record.x + placed.record.width);
    assert.equal(box.y, Math.min(row.y - MEASURE.row / 2, column.y - MEASURE.field / 2));
    assert.equal(box.y + box.height, Math.max(row.y + MEASURE.row / 2, column.y + MEASURE.field / 2));
    // data.Unit is looked up in cache.Units, on the shelf at the top of the canvas, which stays out of the box.
    const units = placed.cards.find((card) => card.card.id === "cache.Units")!;
    assert.equal(units.shelf, true);
    assert.ok(box.y >= units.y + units.height);
  });

  it("bounds nothing for a search that found nothing drawn", () => {
    assert.equal(boundsOf(layout(new Set()), new Set(["data.Unit"]), new Set()), null);
  });
});

describe("framing what a search found", () => {
  const view = { width: 1200, height: 800 };
  const clear = { left: 0, right: 0 };
  const near = (actual: number, expected: number) => assert.ok(Math.abs(actual - expected) < 1e-9, `${actual} is not ${expected}`);

  it("brings one property close, to the middle of the window, and no closer than it frames at", () => {
    const box = { x: 400, y: 300, width: 500, height: 24 };
    const { x, y, k } = framingOf(box, box, view, clear);
    assert.equal(k, ZOOM.found);
    near(x + (box.x + box.width / 2) * k, view.width / 2);
    near(y + (box.y + box.height / 2) * k, view.height / 2);
  });

  it("takes in the columns the properties read, where they fit at the size it reads at", () => {
    const rows = { x: 400, y: 300, width: 500, height: 48 };
    const whole = { x: 0, y: 200, width: 900, height: 148 };
    const { x, k } = framingOf(rows, whole, view, clear);
    assert.equal(k, (view.width - 48) / whole.width);
    near(x, 24);
  });

  it("frames the properties alone, from the first, where their columns would take it under the size it reads at", () => {
    const rows = { x: 400, y: 3000, width: 500, height: 2000 };
    const whole = { x: 0, y: 200, width: 900, height: 4800 };
    const { x, y, k } = framingOf(rows, whole, view, clear);
    assert.equal(k, ZOOM.read);
    near(y + rows.y * k, 24);
    near(x + (rows.x + rows.width / 2) * k, view.width / 2);
  });

  it("keeps the record's side clear of a panel when even the properties are wider than the room", () => {
    const rows = { x: 300, y: 300, width: 1400, height: 24 };
    const { x, k } = framingOf(rows, rows, view, { left: 0, right: 400 });
    assert.equal(k, ZOOM.read);
    near(x + (rows.x + rows.width) * k, view.width - 400 - 24);
  });
});

describe("cutting text", () => {
  it("leaves what fits alone", () => {
    assert.equal(fitText("Name", 100, 12), "Name");
  });

  it("ends what does not in an ellipsis", () => {
    assert.equal(fitText("VerticalMeasurement", 50, 10), "Vertica…");
  });

  it("keeps the end of a reference, which is the part that tells two apart", () => {
    assert.equal(fitValue("dev:reference-data--UnitOfMeasure:M:", 60, 10), "…easure:M:");
  });
});
