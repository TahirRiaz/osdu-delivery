// The curves of a log's bulk data sent under another name than its source files give them
// (osdu/docs/reference/guides/bulk-data.md), as the record's page and its preview say them.

import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { renamedOf, renamedText } from "../src/features/delivery/bulkNames.ts";

describe("curves sent under another name", () => {
  it("read as the old name and the new one, in the order the ledger keeps them", () => {
    assert.deepEqual(renamedOf({ AMP: "CBL", CBL: "X" }), [{ from: "AMP", to: "CBL" }, { from: "CBL", to: "X" }]);
    assert.equal(renamedText(renamedOf({ AMP: "CBL", CBL: "X" })), "AMP to CBL, CBL to X");
  });

  it("say nothing where none is renamed", () => {
    assert.equal(renamedText(renamedOf({})), "");
  });
});
