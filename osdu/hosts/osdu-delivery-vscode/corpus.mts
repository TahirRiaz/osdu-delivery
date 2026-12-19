import { readFileSync, rmSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

// The pages of SQLFlow's documentation the product does not carry. The narrowing of SQLFlow's census
// (osdu/docs/census/narrow.sqlflow.json) names them as `withheldPages`: each documents a source type the product has no
// reader for. The MCP server leaves the same pages out (osdu/hosts/osdu-delivery-mcp, `withheld_docs`), and the packager
// takes them out of the corpus it copies (esbuild.mjs), so neither serves what the product does not offer.

/** A page as SQLFlow's manifest lists it. */
interface ManifestPage {
    id: string;
    path: string;
    corpus?: string;
    related?: string[];
}

/** The page ids a narrowing file names as `withheldPages`. */
export function withheldPages(narrowFile: string): Set<string> {
    const pages: unknown = JSON.parse(readFileSync(narrowFile, 'utf8')).withheldPages;
    if (!Array.isArray(pages) || pages.some((id) => typeof id !== 'string' || id.trim() === '')) {
        throw new Error(`${narrowFile} names no withheldPages, or one that is not a page id.`);
    }
    return new Set(pages as string[]);
}

/**
 * Takes the `withheld` pages out of SQLFlow's corpus copied under `corpus` (its `sqlflow/docs/reference` and
 * `sqlflow/docs/wiki`): their files, their entries in the reference manifest, and every related list that names them. A
 * page the manifest does not list is refused, as the MCP server refuses it, so a page renamed upstream is never carried
 * again by accident.
 */
export function withholdPages(corpus: string, withheld: ReadonlySet<string>): void {
    const reference = join(corpus, 'sqlflow', 'docs', 'reference');
    const manifestFile = join(reference, 'manifest.json');
    const manifest = JSON.parse(readFileSync(manifestFile, 'utf8')) as { docs: ManifestPage[] };
    for (const id of withheld) {
        const page = manifest.docs.find((doc) => doc.id === id);
        if (page === undefined) {
            throw new Error(`The page '${id}' is withheld, but SQLFlow's manifest does not list it.`);
        }
        const root = page.corpus === 'wiki' ? join(corpus, 'sqlflow', 'docs', 'wiki') : reference;
        rmSync(join(root, page.path), { force: true });
    }
    manifest.docs = manifest.docs
        .filter((doc) => !withheld.has(doc.id))
        .map((doc) => (Array.isArray(doc.related) ? { ...doc, related: doc.related.filter((id) => !withheld.has(id)) } : doc));
    writeFileSync(manifestFile, `${JSON.stringify(manifest, null, 2)}\n`);
}
