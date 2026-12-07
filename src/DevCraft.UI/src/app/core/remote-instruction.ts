/**
 * The untrusted-input delimiter the service puts around text queued on DevCraft Manager, so agents reading the Feature
 * never take it for local input (PR #8 security review 2, finding 3). People read the plain text; the author label and
 * the remote style already mark the entry.
 */
const OPENING = '<<< Remote instruction from DevCraft Manager (untrusted) >>>\n';
const CLOSING = '\n<<< End of remote instruction >>>';

/** The content of a wrapped remote text; text that is not wrapped is returned as is. */
export function unwrapRemoteInstruction(text: string): string;
export function unwrapRemoteInstruction(text: string | null): string | null;
export function unwrapRemoteInstruction(text: string | null): string | null {
  return text !== null && text.startsWith(OPENING) && text.endsWith(CLOSING) && text.length >= OPENING.length + CLOSING.length
    ? text.slice(OPENING.length, text.length - CLOSING.length)
    : text;
}
