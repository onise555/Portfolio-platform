/**
 * The look every facet form shares: a list of rows (systems, credits, panels, steps), each a
 * small card with its number, its controls and its fields. One string, read by every form's
 * `styles`, so seven forms do not drift into seven looks.
 */
export const FACET_STYLES = `
  :host { display: grid; gap: var(--folio-space-3); }
  .rows { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--folio-space-3); }
  .rowcard { display: grid; gap: var(--folio-space-3); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-bg); }
  .rowcard__bar { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: var(--folio-space-2); }
  .rowcard__n { margin: 0; font-weight: 500; font-size: var(--folio-step--1); font-variant-numeric: tabular-nums; }
  .sub { margin: 0; font-size: var(--folio-step-0); font-weight: 500; }
  .row--4 { display: grid; gap: var(--folio-space-3); }
  @media (min-width: 720px) { .row--4 { grid-template-columns: repeat(4, minmax(0, 1fr)); } }
  .count { font-variant-numeric: tabular-nums; }
  fieldset.field { border: 0; padding: 0; margin: 0; min-inline-size: 0; }
  fieldset.field legend { padding: 0; margin-block-end: var(--folio-space-1); }
`;
