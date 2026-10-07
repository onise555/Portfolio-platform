import { Directive, inject } from '@angular/core';
import { AdminEnums } from '../enums';
import { ENUM, EnumName, LIMIT, NumberRule, inputChecked, inputValue, label, readNumber, readOptionalNumber } from './spec-kit';

/**
 * What every composition form reads with: the domain's enum lists (live from `/public/enums`,
 * the build's copy until they arrive), their names on screen, the domain's limits, and the
 * readers that turn an input's text into a number the domain accepts.
 */
@Directive()
export abstract class SpecFormBase {
  protected readonly enums = inject(AdminEnums);
  readonly limit = LIMIT;

  options(name: EnumName): readonly string[] {
    return this.enums.values(name, ENUM[name] as readonly string[]);
  }

  label(name: EnumName, value: string | null | undefined): string { return label(name, value); }

  /** The steps 0..max of a token scale, for a select. */
  steps(rule: NumberRule): number[] {
    return Array.from({ length: (rule.max ?? 0) - (rule.min ?? 0) + 1 }, (_, i) => (rule.min ?? 0) + i);
  }

  num(e: Event, rule: NumberRule, previous: number): number { return readNumber(e, rule, previous); }
  optNum(e: Event, rule: NumberRule): number | null { return readOptionalNumber(e, rule); }
  value(e: Event): string { return inputValue(e); }
  /** A select's value, with the empty option read as null. */
  optValue(e: Event): string | null { return inputValue(e) || null; }
  /** A select of steps, the empty option read as null. */
  optStep(e: Event): number | null { const v = inputValue(e); return v === '' ? null : Number(v); }
  checked(e: Event): boolean { return inputChecked(e); }
}
