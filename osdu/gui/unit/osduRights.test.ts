// Reads of OSDU with each person's own rights, as the browser takes part in them (osdu/docs/reference/concepts/user-rights.md):
// what a refusal of the control plane's says, what the browser does about it, which calls carry the person's token
// before they are asked, and the tokens it keeps for them.

import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  RIGHTS_EXTENSION,
  RIGHTS_TYPE_PREFIX,
  TOKEN_LEAD_MS,
  TokenShelf,
  askKey,
  readsOsdu,
  remedyFor,
  rightsRefusal,
  signInText,
} from "../src/api/osduRightsModel.ts";

const ASK = { scopes: ["https://energy.azure.com/.default"], authority: "https://login.microsoftonline.com/tenant/v2.0" };

describe("rightsRefusal", () => {
  it("reads the reason from the problem's type and what to ask for from its member", () => {
    const refusal = rightsRefusal(`${RIGHTS_TYPE_PREFIX}token-required`, { [RIGHTS_EXTENSION]: { reason: "token-required", ...ASK } });
    assert.deepEqual(refusal, { reason: "token-required", ask: ASK });
  });

  it("reads any other problem as none of its own", () => {
    assert.equal(rightsRefusal(null, {}), null);
    assert.equal(rightsRefusal("https://tools.ietf.org/html/rfc9110#section-15.5.4", {}), null);
  });

  it("keeps the reason when the problem names nothing to ask for", () => {
    assert.deepEqual(rightsRefusal(`${RIGHTS_TYPE_PREFIX}local-account`, {}), { reason: "local-account", ask: null });
    assert.deepEqual(rightsRefusal(`${RIGHTS_TYPE_PREFIX}unavailable`, { [RIGHTS_EXTENSION]: { scopes: [], authority: null } }), { reason: "unavailable", ask: null });
  });

  it("keeps only the scopes written as text, and asks the sign-in's own authority when none is named", () => {
    const refusal = rightsRefusal(`${RIGHTS_TYPE_PREFIX}refused`, { [RIGHTS_EXTENSION]: { scopes: ["a/.default", 3, " ", null], authority: "" } });
    assert.deepEqual(refusal?.ask, { scopes: ["a/.default"], authority: null });
  });
});

describe("remedyFor", () => {
  it("asks for a token where none was sent, and for a fresh one where the one sent was not accepted", () => {
    assert.equal(remedyFor("token-required"), "ask");
    for (const reason of ["token-invalid", "token-expired", "refused", "other-tenant"]) {
      assert.equal(remedyFor(reason), "ask-again", reason);
    }
  });

  it("lets a refusal no token changes stand, to be shown", () => {
    for (const reason of ["local-account", "deactivated", "other-account", "forbidden", "unavailable", "sign-in-needed", "anything-else"]) {
      assert.equal(remedyFor(reason), "stand", reason);
    }
  });
});

describe("readsOsdu", () => {
  it("takes the explorer's reads, its builders' previews and a record page's reads", () => {
    for (const path of [
      "/api/v1/delivery/explorer/search",
      "/api/v1/delivery/explorer/types",
      "/api/v1/delivery/explorer/read",
      "/api/v1/delivery/explorer/validate-list",
      "/api/v1/delivery/explorer/file",
      "/api/v1/delivery/explorer/curves",
      "/api/v1/delivery/explorer/dimension/compose",
      "/api/v1/delivery/explorer/cache/preview",
      "/api/v1/delivery/records/0b6e/4f1a/read",
      "/api/v1/delivery/flows/0b6e/osdu/read",
      "/api/v1/delivery/flows/0b6e/osdu/validate",
    ]) {
      assert.equal(readsOsdu(path), true, path);
    }
  });

  it("leaves every other call without the person's token", () => {
    for (const path of [
      "/api/v1/delivery/explorer/connection",
      "/api/v1/delivery/explorer/dimension/candidates",
      "/api/v1/delivery/explorer/cache/compose",
      "/api/v1/delivery/records/0b6e/4f1a",
      "/api/v1/delivery/flows/0b6e/probe",
      "/api/v1/runs",
      "/api/v1/delivery/explorer/search/extra",
    ]) {
      assert.equal(readsOsdu(path), false, path);
    }
  });
});

describe("TokenShelf", () => {
  it("hands a token back while it has more than the lead left, and the last ask's token to a call not yet asked", () => {
    const shelf = new TokenShelf();
    assert.equal(shelf.current(0), null);

    shelf.put(ASK, "token-a", 10 * 60_000);
    assert.equal(shelf.get(ASK, 0), "token-a");
    assert.equal(shelf.current(0), "token-a");
    assert.equal(shelf.get(ASK, 10 * 60_000 - TOKEN_LEAD_MS), null);
    assert.equal(shelf.current(10 * 60_000), null);
  });

  it("keeps a token per ask, the same scopes in any order being one", () => {
    const shelf = new TokenShelf();
    const two = { scopes: ["b/.default", "a/.default"], authority: null };
    shelf.put(two, "token-b", 60 * 60_000);
    assert.equal(shelf.get({ scopes: ["a/.default", "b/.default"], authority: null }, 0), "token-b");
    assert.equal(shelf.get(ASK, 0), null);
    assert.equal(askKey(two), askKey({ scopes: ["a/.default", "b/.default"], authority: null }));
  });

  it("remembers what a platform asks for before a token is held for it, and forgets everything", () => {
    const shelf = new TokenShelf();
    shelf.expect(ASK);
    assert.deepEqual(shelf.last, ASK);
    assert.equal(shelf.current(0), null);

    shelf.put(ASK, "token-a", 60 * 60_000);
    shelf.forget();
    assert.equal(shelf.last, null);
    assert.equal(shelf.get(ASK, 0), null);
  });
});

describe("signInText", () => {
  it("says where to sign in when Microsoft wants the person, and passes every other reason's words on", () => {
    assert.match(signInText("sign-in-needed", "ignored"), /Sign in to read OSDU/);
    assert.equal(signInText("consent-refused", "An administrator must consent."), "An administrator must consent.");
  });
});
