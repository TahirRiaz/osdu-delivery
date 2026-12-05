import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { build } from 'esbuild';

// The extension bundles vscode-languageclient as published, on the minimatch the package's override resolves. The override
// stays though the client asks for minimatch 11 itself: the client takes ^11.0.9 and @vscode/vsce ^10.2.6, and both
// ranges hold a release with an advisory, GHSA-g3hv-75wg-m249 (globparts denial of service, below 11.0.1) and
// GHSA-3924-r96c-gp9w (matcher cache, 11.0.6 to 11.0.9). These run the client from this install, bundled as the
// extension bundles it.

const here = dirname(fileURLToPath(import.meta.url));
const client = join(here, '..', 'node_modules', 'vscode-languageclient', 'lib');

/** The first minimatch release past both advisories. */
const fixed = [11, 0, 10];

type MatchGlobPattern = (pattern: string, resource: { fsPath: string }) => boolean;

/** The client's glob test, which a diagnostic or notebook filter's pattern goes through, bundled as the extension bundles it. */
async function bundledMatchGlobPattern(): Promise<MatchGlobPattern> {
    const result = await build({
        entryPoints: [join(client, 'common', 'utils', 'globPattern.js')],
        bundle: true,
        write: false,
        platform: 'node',
        format: 'cjs',
        external: ['vscode'],
        logLevel: 'silent',
    });
    const module = { exports: {} as { matchGlobPattern: MatchGlobPattern } };
    // The client reaches the vscode module only to build a Uri for a relative pattern, and a string pattern never does.
    const load = (id: string): unknown => {
        if (id === 'vscode') {
            return {};
        }
        throw new Error(`the bundle asked for ${id}, which it should hold itself`);
    };
    new Function('require', 'module', 'exports', result.outputFiles[0].text)(load, module, module.exports);
    return module.exports.matchGlobPattern;
}

/** Whether a release's version comes before the fixed one, compared part by part. */
function olderThanFixed(version: string): boolean {
    const parts = version.split('.').map((part) => Number.parseInt(part, 10));
    for (let index = 0; index < fixed.length; index++) {
        if (parts[index] !== fixed[index]) {
            return parts[index] < fixed[index];
        }
    }
    return false;
}

test('every minimatch in the lock is 11.0.10 or later, past GHSA-g3hv-75wg-m249 and GHSA-3924-r96c-gp9w', () => {
    const lock = JSON.parse(readFileSync(join(here, '..', 'package-lock.json'), 'utf8')) as { packages: Record<string, { version: string }> };
    const minimatches = Object.entries(lock.packages)
        .filter(([path]) => path === 'node_modules/minimatch' || path.endsWith('/node_modules/minimatch'));
    assert.ok(minimatches.length > 0, 'the lock holds no minimatch: drop this test and the package\'s minimatch override');
    const older = minimatches
        .filter(([, entry]) => olderThanFixed(entry.version))
        .map(([path, entry]) => `${path} ${entry.version}`);
    assert.deepEqual(older, []);
});

test('the client as published matches glob patterns on the minimatch this install resolves', async () => {
    const matchGlobPattern = await bundledMatchGlobPattern();
    assert.equal(matchGlobPattern('**/*.sql', { fsPath: '/repo/flows/load.sql' }), true);
    assert.equal(matchGlobPattern('**/*.sql', { fsPath: '/repo/flows/load.yaml' }), false);
    assert.equal(matchGlobPattern('/repo/{flows,mappings}/*.yaml', { fsPath: '/repo/mappings/well.yaml' }), true);
    // A comment leaves minimatch an empty set: the pattern matches nothing.
    assert.equal(matchGlobPattern('#flows', { fsPath: '#flows' }), false);
});

test('no client module calls Minimatch#makeRe(), which minimatch 11 removed', () => {
    const calling = readdirSync(client, { encoding: 'utf8', recursive: true })
        .filter((file) => file.endsWith('.js'))
        .filter((file) => /\bmakeRe\b/.test(readFileSync(join(client, file), 'utf8')));
    assert.deepEqual(calling, [], 'a file operation filter in these modules would throw a TypeError on minimatch 11');
});
