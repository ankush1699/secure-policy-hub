import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { FullConfig } from '@playwright/test';
import { codeAt, currentStep } from './totp';

const STATE = '.e2e-admin.json';

interface State {
  secret: string;
  lastStep: number;
}

/**
 * Gives the tests ten recovery codes of the first administrator. The tests run in parallel, and an
 * authenticator code works only once per 30 seconds. The first run sets two-step sign-in up and keeps
 * the secret in a file that Git ignores.
 */
export default async function setUpAdmin(config: FullConfig): Promise<void> {
  const base = config.projects[0]?.use.baseURL;
  const post = async <T>(path: string, body: object, token?: string): Promise<T> => {
    const response = await fetch(`${base}/api/v1/auth/${path}`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', ...(token && { Authorization: `Bearer ${token}` }) },
      body: JSON.stringify(body),
    });
    if (!response.ok) {
      throw new Error(`${path} answered ${response.status}: ${await response.text()}`);
    }
    return (await response.json()) as T;
  };

  const password = process.env['FIRST_ADMIN_PASSWORD'];
  const login = await post<{ challenge?: string; accessToken: string }>('login', {
    email: process.env['FIRST_ADMIN_EMAIL'],
    password,
  });

  let codes: string[];
  if (login.challenge) {
    if (!existsSync(STATE)) {
      throw new Error(
        `The administrator already uses two-step sign-in, and web/${STATE} is missing. Start with an empty database: docker compose down -v`,
      );
    }
    const state = JSON.parse(readFileSync(STATE, 'utf8')) as State;
    const { accessToken } = await post<{ accessToken: string }>('login/mfa', {
      challenge: login.challenge,
      code: await nextCode(state),
    });
    codes = (await post<{ recoveryCodes: string[] }>('mfa/recovery-codes', { code: await nextCode(state) }, accessToken))
      .recoveryCodes;
  } else {
    const { secret } = await post<{ secret: string }>('mfa/setup', { password }, login.accessToken);
    const code = await nextCode({ secret, lastStep: 0 });
    codes = (await post<{ recoveryCodes: string[] }>('mfa/enable', { code }, login.accessToken)).recoveryCodes;
  }

  process.env['ADMIN_RECOVERY_CODES'] = codes.join(' ');
}

/** The server accepts each code once, and codes up to 30 seconds early. */
async function nextCode(state: State): Promise<string> {
  state.lastStep = Math.max(state.lastStep + 1, currentStep());
  while (currentStep() + 1 < state.lastStep) {
    await new Promise((resolve) => setTimeout(resolve, 1000));
  }
  writeFileSync(STATE, JSON.stringify(state), { mode: 0o600 });
  return codeAt(state.secret, state.lastStep);
}
