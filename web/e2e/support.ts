import AxeBuilder from '@axe-core/playwright';
import { Browser, Page, expect } from '@playwright/test';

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

/** A page in its own browser profile, for a second person. */
export async function newPage(browser: Browser): Promise<Page> {
  return (await browser.newContext()).newPage();
}

/** Goes through the pages of a list until the control appears. */
async function findInList(page: Page, name: string) {
  const control = page.getByRole('combobox', { name });
  await expect(page.getByRole('table')).toBeVisible();
  const next = page.getByRole('button', { name: 'Next page' });
  while (!(await control.isVisible()) && (await next.isEnabled())) {
    const range = page.locator('.mat-mdc-paginator-range-label');
    const before = await range.innerText();
    await next.click();
    await expect(range).not.toHaveText(before);
    await expect(page.getByRole('progressbar')).toHaveCount(0);
  }
  return control;
}

export async function setRole(page: Page, fullName: string, role: string): Promise<void> {
  await page.goto('/admin/users');
  await (await findInList(page, `Role of ${fullName}`)).click();
  await page.getByRole('option', { name: role }).click();
  await expect(page.getByText(`${fullName} now has the role ${role}.`)).toBeVisible();
}

export async function assignAgent(page: Page, customerName: string, agentName: string): Promise<void> {
  await page.goto('/admin/customers');
  await (await findInList(page, `Agent of ${customerName}`)).click();
  await page.getByRole('option', { name: agentName }).click();
  await expect(page.getByText(`Saved the agent of ${customerName}.`)).toBeVisible();
}

/** Checks the current screen for accessibility problems that a program can detect. */
export async function expectAccessible(page: Page): Promise<void> {
  const result = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze();
  expect(result.violations.map((violation) => `${violation.id}: ${violation.nodes[0]?.html}`)).toEqual([]);
}
