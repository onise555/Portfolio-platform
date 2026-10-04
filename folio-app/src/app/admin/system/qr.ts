/**
 * A QR code, drawn here so the two-factor secret never leaves the page to be drawn elsewhere.
 *
 * Byte mode, error-correction level M, versions 1 to 40, the mask chosen by the standard's
 * penalty score - the subset of ISO 18004 an authenticator app needs for an otpauth URI. The
 * answer is a square of booleans, true where a module is dark; `toSvg` turns it into markup.
 * Modelled on Nayuki's reference implementation, reduced to one level and one mode.
 */
export function encodeQr(text: string): boolean[][] {
  const data = new TextEncoder().encode(text);
  const version = pickVersion(data.length);
  const bits: number[] = [];
  push(bits, 4, 4); // byte mode
  push(bits, data.length, version < 10 ? 8 : 16);
  for (const b of data) push(bits, b, 8);
  const capacity = dataCodewords(version) * 8;
  push(bits, 0, Math.min(4, capacity - bits.length));
  while (bits.length % 8) bits.push(0);
  for (let pad = 0xec; bits.length < capacity; pad ^= 0xec ^ 0x11) push(bits, pad, 8);
  const codewords: number[] = [];
  for (let i = 0; i < bits.length; i += 8) codewords.push(parseInt(bits.slice(i, i + 8).join(''), 2));

  const size = version * 4 + 17;
  const modules: boolean[][] = Array.from({ length: size }, () => Array<boolean>(size).fill(false));
  const reserved: boolean[][] = Array.from({ length: size }, () => Array<boolean>(size).fill(false));
  drawFunctionPatterns(version, size, modules, reserved);
  drawCodewords(interleave(codewords, version), size, modules, reserved);

  let best = 0;
  let bestScore = Infinity;
  for (let mask = 0; mask < 8; mask++) {
    applyMask(mask, size, modules, reserved);
    drawFormat(mask, size, modules);
    const score = penalty(size, modules);
    if (score < bestScore) { bestScore = score; best = mask; }
    applyMask(mask, size, modules, reserved);
  }
  applyMask(best, size, modules, reserved);
  drawFormat(best, size, modules);
  return modules;
}

/** The code as an SVG string, one path, with the quiet zone the standard asks for. */
export function toSvg(modules: boolean[][], border = 4): string {
  const n = modules.length;
  const parts: string[] = [];
  for (let y = 0; y < n; y++) for (let x = 0; x < n; x++) if (modules[y][x]) parts.push(`M${x + border},${y + border}h1v1h-1z`);
  const s = n + border * 2;
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${s} ${s}" shape-rendering="crispEdges" role="img" aria-label="QR code"><rect width="100%" height="100%" fill="#fff"/><path d="${parts.join('')}" fill="#000"/></svg>`;
}

// --- capacity, level M ------------------------------------------------------------------------

const ECC_PER_BLOCK = [0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28];
const BLOCKS = [0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49];

function rawDataModules(version: number): number {
  let result = (16 * version + 128) * version + 64;
  if (version >= 2) {
    const align = Math.floor(version / 7) + 2;
    result -= (25 * align - 10) * align - 55;
    if (version >= 7) result -= 36;
  }
  return result;
}
function dataCodewords(version: number): number {
  return Math.floor(rawDataModules(version) / 8) - ECC_PER_BLOCK[version] * BLOCKS[version];
}
function pickVersion(bytes: number): number {
  for (let v = 1; v <= 40; v++) {
    const header = 4 + (v < 10 ? 8 : 16);
    if (header + bytes * 8 <= dataCodewords(v) * 8) return v;
  }
  throw new Error('The text is too long for a QR code.');
}
function push(bits: number[], value: number, length: number): void {
  for (let i = length - 1; i >= 0; i--) bits.push((value >>> i) & 1);
}

// --- Reed-Solomon over GF(256) ----------------------------------------------------------------

function gfMul(a: number, b: number): number {
  let z = 0;
  for (let i = 7; i >= 0; i--) {
    z = (z << 1) ^ ((z >>> 7) * 0x11d);
    z ^= ((b >>> i) & 1) * a;
  }
  return z;
}
function rsDivisor(degree: number): number[] {
  const result = Array<number>(degree).fill(0);
  result[degree - 1] = 1;
  let root = 1;
  for (let i = 0; i < degree; i++) {
    for (let j = 0; j < degree; j++) {
      result[j] = gfMul(result[j], root);
      if (j + 1 < degree) result[j] ^= result[j + 1];
    }
    root = gfMul(root, 2);
  }
  return result;
}
function rsRemainder(data: number[], divisor: number[]): number[] {
  const result = Array<number>(divisor.length).fill(0);
  for (const b of data) {
    const factor = b ^ (result.shift() as number);
    result.push(0);
    divisor.forEach((coef, i) => { result[i] ^= gfMul(coef, factor); });
  }
  return result;
}
function interleave(data: number[], version: number): number[] {
  const blocks = BLOCKS[version];
  const ecc = ECC_PER_BLOCK[version];
  const raw = Math.floor(rawDataModules(version) / 8);
  const shortBlocks = blocks - (raw % blocks);
  const shortLen = Math.floor(raw / blocks);
  const divisor = rsDivisor(ecc);
  const out: number[][] = [];
  for (let i = 0, k = 0; i < blocks; i++) {
    const len = shortLen - ecc + (i < shortBlocks ? 0 : 1);
    const dat = data.slice(k, k + len);
    k += len;
    const rem = rsRemainder(dat, divisor);
    if (i < shortBlocks) dat.push(0);
    out.push(dat.concat(rem));
  }
  const result: number[] = [];
  for (let i = 0; i < out[0].length; i++) {
    out.forEach((block, j) => {
      if (i !== shortLen - ecc || j >= shortBlocks) result.push(block[i]);
    });
  }
  return result;
}

// --- the drawing --------------------------------------------------------------------------------

function drawFunctionPatterns(version: number, size: number, m: boolean[][], r: boolean[][]): void {
  const set = (x: number, y: number, dark: boolean) => { m[y][x] = dark; r[y][x] = true; };
  for (let i = 0; i < size; i++) { set(6, i, i % 2 === 0); set(i, 6, i % 2 === 0); }
  const finder = (cx: number, cy: number) => {
    for (let dy = -4; dy <= 4; dy++) for (let dx = -4; dx <= 4; dx++) {
      const x = cx + dx, y = cy + dy;
      if (x < 0 || y < 0 || x >= size || y >= size) continue;
      const d = Math.max(Math.abs(dx), Math.abs(dy));
      set(x, y, d !== 2 && d !== 4);
    }
  };
  finder(3, 3); finder(size - 4, 3); finder(3, size - 4);
  const positions = alignmentPositions(version);
  for (const cy of positions) for (const cx of positions) {
    if ((cx === 6 && cy === 6) || (cx === 6 && cy === size - 7) || (cx === size - 7 && cy === 6)) continue;
    for (let dy = -2; dy <= 2; dy++) for (let dx = -2; dx <= 2; dx++) set(cx + dx, cy + dy, Math.max(Math.abs(dx), Math.abs(dy)) !== 1);
  }
  // Format areas, reserved now and written once the mask is chosen.
  for (let i = 0; i < 9; i++) { r[8][i] = true; r[i][8] = true; }
  for (let i = 0; i < 8; i++) { r[8][size - 1 - i] = true; r[size - 1 - i][8] = true; }
  m[size - 8][8] = true; r[size - 8][8] = true;
  if (version >= 7) {
    let rem = version;
    for (let i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >>> 11) * 0x1f25);
    const bits = (version << 12) | rem;
    for (let i = 0; i < 18; i++) {
      const dark = ((bits >>> i) & 1) !== 0;
      const a = size - 11 + (i % 3), b = Math.floor(i / 3);
      set(a, b, dark); set(b, a, dark);
    }
  }
}
function alignmentPositions(version: number): number[] {
  if (version === 1) return [];
  const count = Math.floor(version / 7) + 2;
  const size = version * 4 + 17;
  const step = version === 32 ? 26 : Math.ceil((version * 4 + 4) / (count * 2 - 2)) * 2;
  const result = [6];
  for (let pos = size - 7; result.length < count; pos -= step) result.splice(1, 0, pos);
  return result;
}
function drawCodewords(data: number[], size: number, m: boolean[][], r: boolean[][]): void {
  let i = 0;
  for (let right = size - 1; right >= 1; right -= 2) {
    if (right === 6) right = 5;
    for (let vert = 0; vert < size; vert++) {
      for (let j = 0; j < 2; j++) {
        const x = right - j;
        const upward = ((right + 1) & 2) === 0;
        const y = upward ? size - 1 - vert : vert;
        if (!r[y][x] && i < data.length * 8) {
          m[y][x] = ((data[i >>> 3] >>> (7 - (i & 7))) & 1) !== 0;
          i++;
        }
      }
    }
  }
}
function applyMask(mask: number, size: number, m: boolean[][], r: boolean[][]): void {
  for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) {
    if (r[y][x]) continue;
    let invert = false;
    switch (mask) {
      case 0: invert = (x + y) % 2 === 0; break;
      case 1: invert = y % 2 === 0; break;
      case 2: invert = x % 3 === 0; break;
      case 3: invert = (x + y) % 3 === 0; break;
      case 4: invert = (Math.floor(x / 3) + Math.floor(y / 2)) % 2 === 0; break;
      case 5: invert = ((x * y) % 2) + ((x * y) % 3) === 0; break;
      case 6: invert = (((x * y) % 2) + ((x * y) % 3)) % 2 === 0; break;
      default: invert = (((x + y) % 2) + ((x * y) % 3)) % 2 === 0; break;
    }
    if (invert) m[y][x] = !m[y][x];
  }
}
function drawFormat(mask: number, size: number, m: boolean[][]): void {
  const data = (0 << 3) | mask; // level M is 00
  let rem = data;
  for (let i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >>> 9) * 0x537);
  const bits = ((data << 10) | rem) ^ 0x5412;
  const at = (i: number) => ((bits >>> i) & 1) !== 0;
  for (let i = 0; i <= 5; i++) m[i][8] = at(i);
  m[7][8] = at(6); m[8][8] = at(7); m[8][7] = at(8);
  for (let i = 9; i < 15; i++) m[8][14 - i] = at(i);
  for (let i = 0; i < 8; i++) m[8][size - 1 - i] = at(i);
  for (let i = 8; i < 15; i++) m[size - 15 + i][8] = at(i);
  m[size - 8][8] = true;
}
function penalty(size: number, m: boolean[][]): number {
  let score = 0;
  const run = (line: (i: number) => boolean) => {
    let last = line(0), n = 1;
    const history = [0, 0, 0, 0, 0, 0, 0];
    const finderLike = () => {
      const core = history[1] > 0 && history[2] === history[1] && history[3] === history[1] * 3 && history[4] === history[1] && history[5] === history[1];
      return (core && history[0] >= history[1] * 4 && history[6] >= history[1] ? 1 : 0) + (core && history[6] >= history[1] * 4 && history[0] >= history[1] ? 1 : 0);
    };
    const add = (len: number) => { history.pop(); history.unshift(len); };
    for (let i = 1; i <= size; i++) {
      const cur = i < size ? line(i) : !last;
      if (i < size && cur === last) { n++; continue; }
      if (n >= 5) score += 3 + (n - 5);
      if (last) { add(n); } else { add(n); score += finderLike() * 40; }
      last = cur; n = 1;
    }
  };
  for (let y = 0; y < size; y++) run(x => m[y][x]);
  for (let x = 0; x < size; x++) run(y => m[y][x]);
  for (let y = 0; y < size - 1; y++) for (let x = 0; x < size - 1; x++) {
    const c = m[y][x];
    if (c === m[y][x + 1] && c === m[y + 1][x] && c === m[y + 1][x + 1]) score += 3;
  }
  let dark = 0;
  for (const row of m) for (const c of row) if (c) dark++;
  const total = size * size;
  const k = Math.ceil(Math.abs(dark * 20 - total * 10) / total) - 1;
  return score + k * 10;
}
