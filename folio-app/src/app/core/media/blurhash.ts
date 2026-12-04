/**
 * BlurHash, decoded. https://blurha.sh - the algorithm is public domain and short enough to own.
 *
 * The server writes `MediaAsset.Placeholder` as a blurhash at upload (Infrastructure/Media/
 * BlurHash.cs), and a page paints it behind the picture while the bytes are in flight: the box
 * holds the image's own colours instead of a blank rectangle, which is the whole of "CLS = 0 on
 * load" as a visitor experiences it.
 *
 * Two decoders on purpose. `averageColor` reads the DC term alone - four characters, no canvas,
 * runs on the server - so the server-rendered HTML already carries the right colour. `toDataUrl`
 * renders the full hash on a small canvas, which only a browser has, and replaces the flat
 * colour with the blur once the page is idle.
 */

import { signal } from '@angular/core';

const ALPHABET = '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz#$%*+,-.:;=?@[]^_{|}~';

function decode83(s: string): number {
  let value = 0;
  for (const c of s) value = value * 83 + ALPHABET.indexOf(c);
  return value;
}

function sRGBToLinear(v: number): number {
  const x = v / 255;
  return x <= 0.04045 ? x / 12.92 : Math.pow((x + 0.055) / 1.055, 2.4);
}

function linearTosRGB(v: number): number {
  const x = Math.max(0, Math.min(1, v));
  return Math.round(x <= 0.0031308 ? x * 12.92 * 255 + 0.5 : (1.055 * Math.pow(x, 1 / 2.4) - 0.055) * 255 + 0.5);
}

function signPow(v: number, e: number): number {
  return Math.sign(v) * Math.pow(Math.abs(v), e);
}

export function isBlurHash(hash: string | null | undefined): hash is string {
  if (!hash || hash.length < 6) return false;
  const size = decode83(hash[0]);
  const x = (size % 9) + 1;
  const y = Math.floor(size / 9) + 1;
  return hash.length === 4 + 2 * x * y && [...hash].every(c => ALPHABET.includes(c));
}

/** The image's average colour as `rgb(r, g, b)`. Enough for the server render. */
export function averageColor(hash: string): string | null {
  if (!isBlurHash(hash)) return null;
  const value = decode83(hash.substring(2, 6));
  const r = linearTosRGB(sRGBToLinear(value >> 16));
  const g = linearTosRGB(sRGBToLinear((value >> 8) & 255));
  const b = linearTosRGB(sRGBToLinear(value & 255));
  return `rgb(${r}, ${g}, ${b})`;
}

/** The full blur as pixels. `width × height` small - 32 by 32 is plenty behind a photograph. */
export function decode(hash: string, width: number, height: number, punch = 1): Uint8ClampedArray | null {
  if (!isBlurHash(hash)) return null;

  const size = decode83(hash[0]);
  const numX = (size % 9) + 1;
  const numY = Math.floor(size / 9) + 1;
  const maximum = ((decode83(hash[1]) + 1) / 166) * punch;

  const colors: [number, number, number][] = [];
  for (let i = 0; i < numX * numY; i++) {
    if (i === 0) {
      const v = decode83(hash.substring(2, 6));
      colors.push([sRGBToLinear(v >> 16), sRGBToLinear((v >> 8) & 255), sRGBToLinear(v & 255)]);
    } else {
      const v = decode83(hash.substring(4 + i * 2, 6 + i * 2));
      colors.push([
        signPow((Math.floor(v / (19 * 19)) - 9) / 9, 2) * maximum,
        signPow((Math.floor(v / 19) % 19 - 9) / 9, 2) * maximum,
        signPow((v % 19 - 9) / 9, 2) * maximum
      ]);
    }
  }

  // Each cosine once: the same values the loop below used to compute per pixel per component,
  // 32 768 calls for a 4x4 hash at 32x32; a throttled phone spent ~8 ms of Home's load on them.
  const cosX = new Float64Array(width * numX);
  for (let x = 0; x < width; x++) for (let i = 0; i < numX; i++) cosX[x * numX + i] = Math.cos((Math.PI * x * i) / width);
  const cosY = new Float64Array(height * numY);
  for (let y = 0; y < height; y++) for (let j = 0; j < numY; j++) cosY[y * numY + j] = Math.cos((Math.PI * y * j) / height);

  const pixels = new Uint8ClampedArray(width * height * 4);
  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      let r = 0, g = 0, b = 0;
      for (let j = 0; j < numY; j++) {
        for (let i = 0; i < numX; i++) {
          const basis = cosX[x * numX + i] * cosY[y * numY + j];
          const c = colors[i + j * numX];
          r += c[0] * basis; g += c[1] * basis; b += c[2] * basis;
        }
      }
      const p = 4 * (x + y * width);
      pixels[p] = linearTosRGB(r); pixels[p + 1] = linearTosRGB(g); pixels[p + 2] = linearTosRGB(b); pixels[p + 3] = 255;
    }
  }
  return pixels;
}

/**
 * The blur as a data URL, or null where there is no canvas (the server) or no valid hash - and
 * null until the page is idle. Drawing it is a decode and a PNG encode, ~1-2 ms a picture on a
 * throttled phone, and every card asked for its own while the page hydrated: on Home that put
 * 13 ms of pictures nobody could see yet into the task the reader waits behind. The blurs are
 * drawn in idle time instead, a few at a time, and a signal tells whatever asked (a computed, a
 * template) to ask again; until then the box has its flat average colour, as the server drew it.
 */
export function toDataUrl(hash: string, width = 32, height = 32): string | null {
  if (typeof document === 'undefined') return null;
  const key = `${width}x${height}:${hash}`;
  const known = drawn();
  if (known.has(key)) return known.get(key) ?? null;
  if (!waiting.has(key)) waiting.set(key, [hash, width, height]);
  if (!scheduled) {
    scheduled = true;
    later(drawSome);
  }
  return null;
}

/** The blurs drawn so far, by size and hash. */
const drawn = signal<ReadonlyMap<string, string | null>>(new Map());
const waiting = new Map<string, [string, number, number]>();
let scheduled = false;

function later(run: (deadline?: IdleDeadline) => void): void {
  if (typeof requestIdleCallback === 'function') requestIdleCallback(run, { timeout: 2000 });
  else setTimeout(run, 0);
}

/** As many as the idle period has room for - at least one - and the rest in the next. */
function drawSome(deadline?: IdleDeadline): void {
  const next = new Map(drawn());
  for (const [key, [hash, width, height]] of waiting) {
    next.set(key, draw(hash, width, height));
    waiting.delete(key);
    if (deadline && !deadline.didTimeout && deadline.timeRemaining() < 3) break;
  }
  drawn.set(next);
  if (waiting.size) later(drawSome);
  else scheduled = false;
}

function draw(hash: string, width: number, height: number): string | null {
  const pixels = decode(hash, width, height);
  if (!pixels) return null;
  const canvas = document.createElement('canvas');
  canvas.width = width; canvas.height = height;
  const ctx = canvas.getContext('2d');
  if (!ctx) return null;
  const image = ctx.createImageData(width, height);
  image.data.set(pixels);
  ctx.putImageData(image, 0, 0);
  return canvas.toDataURL();
}
