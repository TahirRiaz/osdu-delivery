import { ApiError, isApiError, type ProblemRecovery, type RequestCall } from "@/api/client";
import { EntraAccessError, entraAccess, isEntraAccessError, type EntraAccess } from "@/auth/entraAccess";
import {
  OSDU_TOKEN_HEADER,
  RIGHTS_EXTENSION,
  RIGHTS_TYPE_PREFIX,
  TokenShelf,
  askKey,
  readsOsdu,
  remedyFor,
  rightsRefusal,
  signInText,
  type RightsAsk,
} from "./osduRightsModel";

// Reads of OSDU with each person's own rights (osdu/docs/reference/concepts/user-rights.md), as the browser takes part in
// them: a call that reads OSDU carries the person's token in its own header, the control plane's refusal for want of one
// is answered by asking Microsoft for it and sending the call once more, and when Microsoft wants the person in a page of
// its own, the title bar offers to take them there (OsduSignInPrompt) and the call says so.

const shelf = new TokenShelf();

/** The asks under way, so the calls a page sends at once share one ask of Microsoft rather than each sending its own. */
const asking = new Map<string, Promise<string>>();

/** What Microsoft is waiting for the person to sign in for, while it is; what the title bar's prompt offers. */
let needed: RightsAsk | null = null;
const listeners = new Set<() => void>();

/**
 * The sign-in the held tokens were had through. A new person signed in (or none) is a new one, and the tokens of the one
 * before are forgotten before anything is sent, so no read ever carries another person's token.
 */
let holder: EntraAccess | null = null;

/** The sign-in this page asks Microsoft through now, with every token of an earlier one forgotten. */
function currentAccess(): EntraAccess | null {
  const access = entraAccess();
  if (access !== holder) {
    shelf.forget();
    asking.clear();
    holder = access;
    setNeeded(null);
  }

  return access;
}

function setNeeded(next: RightsAsk | null): void {
  if (next === needed || (next !== null && needed !== null && askKey(next) === askKey(needed))) {
    return;
  }

  needed = next;
  for (const listener of listeners) {
    listener();
  }
}

/** Hears the sign-in Microsoft waits for come and go; the function returned stops listening. */
export function subscribeSignInNeeded(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

/** What Microsoft is waiting for the person to sign in for; null while nothing is. */
export function signInNeeded(): RightsAsk | null {
  return needed;
}

/** The header a call that reads OSDU carries before it is asked: the person's token held for the platform used last. */
export function osduTokenHeader(call: RequestCall): string | null {
  if (!readsOsdu(call.path) || currentAccess() === null) {
    return null;
  }

  const token = shelf.current(Date.now());
  return token === null ? null : `Bearer ${token}`;
}

/**
 * What a platform's connection says the browser asks Microsoft for (the explorer's connection names it before any read):
 * kept, and a token asked for silently now, so the first read already carries it. A failure is left for the read to meet.
 */
export function expectOsduRights(ask: RightsAsk | null): void {
  if (ask === null || ask.scopes.length === 0) {
    return;
  }

  if (currentAccess() === null) {
    return;
  }

  shelf.expect(ask);
  if (shelf.get(ask, Date.now()) === null) {
    void tokenFor(ask, false).catch(() => undefined);
  }
}

/** A token for `ask`, held or asked of Microsoft; one ask per platform at a time, however many calls wait on it. */
function tokenFor(ask: RightsAsk, fresh: boolean): Promise<string> {
  const access = currentAccess();
  if (access === null) {
    // A page with no Microsoft sign-in (one an editor hosts): the title bar says where OSDU can be read instead.
    setNeeded(ask);
    return Promise.reject(new EntraAccessError(
      "unavailable",
      "This deployment reads OSDU with each person's own rights, which come from their Microsoft sign-in, and this page has none to ask with. "
        + "Open the page in a browser and sign in with Microsoft there.",
    ));
  }

  if (!fresh) {
    const held = shelf.get(ask, Date.now());
    if (held !== null) {
      return Promise.resolve(held);
    }
  }

  const key = `${askKey(ask)}|${fresh ? "fresh" : "any"}`;
  const under = asking.get(key);
  if (under !== undefined) {
    return under;
  }

  const asked = access.token({ scopes: ask.scopes, authority: ask.authority, forceRefresh: fresh })
    .then((token) => {
      shelf.put(ask, token.accessToken, token.expiresOnMs);
      setNeeded(null);
      return token.accessToken;
    })
    .catch((error: unknown) => {
      if (isEntraAccessError(error) && error.reason === "sign-in-needed") {
        setNeeded(ask);
      }

      throw error;
    })
    .finally(() => asking.delete(key));
  asking.set(key, asked);
  return asked;
}

/** A failure to get a token, as the refusal the call that wanted it rejects with, naming what to ask for again. */
function refusalOf(error: unknown, refused: ApiError, ask: RightsAsk): ApiError {
  const reasons = { "sign-in-needed": "sign-in-needed", refused: "consent-refused", unavailable: "sign-in-unavailable", failed: "sign-in-failed" } as const;
  const reason = isEntraAccessError(error) ? reasons[error.reason] : "sign-in-failed";
  const detail = error instanceof Error ? error.message : String(error);
  const titles = {
    "sign-in-needed": "Sign in to read OSDU",
    "consent-refused": "Microsoft will not give this page your OSDU token",
    "sign-in-unavailable": "Reading OSDU needs a Microsoft sign-in",
    "sign-in-failed": "Your OSDU token could not be had",
  } as const;
  return new ApiError(
    403,
    titles[reason],
    signInText(reason, detail),
    refused.correlationId,
    RIGHTS_TYPE_PREFIX + reason,
    { [RIGHTS_EXTENSION]: { reason, scopes: ask.scopes, authority: ask.authority } },
  );
}

/**
 * The module's answer to a refusal of a person's read: a token, for the call to be sent once more with, where asking
 * Microsoft can help; the refusal as it stands otherwise. A call that cannot be given a token rejects with why.
 */
export const osduRightsRecovery: ProblemRecovery = {
  recover: async (error: ApiError) => {
    const refusal = rightsRefusal(error.type, error.extensions);
    if (refusal === null || refusal.ask === null) {
      return null;
    }

    const remedy = remedyFor(refusal.reason);
    if (remedy === "stand") {
      return null;
    }

    try {
      const token = await tokenFor(refusal.ask, remedy === "ask-again");
      return { [OSDU_TOKEN_HEADER]: `Bearer ${token}` };
    } catch (failure) {
      throw refusalOf(failure, error, refusal.ask);
    }
  },
};

/** The ask a refused read names when Microsoft wants the person to sign in; null for any other failure. */
export function signInAskOf(error: unknown): RightsAsk | null {
  if (!isApiError(error) || error.type !== `${RIGHTS_TYPE_PREFIX}sign-in-needed`) {
    return null;
  }

  return rightsRefusal(error.type, error.extensions)?.ask ?? null;
}
