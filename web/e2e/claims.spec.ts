import { Page, expect, test } from '@playwright/test';
import { assignAgent, expectAccessible, newPage, register, setRole, signIn, signInAsAdmin } from './support';

const SCRIPT = '<img src=x onerror="document.title=\'hacked\'"><script>document.title="hacked"</script>';

/** Opens the claims list and goes to the newest claim of this customer. */
async function openClaim(page: Page, customer: string): Promise<void> {
  await page.goto('/claims');
  await page.getByRole('row').filter({ hasText: customer }).getByRole('link').click();
}

test('a large claim needs two adjusters and a script in its text stays text', async ({ page, browser }) => {
  test.slow();
  const tag = crypto.randomUUID().slice(0, 8);
  const [customer, agent, first, second] = await Promise.all([1, 2, 3, 4].map(() => newPage(browser)));
  await register(customer, `Clara ${tag}`);
  const agentEmail = await register(agent, `Alan ${tag}`);
  const firstEmail = await register(first, `Fiona ${tag}`);
  const secondEmail = await register(second, `Sam ${tag}`);
  await signInAsAdmin(page, 0);
  await setRole(page, `Alan ${tag}`, 'Agent');
  await setRole(page, `Fiona ${tag}`, 'Adjuster');
  await setRole(page, `Sam ${tag}`, 'Adjuster');
  await assignAgent(page, `Clara ${tag}`, `Alan ${tag}`);
  for (const [person, email] of [
    [agent, agentEmail],
    [first, firstEmail],
    [second, secondEmail],
  ] as const) {
    await person.getByRole('button', { name: 'Sign out' }).click();
    await signIn(person, email);
  }

  await agent.goto('/policies/new');
  await agent.getByRole('combobox', { name: 'Customer' }).click();
  await agent.getByRole('option', { name: `Clara ${tag}` }).click();
  await agent.getByLabel('Premium').fill('900');
  await agent.getByLabel('Coverage').fill('50000');
  await agent.getByLabel('Start date').fill('2026-01-01');
  await agent.getByLabel('End date').fill('2099-01-01');
  await agent.getByRole('button', { name: 'Save draft' }).click();
  await agent.getByRole('button', { name: 'Send quote' }).click();
  await agent.getByRole('button', { name: 'Activate' }).click();
  await expect(agent.getByText('Active', { exact: true })).toBeVisible();

  await customer.goto('/policies');
  await customer.getByRole('link', { name: /^POL-/ }).click();
  await customer.getByRole('link', { name: 'File a claim' }).click();
  await customer.getByLabel('Amount').fill('20000');
  await customer.getByLabel('Date of the incident').fill('2026-02-01');
  await customer.getByLabel('What happened?').fill(SCRIPT);
  await expectAccessible(customer);
  await customer.getByRole('button', { name: 'Send claim' }).click();
  await expect(customer.getByRole('heading', { name: /^CLM-/ })).toBeVisible();
  await customer
    .locator('input[type=file]')
    .setInputFiles({ name: 'program.pdf', mimeType: 'application/pdf', buffer: Buffer.from('MZ not a pdf') });
  await expect(customer.getByRole('alert')).toContainText('Only PDF, PNG and JPEG files are accepted');
  await customer
    .locator('input[type=file]')
    .setInputFiles({ name: 'invoice.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.7 invoice') });
  await expect(customer.getByRole('button', { name: 'invoice.pdf' })).toBeVisible();
  await expectAccessible(customer);

  await openClaim(first, `Clara ${tag}`);
  await expect(first.getByText(SCRIPT)).toBeVisible();
  expect(await first.title()).not.toBe('hacked');
  const download = first.waitForEvent('download');
  await first.getByRole('button', { name: 'invoice.pdf' }).click();
  expect((await download).suggestedFilename()).toBe('invoice.pdf');
  await first.getByRole('button', { name: 'Start review' }).click();
  await first.getByRole('button', { name: 'Approve', exact: true }).click();
  await expect(first.getByText('Waiting for a second approval')).toBeVisible();
  await expect(first.getByRole('button', { name: /Approve/ })).toHaveCount(0);

  await openClaim(second, `Clara ${tag}`);
  await second.getByRole('button', { name: 'Approve as second person' }).click();
  await expect(second.getByText('Approved', { exact: true })).toBeVisible();
  await expectAccessible(second);

  await customer.reload();
  await expect(customer.getByText('Approved', { exact: true })).toBeVisible();
  await expect(customer.getByText(`Fiona ${tag}`)).toHaveCount(0);

  await page.goto('/admin/claims-report');
  await expect(page.getByRole('cell', { name: 'Home' })).toBeVisible();
  await expectAccessible(page);
  await page.goto('/admin/audit');
  await expect(page.getByRole('row').filter({ hasText: `Sam ${tag}` }).filter({ hasText: 'ApproveClaim' })).toHaveCount(1);
  await expectAccessible(page);
});
