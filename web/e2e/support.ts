import AxeBuilder from '@axe-core/playwright';
import { Page, expect } from '@playwright/test';

export const PASSWORD = 'correct horse battery staple';

export const newEmail = () => `e2e-${crypto.randomUUID()}@example.test`;

export async function register(page: Page, fullName: string, email = newEmail()): Promise<string> {
  await page.goto('/register');
  await page.getByLabel('Full name').fill(fullName);
  await page.getByLabel('Email').fill(email);
  await page.getByLabel('Password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Create account' }).click();
  await expect(page.getByRole('heading', { name: `Welcome, ${fullName}` })).toBeVisible();
  return email;
}

export async function signIn(page: Page, email: string, password = PASSWORD): Promise<void> {
  await page.goto('/login');
  await page.getByLabel('Email').fill(email);
  await page.getByLabel('Password').fill(password);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('heading', { name: /^Welcome/ })).toBeVisible();
}

export async function signInAsAdmin(page: Page): Promise<void> {
  await signIn(page, process.env['FIRST_ADMIN_EMAIL'] ?? '', process.env['FIRST_ADMIN_PASSWORD'] ?? '');
}

/** Checks the current screen for accessibility problems that a program can detect. */
export async function expectAccessible(page: Page): Promise<void> {
  const result = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze();
  expect(result.violations.map((violation) => `${violation.id}: ${violation.nodes[0]?.html}`)).toEqual([]);
}
