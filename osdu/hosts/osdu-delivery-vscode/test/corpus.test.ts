import assert from 'node:assert/strict';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { after, test } from 'node:test';
import { withheldPages, withholdPages } from '../corpus.mts';

// The pages of SQLFlow's documentation the package leaves out of the corpus it carries (corpus.mts).

const repository = join(dirname(fileURLToPath(import.meta.url)), '..', '..', '..', '..');
const narrowFile = join(repository, 'osdu', 'docs', 'census', 'narrow.sqlflow.json');
const scratch = mkdtempSync(join(tmpdir(), 'osdu-corpus-'));
after(() => rmSync(scratch, { recursive: true, force: true }));

function corpusWith(docs: object[]): string {
    const corpus = mkdtempSync(join(scratch, 'corpus-'));
    const reference = join(corpus, 'sqlflow', 'docs', 'reference');
    for (const doc of docs as { path: string; corpus?: string }[]) {
        const file = join(doc.corpus === 'wiki' ? join(corpus, 'sqlflow', 'docs', 'wiki') : reference, doc.path);
        mkdirSync(dirname(file), { recursive: true });
        writeFileSync(file, '# page\n');
    }
    writeFileSync(join(reference, 'manifest.json'), JSON.stringify({ version: 1, product: 'SQLFlow', docs }));
    return corpus;
}

test('a withheld page leaves the corpus: its file, its manifest entry, and every related list naming it', () => {
    const corpus = corpusWith([
        { id: 'source-type-thing', path: 'flow/source-types/thing.md', related: ['flow-source'] },
        { id: 'flow-source', path: 'flow/source.md', related: ['source-type-thing', 'flow-incremental'] },
        { id: 'flow-incremental', path: 'flow/incremental.md' },
    ]);

    withholdPages(corpus, new Set(['source-type-thing']));

    const reference = join(corpus, 'sqlflow', 'docs', 'reference');
    assert.equal(existsSync(join(reference, 'flow', 'source-types', 'thing.md')), false);
    assert.equal(existsSync(join(reference, 'flow', 'source.md')), true);
    const manifest = JSON.parse(readFileSync(join(reference, 'manifest.json'), 'utf8'));
    assert.deepEqual(manifest.docs.map((doc: { id: string }) => doc.id), ['flow-source', 'flow-incremental']);
    assert.deepEqual(manifest.docs[0].related, ['flow-incremental']);
});

test('withholding a page the manifest does not list is refused, so a page renamed upstream is never carried by accident', () => {
    const corpus = corpusWith([{ id: 'flow-source', path: 'flow/source.md' }]);

    assert.throws(() => withholdPages(corpus, new Set(['source-type-gone'])), /'source-type-gone'.*does not list it/);
});

test("the product's narrowing names the pages it withholds, and SQLFlow documents each of them", () => {
    const withheld = withheldPages(narrowFile);
    assert.ok(withheld.has('source-type-duckdb'), [...withheld].join(', '));

    const manifest = JSON.parse(readFileSync(join(repository, 'sqlflow', 'docs', 'reference', 'manifest.json'), 'utf8'));
    for (const id of withheld) {
        assert.ok(manifest.docs.some((doc: { id: string }) => doc.id === id), `${id} is a page of SQLFlow's`);
    }
});

test('a narrowing that names no page id is refused', () => {
    const file = join(scratch, 'narrow.json');
    writeFileSync(file, JSON.stringify({ narrow: { keys: [] } }));
    assert.throws(() => withheldPages(file), /names no withheldPages/);
    writeFileSync(file, JSON.stringify({ withheldPages: [''] }));
    assert.throws(() => withheldPages(file), /not a page id/);
});
