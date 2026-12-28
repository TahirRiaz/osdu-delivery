import assert from 'node:assert/strict';
import { test } from 'node:test';
import { openAddress } from '../src/openAddress.ts';

test('an address is handed to the editor as the text it was written as, its escapes kept', async () => {
    const opened: unknown[] = [];
    const env = {
        openExternal: (target: unknown): Promise<boolean> => {
            opened.push(target);
            return Promise.resolve(true);
        },
    };

    const signed = 'https://files.example.com/a%20b.txt?se=2026-01-01T00%3A00%3A00Z&sig=ab%2Bcd%2Fef%3D';
    assert.equal(await openAddress(env, signed), true);
    assert.deepEqual(opened, [signed]);
});
