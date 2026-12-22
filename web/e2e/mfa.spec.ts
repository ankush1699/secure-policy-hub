import { expect, test } from '@playwright/test';
import { adminCode, expectAccessible, fillLogin, newPage, register, setRole, signInAsAdmin } from './support';
import { codeAt, currentStep } from './totp';

test('a customer turns on two-step sign-in and needs a code from then on', async ({ page }) => {
  const email = await register(page, 'Mia Mfa');
  await page.getByRole('link', { name: 'Open sign-in security' }).click();
  await page.getByLabel('Password').fill('correct horse battery staple');
  await expectAccessible(page);
  await page.getByRole('button', { name: 'Set up' }).click();
  await expect(page.getByRole('img', { name: 'QR code' })).toBeVisible();
  await expectAccessible(page);

  const secret = await page.locator('.secret').innerText();
  const step = currentStep();
  await page.getByRole('textbox', { name: 'Code' }).fill(codeAt(secret, step));
  await page.getByRole('button', { name: 'Turn on' }).click();
  await expect(page.getByRole('listitem')).toHaveCount(10);
  await expectAccessible(page);
  const recoveryCode = await page.getByRole('listitem').first().innerText();
  await page.getByRole('button', { name: 'I have saved them' }).click();
  await expect(page.getByRole('heading', { name: 'Two-step sign-in is on' })).toBeVisible();

  await page.getByRole('button', { name: 'Sign out' }).click();
  await fillLogin(page, email);
  await expect(page.getByText('Enter the code from your authenticator app')).toBeVisible();
  await expectAccessible(page);
  await page.getByRole('textbox', { name: 'Code' }).fill(codeAt(secret, step));
  await page.getByRole('button', { name: 'Continue' }).click();
  await expect(page.getByRole('alert')).toContainText('already used');
  await page.getByRole('textbox', { name: 'Code' }).fill(codeAt(secret, Math.max(step + 1, currentStep())));
  await page.getByRole('button', { name: 'Continue' }).click();
  await expect(page.getByRole('heading', { name: 'Welcome, Mia Mfa' })).toBeVisible();

  await page.getByRole('button', { name: 'Sign out' }).click();
  await fillLogin(page, email);
  await page.getByRole('textbox', { name: 'Code' }).fill(recoveryCode);
  await page.getByRole('button', { name: 'Continue' }).click();
  await expect(page.getByRole('heading', { name: 'Welcome, Mia Mfa' })).toBeVisible();
});

test('changing a role asks for a code when the last one is old', async ({ page, browser }) => {
  const name = `Olga ${crypto.randomUUID().slice(0, 8)}`;
  await register(await newPage(browser), name);
  await signInAsAdmin(page, 3);

  // Stands in for waiting 15 minutes. MfaTests checks that the API really answers like this.
  await page.route(
    '**/api/v1/admin/users/*/role',
    (route) => route.fulfill({ status: 403, json: { title: 'Confirm with your second factor.', code: 'mfa_required' } }),
    { times: 1 },
  );
  await setRole(page, name, 'Agent', async () => {
    await expect(page.getByRole('dialog', { name: 'Confirm it is you' })).toBeVisible();
    await expectAccessible(page);
    await page.getByRole('textbox', { name: 'Code' }).fill(adminCode(4));
    await page.getByRole('button', { name: 'Confirm' }).click();
  });
});
