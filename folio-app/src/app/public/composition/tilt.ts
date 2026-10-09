import { isPlatformBrowser } from '@angular/common';
import { DestroyRef, Directive, ElementRef, PLATFORM_ID, afterNextRender, inject, input } from '@angular/core';

/**
 * A cover that leans toward the pointer: a few degrees in depth, and a soft light on its glass
 * where the pointer is - the card answers the hand without moving out of its place.
 *
 * Only with a fine pointer that hovers; never under reduced motion; never on a touch screen,
 * where there is no pointer to follow. The lean is two custom properties (`--tilt-x`,
 * `--tilt-y`) and the light's place two more (`--glare-x`, `--glare-y`); the host's CSS draws
 * them (`.folio-tilt` in styles.css), so a card that does not want the light leaves it out.
 * One frame per pointer move at most.
 */
@Directive({
  selector: '[folioTilt]',
  host: { class: 'folio-tilt' }
})
export class FolioTilt {
  /** The widest lean, in degrees. */
  readonly folioTilt = input<number | ''>(4);
  /**
   * The part that leans, when it is not the whole host: the host hears the pointer (a card whose
   * link covers it), the part is measured for where the light falls. Its CSS reads the properties.
   */
  readonly tiltPart = input<string | null>(null);

  constructor() {
    const el = inject(ElementRef<HTMLElement>).nativeElement as HTMLElement;
    const inBrowser = isPlatformBrowser(inject(PLATFORM_ID));
    const destroy = inject(DestroyRef);
    if (!inBrowser) return;

    afterNextRender(() => {
      const fine = globalThis.matchMedia?.('(hover: hover) and (pointer: fine)');
      const still = globalThis.matchMedia?.('(prefers-reduced-motion: reduce)');
      if (!fine?.matches || still?.matches) return;

      let frame = 0;
      let last: PointerEvent | null = null;
      const paint = () => {
        frame = 0;
        if (!last) return;
        const sel = this.tiltPart();
        const r = ((sel && el.querySelector(sel)) || el).getBoundingClientRect();
        const x = Math.min(1, Math.max(0, (last.clientX - r.left) / r.width));
        const y = Math.min(1, Math.max(0, (last.clientY - r.top) / r.height));
        const max = Number(this.folioTilt()) || 4;
        el.style.setProperty('--tilt-x', `${((0.5 - y) * 2 * max).toFixed(2)}deg`);
        el.style.setProperty('--tilt-y', `${((x - 0.5) * 2 * max).toFixed(2)}deg`);
        el.style.setProperty('--glare-x', `${(x * 100).toFixed(1)}%`);
        el.style.setProperty('--glare-y', `${(y * 100).toFixed(1)}%`);
      };
      const move = (e: PointerEvent) => {
        last = e;
        el.classList.add('folio-tilt--on');
        if (!frame) frame = requestAnimationFrame(paint);
      };
      const leave = () => {
        last = null;
        if (frame) cancelAnimationFrame(frame);
        frame = 0;
        el.classList.remove('folio-tilt--on');
        el.style.setProperty('--tilt-x', '0deg');
        el.style.setProperty('--tilt-y', '0deg');
      };
      el.addEventListener('pointermove', move);
      el.addEventListener('pointerleave', leave);
      destroy.onDestroy(() => {
        el.removeEventListener('pointermove', move);
        el.removeEventListener('pointerleave', leave);
        if (frame) cancelAnimationFrame(frame);
      });
    });
  }
}
