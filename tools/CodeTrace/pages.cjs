'use strict'

// All business requests must come from the rendered controls of the authenticated pages.
// Listen to responses for reconciliation. Never print payloads, server messages or Playwright input logs.
module.exports = async function run({ alpha, beta, gamma, web, shot, check }) {
  const base = web + '/platform/marketing/'
  const endpoint = '/api/admin/code-trace/'
  const sheet = page => page.locator('.el-drawer:visible .sheet')
  const field = (page, id) => page.locator('input[data-testid="' + id + '"], [data-testid="' + id + '"] input')
  let phase = '进入双码追溯'
  let reason = ''
  const verify = (name, value) => {
    check('PC · ' + name, !!value)
    if (!value) throw new Error('check')
  }
  async function read(page, name, gesture) {
    const [response] = await Promise.all([
      page.waitForResponse(response => new URL(response.url()).pathname.endsWith(endpoint + name) &&
        response.request().method() === 'POST', { timeout: 25000 }),
      gesture(),
    ])
    const body = await response.json()
    if (!response.ok() || body?.success !== true || !body.data || new URL(response.url()).search) {
      reason = name + ' HTTP ' + response.status() + (/^CT\.[A-Za-z]+$/.test(body?.code) ? ' ' + body.code : '')
      throw new Error('rejected')
    }
    return body.data
  }
  async function capture(page, name) {
    await page.locator('.el-loading-mask:visible').first().waitFor({ state: 'hidden' })
    if (await page.locator('input[type=password]:visible').evaluateAll(nodes => nodes.some(node => !!node.value))) {
      throw new Error('sensitive input')
    }
    await page.evaluate(() => Promise.allSettled(document.getAnimations().filter(a =>
      a.playState === 'running' && Number.isFinite(a.effect?.getComputedTiming().endTime)
    ).map(a => a.finished)))
    await shot(page, name)
  }
  async function scan(label) {
    const input = field(alpha, 'ct-raw')
    const sample = ['00', label, '-17'].join('')
    await input.fill(sample)
    const data = await read(alpha, 'resolve', () => alpha.getByTestId('ct-resolve').click())
    await alpha.locator('.identification').waitFor()
    if (await input.inputValue() || JSON.stringify(data).includes(sample) || alpha.url().includes(sample)) throw new Error('echo')
    return data
  }
  const waitForVersion = async (page, data) => {
    await sheet(page).locator('.summary').filter({ hasText: '版本 ' + data.row.version + ' ·' }).waitFor()
    await sheet(page).locator('.history li').nth(data.entries.length - 1).waitFor()
  }
  let savedList = false
  async function openCase(page) {
    await read(page, 'list', () => page.goto(base + 'cases'))
    await page.getByPlaceholder('输入内部标识，勿填原码').fill('A-Fix')
    const filtered = await read(page, 'list', () => page.locator('.ct-filter button[type=submit]').click())
    if (filtered.total !== 1 || filtered.items[0]?.codeId !== 'A-Fix') throw new Error('case scope')
    const row = page.locator('.ct-cases .el-table__row').filter({ hasText: 'A-Fix' }).first()
    await row.waitFor()
    if (!savedList && page === gamma) {
      await capture(page, '04-case-list')
      savedList = true
    }
    const data = await read(page, 'detail', () => row.getByTestId('ct-detail').click())
    await waitForVersion(page, data)
    return data
  }
  async function act(page, action, evidence) {
    const panel = sheet(page)
    await panel.getByTestId('ct-action-' + action).click()
    if (action === 'submit') await panel.locator('label.el-radio').filter({ hasText: '建议修正' }).click()
    if (evidence) await field(panel, 'ct-evidence').fill(evidence)
    let ack
    const current = await read(page, 'detail', async () => {
      ack = await read(page, 'execute', () => panel.getByTestId('ct-confirm').click())
    })
    await waitForVersion(page, current)
    if (ack.row.caseId !== current.row.caseId || ack.receiptId !== current.receiptId ||
        current.entries.at(-1).action !== action) throw new Error('receipt')
    return current
  }
  try {
    await alpha.goto(base + 'trace')
    phase = '南大历史凭据'
    const nd = await scan('Nanda')
    verify(phase, nd.sourceInstance === 'NANDA-A' && nd.activityRef &&
      (await alpha.locator('.historic').innerText()).includes(nd.activityRef))
    phase = '两源同文'
    const twin = await scan('Twin')
    verify(phase, twin.status === 'Ambiguous' && !twin.codeId &&
      (await alpha.locator('.identification').innerText()).includes('归属不唯一'))
    phase = '盖码换箱前后'
    const cap = await scan('Cap')
    const graphs = alpha.locator('.ct-graph')
    await graphs.nth(1).waitFor()
    verify(phase, cap.status === 'Identified' && cap.historical.relationVersion === 'R1' &&
      cap.current.relationVersion === 'R2' && (await graphs.first().innerText()).includes('A-CaseA') &&
      (await graphs.nth(1).innerText()).includes('A-CaseB'))
    phase = '包装节点联动明细'
    await graphs.first().getByText('A-Cap', { exact: true }).click()
    await alpha.locator('.relations .el-tag').filter({ hasText: 'A-Cap' }).waitFor()
    const rows = alpha.locator('.ct-content .el-table__row')
    verify(phase, await rows.count() === 2 && (await rows.allTextContents()).every(text => text.includes('盖瓶关联')))
    await capture(alpha, '01-packing-history')
    phase = '定位原凭据'
    await rows.first().getByRole('button').first().click()
    const evidence = alpha.locator('.el-drawer:visible .el-descriptions')
    await evidence.waitFor()
    verify(phase, (await evidence.innerText()).includes('A-PACK-'))
    await capture(alpha, '02-evidence')
    await alpha.locator('.el-drawer:visible .el-drawer__close-btn').click()
    await evidence.waitFor({state:'hidden'})

    phase = '缺映射原工单'
    const fix = await scan('Fix')
    let current
    if (fix.status === 'MissingMapping') {
      current = await read(alpha, 'detail', () => read(alpha, 'execute', () => alpha.getByTestId('ct-open').click()))
      await waitForVersion(alpha, current)
    } else current = await openCase(alpha)
    const id = current.row.caseId
    verify(phase, id && current.row.codeId === 'A-Fix' && current.row.originalStatus === 'MissingMapping' &&
      current.entries[0].action === 'open')
    const plan = [
      [alpha, 'supplement', '首次补证', 'TEST-REF-PC01'],
      [alpha, 'submit', '建议修正'],
      [gamma, 'return', '独立退回'],
      [beta, 'supplement', '第二人追加凭据', 'TEST-REF-PC02'],
      [alpha, 'submit', '再次提交核查'],
      [gamma, 'review', '独立复核通过'],
      [alpha, 'adopt', '上游采用', 'TEST-ADOPT-01'],
      [alpha, 'recheck', '待办重验'],
      [alpha, 'correct', '登记更正', 'TEST-CORRECT-01'],
      [beta, 'appeal', '关联异议', 'TEST-REF-PC03'],
    ]
    // On a resumed run only continue an exact prefix of this isolated scenario.
    let active = alpha
    for (const [index, [page, action, name, ref]] of plan.entries()) {
      phase = name
      if (current.entries.length === index + 1) {
        if (active !== page) {
          current = await openCase(page)
          active = page
          if (current.row.caseId !== id || current.entries.length !== index + 1) throw new Error('version changed')
        }
        current = await act(page, action, ref)
        if (action === 'submit') {
          verify(name + '禁止自审', await sheet(page).getByTestId('ct-action-review').count() === 0 &&
            !current.row.actions.includes('review'))
          if (index === 1) await capture(page, '03-submitted')
        }
        if (action === 'review') await capture(page, '05-reviewed')
        if (action === 'correct') await capture(page, '06-corrected')
      }
      const step = current.entries[index + 1]
      verify(name, current.row.caseId === id && step?.action === action && (!ref || step.evidenceRef === ref) &&
        (action !== 'submit' || step.decision === 'Propose'))
    }
    phase = '原单结论和异议对账'
    verify(phase, current.entries.length === 11 && current.entries[7].mappingStatus === 'Adopted' &&
      current.entries[8].recheckStatus === 'Passed' && current.entries[9].correctionStatus === 'Corrected' &&
      current.row.appealId && current.row.conclusion === 'Propose' && current.row.state === 'Investigating' &&
      new Set(current.entries.map(e => e.receiptId)).size === 11 &&
      current.entries[1].actorLabel !== current.entries[4].actorLabel &&
      current.entries[5].actorLabel !== current.entries[6].actorLabel)
    await capture(active, '07-appeal')
    phase = '核对异议期间映射和限制'
    await alpha.goto(base + 'trace')
    const held = await scan('Fix')
    verify(phase, held.status === 'Restricted' && held.mappingVersion === 'M2' && held.productId === 'A-P17')
    return id
  } catch {
    throw new Error('PC 校验中断 · ' + phase + (reason ? ' · ' + reason : ''))
  }
}
