import { Palette, ThemeTokens, derivedVars, loadWebFonts, themeCss, webFontsHref } from 'design';

/**
 * The owner's theme as the site writes it (design: theme-applier.ts). A theme stores six colours;
 * the stylesheet uses twenty, and the fourteen it did not store used to stay the built-in cool
 * ink and cobalt - on a lime accent the button label was white at 1.3:1.
 */
describe('the owner theme', () => {
  // A night-only studio: the palette of legionstudio.ge.
  const night: Palette = { background: '#0B0B0C', surface: '#141516', text: '#F2F2EE', mutedText: '#B4B8AE', accent: '#C6F432', border: '#2C2E30' };
  const day: Palette = { background: '#FFFFFF', surface: '#FFFFFF', text: '#23252B', mutedText: '#575C68', accent: '#1D4ED8', border: '#E2E4E9' };
  const tokens = (light: Palette, dark: Palette | null = null): ThemeTokens => ({
    light, dark, typeScale: [17, 20, 25, 32, 40, 52], spacing: [4, 8, 16, 24, 40, 64, 104], radius: [0, 4, 10],
    motion: { smallMs: 150, mediumMs: 300, largeMs: 500 }, heading: { name: 'Space Grotesk', fallback: 'Sans' }, body: { name: 'Inter', fallback: 'Sans' }
  });

  const lum = (hex: string) => {
    const v = parseInt(hex.slice(1), 16);
    const lin = (c: number) => { const s = c / 255; return s <= 0.03928 ? s / 12.92 : Math.pow((s + 0.055) / 1.055, 2.4); };
    return 0.2126 * lin((v >> 16) & 255) + 0.7152 * lin((v >> 8) & 255) + 0.0722 * lin(v & 255);
  };
  const ratio = (a: string, b: string) => { const x = lum(a), y = lum(b); return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05); };

  it('writes the ink on the accent that reads on it', () => {
    expect(derivedVars(night)['--folio-on-accent']).toBe('#0B0C10');
    expect(derivedVars(day)['--folio-on-accent']).toBe('#FFFFFF');
    expect(ratio(derivedVars(night)['--folio-on-accent'], night.accent)).toBeGreaterThan(4.5);
  });

  it('takes the title, focus and solid accent from the palette, not the built-in cobalt', () => {
    const v = derivedVars(night);
    expect(v['--folio-focus']).toBe('#C6F432');
    expect(v['--folio-accent-solid']).toBe('#C6F432');
    expect(lum(v['--folio-text-title'])).toBeGreaterThan(lum(night.text));
    expect(lum(derivedVars(day)['--folio-text-title'])).toBeLessThan(lum(day.text));
  });

  it('gives a control an edge of at least 3:1 on the page', () => {
    for (const p of [night, day]) expect(ratio(derivedVars(p)['--folio-control'], p.background)).toBeGreaterThanOrEqual(3);
  });

  it('says color-scheme: dark when the day itself is dark, and not otherwise', () => {
    expect(themeCss(tokens(night))).toContain(':root{color-scheme:dark;');
    expect(themeCss(tokens(day))).not.toContain('color-scheme');
  });

  it('builds a Google Fonts address only for the families it lists', () => {
    expect(webFontsHref(['Space Grotesk', 'Inter', 'Inter'])).toBe(
      'https://fonts.googleapis.com/css2?family=Space+Grotesk:wght@400;500;600;700&family=Inter:wght@400;500;600;700&display=swap');
    expect(webFontsHref(['Geist', 'Arial', null])).toBeNull();
    expect(webFontsHref(['x"); @import url(evil'])).toBeNull();
  });

  it('keeps one link in the head, and takes it away when the theme names none', () => {
    loadWebFonts(document, ['Inter'], 'spec-fonts');
    loadWebFonts(document, ['Inter', 'Fraunces'], 'spec-fonts');
    const links = document.querySelectorAll('#spec-fonts');
    expect(links.length).toBe(1);
    expect(links[0].getAttribute('href')).toContain('family=Fraunces');
    loadWebFonts(document, ['Geist'], 'spec-fonts');
    expect(document.getElementById('spec-fonts')).toBeNull();
  });
});
