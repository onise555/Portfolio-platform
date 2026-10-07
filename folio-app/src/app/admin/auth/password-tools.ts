/**
 * A password an administrator hands to somebody else.
 *
 * Twenty letters and digits from `crypto.getRandomValues`, in four groups of five so it can be
 * read out over a phone. The alphabet leaves out the characters people confuse when they copy by
 * hand (0/O, 1/l/I), which costs a little entropy per character and still leaves about 100 bits -
 * well past the server's twelve-character floor, which is about length and nothing else.
 */
const ALPHABET = 'abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789';

export function generatePassword(): string {
  const bytes = new Uint8Array(20);
  crypto.getRandomValues(bytes);
  // 256 is not a multiple of the alphabet's length, so a byte that would favour the first few
  // characters is redrawn rather than wrapped round.
  const limit = 256 - (256 % ALPHABET.length);
  const out: string[] = [];
  for (let i = 0; i < bytes.length; i++) {
    let b = bytes[i];
    while (b >= limit) b = crypto.getRandomValues(new Uint8Array(1))[0];
    out.push(ALPHABET[b % ALPHABET.length]);
  }
  return out.join('').replace(/(.{5})(?=.)/g, '$1-');
}

/** Copies text, and says whether it worked: the clipboard is refused outside a secure context. */
export async function copyText(text: string): Promise<boolean> {
  try { await navigator.clipboard.writeText(text); return true; } catch { return false; }
}
