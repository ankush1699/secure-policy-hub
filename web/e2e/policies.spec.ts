import { expect, test } from '@playwright/test';
import { assignAgent, expectAccessible, newPage, register, setRole, signIn, signInAsAdmin } from './support';

test('an agent creates a policy and the customer sees it once it is quoted', async ({ page, browser }) => {
  const tag = crypto.randomUUID().slice(0, 8);
  const customer = await newPage(browser);
  const agent = await newPage(browser);
  await register(customer, `Cora ${tag}`);
  const agentEmail = await register(agent, `Alan ${tag}`);

  await signInAsAdmin(page, 2);
  await setRole(page, `Alan ${tag}`, 'Agent');
  await assignAgent(page, `Cora ${tag}`, `Alan ${tag}`);
  await expectAccessible(page);

  await agent.getByRole('button', { name: 'Sign out' }).click();
  await signIn(agent, agentEmail);
  await agent.getByRole('link', { name: 'Open policies' }).click();
  await expect(agent.getByText('No policies yet.')).toBeVisible();
  await agent.getByRole('link', { name: 'New policy' }).click();
  await agent.getByRole('combobox', { name: 'Customer' }).click();
  await agent.getByRole('option', { name: `Cora ${tag}` }).click();
  await agent.getByLabel('Premium').fill('480');
  await agent.getByLabel('Coverage').fill('25000');
  await agent.getByLabel('Start date').fill('2026-01-01');
  await agent.getByLabel('End date').fill('2099-01-01');
  await expectAccessible(agent);
  await agent.getByRole('button', { name: 'Save draft' }).click();
  await expect(agent.getByRole('heading', { name: /^POL-/ })).toBeVisible();
  await expectAccessible(agent);

  await customer.getByRole('link', { name: 'Open policies' }).click();
  await expect(customer.getByText('You have no policies yet.')).toBeVisible();

  await agent.getByRole('button', { name: 'Send quote' }).click();
  await agent.getByRole('button', { name: 'Activate' }).click();
  await expect(agent.getByText('Active', { exact: true })).toBeVisible();

  await customer.reload();
  await expect(customer.getByRole('cell', { name: 'Active' })).toBeVisible();
  await expectAccessible(customer);
  await customer.getByRole('link', { name: /^POL-/ }).click();
  await expect(customer.getByText('$25,000.00')).toBeVisible();
  await expect(customer.getByRole('button', { name: 'Cancel policy' })).toHaveCount(0);
});
