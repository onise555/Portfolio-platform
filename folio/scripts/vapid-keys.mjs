// Prints a fresh VAPID key pair (RFC 8292) for web push, in the shapes WebPush:PublicKey and
// WebPush:PrivateKey take: the public key as a 65-byte uncompressed P-256 point and the private
// key as its 32-byte scalar, both base64url without padding.
//
//   node folio/scripts/vapid-keys.mjs
//
// Generate once per deployment and keep the pair: every browser subscribes against the public
// key, so a new pair means every browser has to subscribe again.

import { generateKeyPairSync } from 'node:crypto';

const { publicKey, privateKey } = generateKeyPairSync('ec', { namedCurve: 'prime256v1' });
const pub = publicKey.export({ format: 'jwk' });
const priv = privateKey.export({ format: 'jwk' });

const bytes = s => Buffer.from(s, 'base64url');
const uncompressed = Buffer.concat([Buffer.from([0x04]), bytes(pub.x), bytes(pub.y)]);

console.log(`WebPush__PublicKey=${uncompressed.toString('base64url')}`);
console.log(`WebPush__PrivateKey=${bytes(priv.d).toString('base64url')}`);
console.log('WebPush__Subject=mailto:you@example.com');
