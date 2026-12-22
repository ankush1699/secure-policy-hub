import { expect, test } from '@playwright/test';
import { expectAccessible, newEmail, register, signInAsAdmin } from './support';

test('a customer registers, stays signed in after a reload and signs out', async ({ page, context }) => {
  await page.goto('/admin/users');
  await expect(page).toHaveURL(/\/login\?returnUrl=/);
  await expectAccessible(page);

  await register(page, 'Rita Reload');
  await expectAccessible(page);
  await page.reload();
  await expect(page.getByRole('heading', { name: 'Welcome, Rita Reload' })).toBeVisible();

  const cookies = await context.cookies(`${new URL(page.url()).origin}/api/v1/auth/refresh`);
  expect(cookies).toHaveLength(1);
  expect(cookies[0]).toMatchObject({ httpOnly: true, secure: true, sameSite: 'Strict', path: '/api/v1/auth' });
  // eslint-disable-next-line no-restricted-globals -- reads the forbidden places to prove they are empty
  const visibleToScripts = await page.evaluate(() => document.cookie + JSON.stringify({ ...localStorage, ...sessionStorage }));
  expect(visibleToScripts).toBe('{}');

  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible();
  await page.reload();
  await page.goto('/');
  await expect(page).toHaveURL(/\/login/);
});

test('signing out in one tab signs out the other', async ({ page, context }) => {
  await register(page, 'Tom Tabs');
  const other = await context.newPage();
  await other.goto('/');
  await expect(other.getByRole('heading', { name: 'Welcome, Tom Tabs' })).toBeVisible();

  await page.getByRole('button', { name: 'Sign out' }).click();

  await expect(other).toHaveURL(/\/login/);
});

test('a wrong password shows one general message', async ({ page }) => {
  await page.goto('/login');
  await page.getByLabel('Email').fill(newEmail());
  await page.getByLabel('Password').fill('not the password');
  await page.getByRole('button', { name: 'Sign in' }).click();

  await expect(page.getByRole('alert')).toContainText('The email or password is wrong');
});

test('an administrator changes a role', async ({ page, browser }) => {
  const customer = await (await browser.newContext()).newPage();
  const name = `Aaron ${crypto.randomUUID().slice(0, 8)}`;
  await register(customer, name, `0-${crypto.randomUUID()}@example.test`);

  await signInAsAdmin(page);
  await page.getByRole('link', { name: 'Open users' }).click();
  await expect(page.getByRole('table')).toBeVisible();
  await expectAccessible(page);
  await page.getByRole('combobox', { name: `Role of ${name}` }).click();
  await page.getByRole('option', { name: 'Agent' }).click();

  await expect(page.getByText(`${name} now has the role Agent.`)).toBeVisible();
});
