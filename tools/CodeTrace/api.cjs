'use strict';
const { randomUUID, randomBytes } = require('node:crypto');

// Clients are already authenticated by the local Lab. Only boolean assertions are emitted.
// Keep original text, user identities, keys, traces and all response bodies in this process.
module.exports = async function run({ alpha, beta, gamma, other, reader, control, check }) {
  const A = '73031001';
  const B = '73031002';
  const when = '2026-03-01T08:00:00Z';
  const earlier = '2025-12-31T23:59:59Z';
  const synthetic = label => ['00', label, '-17'].join('');
  const ref = () => 'TEST-REF-' + randomBytes(5).toString('hex').toUpperCase();
  const good = response => response.http === 200 && response.success === true && response.data != null;
  const ok = (name, response) => {
    check(name, good(response));
    return response.data;
  };
  const reject = (name, response, code) => {
    check(name, response.success !== true && response.data == null &&
      (code ? response.code === 'CT.' + code : [401, 403].includes(response.http) ||
        ['CT.Scope', 'CT.Access', 'CT.Disabled', 'CT.Forbidden', 'CT.Org'].includes(response.code)));
  };
  const scan = (label, expectedOrgId = A, occurredAt = when) =>
    ({ expectedOrgId, occurredAt, rawCode: synthetic(label) });
  const resolve = async (label, name, user = alpha, org = A, at = when) => {
    const payload = scan(label, org, at);
    const response = await user('resolve', payload);
    check(name + ' · 无原码回显', !JSON.stringify(response).includes(payload.rawCode));
    return ok(name, response);
  };
  const query = (caseId, expectedOrgId = A) => ({ caseId, expectedOrgId });
  const open = (probe, expectedOrgId = A) => ({ expectedOrgId, action: 'open', caseId: '', probeId: probe.probeId });
  const act = (detail, action, extra = {}, org = A) => ({
    ...query(detail.row.caseId, org), action, expectedVersion: detail.row.version, ...extra
  });
  const run = async (name, user, command, key) => ok(name, await user('execute', command, key));
  const list = async (name, extra = {}, user = alpha) => ok(name, await user('list',
    { expectedOrgId: A, page: 1, size: 20, ...extra }));
  const inspect = async (caseId, name, user = alpha) => ok(name, await user('detail', query(caseId)));

  const scope = ok('甲组织最新范围', await alpha('scope'));
  const foreign = ok('乙组织最新范围', await other('scope'));
  check('主体和组织均独立', scope.orgId === A && foreign.orgId === B && scope.subjectId !== foreign.subjectId);
  const cap = await resolve('Cap', '盖码');
  const bottle = await resolve('Bottle', '瓶码');
  const sibling = await resolve('Bottle2', '同箱另一瓶');
  const old = await resolve('Bottle', '历史包装', alpha, A, earlier);
  check('盖瓶同实物、标识独立', cap.status === 'Identified' && cap.codeId !== bottle.codeId &&
    cap.physicalItemId === bottle.physicalItemId && cap.sourceInstance === 'ETS-A');
  check('同箱不同瓶不聚合权益', sibling.rootCodeId === bottle.rootCodeId &&
    sibling.physicalItemId !== bottle.physicalItemId && !('entitlementKey' in sibling));
  check('换箱前后保留独立版本和撤销明细', old.historical.rootCodeId === 'A-CaseA' &&
    old.current.rootCodeId === 'A-CaseB' && old.relationVersion !== bottle.relationVersion &&
    old.historical.edges.some(edge => edge.status === 'Revoked'));
  const legacy = await resolve('Nanda', '南大历史码');
  check('南大活动仅回查凭据', legacy.status === 'Identified' && legacy.sourceInstance === 'NANDA-A' &&
    Boolean(legacy.activityRef) && Boolean(legacy.activityStatus));
  const foreignCap = await resolve('Cap', '乙组织相同原商品编码', other, B);
  check('同编码未跨主体归并', foreignCap.productCode === '00017' &&
    cap.productCode === '00017' && cap.productId !== foreignCap.productId);
  const checks = [
    ['Twin', 'Ambiguous'], ['Double', 'Ambiguous'], ['Loop', 'Cycle'], ['Break', 'Broken'],
    ['Cross', 'CrossSubject'], ['Overlap', 'Overlap'], ['Frozen', 'Restricted'], ['Stale', 'Stale'],
    ['cap', 'Unknown']
  ];
  for (const [label, status] of checks) {
    const result = await resolve(label, '风险识别 ' + label);
    check('拒绝自动放行 ' + label, result.status === status && Boolean(result.reason) &&
      (!['Ambiguous', 'Unknown'].includes(status) || !result.codeId));
    if (label === 'Cross') check('跨主体节点不可见', !JSON.stringify(result).includes('B-OtherPack'));
  }
  const noZero = ok('前导零敏感', await alpha('resolve', { ...scan('Cap'), rawCode: synthetic('Cap').slice(1) }));
  check('少一位不得命中', noZero.status === 'Unknown');
  for (const scene of ['M03', 'M06', 'M08', 'P11', 'Wechat']) {
    const data = ok('场景契约 ' + scene, await alpha('identify', { ...scan('Cap'), scene }));
    check('裁剪到识别结果 ' + scene, data.status === 'Identified' && data.codeId === cap.codeId &&
      ['probeId', 'historical', 'current', 'sourceKey', 'eligible', 'entitlementKey', 'rawCode', 'balance', 'stock']
        .every(field => !(field in data)));
  }
  reject('查询岗无场景授权', await reader('identify', { ...scan('Cap'), scene: 'M03' }));
  reject('旧组织识别拒绝', await alpha('resolve', scan('Cap', B)));
  const invalidScene = await alpha('identify', { ...scan('Cap'), scene: 'Unsupported' });
  check('拒绝未定义场景', invalidScene.success === false && invalidScene.data == null);
  const tooLarge = await alpha('list', { expectedOrgId: A, page: 1, size: 101 });
  reject('分页上限', tooLarge, 'Page');

  // Repeatable after partial runs: use a fresh synthetic unknown when all named fixtures already have a case.
  const candidates = ['Frozen', 'Loop', 'Break', 'Overlap', 'Stale'];
  let selected = 'Unresolved' + randomUUID();
  for (const label of candidates) {
    const page = await list('核对可用样例 ' + label, { codeId: 'A-' + label });
    if (!page.total) { selected = label; break; }
  }
  const probe = await resolve(selected, '生成本次待核凭据');
  check('返回受控凭据', Boolean(probe.probeId));
  const create = open(probe);
  const forged = await alpha('execute', { ...create, probeId: randomUUID() });
  check('伪造凭据不可用', !forged.success && forged.data == null);
  const stolen = await beta('execute', create);
  check('识别凭据不可跨人员复用', !stolen.success && stolen.data == null);
  const readProbe = await resolve('Break', '查询岗可识别', reader);
  reject('查询岗禁止开单', await reader('execute', open(readProbe.probeId ? readProbe : probe)));

  const total = (await list('注入前原单数')).total;
  const openingKey = randomUUID();
  try {
    control('Fail');
    const failure = await alpha('execute', create, openingKey);
    check('流水写故障不得成功或泄露数据库细节', !failure.success && failure.data == null &&
      !/INSERT INTO|mkt_ct_|MySql|stackTrace/i.test(JSON.stringify(failure)));
  } finally { control('Repair'); }
  check('回滚后无半单', (await list('回滚后原单数')).total === total);

  const twins = await Promise.all([alpha('execute', create, openingKey), alpha('execute', create, openingKey)]);
  let current = ok('故障后原键重试成功', twins[0]);
  const same = ok('同键并发成功', twins[1]);
  const id = current.row.caseId;
  check('同键并发仅一份回执', current.receiptId === same.receiptId && current.entries.length === 1 &&
    current.row.version === '1' && typeof id === 'string');
  const again = await run('同物原单复用', alpha, create);
  check('不同请求不另开单', again.row.caseId === id && again.receiptId === current.receiptId);
  const page = await list('查询岗列表与筛选', { caseId: id, state: 'PendingEvidence' }, reader);
  check('筛选返回原单', page.total === 1 && page.items[0].caseId === id);
  reject('乙不可查看甲工单', await other('detail', query(id, B)));
  reject('乙不可修改甲工单', await other('execute', act(current, 'supplement', { evidenceRef: ref() }, B)));
  const invisible = await list('乙组织按原单搜索', query(id, B), other);
  check('跨主体列表与统计均不可见', invisible.total === 0 && invisible.items.length === 0);
  reject('旧组织写入拒绝', await alpha('execute', act(current, 'supplement', { evidenceRef: ref() }, B)));
  reject('查询岗无写权限', await reader('execute', act(current, 'supplement', { evidenceRef: ref() })));
  reject('非法证据拒绝', await alpha('execute', act(current, 'supplement', { evidenceRef: 'INVALID' })), 'Evidence');

  const first = ref();
  const command = act(current, 'supplement', { evidenceRef: first });
  const requestKey = randomUUID();
  const original = await run('甲逐次补证', alpha, command, requestKey);
  const duplicate = await run('同凭证换键重试', alpha, command);
  check('补证重传不追加流水', duplicate.receiptId === original.receiptId && duplicate.entries.length === 2);
  reject('同键不同内容', await alpha('execute', { ...command, evidenceRef: ref() }, requestKey), 'Conflict');
  reject('同键不同动作', await alpha('execute', act(original, 'submit', { decision: 'Restrict' }), requestKey), 'Conflict');
  reject('跨人员重复补证', await beta('execute', command, requestKey), 'Duplicate');
  reject('过期版本拒绝', await beta('execute', { ...command, evidenceRef: ref() }), 'Stale');

  const submit = act(original, 'submit', { decision: 'Restrict' });
  const race = await Promise.all([alpha('execute', submit), beta('execute', submit)]);
  check('同版并发核查仅一人成功', race.filter(good).length === 1 && race.filter(r => r.code === 'CT.Stale').length === 1);
  current = race.find(good).data;
  reject('禁止自审', await alpha('execute', act(current, 'review')), 'SelfReview');
  current = await run('独立退回', gamma, act(current, 'return'));
  current = await run('乙逐次补证', beta, act(current, 'supplement', { evidenceRef: ref() }));
  current = await run('提交维持限制', alpha, act(current, 'submit', { decision: 'Restrict' }));
  reject('补证人不得独立裁决', await beta('execute', act(current, 'review')), 'SelfReview');
  current = await run('异人复核结案', gamma, act(current, 'review'));
  check('原单保留两份独立证据', current.row.state === 'Closed' && current.row.conclusion === 'Restrict' &&
    current.entries.filter(x => x.action === 'supplement').length === 2);
  reject('旧证据不得发起异议', await beta('execute', act(current, 'appeal', { evidenceRef: first })), 'Duplicate');
  const appeal = act(current, 'appeal', { evidenceRef: ref() });
  current = await run('新证据关联异议', beta, appeal);
  const retried = await run('异议重传', beta, appeal);
  check('原结论持续可见且仅一张异议', Boolean(current.row.appealId) && current.row.conclusion === 'Restrict' &&
    current.receiptId === retried.receiptId && current.entries.filter(x => x.action === 'appeal').length === 1);
  current = await run('异议建议上游核实', alpha, act(current, 'submit', { decision: 'Propose' }));
  reject('异议提报人不能独自推翻', await beta('execute', act(current, 'review')), 'SelfReview');
  current = await run('异议独立复核', gamma, act(current, 'review'));
  reject('缺上游采用凭据保持挂起', await alpha('execute', act(current, 'adopt', { evidenceRef: 'TEST-ADOPT-01' })), 'Pending');
  const retained = await inspect(id, '独立读取工单明细');
  check('旧结论与新建议并存且不误写更正', retained.row.caseId === id &&
    retained.row.state === 'AwaitingAdoption' && retained.row.mappingStatus === 'Proposed' &&
    retained.row.correctionStatus === 'Unchanged' && retained.entries.some(e => e.conclusion === 'Restrict') &&
    retained.entries.at(-1).conclusion === 'Propose' &&
    new Set(retained.entries.map(e => e.receiptId)).size === retained.entries.length);
  const replay = await run('状态改变后重放原键', alpha, command, requestKey);
  check('重放返回原回执完整快照', JSON.stringify(replay) === JSON.stringify(original));

  const foreignProbe = await resolve('Fix', '乙组织缺映射', other, B);
  const foreignCase = await run('乙组织独立原单', other, open(foreignProbe, B));
  const foreignResult = await run('乙组织独立补证', other, act(foreignCase, 'supplement', { evidenceRef: ref() }, B));
  check('乙原单独立，缺映射未自动修正', foreignResult.row.caseId !== id && foreignResult.row.originalStatus === 'MissingMapping' &&
    foreignResult.row.mappingStatus === 'Unchanged');
  reject('甲不能读乙详情', await alpha('detail', query(foreignCase.row.caseId)));

  for (const [before, after] of [['Revoke','Restore'], ['Switch','SwitchBack'], ['Disable','Enable']]) {
    try {
      control(before);
      reject(before + ' 后拒绝旧页面详情', await alpha('detail', query(id)));
      reject(before + ' 后拒绝旧键回放', await alpha('execute', command, requestKey));
    } finally { control(after); }
    const verified = await inspect(id, after + ' 后第三人核对原单', gamma);
    check(before + ' 未增加流水', verified.row.version === retained.row.version);
  }
};
