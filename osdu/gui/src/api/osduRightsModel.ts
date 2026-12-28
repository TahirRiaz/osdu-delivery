// Reads of OSDU with each person's own rights (osdu/docs/reference/concepts/user-rights.md), as the browser takes part in
// them: what a refusal of the control plane's says, what the browser does about it, which calls read OSDU, and the tokens
// it keeps for them. Pure, with nothing to import, so the unit suite reads it; osduRights.ts wires it to the API client and
// to Microsoft's sign-in.

/** The request header the person's own OSDU token travels in. */
export const OSDU_TOKEN_HEADER = "X-Osdu-Authorization";

/** What every refusal of a person's read is typed as, the reason following it (OsduUserRights on the control plane). */
export const RIGHTS_TYPE_PREFIX = "urn:osdu-delivery:osdu-rights:";

/** The problem member that names the reason and what to ask Microsoft for. */
export const RIGHTS_EXTENSION = "osduRights";

/**
 * Why a person's read was refused: the control plane's reasons, and the browser's own when it could not get a token
 * (`sign-in-needed`: Microsoft wants the person in a page of its own; `sign-in-unavailable`: this page has no Microsoft
 * sign-in to ask with; `consent-refused`: Entra will not issue the token at all; `sign-in-failed`: anything else).
 */
export type RightsReason =
  | "local-account"
  | "deactivated"
  | "token-required"
  | "token-invalid"
  | "token-expired"
  | "other-account"
  | "other-tenant"
  | "refused"
  | "forbidden"
  | "unavailable"
  | "sign-in-needed"
  | "sign-in-unavailable"
  | "consent-refused"
  | "sign-in-failed";

/** What the browser asks Microsoft for to read a platform: the scopes, from the platform's tenant's authority. */
export interface RightsAsk {
  scopes: readonly string[];
  /** `https://login.microsoftonline.com/<tenant>/v2.0`; null asks the authority the person signs in at. */
  authority: string | null;
}

/** A refusal of a person's read: why, and what to ask Microsoft for when it says. */
export interface RightsRefusal {
  reason: string;
  ask: RightsAsk | null;
}

/** The refusal a problem carries, read from its type and its `osduRights` member; null for any other problem. */
export function rightsRefusal(type: string | null, extensions: Readonly<Record<string, unknown>>): RightsRefusal | null {
  if (type === null || !type.startsWith(RIGHTS_TYPE_PREFIX)) {
    return null;
  }

  const reason = type.slice(RIGHTS_TYPE_PREFIX.length);
  const member = extensions[RIGHTS_EXTENSION];
  if (typeof member !== "object" || member === null) {
    return { reason, ask: null };
  }

  const { scopes, authority } = member as { scopes?: unknown; authority?: unknown };
  const asked = Array.isArray(scopes) ? scopes.filter((scope): scope is string => typeof scope === "string" && scope.trim() !== "") : [];
  return {
    reason,
    ask: asked.length === 0 ? null : { scopes: asked, authority: typeof authority === "string" && authority !== "" ? authority : null },
  };
}

/**
 * What the browser does about a refusal: `ask` for a token (one held will do), `ask-again` for a fresh one (the one sent
 * was not accepted), or let it `stand` and show it (a local account, another account's token, what the person's own
 * entitlements do not let them read, a platform no person's token reaches).
 */
export type RightsRemedy = "ask" | "ask-again" | "stand";

export function remedyFor(reason: string): RightsRemedy {
  switch (reason) {
    case "token-required":
      return "ask";
    case "token-invalid":
    case "token-expired":
    case "refused":
    case "other-tenant":
      return "ask-again";
    default:
      return "stand";
  }
}

/**
 * The calls that read OSDU for the person, which carry the token the browser holds without waiting to be asked for it:
 * the explorer's reads and its builders' previews, and a record page's read of a record and its check. Any other call a
 * control plane answers with a refusal of its own still gets one, after asking.
 */
const READS_OSDU: readonly RegExp[] = [
  /^\/api\/v1\/delivery\/explorer\/(types|schemas|schema|search|fields|read|validate|validate-list|referenced-by|element-queries|file|curves)$/,
  /^\/api\/v1\/delivery\/explorer\/dimension\/(keys|compose|preview)$/,
  /^\/api\/v1\/delivery\/explorer\/cache\/preview$/,
  /^\/api\/v1\/delivery\/records\/[^/]+\/[^/]+\/read$/,
  /^\/api\/v1\/delivery\/flows\/[^/]+\/osdu\/(read|validate)$/,
];

export function readsOsdu(path: string): boolean {
  return READS_OSDU.some((pattern) => pattern.test(path));
}

/** The one key an ask is kept under: the same scopes from the same authority are the same token. */
export function askKey(ask: RightsAsk): string {
  return `${ask.authority ?? ""}|${[...ask.scopes].sort().join(" ")}`;
}

/** A token is not sent once it has this little left; a fresh one is asked for instead. */
export const TOKEN_LEAD_MS = 60_000;

/**
 * The tokens the browser holds for the person, by what they were asked for, and the ask it used last, which a call that
 * reads OSDU carries before the control plane names one. Forgotten when the person signs out (the page's session ends).
 */
export class TokenShelf {
  private readonly tokens = new Map<string, { accessToken: string; expiresOnMs: number }>();
  private lastAsk: RightsAsk | null = null;

  put(ask: RightsAsk, accessToken: string, expiresOnMs: number): void {
    this.tokens.set(askKey(ask), { accessToken, expiresOnMs });
    this.lastAsk = ask;
  }

  /** The token held for `ask` while it has more than TOKEN_LEAD_MS left at `nowMs`; null otherwise. */
  get(ask: RightsAsk, nowMs: number): string | null {
    const held = this.tokens.get(askKey(ask));
    return held !== undefined && held.expiresOnMs - nowMs > TOKEN_LEAD_MS ? held.accessToken : null;
  }

  /** The token of the ask used last, while it has time left: what a call that reads OSDU carries before it is asked. */
  current(nowMs: number): string | null {
    return this.lastAsk === null ? null : this.get(this.lastAsk, nowMs);
  }

  /** The ask used last; null before any. */
  get last(): RightsAsk | null {
    return this.lastAsk;
  }

  /** Remembers what a platform asks for before any token is held for it, so a token asked for later is the one sent. */
  expect(ask: RightsAsk): void {
    this.lastAsk = ask;
  }

  forget(): void {
    this.tokens.clear();
    this.lastAsk = null;
  }
}

/** What a person reads when the browser could not get them a token: the browser's own words, or Microsoft's. */
export function signInText(reason: string, detail: string): string {
  return reason === "sign-in-needed"
    ? "Microsoft needs you to sign in again before this page can read OSDU with your own rights. Use Sign in to read OSDU."
    : detail;
}
