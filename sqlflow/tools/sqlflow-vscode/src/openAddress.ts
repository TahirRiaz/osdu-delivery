import type * as vscode from 'vscode';

/**
 * Opens an address where the person browses, exactly as it is written. The editor's own type for one, a Uri, holds its
 * parts decoded, and an address opened from it goes out with its escapes undone: a link signed with an escaped `+` arrives
 * with a plain one, and is refused where it leads. The editor takes the text as well, though its declaration names the Uri
 * alone, and opens that unchanged.
 */
export function openAddress(env: Pick<typeof vscode.env, 'openExternal'>, address: string): Thenable<boolean> {
    return env.openExternal(address as unknown as vscode.Uri);
}
