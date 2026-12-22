import { createHmac } from 'node:crypto';

// Plays the authenticator app: RFC 6238 with SHA-1, six digits and 30 seconds.

export const currentStep = (): number => Math.floor(Date.now() / 30_000);

export function codeAt(secret: string, step: number): string {
  const bits = [...secret]
    .map((letter) => 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'.indexOf(letter).toString(2).padStart(5, '0'))
    .join('');
  const key = Buffer.from((bits.match(/.{8}/g) ?? []).map((byte) => parseInt(byte, 2)));
  const message = Buffer.alloc(8);
  message.writeBigInt64BE(BigInt(step));
  const hash = createHmac('sha1', key).update(message).digest();
  const number = hash.readUInt32BE(hash.readUInt8(hash.length - 1) & 15) & 0x7fffffff;
  return String(number % 1_000_000).padStart(6, '0');
}
