import { useEffect, useState, useSyncExternalStore } from "react";
import { useLocation } from "react-router-dom";
import { LogIn } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { RichTooltip } from "@/components/RichTooltip";
import { entraAccess, takeEntraAccessFailure } from "@/auth/entraAccess";
import { signInAskOf, signInNeeded, subscribeSignInNeeded } from "../../api/osduRights";
import type { RightsAsk } from "../../api/osduRightsModel";

// Signing in to read OSDU with your own rights (osdu/docs/reference/concepts/user-rights.md): when Microsoft wants the person
// in a page of its own before it gives the browser their OSDU token, the title bar offers to take them there, and so does
// the refusal a read shows. Signing in leaves for Microsoft in this tab and comes back to the same page, still signed in.

/** Leaves for Microsoft to get the person's OSDU token for `ask`, coming back to the page in view; reports a failure to leave. */
function useSignIn(ask: RightsAsk) {
  const location = useLocation();
  const [busy, setBusy] = useState(false);
  const start = () => {
    const access = entraAccess();
    if (access === null) {
      return;
    }

    setBusy(true);
    access.signIn({ scopes: ask.scopes, authority: ask.authority }, `${location.pathname}${location.search}`).catch((error: unknown) => {
      setBusy(false);
      toast.error("Microsoft's sign-in did not open", { description: error instanceof Error ? error.message : String(error) });
    });
  };
  return { busy, start, possible: entraAccess() !== null };
}

/**
 * The title bar's prompt to sign in to read OSDU: shown only while Microsoft waits for the person, and gone once a token is
 * had. A sign-in that came back with no token (declined, or refused by an administrator's setting) says why, once.
 */
export function OsduSignInPrompt() {
  const ask = useSyncExternalStore(subscribeSignInNeeded, signInNeeded);
  useEffect(() => {
    const failure = takeEntraAccessFailure();
    if (failure !== null) {
      toast.error("Signing in to read OSDU did not finish", { description: failure.message });
    }
  }, []);

  return ask === null ? null : <TitleBarSignIn ask={ask} />;
}

function TitleBarSignIn({ ask }: { ask: RightsAsk }) {
  const { busy, start, possible } = useSignIn(ask);
  return (
    <RichTooltip
      title="Sign in to read OSDU"
      body={possible
        ? "This deployment reads OSDU with your own rights, and Microsoft needs you to sign in again before it gives this page your OSDU token. You come back to this page, still signed in."
        : "This deployment reads OSDU with your own rights, which come from your Microsoft sign-in in a browser. Open this page in a browser to read OSDU."}
    >
      <button
        type="button"
        onClick={start}
        disabled={busy || !possible}
        className="flex h-6 shrink-0 items-center gap-1.5 rounded-md bg-warning px-2 text-[12px] text-warning-foreground transition-opacity hover:opacity-90 disabled:opacity-60"
        data-testid="osdu-sign-in"
      >
        <LogIn className="size-3.5" />
        <span>{possible ? "Sign in to read OSDU" : "OSDU needs a browser"}</span>
      </button>
    </RichTooltip>
  );
}

/** Under a refused read that Microsoft's sign-in would settle: the way to it, where the refusal is shown. */
export function OsduSignInAction({ error }: { error: unknown }) {
  const ask = signInAskOf(error);
  return ask === null ? null : <InlineSignIn ask={ask} />;
}

function InlineSignIn({ ask }: { ask: RightsAsk }) {
  const { busy, start, possible } = useSignIn(ask);
  if (!possible) {
    return null;
  }

  return (
    <Button size="sm" variant="outline" className="mt-2 gap-1.5" onClick={start} disabled={busy} data-testid="osdu-sign-in-inline">
      <LogIn className="size-3.5" />
      Sign in to read OSDU
    </Button>
  );
}
