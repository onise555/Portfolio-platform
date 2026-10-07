/**
 * A count with its noun, agreed: "1 piece", "3 pieces", "No pieces". Every list header and
 * every summary in the admin says its number this way, so none of them reads "1 pages".
 */
export function count(n: number | null | undefined, one: string, many = one + 's', none?: string): string {
  const k = n ?? 0;
  if (k === 0 && none !== undefined) return none;
  return `${k.toLocaleString('en-GB')} ${k === 1 ? one : many}`;
}
