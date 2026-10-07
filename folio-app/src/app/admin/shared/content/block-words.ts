/**
 * The words and the guesses the block editor needs, kept apart so the work editor, the page
 * editor and the translations screen name a block, a code language and an embed the same way.
 */

/** What each block kind is called on screen. */
export const BLOCK_KINDS: readonly { value: string; name: string }[] = [
  { value: 'RichText', name: 'Text' },
  { value: 'Media', name: 'Picture or film' },
  { value: 'Code', name: 'Code' },
  { value: 'Metrics', name: 'Numbers' },
  { value: 'Decision', name: 'Decision' },
  { value: 'Embed', name: 'Embed' },
  { value: 'Diagram', name: 'Diagram' },
  { value: 'Comparison', name: 'Before and after' }
];

/** The code languages a case study is likely to show, stored by the short name the page prints. */
export const CODE_LANGUAGES: readonly { value: string; name: string }[] = [
  { value: 'csharp', name: 'C#' }, { value: 'typescript', name: 'TypeScript' }, { value: 'javascript', name: 'JavaScript' },
  { value: 'html', name: 'HTML' }, { value: 'css', name: 'CSS' }, { value: 'scss', name: 'SCSS' }, { value: 'sql', name: 'SQL' },
  { value: 'python', name: 'Python' }, { value: 'go', name: 'Go' }, { value: 'rust', name: 'Rust' }, { value: 'java', name: 'Java' },
  { value: 'kotlin', name: 'Kotlin' }, { value: 'swift', name: 'Swift' }, { value: 'cpp', name: 'C++' }, { value: 'c', name: 'C' },
  { value: 'hlsl', name: 'HLSL' }, { value: 'glsl', name: 'GLSL' }, { value: 'gdscript', name: 'GDScript' }, { value: 'lua', name: 'Lua' },
  { value: 'php', name: 'PHP' }, { value: 'ruby', name: 'Ruby' }, { value: 'bash', name: 'Shell' }, { value: 'powershell', name: 'PowerShell' },
  { value: 'json', name: 'JSON' }, { value: 'yaml', name: 'YAML' }, { value: 'xml', name: 'XML' }, { value: 'markdown', name: 'Markdown' },
  { value: 'dockerfile', name: 'Dockerfile' }, { value: 'text', name: 'Plain text' }
];

/** A code language's name, or the stored value itself when it is not one of the list. */
export function codeLanguageName(value: string | null | undefined): string {
  if (!value) return '';
  return CODE_LANGUAGES.find(l => l.value === value.toLowerCase())?.name ?? value;
}

/** The embed providers the domain knows; anything else is stored as Other and shown as a link. */
const PROVIDERS: readonly { name: string; hosts: readonly string[] }[] = [
  { name: 'YouTube', hosts: ['youtube.com', 'youtu.be', 'youtube-nocookie.com'] },
  { name: 'Vimeo', hosts: ['vimeo.com'] },
  { name: 'CodePen', hosts: ['codepen.io'] },
  { name: 'Figma', hosts: ['figma.com'] }
];

/** The provider an address belongs to, read from its host: "YouTube", or "Other". */
export function embedProvider(url: string | null | undefined): string {
  try {
    const host = new URL((url ?? '').trim()).hostname.toLowerCase().replace(/^www\./, '');
    return PROVIDERS.find(p => p.hosts.some(h => host === h || host.endsWith('.' + h)))?.name ?? 'Other';
  } catch {
    return 'Other';
  }
}

/** The frame shapes a film or a board is most often made in; the last option is any other. */
export const ASPECTS: readonly { name: string; width: number; height: number }[] = [
  { name: 'Widescreen 16:9', width: 16, height: 9 },
  { name: 'Cinema 2.39:1', width: 239, height: 100 },
  { name: 'Flat 1.85:1', width: 185, height: 100 },
  { name: 'Classic 4:3', width: 4, height: 3 },
  { name: 'Square 1:1', width: 1, height: 1 },
  { name: 'Portrait 4:5', width: 4, height: 5 },
  { name: 'Vertical 9:16', width: 9, height: 16 },
  { name: 'Ultra-wide 21:9', width: 21, height: 9 }
];

/** The preset an aspect is, or null for a custom one. */
export function aspectPreset(a: { width: number; height: number } | null | undefined): string | null {
  if (!a || !a.width || !a.height) return null;
  return ASPECTS.find(p => p.width * a.height === p.height * a.width)?.name ?? null;
}
