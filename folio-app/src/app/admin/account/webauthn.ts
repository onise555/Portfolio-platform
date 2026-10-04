/**
 * The translation between the API's WebAuthn JSON and the browser's WebAuthn objects.
 *
 * The server runs Fido2NetLib 4. Its options JSON (`optionsJson` from `.../begin`) carries every
 * binary member - `challenge`, `user.id`, each credential `id` - as unpadded base64url, and the
 * browser wants those as ArrayBuffers. Going back, the library deserialises the
 * W3C `PublicKeyCredential` JSON shape (`id`, `rawId`, `type`, `response`,
 * `clientExtensionResults`) with every binary member again as unpadded base64url, strictly: a
 * `+`, `/` or `=` is refused. Transports are an enum on the server, so only the six it knows are
 * sent; a newer one would make the whole response unreadable rather than merely unlisted.
 *
 * Nulls are removed from the options before they reach the browser: WebIDL turns a null
 * `timeout` into zero and a null nested dictionary into an error, where an absent member means
 * the default.
 */

const KNOWN_TRANSPORTS = new Set(['usb', 'nfc', 'ble', 'internal', 'hybrid', 'smart-card']);

export function passkeysSupported(): boolean {
  return typeof window !== 'undefined' && typeof window.PublicKeyCredential === 'function' && !!navigator.credentials;
}

export function base64UrlToBuffer(value: string): ArrayBuffer {
  const base64 = value.replace(/-/g, '+').replace(/_/g, '/');
  const padded = base64 + '='.repeat((4 - (base64.length % 4)) % 4);
  const binary = atob(padded);
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
  return bytes.buffer;
}

export function bufferToBase64Url(buffer: ArrayBuffer | ArrayBufferView): string {
  const bytes = buffer instanceof ArrayBuffer ? new Uint8Array(buffer) : new Uint8Array(buffer.buffer, buffer.byteOffset, buffer.byteLength);
  let binary = '';
  for (const b of bytes) binary += String.fromCharCode(b);
  return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

type Json = Record<string, unknown>;

/** `optionsJson` from register/begin, ready for `navigator.credentials.create({ publicKey })`. */
export function toCreationOptions(optionsJson: string): PublicKeyCredentialCreationOptions {
  const o = withoutNulls(JSON.parse(optionsJson)) as Json;
  const user = o['user'] as Json;
  return {
    ...(o as unknown as PublicKeyCredentialCreationOptions),
    challenge: base64UrlToBuffer(o['challenge'] as string),
    user: { ...(user as unknown as PublicKeyCredentialUserEntity), id: base64UrlToBuffer(user['id'] as string) },
    excludeCredentials: descriptors(o['excludeCredentials'])
  };
}

/** `optionsJson` from login/begin, ready for `navigator.credentials.get({ publicKey })`. */
export function toRequestOptions(optionsJson: string): PublicKeyCredentialRequestOptions {
  const o = withoutNulls(JSON.parse(optionsJson)) as Json;
  const options: PublicKeyCredentialRequestOptions = {
    ...(o as unknown as PublicKeyCredentialRequestOptions),
    challenge: base64UrlToBuffer(o['challenge'] as string)
  };
  const allow = descriptors(o['allowCredentials']);
  if (allow) options.allowCredentials = allow; else delete options.allowCredentials;
  return options;
}

/** The new credential as the `responseJson` register/complete reads. */
export function attestationJson(credential: PublicKeyCredential, optionsJson: string): string {
  const response = credential.response as AuthenticatorAttestationResponse;
  const transports = typeof response.getTransports === 'function'
    ? response.getTransports().filter(t => KNOWN_TRANSPORTS.has(t))
    : [];
  return JSON.stringify({
    id: credential.id,
    rawId: bufferToBase64Url(credential.rawId),
    type: credential.type,
    response: {
      attestationObject: bufferToBase64Url(response.attestationObject),
      clientDataJSON: bufferToBase64Url(response.clientDataJSON),
      transports
    },
    clientExtensionResults: requestedExtensions(credential, optionsJson)
  });
}

/** The signed assertion as the `responseJson` login/complete reads. */
export function assertionJson(credential: PublicKeyCredential, optionsJson: string): string {
  const response = credential.response as AuthenticatorAssertionResponse;
  return JSON.stringify({
    id: credential.id,
    rawId: bufferToBase64Url(credential.rawId),
    type: credential.type,
    response: {
      authenticatorData: bufferToBase64Url(response.authenticatorData),
      clientDataJSON: bufferToBase64Url(response.clientDataJSON),
      signature: bufferToBase64Url(response.signature),
      userHandle: response.userHandle ? bufferToBase64Url(response.userHandle) : null
    },
    clientExtensionResults: requestedExtensions(credential, optionsJson)
  });
}

/**
 * The browser's words for a ceremony that did not finish. The person cancelling the prompt is
 * the common case and is not an error worth alarming anyone over.
 */
export function ceremonyMessage(error: unknown): string {
  const name = (error as { name?: string } | null)?.name;
  if (name === 'NotAllowedError') return 'The passkey prompt was closed or timed out. Nothing was changed.';
  if (name === 'InvalidStateError') return 'This device already holds a passkey for this account.';
  if (name === 'SecurityError') return 'This address cannot use passkeys. They need HTTPS, or localhost, on the domain the server is configured for.';
  if (name === 'NotSupportedError') return 'This device has no authenticator that can make a passkey.';
  if (name === 'AbortError') return 'The passkey prompt was cancelled.';
  return (error as { message?: string } | null)?.message || 'The passkey could not be used.';
}

/**
 * Only the extension outputs the server asked for. Browsers add outputs of their own, and the
 * server's model has a typed member for each extension it knows - an output it was not
 * expecting, in a shape it was not expecting, is a reason for the whole response to be refused.
 */
function requestedExtensions(credential: PublicKeyCredential, optionsJson: string): Json {
  const requested = (withoutNulls(JSON.parse(optionsJson)) as Json)['extensions'] as Json | undefined;
  if (!requested) return {};
  const results = credential.getClientExtensionResults() as Json;
  const out: Json = {};
  for (const key of Object.keys(requested)) if (key in results) out[key] = results[key];
  return out;
}

function descriptors(value: unknown): PublicKeyCredentialDescriptor[] | undefined {
  if (!Array.isArray(value)) return undefined;
  return value.map(d => {
    const descriptor = d as Json;
    const out: PublicKeyCredentialDescriptor = { type: 'public-key', id: base64UrlToBuffer(descriptor['id'] as string) };
    if (Array.isArray(descriptor['transports'])) out.transports = descriptor['transports'] as AuthenticatorTransport[];
    return out;
  });
}

function withoutNulls(value: unknown): unknown {
  if (Array.isArray(value)) return value.map(withoutNulls);
  if (value && typeof value === 'object') {
    const out: Json = {};
    for (const [k, v] of Object.entries(value)) if (v !== null && v !== undefined) out[k] = withoutNulls(v);
    return out;
  }
  return value;
}
