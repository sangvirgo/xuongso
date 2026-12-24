import { mkdir } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { expect, test, type Page } from '@playwright/test';

const password = process.env.DEMO_PASSWORD ?? 'XuongSo-Demo!2026';
const screenshots = fileURLToPath(new URL('../../docs/screenshots/', import.meta.url));
const validWorkbook = fileURLToPath(new URL('../../seed/catalog-valid.xlsx', import.meta.url));

async function login(page: Page, username: string) {
  await page.goto('/');
  await page.getByLabel('Tài khoản').fill(username);
  await page.getByLabel('Mật khẩu').fill(password);
  await page.getByRole('button', { name: 'Đăng nhập' }).click();
  await expect(page.getByRole('button', { name: 'Đăng xuất' })).toBeVisible();
}

async function openPage(page: Page, name: string) {
  await page.getByRole('menuitem', { name: new RegExp(`${name}$`) }).click();
}

async function choose(page: Page, label: string, option: string | RegExp) {
  await page.getByLabel(label, { exact: true }).click({ force: true });
  await page.getByRole('option', { name: option }).click();
}

async function capture(page: Page, filename: string) {
  await mkdir(screenshots, { recursive: true });
  // Sticky navigation is drawn mid-page in full-page captures unless the page starts at the top.
  await page.evaluate(() => window.scrollTo(0, 0));
  await page.screenshot({ path: `${screenshots}/${filename}.png`, fullPage: true });
}

test('admin imports the sample catalog', async ({ page }) => {
  await login(page, 'admin');
  await openPage(page, 'Nhập Excel');
  await page.getByLabel('Tệp Excel').setInputFiles(validWorkbook);
  await page.getByRole('button', { name: 'Nhập Excel' }).click();
  await expect(page.getByText('Đã nhập 8 dòng')).toBeVisible();
  await capture(page, '01-import');
});

test('operator output refreshes another tab and can no longer be edited after payroll locks', async ({ page, browser }) => {
  await login(page, 'totruong1');
  const watch = await page.context().newPage();
  await watch.goto('/');
  // Session storage is tab-scoped. Sign in on the second tab and wait for the actual subscription.
  await login(watch, 'totruong1');
  await openPage(watch, 'Tiến độ');
  await choose(watch, 'Lệnh sản xuất', /DEMO-NEW/);
  await expect(watch.getByText('Đang kết nối trực tiếp')).toBeVisible();
  const bar = watch.getByRole('progressbar', { name: 'May thân', exact: true });
  const previous = Number(await bar.getAttribute('aria-valuenow'));

  await openPage(page, 'Ghi sản lượng');
  await page.getByLabel('Mã QR bó').fill('DEMO-NEW-01');
  await page.getByRole('button', { name: 'Tìm bó' }).click();
  await choose(page, 'Công đoạn', 'May thân');
  await choose(page, 'Công nhân', /CN01/);
  await page.getByLabel('Số đạt').fill('1');
  await page.getByRole('button', { name: 'Ghi sản lượng', exact: true }).click();
  await expect(page.getByText(/Đã lưu sản lượng #\d+/)).toBeVisible();
  await expect(bar).toHaveAttribute('aria-valuenow', String(previous + 1), { timeout: 2000 });
  await capture(watch, '02-live-production');

  const supervisor = await browser.newPage();
  try {
    await login(supervisor, 'quandoc');
    await openPage(supervisor, 'Lương khoán');
    await choose(supervisor, 'Chuyền', 'Chuyền 1');
    await supervisor.getByRole('button', { name: 'Duyệt sản lượng', exact: true }).click();
    await expect(supervisor.getByText(/Đã duyệt [1-9]\d* dòng/)).toBeVisible();
  } finally {
    await supervisor.close();
  }

  const payroll = await browser.newPage();
  try {
    await login(payroll, 'ketoan');
    await openPage(payroll, 'Lương khoán');
    await payroll.getByRole('row').filter({ hasText: 'Đang mở' }).getByRole('button', { name: 'Khóa kỳ' }).click();
    await payroll.getByRole('button', { name: 'Xác nhận khóa' }).click();
    await expect(payroll.getByRole('row').filter({ hasText: 'Đang mở' })).toHaveCount(0);
    await capture(payroll, '04-pay-period-locked');
  } finally {
    await payroll.close();
  }

  await page.getByRole('button', { name: 'Tải dòng để sửa' }).click();
  await expect(page.getByRole('button', { name: 'Lưu chỉnh sửa' })).toBeVisible();
  await page.getByLabel('Số đạt').fill('2');
  const result = page.waitForResponse(response =>
    response.request().method() === 'PUT' && response.url().includes('/api/production/output/'));
  await page.getByRole('button', { name: 'Lưu chỉnh sửa' }).click();
  expect((await result).status()).toBe(409);
  await expect(page.getByText('Kỳ lương đã khóa', { exact: true })).toBeVisible();
  await capture(page, '05-edit-rejected');
});

test('warehouse overshoot requires approval and deducts stock once', async ({ page, browser }) => {
  await login(page, 'thukho');
  await openPage(page, 'Kho vật tư');
  const stock = page.getByRole('row').filter({ hasText: /FABRIC/ });
  await expect(stock).toBeVisible();
  const before = Number((await stock.getByRole('cell').last().innerText()).replace(/[^0-9]/g, ''));
  await choose(page, 'Lệnh sản xuất', 'DEMO-NEW');
  await choose(page, 'Vật tư', 'Vải cotton');
  await page.getByLabel('Số lượng xuất').fill('150');
  await page.getByRole('button', { name: 'Lập phiếu xuất' }).click();
  const pending = page.getByText(/Phiếu #\d+ · Chờ duyệt/);
  await expect(pending).toBeVisible();
  const issueId = (await pending.innerText()).match(/#(\d+)/)?.[1];
  expect(issueId).toBeTruthy();
  await expect(stock.getByRole('cell').last()).toHaveText(`${before.toLocaleString('vi-VN')} m`);
  await capture(page, '03-issue-pending');

  const manager = await browser.newPage();
  try {
    await login(manager, 'quandoc');
    await openPage(manager, 'Kho vật tư');
    await manager.getByRole('button', { name: `Duyệt phiếu #${issueId}`, exact: true }).click();
    await expect(manager.getByRole('row').filter({ has: manager.getByRole('cell', { name: `#${issueId}`, exact: true }) })
      .getByText('Đã duyệt')).toBeVisible();
    await expect(manager.getByRole('row').filter({ hasText: /FABRIC/ }).getByRole('cell').last())
      .toHaveText(`${(before - 150).toLocaleString('vi-VN')} m`);
    await capture(manager, '06-issue-approved');
  } finally {
    await manager.close();
  }
});
