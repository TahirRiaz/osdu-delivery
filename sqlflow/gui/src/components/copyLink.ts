import { toast } from "sonner";
import { linkHtml } from "../lib/pageLink";

/** A link as it is handed on: what it is called, and the address it opens. */
export interface NamedLink {
  name: string;
  address: string;
}

/**
 * Puts a link on the clipboard in both forms the place it is pasted into may take: a mail, a document or a chat gets the
 * name opening the address, and a plain field (an address bar, a terminal, a commit message) the address. A browser or
 * an editor's web view that takes text only gets the address. Fails when the clipboard is refused, or is not there at
 * all, as on a page served without a secure origin.
 */
async function writeLink({ name, address }: NamedLink): Promise<void> {
  if (typeof ClipboardItem !== "undefined" && typeof navigator.clipboard?.write === "function") {
    try {
      await navigator.clipboard.write([new ClipboardItem({
        "text/html": new Blob([linkHtml(name, address)], { type: "text/html" }),
        "text/plain": new Blob([address], { type: "text/plain" }),
      })]);
      return;
    } catch {
      // Refused in both forms, or only in the rich one: the plain text below settles which.
    }
  }

  if (navigator.clipboard === undefined) {
    throw new Error("the browser gives a clipboard only to pages served over https");
  }

  await navigator.clipboard.writeText(address);
}

/**
 * Copies a link and says so, naming it as it will read where it is pasted. A refused clipboard is said too, with the
 * reason and `otherwise`: where the address can be taken from instead. Answers whether the link was copied.
 */
export async function copyLink(link: NamedLink, otherwise: string): Promise<boolean> {
  try {
    await writeLink(link);
  } catch (error) {
    const reason = error instanceof Error ? error.message : String(error);
    toast.error("The link could not be copied.", { description: `${otherwise} (${reason})` });
    return false;
  }

  toast.success("Link copied.", { description: link.name });
  return true;
}
