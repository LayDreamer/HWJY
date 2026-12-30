'use strict';
// A04-D03 local delta. Node built-ins only. No Git, network access or process execution.
const fs = require('node:fs');
const path = require('node:path');
const hash = bytes => require('node:crypto').createHash('sha256').update(bytes).digest('hex');
const encode = value => Buffer.from(JSON.stringify(value, null, 2) + '\n');
const ensure = (ok, message) => { if (!ok) throw Error(message); };
const read = file => fs.readFileSync(file);
const baseSha = 'd168d9216b1cf61c69e0d466ccef6f5eb0a6db71';
const baselineDigest = '405ee91c9aa7cff09e408113f97dff3cad07038f825d26bed04bc783f9c23325';
const host = 'src/modules/admin/ZhonTai.Admin.Host/Program.cs';
const ui = 'ui/zhontai.ui.admin.vue3/';
const entry = 'tools/a04-delivery/restore.cjs';
const docs = 'tools/a04-delivery/README.md';
const portable = path.basename(__dirname) === 'delivery';
const home = path.resolve(__dirname, portable ? '..' : '../../..');
const source = path.join(home, 'Source');
const bundle = path.join(home, 'delivery');
const evidence = path.join(home, 'evidence');
const generated = new Set(['obj', 'bin', 'node_modules', 'TestResults', '.vite', 'coverage', '.pnpm-store']);
const singles = new Set([
  'database/mysql/a04-main.json', 'src/modules/company/HWJY.Data.Contracts/UnitReview.cs',
  'src/modules/admin/ZhonTai.Admin.Tests/UnitReviewEngineTests.cs',
  ui + 'gen/a04.mjs', ui + 'tests/unit-review.test.mjs', entry, docs
]);
const folders = [
  ['database/mysql/a04/', /\.sql$/],
  ['src/modules/company/HWJY.Data/UnitReview/', /\.cs$/],
  ['tools/a04-lab/', /\.(?:cs|csproj|ps1|sql|cjs|mjs|md)$/],
  ['tools/a04-delivery/', /\.(?:cjs|md)$/],
  [ui + 'src/api/unit-review/', /\.ts$/],
  [ui + 'src/views/g1/unit-review/', /\.(?:ts|vue)$/]
];
function allowed(file) {
  return file.split('/').every(part => /^[\w-][\w.-]*$/.test(part) && !generated.has(part)) &&
    (singles.has(file) || folders.some(([dir, ext]) => file.startsWith(dir) && ext.test(file)));
}
function directory(dir) {
  const stat = fs.lstatSync(dir);
  ensure(stat.isDirectory() && !stat.isSymbolicLink(), 'Expected a real directory: ' + dir);
}
function create(file, data) {
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, data, { flag: 'wx' });
  ensure(read(file).equals(data), 'Write verification failed: ' + file);
}
function inventory(root, development = false) {
  directory(root);
  const files = new Map(), directories = new Set(), folded = new Set();
  function walk(prefix) {
    for (const item of fs.readdirSync(path.join(root, prefix), { withFileTypes: true })) {
      const file = prefix + item.name;
      ensure(!item.isSymbolicLink(), 'Link rejected: ' + file);
      const lower = file.toLowerCase();
      ensure(!folded.has(lower), 'Case collision: ' + file);
      folded.add(lower);
      if (item.isDirectory()) {
        // Do not skip tracked src/platform/ZhonTai.ApiUI/src/dist/.
        if (development && (generated.has(item.name) || file === ui + 'dist' || file === 'output/playwright' || file === 'artifacts/quality')) continue;
        directories.add(file);
        walk(file + '/');
      } else {
        ensure(item.isFile(), 'Unexpected object: ' + file);
        if (development && /^src\/(?:platform|modules\/admin)\/(ZhonTai\.[\w.]+)\/\1\.xml$/.test(file)
            && file !== 'src/platform/ZhonTai.Plugin.Lazy.SlideCaptcha.Core/ZhonTai.Plugin.Lazy.SlideCaptcha.Core.xml') continue;
        const absolute = path.join(root, file);
        if (!development) ensure(fs.lstatSync(absolute).nlink === 1, 'Linked file rejected: ' + file);
        files.set(file, read(absolute));
      }
    }
  }
  walk('');
  return { files, directories };
}
function assertExact(tree, expected, label) {
  const dirs = new Set();
  for (const [file, digest] of expected) {
    ensure(tree.files.has(file) && hash(tree.files.get(file)) === digest, label + ' content or case: ' + file);
    for (let d = path.posix.dirname(file); d !== '.'; d = path.posix.dirname(d)) dirs.add(d);
  }
  for (const file of tree.files.keys()) ensure(expected.has(file), label + ' extra file: ' + file);
  for (const dir of tree.directories) ensure(dirs.has(dir), label + ' extra directory: ' + dir);
}
function baseline(raw) {
  ensure(hash(raw) === baselineDigest, 'Baseline manifest digest mismatch');
  const { sha, entries } = JSON.parse(raw);
  ensure(sha === baseSha && entries.length === 1493, 'Unexpected baseline');
  return new Map(entries.map(e => [e.file, e.sha256]));
}
function utf8Lines(bytes) {
  const text = bytes.toString('utf8');
  ensure(Buffer.from(text).equals(bytes), 'Host source is not lossless UTF-8');
  return text.match(/[^\n]*\n|[^\n]+$/g) || [];
}
// Keep original line endings, UTF-8 BOM and two context anchors for each edit.
// A01 can inspect each insertion or replacement without a full-file overlay.
function diff(before, after) {
  const a = utf8Lines(before), b = utf8Lines(after);
  ensure(a[0].startsWith('\uFEFF') === b[0].startsWith('\uFEFF'), 'Host BOM changed');
  ensure(b.length < 1500, 'Unexpected Host length');
  const lcs = Array.from({ length: a.length + 1 }, () => new Uint16Array(b.length + 1));
  for (let i = a.length - 1; i >= 0; i--)
    for (let j = b.length - 1; j >= 0; j--)
      lcs[i][j] = a[i] === b[j] ? 1 + lcs[i + 1][j + 1] : Math.max(lcs[i + 1][j], lcs[i][j + 1]);
  const edits = [];
  let i = 0, j = 0;
  while (i < a.length || j < b.length) {
    if (a[i] === b[j]) { i++; j++; continue; }
    const start = i, next = j;
    while ((i < a.length || j < b.length) && a[i] !== b[j]) {
      if (j === b.length || (i < a.length && lcs[i + 1][j] >= lcs[i][j + 1])) i++;
      else j++;
    }
    edits.push({ line: start + 1, prior: a[start - 1] ?? null, remove: a.slice(start, i),
      insert: b.slice(next, j), following: a[i] ?? null });
  }
  ensure(edits.length && edits.every(e => /UnitReview|ReviewLab|ReviewEndpoints|HWJY_A04/.test(e.insert.join(''))),
    'Host contains unrelated edits or no edits');
  return { file: host, beforeSha256: hash(before), afterSha256: hash(after), edits };
}
function applyEdits(before, patch) {
  ensure(patch.file === host && hash(before) === patch.beforeSha256, 'Wrong Host input');
  const lines = utf8Lines(before), out = [];
  let cursor = 0;
  for (const change of patch.edits) {
    const i = change.line - 1, end = i + change.remove.length;
    ensure(Number.isSafeInteger(i) && i >= cursor && end <= lines.length &&
      (lines[i - 1] ?? null) === change.prior && (lines[end] ?? null) === change.following &&
      change.remove.every((text, k) => lines[i + k] === text), 'Host context mismatch at ' + change.line);
    out.push(...lines.slice(cursor, i), ...change.insert);
    cursor = end;
  }
  const result = Buffer.from([...out, ...lines.slice(cursor)].join(''));
  ensure(hash(result) === patch.afterSha256, 'Host output mismatch');
  return result;
}
function change(file, bytes, before = null) {
  return { file, kind: before ? 'shared' : 'add', beforeSha256: before, sha256: hash(bytes), size: bytes.length,
    crlf: (bytes.toString('latin1').match(/\r\n/g) || []).length, utf8Bom: bytes.subarray(0, 3).toString('hex') === 'efbbbf' };
}
function treeDigest(files) {
  const sorted = [...files.keys()].sort().map(file => [file, files.get(file)]);
  return hash(encode(sorted));
}
function additions(files) {
  const names = [...files.keys()].sort();
  for (const name of names) ensure(allowed(name), 'Unlisted file: ' + name);
  for (const name of singles) ensure(files.has(name), 'Missing required addition: ' + name);
  for (const [prefix] of folders) ensure(names.some(n => n.startsWith(prefix)), 'Empty required folder: ' + prefix);
  return names;
}
function describe(base, added, patchBytes) {
  const patch = JSON.parse(patchBytes);
  ensure(patch.file === host && patch.beforeSha256 === base.get(host), 'Wrong Host patch base');
  const target = new Map(base);
  const names = additions(added);
  const changes = names.map(name => {
    ensure(!base.has(name), 'Baseline collision: ' + name);
    target.set(name, hash(added.get(name)));
    return change(name, added.get(name));
  });
  target.set(host, patch.afterSha256);
  changes.push({ file: host, kind: 'shared', beforeSha256: patch.beforeSha256,
    sha256: patch.afterSha256, hunks: patch.edits.length, patchSha256: hash(patchBytes) });
  const summary = { task: 'A04-D03', baseSha, baselineDigest, baselineFiles: base.size, added: added.size,
    modified: 1, totalFiles: target.size, treeSha256: treeDigest(target), changes };
  return { target, summary };
}
function collect(pristine) {
  ensure(!portable, 'Collection requires the development source');
  ensure(!fs.existsSync(bundle), 'Existing delivery preserved');
  if (fs.existsSync(evidence)) directory(evidence);
  ensure(!fs.existsSync(path.join(evidence, 'changes.json')), 'Existing changes.json preserved');
  const raw = read(path.join(home, 'baseline.json')), base = baseline(raw);
  assertExact(pristine, base, 'Clean export');
  const dev = inventory(source, true), added = new Map();
  for (const [file, bytes] of dev.files) if (!base.has(file)) added.set(file, bytes);
  const patchBytes = encode(diff(pristine.files.get(host), dev.files.get(host)));
  ensure(applyEdits(pristine.files.get(host), JSON.parse(patchBytes)).equals(dev.files.get(host)), 'Host round-trip failed');
  const { target, summary } = describe(base, added, patchBytes);
  for (const [file, sha] of target)
    ensure(dev.files.has(file) && hash(dev.files.get(file)) === sha, 'Unexpected source drift: ' + file);
  fs.mkdirSync(bundle);
  for (const [file, bytes] of added) create(path.join(bundle, 'new', file), bytes);
  create(path.join(bundle, 'baseline.json'), raw);
  create(path.join(bundle, 'public', 'Program.cs.edits.json'), patchBytes);
  create(path.join(bundle, 'changes.json'), encode(summary));
  create(path.join(bundle, 'restore.cjs'), added.get(entry));
  create(path.join(bundle, 'README.md'), added.get(docs));
  return target;
}
function loadBundle() {
  const tree = inventory(bundle);
  const base = baseline(tree.files.get('baseline.json'));
  const patchFile = 'public/Program.cs.edits.json';
  const patchBytes = tree.files.get(patchFile);
  const added = new Map();
  for (const [file, bytes] of tree.files) if (file.startsWith('new/')) added.set(file.slice(4), bytes);
  const { target, summary } = describe(base, added, patchBytes);
  const expected = new Map([
    ['baseline.json', baselineDigest], [patchFile, hash(patchBytes)], ['changes.json', hash(encode(summary))],
    ['restore.cjs', hash(added.get(entry))], ['README.md', hash(added.get(docs))]
  ]);
  for (const [file, bytes] of added) expected.set('new/' + file, hash(bytes));
  assertExact(tree, expected, 'Delivery');
  return { base, target, summary, added, patch: JSON.parse(patchBytes) };
}
function restore(targetDir, delta) {
  const pristine = inventory(targetDir);
  assertExact(pristine, delta.base, 'Restoration input');
  const before = pristine.files.get(host), after = applyEdits(before, delta.patch);
  const file = path.join(targetDir, host);
  // Only the checked Host file of the clean export may be modified in place.
  for (const [name, bytes] of delta.added) create(path.join(targetDir, name), bytes);
  const fd = fs.openSync(file, 'r+');
  try {
    ensure(fs.fstatSync(fd).nlink === 1 && read(file).equals(before), 'Host changed during restoration');
    ensure(fs.writeSync(fd, after, 0, after.length, 0) === after.length, 'Incomplete Host write');
    fs.ftruncateSync(fd, after.length);
    fs.fsyncSync(fd);
  } finally { fs.closeSync(fd); }
}
function main() {
  const args = process.argv.slice(2);
  const [mode, name] = args.length === 1 ? ['collect', args[0]] : args;
  ensure(args.length <= 2 && ['collect', 'apply', 'verify'].includes(mode) &&
    typeof name === 'string' && /^Restore-[A-Za-z0-9][A-Za-z0-9_-]{0,40}$/.test(name),
    'Usage: node restore.cjs [apply|verify] Restore-01');
  directory(home);
  ensure(portable || __filename === path.join(source, entry), 'Run the script from the development tree or delivery');
  ensure(fs.readdirSync(home).includes(name), 'Missing exact-case export directory');
  const targetDir = path.join(home, name);
  const expected = mode === 'collect' ? collect(inventory(targetDir)) : null;
  const delta = loadBundle();
  if (expected) ensure(treeDigest(expected) === delta.summary.treeSha256, 'Delivery changed after collection');
  if (mode !== 'verify') restore(targetDir, delta);
  const result = inventory(targetDir);
  assertExact(result, delta.target, 'Final tree');
  const report = { ...delta.summary, restore: { directory: name, verifiedFiles: result.files.size,
    missing: 0, extra: 0, caseDifferences: 0, mismatchedBytes: 0 } };
  if (mode === 'collect') create(path.join(evidence, 'changes.json'), encode(report));
  console.log(JSON.stringify({ mode, baseSha, added: report.added, modified: report.modified,
    treeSha256: report.treeSha256, ...report.restore }));
}
main();

