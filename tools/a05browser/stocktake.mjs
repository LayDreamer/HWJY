// Browser acceptance, isolated lab only. Fresh contexts, real UI login, no injected credentials or APIs.
import { createRequire } from "node:module";
import { readFileSync, writeFileSync } from "node:fs";
import { resolve } from "node:path";
import { strict as assert } from "node:assert";

const require = createRequire(import.meta.url);
const { chromium } = require(
  process.env.A05_PLAYWRIGHT ||
    "C:/nvm4w/nodejs/node_modules/openclaw/node_modules/playwright-core",
);
const chrome =
  process.env.A05_CHROME ||
  "C:/Program Files/Google/Chrome/Application/chrome.exe";
const { web, api, accounts, newBatch, formOnly, joint } = JSON.parse(
  readFileSync(0, "utf8").replace(/^\uFEFF/, ""),
);
assert([web, api].every((url) => /^http:\/\/127\.0\.0\.1:\d{4,5}$/.test(url)));
const evidence = resolve("../Evidence");
const batch = newBatch ? "NEW-01" : "OLD-01";
const linked = joint && joint.find((row) => row.batchId === batch);
if (joint) {
  assert.equal(joint.length, 2);
  assert.deepEqual(linked?.codes, ["BOX-01", "BOX-02"]);
  assert.equal(linked.balance, newBatch ? 76 : 88);
}
const stem = formOnly ? "web-form-" : newBatch ? "web-new-" : "web-";
const trace = {
  batch,
  mode: "A05 local synthetic / real Chrome",
  steps: [],
  requests: [],
  screenshots: [],
  blocked: 0,
  errors: 0,
  pass: false,
};
const record = (stage) => {
  trace.steps.push(stage);
  console.log(stage);
};
const browser = await chromium.launch({
  executablePath: chrome,
  headless: true,
  args: [
    "--no-proxy-server",
    "--disable-background-networking",
    "--disable-sync",
  ],
});
trace.version = browser.version();
let page;
const prefix = api + "/api/admin/stocktake/";
const button = (title) =>
  page.getByRole("button", { name: title, exact: true });
const drawer = () => page.locator(".el-drawer:visible");
const wait = (action) =>
  page.waitForResponse(
    (r) => r.url() === prefix + action && r.request().method() !== "OPTIONS",
  );
const response = async (pending) => {
  const r = await pending;
  assert.equal(r.status(), 200);
  const body = await r.json();
  assert(body.success && body.data);
  return body.data;
};
const matches = (row) => {
  const p = row?.plan;
  return (
    p?.cycle === "first" &&
    p.category === "channel1" &&
    p.period === "2026-10" &&
    p.warehouse === "W01" &&
    p.bin === "B01" &&
    p.productCode === "00017" &&
    p.batchId === batch &&
    p.scopeVersion === "V1"
  );
};
async function shot(name, target = drawer()) {
  const file = stem + name + ".png";
  await target.screenshot({
    path: resolve(evidence, file),
    animations: "disabled",
    caret: "hide",
    style: ".el-message {visibility:hidden!important}",
    mask: [
      target.locator(
        'input[placeholder^="TEST-"]:visible, .references .el-input__inner:visible, .review .el-input__inner:visible',
      ),
      target.locator("details[open]"),
    ],
    maskColor: "#d6e0ec",
  });
  trace.screenshots.push(file);
}

async function visit(role) {
  record("Login via account form · " + role);
  const context = await browser.newContext({
    viewport: { width: 1550, height: 1040 },
    locale: "zh-CN",
    timezoneId: "Asia/Shanghai",
    serviceWorkers: "block",
  });
  await context.route("**/*", (route) => {
    const u = new URL(route.request().url());
    if (u.origin === web || u.origin === api) return route.continue();
    trace.blocked++;
    return route.abort("blockedbyclient");
  });
  await context.routeWebSocket("**/*", (socket) => {
    if (new URL(socket.url()).origin === web.replace("http:", "ws:"))
      socket.connectToServer();
    else socket.close();
  });
  page = await context.newPage();
  page.setDefaultTimeout(18000);
  page.on("pageerror", () => trace.errors++);
  page.on("response", (r) => {
    if (!r.url().startsWith(prefix) || r.request().method() === "OPTIONS")
      return;
    const action = r.url().slice(prefix.length);
    if (!/^(page|detail|scope|create|report|review|precheck)$/.test(action))
      trace.errors++;
    else trace.requests.push({ action, status: r.status() });
  });
  await page.goto(web + "/marketing/stocktake", {
    waitUntil: "domcontentloaded",
  });
  await page.getByPlaceholder("请输入账号").fill(role);
  await page.getByPlaceholder("请输入密码").fill(accounts[role]);
  const login = page.waitForResponse(
    (r) =>
      r.url() === api + "/api/admin/auth/login" &&
      r.request().method() === "POST",
  );
  await page.locator(".login-content-submit").click();
  assert.equal((await login).status(), 200);
  await page.waitForURL((u) => u.origin === web && u.pathname !== "/login");
  if (new URL(page.url()).pathname !== "/marketing/stocktake")
    await page.goto(web + "/marketing/stocktake", {
      waitUntil: "domcontentloaded",
    });
  await page.locator(".stocktake .metrics").waitFor();
  await page.getByRole("textbox", { name: "搜索任务" }).fill("2026-10");
  const list = page.waitForResponse(
    (r) =>
      r.url() === prefix + "page" &&
      r.request().method() === "POST" &&
      r.request().postDataJSON()?.keyword === "2026-10",
  );
  await button("查询").click();
  const data = await response(list);
  assert(data.total <= 15);
  if (formOnly) return;
  const existing = data.items.filter(matches);
  assert(existing.length <= 1);
  if (!existing.length) return;
  const id = existing[0].id;
  const pending = wait("detail");
  await page
    .locator(".stocktake .el-table__body tr")
    .filter({ hasText: "一级渠道" })
    .filter({ hasText: "W01" })
    .filter({ hasText: batch })
    .filter({ hasText: "00017" })
    .filter({ hasText: "首盘" })
    .getByRole("button", { name: "查看详情" })
    .click();
  const loaded = await response(pending);
  assert(loaded.task.id === id && matches(loaded.task));
  await drawer().locator(".summary").waitFor();
  return loaded;
}

async function transact(action, label) {
  const write = wait(action),
    detail = wait("detail");
  await button(label).click();
  const [receipt, loaded] = await Promise.all([
    response(write),
    response(detail),
  ]);
  if (linked && (action === "review" || action === "precheck")) {
    const count = Number(await (await write).headerValue("x-a05-checks"));
    assert.equal(count, newBatch ? 28 : 16);
    record(`A05 verified ${count} identity and unit responses before ${action}`);
  }
  assert(
    matches(loaded.task) &&
      receipt.id === loaded.task.id &&
      receipt.version === loaded.task.version,
  );
  await drawer().locator(".summary").waitFor();
  record(action + " · " + receipt.status + " · v" + receipt.version);
  return loaded;
}
async function review(label, proof) {
  await drawer().locator(".review .el-select").click();
  await page
    .locator(".el-select-dropdown__item:visible")
    .filter({ hasText: /^复点$/ })
    .click();
  await drawer().getByPlaceholder("TEST-REF-02").fill(proof);
  return transact("review", label);
}

try {
  let data = await visit("owner");
  if (formOnly) {
    await button("新建任务").click();
    for (const name of ["B01", "B02", "00017", "00018"])
      await drawer().getByText(name, { exact: true }).waitFor();
    await drawer()
      .locator(".el-form-item")
      .filter({ hasText: "批次" })
      .locator(".el-select")
      .click();
    await page
      .locator(".el-select-dropdown__item:visible")
      .filter({ hasText: /^NEW-01$/ })
      .click();
    await shot("00-create");
    record("Visible B01/B02 and 00017/00018 labels");
  } else {
    if (!data) {
      record("Create · first inventory · channel 1 · W01 / B01");
      await button("新建任务").click();
      if (newBatch) {
        await drawer()
          .locator(".el-form-item")
          .filter({ hasText: "批次" })
          .locator(".el-select")
          .click();
        await page
          .locator(".el-select-dropdown__item:visible")
          .filter({ hasText: /^NEW-01$/ })
          .click();
        await shot("00-create");
      }
      await drawer().getByPlaceholder("TEST-REF-01").fill("TEST-REF-01");
      data = await transact("create", "创建任务");
      assert.equal(data.task.status, "unreported");
      await shot("01-unreported");
    }
    if (data.task.status === "unreported") {
      record("Report · 100 bottles");
      if (linked) {
        record("Two authorized box references and separate bottle quantity");
        for (const [index, code] of linked.codes.entries()) {
          const line = drawer().locator(".sheet .line:not(.columns)").nth(index);
          await line.locator(".el-select").first().click();
          await page.locator(".el-select-dropdown__item:visible").filter({ hasText: /^逐码$/ }).click();
          await line.locator(".el-select").last().click();
          await page.locator(".el-select-dropdown__item:visible").filter({ hasText: /^箱$/ }).click();
          await line.getByPlaceholder("BOX-01").fill(code);
          await button("增加一行").click();
        }
        await drawer().getByPlaceholder("填写数量").last().fill(String(linked.balance));
      } else {
        await drawer().getByPlaceholder("填写数量").fill("100");
      }
      await drawer().getByPlaceholder("TEST-REF-01").fill("TEST-REF-01");
      data = await transact("report", "提交上报");
      assert.equal(data.task.status, "accepted");
      await shot("02-reported");
    }
    assert.equal(data.task.count.total, 100);
    if (linked) {
      const report = data.history.find((row) => row.action === "report");
      assert.equal(report?.lines?.length, 3);
      assert.deepEqual(report.lines.slice(0, 2).map((line) => line.code), linked.codes);
      assert.equal(data.task.count.coded, newBatch ? 24 : 12);
      assert.equal(data.task.count.batch, linked.balance);
      trace.joint = { boxes: 2, coded: data.task.count.coded, batch: data.task.count.batch };
    }
    await page.context().close();
    data = await visit("finance");
    assert.equal(await button("提交补报").count(), 0);
    if (data.task.status === "accepted") {
      record("Independent finance check");
      await shot("03-finance");
      data = await review("财务核差", "TEST-REF-02");
      assert.equal(data.task.status, "checked");
    }
    await page.context().close();
    data = await visit("region");
    if (data.task.status === "checked") {
      record("Independent regional approval");
      data = await review("区域核准", "TEST-REF-03");
      assert.equal(data.task.status, "approved");
    }
    assert.equal(data.task.approved, 100);
    const checked = data.history.some((row) => row.action === "precheck");
    record("Frozen first-count precheck");
    data = await transact("precheck", checked ? "重做期初预检" : "期初预检");
    assert.equal(data.task.comparison.eligible, true);
    assert.equal(data.task.snapshot.book, 100);
    assert.equal(data.task.snapshot.etsCodes, 108);
    assert.equal(data.task.snapshot.etsComparable, 100);
    assert.equal(data.task.snapshot.shipped, 1);
    assert.equal(data.task.comparison.afterCutoff, 99);
    await drawer()
      .getByText(/样本可交接 · 核准 100/)
      .first()
      .waitFor();
    if (linked) {
      const expected = {
        原商品编码: "00017",
        来源行: newBatch ? "LINE-62" : "LINE-61",
        映射版本: "101",
        单位版本: newBatch ? "SYN-U02" : "A04-OLD-6",
        本地核实状态: "已核实",
        上游采用状态: "未确认（快照无采用回执）",
      };
      for (const [label, value] of Object.entries(expected)) {
        const key = drawer().locator(".el-descriptions").getByText(label, { exact: true });
        const cell = key.locator("xpath=following-sibling::td[1]");
        assert.equal((await cell.textContent()).trim(), value);
      }
      trace.source = expected;
      record("Verified original code, source row, mapping, unit, local and upstream status");
    }
    await shot("04-precheck");
    const prior = data.task.version;
    await page.getByRole("tab", { name: "任务办理" }).click();
    data = await transact("precheck", "重做期初预检");
    assert.equal(data.task.version, prior);
    assert.equal(data.task.comparison.afterCutoff, 99);
    assert.deepEqual(
      data.history.map((row) => row.action).sort(),
      ["create", "finance", "approve", "report", "precheck"].sort(),
    );
    await page.getByRole("tab", { name: /历史记录/ }).click();
    await drawer().locator(".el-collapse").waitFor();
    if (linked) {
      const basis = await drawer().locator(".history-source").innerText();
      assert(basis.includes("原商品编码 00017"));
      assert(basis.includes("来源行 " + trace.source.来源行));
      assert(basis.includes("映射版本 101"));
      assert(basis.includes("单位版本 " + trace.source.单位版本));
      const report = data.history.find((row) => row.action === "report");
      assert.equal(report.count.coded, newBatch ? 24 : 12);
      assert.equal(report.count.batch, linked.balance);
      record("Rechecked frozen task identity and two-box conversion in history");
    }
    await shot("05-history");
    trace.result = {
      states: data.history.map((r) => r.status),
      revisions: data.history.length,
      book: 100,
      etsCodes: data.task.snapshot.etsCodes,
      etsComparable: data.task.snapshot.etsComparable,
      shipped: data.task.snapshot.shipped,
      count: 100,
      approved: 100,
      afterCutoff: 99,
      precheckRepeated: true,
    };
    record("Reload and verify scoped difference download");
    const reload = wait("page");
    await drawer().locator(".el-drawer__close-btn").click();
    await response(reload);
    await page.locator(".el-drawer:visible").waitFor({ state: "hidden" });
    await shot("06-list", page.locator(".stocktake"));
    const download = page.waitForEvent("download");
    await button("导出本页差异").click();
    const file = await download;
    const content = readFileSync(await file.path(), "utf8");
    assert(
      !/TEST-REF|TEST-PHOTO|physicalIds|ledger|ownerId|orgId|subjectId/i.test(
        content,
      ),
    );
    const exported = JSON.parse(content);
    assert(
      exported.some(
        (row) =>
          row.仓库 === "W01" &&
          row.对象 === "一级渠道" &&
          row.批次 === batch &&
          row.核准 === 100 &&
          row.后续只读量 === 99,
      ),
    );
    trace.result.export = true;
  }
  await page.context().close();
  trace.pass = trace.errors === 0;
  if (!trace.pass) throw Error();
  record("PASS");
} catch (error) {
  process.exitCode = 1;
  const frame = String(error.stack)
    .split("\n")
    .find((s) => s.includes("stocktake.mjs:"));
  trace.failure = {
    phase: trace.steps.at(-1),
    error: error.name,
    line: frame?.match(/stocktake\.mjs:(\d+)/)?.[1],
  };
  if (page && !page.isClosed()) {
    trace.failure.view = (await page.locator(".stocktake").count())
      ? "stocktake"
      : (await page.locator(".login-content-form").count())
        ? "login"
        : "other";
    trace.failure.dialog = await page.locator(".el-drawer:visible").count();
    trace.failure.codes =
      (await page.locator(".el-alert__title:visible").allInnerTexts())
        .join(" ")
        .match(/ST\.[A-Za-z_]+/g) ?? [];
  }
  console.error(JSON.stringify(trace.failure));
} finally {
  await browser.close();
  writeFileSync(
    resolve(evidence, stem + "browser.json"),
    JSON.stringify(trace, null, 2),
  );
}
