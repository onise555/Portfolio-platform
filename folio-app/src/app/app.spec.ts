import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';

/**
 * The document every page is drawn into. Until now this was the CLI's scaffold, which expected an
 * "Hello, folio-app" heading the site never had and failed whenever it was run. What a page owes the
 * reader here is the skip link first, one main landmark it points at, and the router's outlet inside
 * it; whether each page then reads right is the verify tools' work (tools/verify), in a browser.
 */
describe('App', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideZonelessChangeDetection(), provideRouter([]), provideHttpClient(), provideHttpClientTesting()]
    }).compileComponents();
  });

  it('creates the document shell', () => {
    const fixture = TestBed.createComponent(App);
    expect(fixture.componentInstance).toBeTruthy();
  });

  it('puts the skip link first, pointing at the one main landmark that holds the page', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;

    const skip = root.firstElementChild as HTMLAnchorElement | null;
    expect(skip?.matches('a.skip')).toBeTrue();
    expect(skip?.getAttribute('href')).toBe('#main');

    const mains = root.querySelectorAll('main');
    expect(mains.length).toBe(1);
    expect(mains[0].id).toBe('main');
    expect(mains[0].querySelector('router-outlet')).not.toBeNull();
  });
});
