import { PlatformLocation } from '@angular/common';
import { FetchBackend, HttpEvent, HttpHeaders, HttpRequest, HttpResponse } from '@angular/common/http';
import { provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Observable, firstValueFrom, of } from 'rxjs';
import { SERVER_API_ORIGIN } from './api-origin';
import { ServerApiBackend } from './server-backend';

/**
 * The server render's backend (server-backend.ts): where a request goes, and which responses the
 * transfer cache may keep. What went wrong without it is in api-origin.ts - Home's sections empty
 * on a phone while the browser read everything a second time.
 */
describe('ServerApiBackend', () => {
  let sent: HttpRequest<unknown>[];
  let answer: HttpHeaders;

  const fetch = { handle: (req: HttpRequest<unknown>): Observable<HttpEvent<unknown>> => {
    sent.push(req);
    return of(new HttpResponse({ status: 200, body: {}, headers: answer, url: req.url }));
  } };

  beforeEach(() => {
    sent = [];
    answer = new HttpHeaders({ 'cache-control': 'no-cache', etag: '"7"', 'content-type': 'application/json' });
    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        ServerApiBackend,
        { provide: FetchBackend, useValue: fetch },
        { provide: SERVER_API_ORIGIN, useValue: 'http://127.0.0.1:5133/' },
        // The page being rendered, as the server platform knows it.
        { provide: PlatformLocation, useValue: { protocol: 'https:', hostname: 'onise.example', port: '' } }
      ]
    });
  });

  const run = async (url: string, method = 'GET') => {
    const req = method === 'GET' ? new HttpRequest('GET', url) : new HttpRequest(method as 'POST', url, {});
    const event = await firstValueFrom(TestBed.inject(ServerApiBackend).handle(req));
    return { to: sent.at(-1)!.url, response: event as HttpResponse<unknown> };
  };

  it('sends a relative /api/ request to the internal address', async () => {
    expect((await run('/api/v1/public/portfolios/onise?language=ka')).to)
      .toBe('http://127.0.0.1:5133/api/v1/public/portfolios/onise?language=ka');
  });

  it('sends one the platform made absolute on the page\'s own origin there too', async () => {
    expect((await run('https://onise.example/api/v1/public/portfolios/onise/work')).to)
      .toBe('http://127.0.0.1:5133/api/v1/public/portfolios/onise/work');
  });

  it('leaves another origin, and a path that is not the API, as they are', async () => {
    expect((await run('https://api.github.com/api/v1/x')).to).toBe('https://api.github.com/api/v1/x');
    expect((await run('https://onise.example/fonts/geist.woff2')).to).toBe('https://onise.example/fonts/geist.woff2');
  });

  it('takes no-cache off a public read, and keeps the rest of its headers', async () => {
    const { response } = await run('/api/v1/public/portfolios/onise');
    expect(response.headers.has('cache-control')).toBeFalse();
    expect(response.headers.get('etag')).toBe('"7"');
    expect((await run('/api/v1/themes/3f1c')).response.headers.has('cache-control')).toBeFalse();
  });

  it('keeps it where a response belongs to one reader, or the read is not public', async () => {
    answer = new HttpHeaders({ 'cache-control': 'private, no-cache' });
    expect((await run('/api/v1/public/portfolios/onise')).response.headers.get('cache-control')).toBe('private, no-cache');
    answer = new HttpHeaders({ 'cache-control': 'no-store' });
    expect((await run('/api/v1/public/portfolios/onise')).response.headers.get('cache-control')).toBe('no-store');
    answer = new HttpHeaders({ 'cache-control': 'no-cache', 'set-cookie': 'a=b' });
    expect((await run('/api/v1/public/portfolios/onise')).response.headers.get('cache-control')).toBe('no-cache');
    answer = new HttpHeaders({ 'cache-control': 'no-cache' });
    expect((await run('/api/v1/auth/me')).response.headers.get('cache-control')).toBe('no-cache');
    expect((await run('/api/v1/public/portfolios/onise/visits', 'POST')).response.headers.get('cache-control')).toBe('no-cache');
  });
});
