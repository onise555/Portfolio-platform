import { languageName } from '../enums';

/**
 * The languages a person or a film is likely to be in, by their codes. Not the languages the
 * site can be translated into - those are the domain's own list (`AdminEnums.languages`) - but
 * the wider set a film's dialogue, its subtitles or a CV's language line may name. Offered as a
 * list so nobody has to know that Brazilian Portuguese is "pt-BR".
 */
const CODES = [
  'en', 'ka', 'ru', 'uk', 'de', 'fr', 'es', 'it', 'pt', 'pt-BR', 'nl', 'pl', 'cs', 'sk', 'ro', 'hu', 'bg', 'el', 'tr',
  'hy', 'az', 'kk', 'he', 'ar', 'fa', 'hi', 'bn', 'ur', 'zh', 'zh-Hant', 'ja', 'ko', 'vi', 'th', 'id', 'ms',
  'sv', 'no', 'da', 'fi', 'et', 'lv', 'lt', 'sr', 'hr', 'sl', 'sq', 'mk', 'ca', 'eu', 'ga', 'cy', 'is', 'sw'
] as const;

export interface LanguageOption { code: string; name: string }

/** Every offered language, by name, English first and Georgian second (the owner's own two). */
export const LANGUAGE_OPTIONS: readonly LanguageOption[] = (() => {
  const all = CODES.map(code => ({ code, name: languageName(code) }));
  const head = all.slice(0, 2);
  return [...head, ...all.slice(2).sort((a, b) => a.name.localeCompare(b.name))];
})();

/** The options, with a stored value that is not among them kept as an option of its own. */
export function languageOptionsWith(current: readonly (string | null | undefined)[]): LanguageOption[] {
  const extra = current.filter((c): c is string => !!c && !LANGUAGE_OPTIONS.some(o => o.code.toLowerCase() === c.toLowerCase()));
  return [...LANGUAGE_OPTIONS, ...[...new Set(extra)].map(code => ({ code, name: languageName(code) }))];
}

/** A language's English name alone, for a field that stores the name ("Georgian"), not the code. */
export function englishName(code: string): string {
  try { return new Intl.DisplayNames(['en'], { type: 'language' }).of(code) ?? code; } catch { return code; }
}
