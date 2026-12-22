import { existsSync } from 'node:fs';
import { loadEnvFile } from 'node:process';
import { defineConfig, devices } from '@playwright/test';

// The tests sign in as the first administrator, whose random password is in .env.
if (existsSync('../.env')) {
  loadEnvFile('../.env');
}

/** Drives a real browser through the running Compose stack. */
export default defineConfig({
  testDir: 'e2e',
  globalSetup: './e2e/admin-setup.ts',
  forbidOnly: !!process.env['CI'],
  reporter: 'list',
  use: { baseURL: process.env['E2E_BASE_URL'] ?? 'http://localhost:8081', trace: 'retain-on-failure' },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
});
