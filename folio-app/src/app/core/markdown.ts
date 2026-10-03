/**
 * The subset of Markdown a case study is written in, to HTML.
 *
 * Paragraphs, headings (## and ###), emphasis, strong, inline code, links, unordered and
 * ordered lists, block quotes and fenced code. Nothing else - a RichText block is prose, and
 * prose needs no tables. Every piece of text is escaped before any tag is emitted, so a block
 * can quote `<script>` and mean it; the sanitizer on the binding is the second lock on the
 * same door. Small enough to read in one sitting, which is why it is not a dependency.
 */
export function markdownToHtml(source: string | null | undefined): string {
  if (!source) return '';
  const lines = source.replace(/\r\n?/g, '\n').split('\n');
  const out: string[] = [];
  let i = 0;

  const flushParagraph = (buffer: string[]) => {
    if (buffer.length === 0) return;
    out.push(`<p>${inline(buffer.join(' ').trim())}</p>`);
    buffer.length = 0;
  };

  const paragraph: string[] = [];

  while (i < lines.length) {
    const line = lines[i];

    // Fenced code: verbatim, escaped, with the language as a class.
    const fence = /^```\s*([\w-]*)\s*$/.exec(line);
    if (fence) {
      flushParagraph(paragraph);
      const code: string[] = [];
      i++;
      while (i < lines.length && !/^```\s*$/.test(lines[i])) code.push(lines[i++]);
      i++;
      const lang = fence[1] ? ` class="language-${escape(fence[1])}"` : '';
      out.push(`<pre><code${lang}>${escape(code.join('\n'))}</code></pre>`);
      continue;
    }

    const heading = /^(#{2,4})\s+(.+?)\s*#*\s*$/.exec(line);
    if (heading) {
      flushParagraph(paragraph);
      const level = heading[1].length;
      out.push(`<h${level}>${inline(heading[2])}</h${level}>`);
      i++;
      continue;
    }

    if (/^\s*>\s?/.test(line)) {
      flushParagraph(paragraph);
      const quote: string[] = [];
      while (i < lines.length && /^\s*>\s?/.test(lines[i])) quote.push(lines[i++].replace(/^\s*>\s?/, ''));
      out.push(`<blockquote>${markdownToHtml(quote.join('\n'))}</blockquote>`);
      continue;
    }

    const bullet = /^\s*[-*+]\s+/.test(line);
    const numbered = /^\s*\d+[.)]\s+/.test(line);
    if (bullet || numbered) {
      flushParagraph(paragraph);
      const tag = bullet ? 'ul' : 'ol';
      const test = bullet ? /^\s*[-*+]\s+/ : /^\s*\d+[.)]\s+/;
      const items: string[] = [];
      while (i < lines.length && test.test(lines[i])) items.push(`<li>${inline(lines[i++].replace(test, ''))}</li>`);
      out.push(`<${tag}>${items.join('')}</${tag}>`);
      continue;
    }

    if (line.trim() === '') {
      flushParagraph(paragraph);
      i++;
      continue;
    }

    paragraph.push(line);
    i++;
  }
  flushParagraph(paragraph);
  return out.join('\n');
}

/** Emphasis, strong, code and links inside a line. Text is escaped first, always. */
function inline(text: string): string {
  let s = escape(text);
  s = s.replace(/`([^`]+)`/g, (_, code: string) => `<code>${code}</code>`);
  s = s.replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>');
  s = s.replace(/(^|[^*])\*([^*\n]+)\*/g, '$1<em>$2</em>');
  s = s.replace(/_([^_\n]+)_/g, '<em>$1</em>');
  s = s.replace(/\[([^\]]+)\]\((https?:\/\/[^)\s]+|\/[^)\s]*|mailto:[^)\s]+)\)/g,
    (_, label: string, href: string) => `<a href="${href}" rel="noopener">${label}</a>`);
  return s;
}

function escape(text: string): string {
  return text
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;');
}
