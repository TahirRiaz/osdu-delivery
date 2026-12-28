// What the explorer offers to download of a record: the file a dataset id names, and the curves the Wellbore DDMS holds.

import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { curvesOf, fileDatasetOf } from "../src/features/delivery/explorer/explorerDownloads.ts";

describe("fileDatasetOf", () => {
  it("reads the dataset a value names, without the version a reference carries", () => {
    assert.equal(fileDatasetOf("dev:dataset--File.Generic:0737-enrich.lasfile:"), "dev:dataset--File.Generic:0737-enrich.lasfile");
    assert.equal(fileDatasetOf("dev:dataset--File.Generic:0737-enrich.lasfile:1700000000000001"), "dev:dataset--File.Generic:0737-enrich.lasfile");
    assert.equal(fileDatasetOf("dev:dataset--File.WITSML:run-7"), "dev:dataset--File.WITSML:run-7");
  });

  it("offers nothing for a file collection, another type, or a value that is no id", () => {
    for (const value of [
      "dev:dataset--FileCollection.SEGY:survey-1:",
      "dev:dataset--File.:nothing",
      "dev:work-product-component--WellLog:gamma:",
      "dataset--File.Generic",
      "a file",
      "",
      7,
      null,
      ["dev:dataset--File.Generic:one:"],
    ]) {
      assert.equal(fileDatasetOf(value), null, JSON.stringify(value));
    }
  });
});

describe("curvesOf", () => {
  const written = { data: { ExtensionProperties: { wdms: { bulkURI: "urn:wdms-1:uuid:5d2c" } } } };

  it("names what the DDMS holds beside a record of a type it keeps curves for", () => {
    assert.equal(curvesOf("dev:work-product-component--WellLog:gamma", written), "curves");
    assert.equal(curvesOf("dev:work-product-component--WellboreTrajectory:survey", written), "stations");
    assert.equal(curvesOf("dev:work-product-component--PPFGDataset:pore", written), "curves");
    assert.equal(curvesOf("dev:work-product-component--WellPressureTestRawMeasurement:dst", written), "measurements");
  });

  it("offers nothing where no curves were written, or for a type the DDMS keeps none for", () => {
    for (const record of [{}, { data: null }, { data: { ExtensionProperties: {} } }, { data: { ExtensionProperties: { wdms: { bulkURI: "" } } } }, { data: { ExtensionProperties: { wdms: [] } } }]) {
      assert.equal(curvesOf("dev:work-product-component--WellLog:gamma", record), null, JSON.stringify(record));
    }

    assert.equal(curvesOf("dev:master-data--Wellbore:one", written), null);
    assert.equal(curvesOf("dev:work-product-component--WellboreMarkerSet:tops", written), null);
    assert.equal(curvesOf("dev:work-product-component--constructor:odd", written), null);
  });
});
