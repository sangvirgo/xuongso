// Runs the app in a throwaway Compose project, checks every page for layout faults,
// then writes the README images to docs/images. Everything runs headless.
import { execFileSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from '@playwright/test';

const root = fileURLToPath(new URL('../../', import.meta.url));
const images = join(root, 'docs/images');
const fonts = join(root, 'web/node_modules/@fontsource-variable/ibm-plex-sans/files');
const api = 'http://127.0.0.1:18080';
const web = 'http://127.0.0.1:14173';
const password = 'XuongSo-Demo!2026';
const checkOnly = process.argv.includes('--check');
const raw = mkdtempSync(join(tmpdir(), 'xuongso-shots-'));
const env = {
  ...process.env, XUONGSO_API_PORT: '18080', XUONGSO_WEB_PORT: '14173', XUONGSO_DEMO_PASSWORD: password,
};
const compose = (...args) =>
  execFileSync('docker', ['compose', '-p', 'xuongso-shots', ...args], { cwd: root, env, stdio: ['ignore', 'ignore', 'inherit'] });

const desktop = { width: 1360, height: 850 };
const phone = { width: 390, height: 844 };
const day = offset => new Intl.DateTimeFormat('sv-SE', { timeZone: 'Asia/Ho_Chi_Minh' })
  .format(new Date(Date.now() + offset * 86_400_000));

async function waitForApi() {
  for (let attempt = 0; attempt < 90; attempt++) {
    if (await fetch(`${api}/health/live`).then(response => response.ok, () => false)) return;
    await new Promise(resolve => setTimeout(resolve, 1000));
  }
  throw new Error('API did not start within 90 seconds.');
}

async function call(token, path, body) {
  const response = await fetch(api + path, {
    method: body ? 'POST' : 'GET',
    headers: { 'Content-Type': 'application/json', ...(token && { Authorization: `Bearer ${token}` }) },
    body: body && JSON.stringify(body),
  });
  if (!response.ok) throw new Error(`${path}: ${response.status} ${await response.text()}`);
  return response.json();
}

const signIn = async username => (await call('', '/api/auth/login', { username, password })).accessToken;

async function recordSampleOutput() {
  const token = await signIn('totruong1');
  const bundle = await call(token, '/api/production/bundles/by-qr/DEMO-NEW-01');
  const route = await call(token, `/api/production/orders/${bundle.workOrderId}/route`);
  const workers = await call(token, `/api/production/lines/${bundle.lineId}/workers`);
  const good = [82, 80, 77, 75, 71, 68, 64, 61, 57, 52, 48, 45, 41, 38, 34];
  for (const [index, step] of route.sort((a, b) => a.sequence - b.sequence).entries()) {
    await call(token, '/api/production/output', {
      bundleId: bundle.bundleId, operationId: step.id, workerId: workers[index % workers.length].id,
      goodQuantity: good[index], defectQuantity: 0, workDate: day(0),
    });
  }
  return { lineId: bundle.lineId, workerId: workers[0].id };
}

async function launch() {
  const options = { headless: true, args: ['--lang=vi'], env: { ...process.env, LANGUAGE: 'vi' } };
  // Prefer Playwright's browser and fall back to an installed Chrome.
  return chromium.launch(options).catch(() => chromium.launch({ ...options, channel: 'chrome' }));
}

let browser;

async function open(username, viewport = desktop) {
  const context = await browser.newContext({
    viewport, deviceScaleFactor: 2, locale: 'vi-VN', timezoneId: 'Asia/Ho_Chi_Minh',
  });
  context.setDefaultTimeout(10_000);
  const page = await context.newPage();
  await page.goto(web);
  await page.getByLabel('Tài khoản').fill(username);
  await page.getByLabel('Mật khẩu').fill(password);
  await page.getByRole('button', { name: 'Đăng nhập' }).click();
  await page.getByRole('button', { name: 'Đăng xuất' }).waitFor();
  return page;
}

const go = (page, name) => page.getByRole('menuitem', { name: new RegExp(`${name}$`) }).click();

async function choose(page, label, option) {
  await page.getByLabel(label, { exact: true }).click({ force: true });
  await page.getByRole('option', { name: option }).click();
}

async function findBundle(page) {
  await go(page, 'Ghi sản lượng');
  await page.getByLabel('Mã QR bó').fill('DEMO-NEW-01');
  await page.getByRole('button', { name: 'Tìm bó' }).click();
  await page.getByRole('button', { name: 'Thêm mã lỗi' }).waitFor();
}

async function settle(page) {
  await page.evaluate(() => document.activeElement?.blur());
  await page.mouse.move(2, 600);
  await page.waitForLoadState('networkidle');
  await page.waitForTimeout(500);
}

async function snap(page, name) {
  await settle(page);
  await page.screenshot({ path: join(raw, `${name}.png`) });
}

function layoutFaults() {
  const faults = [];
  const viewport = document.documentElement.clientWidth;
  if (document.documentElement.scrollWidth > viewport) {
    faults.push(`page is ${document.documentElement.scrollWidth}px wide in a ${viewport}px viewport`);
  }
  for (const element of document.querySelectorAll('.shell *')) {
    if (getComputedStyle(element).textOverflow === 'ellipsis' && element.scrollWidth > element.clientWidth + 1
      && element.textContent) faults.push(`text is cut off: ${element.textContent.slice(0, 50)}`);
  }
  const buttons = [...document.querySelectorAll('.content button')].map(element =>
    ({ text: element.textContent, box: element.getBoundingClientRect() })).filter(item => item.box.width);
  buttons.forEach((left, index) => buttons.slice(index + 1).forEach(right => {
    const shared = Math.min(left.box.bottom, right.box.bottom) - Math.max(left.box.top, right.box.top);
    const gap = Math.max(left.box.left, right.box.left) - Math.min(left.box.right, right.box.right);
    if (shared > 8 && gap < 4) faults.push(`buttons touch: ${left.text} / ${right.text}`);
  }));
  const raw = document.querySelector('.content').innerText.match(/\d{4}-\d{2}-\d{2}(T[\d:]+)?|No data/);
  if (raw) faults.push(`unformatted text: ${raw[0]}`);
  return [...new Set(faults)];
}

async function checkPages() {
  const faults = [];
  const sizes = { desktop, tablet: { width: 820, height: 1100 }, phone };
  for (const [size, viewport] of Object.entries(sizes)) {
    await Promise.all(['admin', 'quandoc', 'totruong1', 'thukho', 'ketoan'].map(async username => {
      const page = await open(username, viewport);
      page.on('pageerror', error => faults.push(`${size} ${username}: ${error.message}`));
      page.on('response', response => {
        if (response.status() >= 400) faults.push(`${size} ${username}: ${response.status()} ${response.url()}`);
      });
      const names = await page.getByRole('menuitem').allInnerTexts();
      for (const name of names.map(text => text.trim())) {
        if (name === 'Ghi sản lượng') {
          await findBundle(page);
          await page.getByRole('button', { name: 'Thêm mã lỗi' }).click();
        } else {
          await go(page, name);
        }
        await settle(page);
        for (const fault of await page.evaluate(layoutFaults)) faults.push(`${size} ${username} ${name}: ${fault}`);
      }
      await page.context().close();
    }));
  }
  if (faults.length) throw new Error(`Layout faults:\n${faults.join('\n')}`);
  console.log('PASS layout check: 5 accounts, 3 screen sizes');
}

async function captureLiveUpdate() {
  const viewport = { width: 760, height: 850 };
  const [entry, board] = await Promise.all([open('totruong1', viewport), open('totruong1', viewport)]);
  await go(board, 'Tiến độ');
  await choose(board, 'Lệnh sản xuất', /DEMO-NEW/);
  await board.getByText('Đang kết nối trực tiếp').waitFor();
  await findBundle(entry);
  await choose(entry, 'Công đoạn', 'May thân');
  await choose(entry, 'Công nhân', /CN01/);
  await entry.getByLabel('Số đạt').fill('6');
  const shoot = async step => {
    const form = await entry.locator('.form-card').boundingBox();
    const filter = await board.locator('.board-filter').boundingBox();
    const clip = box => ({ x: 176, y: box.y - 12, width: 584, height: 676 });
    await settle(entry);
    await settle(board);
    await entry.screenshot({ path: join(raw, `entry-${step}.png`), fullPage: true, clip: clip(form) });
    await board.screenshot({ path: join(raw, `board-${step}.png`), fullPage: true, clip: clip(filter) });
  };
  await shoot(0);
  await entry.getByRole('button', { name: 'Ghi sản lượng', exact: true }).click();
  await entry.getByText(/Đã lưu sản lượng/).waitFor();
  await board.locator('[role=progressbar][aria-label="May thân"][aria-valuenow="88"]').waitFor();
  await shoot(1);
}

async function captureInventory() {
  const keeper = await open('thukho');
  await go(keeper, 'Kho vật tư');
  await keeper.getByRole('row').filter({ hasText: 'FABRIC' }).waitFor();
  await choose(keeper, 'Lệnh sản xuất', 'DEMO-NEW');
  await choose(keeper, 'Vật tư', 'Vải cotton');
  await keeper.getByLabel('Số lượng xuất').fill('150');
  await keeper.getByRole('button', { name: 'Lập phiếu xuất' }).click();
  await keeper.getByText(/Phiếu #\d+ · Chờ duyệt/).waitFor();
  const manager = await open('quandoc');
  await go(manager, 'Kho vật tư');
  await manager.getByRole('button', { name: /Duyệt phiếu/ }).waitFor();
  await snap(manager, 'inventory');
}

async function captureImportError() {
  const page = await open('admin');
  await go(page, 'Nhập Excel');
  await page.getByLabel('Tệp Excel').setInputFiles(join(root, 'seed/catalog-invalid-row7.xlsx'));
  await page.getByRole('button', { name: 'Nhập Excel' }).click();
  await page.getByText(/dòng 7/).waitFor();
  await snap(page, 'import-error');
}

async function captureReports(name, viewport) {
  const page = await open('quandoc', viewport);
  await go(page, 'Báo cáo');
  await page.getByLabel('Từ ngày').fill(day(-9));
  await page.getByLabel('Đến ngày').fill(day(-1));
  await choose(page, 'Chuyền', 'Chuyền 1');
  await page.getByRole('button', { name: 'Áp dụng' }).click();
  await snap(page, name);
}

async function captureOverview(name, viewport) {
  const page = await open('quandoc', viewport);
  await page.getByRole('heading', { name: 'Thành phẩm mỗi ngày' }).waitFor();
  await page.getByText('Đang kết nối trực tiếp').waitFor();
  await snap(page, name);
}

async function capturePayroll(workerId) {
  const page = await open('ketoan');
  await go(page, 'Lương khoán');
  await page.getByRole('row').filter({ hasText: 'Đang mở' }).waitFor();
  await choose(page, 'Kỳ lương', new RegExp(`^${day(-5).split('-').reverse().join('/')}`));
  await page.getByLabel('Mã công nhân (ID)').fill(String(workerId));
  await page.getByRole('button', { name: 'Xem phiếu lương' }).click();
  await page.getByText(/Tổng lương/).waitFor();
  await snap(page, 'payroll');
}

const data = (path, type) => `data:${type};base64,${readFileSync(path).toString('base64')}`;
const image = name => `<img src="${data(join(raw, `${name}.png`), 'image/png')}">`;
const frame = (name, title = 'localhost:4173') =>
  `<div class="window"><div class="bar"><i></i><i></i><i></i><span>${title}</span></div>${image(name)}</div>`;

async function render(path, width, height, html, scale = 1.5) {
  const font = subset => `@font-face{font-family:Plex${subset};font-weight:100 700;src:url(${
    data(join(fonts, `ibm-plex-sans-${subset}-wght-normal.woff2`), 'font/woff2')})}`;
  const page = await browser.newPage({ viewport: { width, height }, deviceScaleFactor: scale });
  await page.setContent(`<style>${font('vietnamese')}${font('latin')}
    *{box-sizing:border-box;margin:0}body{font-family:Plexlatin,Plexvietnamese,sans-serif;color:#262b32;background:#dfe5f1}
    .window,.phone{overflow:hidden;background:#fffefa;box-shadow:0 0 0 1px #0002,0 18px 40px #101c3a40}
    .window{border-radius:12px}.phone{border-radius:28px;border:7px solid #262b32}
    .bar{height:34px;background:#e9eaec;display:flex;align-items:center;gap:7px;padding:0 14px}
    .bar i{width:11px;height:11px;border-radius:50%;background:#ec6a5e}.bar i:nth-child(2){background:#f4bf4f}
    .bar i:nth-child(3){background:#61c554}.bar span{margin:0 auto;font-size:12px;color:#666d79;transform:translateX(-24px)}
    img{display:block;width:100%}</style>${html}`);
  await page.evaluate(() => document.fonts.ready);
  await page.screenshot({ path });
  await page.close();
}

async function composeImages() {
  mkdirSync(images, { recursive: true });
  const cards = ['inventory', 'payroll', 'reports', 'import-error'].map(name =>
    render(join(images, `${name}.png`), 1040, 732, `<div style="padding:32px">${frame(name)}</div>`));
  const hero = render(join(images, 'hero.png'), 1280, 1100, `
    <div style="height:100vh;overflow:hidden;background:#344d7f;color:#fffefa;position:relative">
      <div style="padding:56px 64px"><div style="font-size:60px;font-weight:700;letter-spacing:-1.5px">XưởngSố</div>
      <div style="font-size:24px;margin-top:6px;color:#dfe5f1">Từ mã QR trên bó hàng đến phiếu lương của công nhân</div></div>
      <div style="position:absolute;left:64px;right:64px;top:208px;color:#262b32">${frame('overview')}</div></div>`);
  const mobile = render(join(images, 'mobile.png'), 1280, 860, `
    <div style="padding:48px 64px;display:grid;grid-template-columns:repeat(3,336px);justify-content:space-between">
      ${['phone-overview', 'phone-entry', 'phone-reports'].map(name => `<div class="phone">${image(name)}</div>`).join('')}</div>`);
  const captions = [['Tổ trưởng nhập 6 sản phẩm', 'Bảng tiến độ: May thân 82%'],
    ['Bấm ghi, sản lượng đã lưu', 'Bảng tự nhảy lên 88%, không tải lại trang']];
  const steps = captions.map(([left, right], step) => render(join(raw, `live-${step}.png`), 1280, 810, `
    <div style="padding:24px 32px;display:grid;grid-template-columns:584px 584px;gap:48px">
      ${[[left, 'entry', 'Tab 1'], [right, 'board', 'Tab 2']].map(([text, name, title]) => `<div>
        <div style="font-size:20px;font-weight:600;margin-bottom:14px">${text}</div>${frame(`${name}-${step}`, title)}</div>`).join('')}
    </div>`, 1));
  await Promise.all([...cards, hero, mobile, ...steps]);
  execFileSync('ffmpeg', ['-v', 'error', '-y', '-loop', '1', '-t', '2.5', '-i', join(raw, 'live-0.png'),
    '-loop', '1', '-t', '3.5', '-i', join(raw, 'live-1.png'), '-filter_complex',
    '[0][1]concat=n=2,fps=2,split[a][b];[a]palettegen[p];[b][p]paletteuse=dither=none', join(images, 'live-update.gif')]);
}

try {
  compose('up', '-d', '--build', '--quiet-pull');
  await waitForApi();
  browser = await launch();
  await checkPages();
  if (!checkOnly) {
    await Promise.all([captureOverview('overview', { width: 1360, height: 1130 }), captureOverview('phone-overview', phone)]);
    const { lineId, workerId } = await recordSampleOutput();
    await Promise.all([
      captureLiveUpdate(), captureInventory(), captureImportError(), captureReports('reports', desktop),
      captureReports('phone-reports', phone),
      open('totruong1', phone).then(async page => { await findBundle(page); await snap(page, 'phone-entry'); }),
    ]);
    await call(await signIn('quandoc'), '/api/payroll/approvals', { lineId, workDate: day(0) });
    await capturePayroll(workerId);
    await composeImages();
    console.log(`PASS images written to ${images}`);
  }
} finally {
  await browser?.close();
  compose('down', '--volumes');
  rmSync(raw, { recursive: true, force: true });
}
