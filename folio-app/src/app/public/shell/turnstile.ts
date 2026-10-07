import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, afterNextRender, inject, input, output, viewChild } from '@angular/core';

/** The slice of Cloudflare's widget API this uses. */
interface TurnstileApi {
  render(el: HTMLElement, options: Record<string, unknown>): string;
  reset(id: string): void;
  remove(id: string): void;
}

declare global {
  interface Window { turnstile?: TurnstileApi }
}

const SCRIPT = 'https://challenges.cloudflare.com/turnstile/v0/api.js?render=explicit';
let loading: Promise<TurnstileApi> | null = null;

/** Cloudflare's script, added once for the whole page however many forms ask for it. */
function load(doc: Document): Promise<TurnstileApi> {
  if (doc.defaultView?.turnstile) return Promise.resolve(doc.defaultView.turnstile);
  loading ??= new Promise((resolve, reject) => {
    const s = doc.createElement('script');
    s.src = SCRIPT;
    s.async = true;
    s.defer = true;
    s.onload = () => (doc.defaultView?.turnstile ? resolve(doc.defaultView.turnstile) : reject(new Error('turnstile')));
    s.onerror = () => { loading = null; reject(new Error('turnstile')); };
    doc.head.appendChild(s);
  });
  return loading;
}

/**
 * The human check a public form carries when the owner switched it on (SPEC 7.3). The site key
 * comes from the public site read, which has one only when the API verifies tokens; without it
 * this renders nothing and the form posts without a token, which the API then accepts.
 *
 * Browser only: the widget is Cloudflare's iframe, rendered after the page hydrates. Each form
 * has its own, because a token is spent by one submission - `reset()` asks for a fresh one.
 */
@Component({
  selector: 'folio-turnstile',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<div #box class="turnstile"></div>`,
  styles: `:host { display: block; } .turnstile:empty { display: none; }`
})
export class Turnstile {
  readonly siteKey = input.required<string>();
  /** The token, or null when it expired or the check failed. */
  readonly token = output<string | null>();
  /**
   * The check could not run: Cloudflare's script did not load (a blocker, a network that refuses
   * it) or the widget reported an error. The form says so in a sentence rather than waiting, with
   * its button dead, for a token that is never coming.
   */
  readonly failed = output<void>();

  private readonly box = viewChild.required<ElementRef<HTMLElement>>('box');
  private api: TurnstileApi | null = null;
  private widget: string | null = null;

  constructor() {
    const destroy = inject(DestroyRef);
    afterNextRender(() => {
      const el = this.box().nativeElement;
      load(el.ownerDocument).then(api => {
        this.api = api;
        this.widget = api.render(el, {
          sitekey: this.siteKey(),
          callback: (t: string) => this.token.emit(t),
          'expired-callback': () => this.token.emit(null),
          'error-callback': () => { this.token.emit(null); this.failed.emit(); }
        });
      }).catch(() => { this.token.emit(null); this.failed.emit(); });
    });
    destroy.onDestroy(() => { if (this.api && this.widget) this.api.remove(this.widget); });
  }

  /** A spent token is not accepted twice; this asks the widget for the next one. */
  reset(): void {
    if (this.api && this.widget) this.api.reset(this.widget);
    this.token.emit(null);
  }
}
