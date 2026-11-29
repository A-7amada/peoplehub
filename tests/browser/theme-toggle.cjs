// D3 check: dark theme toggle sets data-theme, persists across pages, and can be switched back.
const p = require('puppeteer-core');
const base = process.env.BASE || 'http://localhost:5123';
(async () => {
  const b = await p.launch({ executablePath: process.env.CHROME || '/usr/bin/google-chrome', args: ['--no-sandbox'] });
  const g = await b.newPage();
  const fail = m => { console.error('FAIL ' + m); process.exit(1); };
  await g.goto(base + '/Account/Login');
  await g.type('[name=email]', 'hr@peoplehub.local'); await g.type('[name=password]', 'Admin123!');
  await Promise.all([g.waitForNavigation(), g.click('form button')]);
  const t = () => g.$eval('html', h => h.dataset.theme);
  if (await t() !== 'light') fail('default should be light');
  await g.goto(base + '/Account/Theme?to=dark&returnUrl=%2F');
  if (await t() !== 'dark') fail('toggle to dark');
  await g.goto(base + '/Employees');
  if (await t() !== 'dark') fail('dark should persist');
  await g.goto(base + '/Account/Theme?to=light&returnUrl=%2F');
  if (await t() !== 'light') fail('toggle back to light');
  await g.goto(base + '/Account/Theme?to=dark&returnUrl=https%3A%2F%2Fevil.example%2F');
  if (!g.url().startsWith(base)) fail('open redirect');
  console.log('PASS theme toggle');
  await b.close();
})();
