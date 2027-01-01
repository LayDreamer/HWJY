import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import ts from 'typescript'
import * as Vue from 'vue'
import { compileScript, parse } from 'vue/compiler-sfc'
import { renderToString } from 'vue/server-renderer'
const read = (path) => readFileSync(new URL('../src/' + path, import.meta.url), 'utf8')
function load(src) {
  const exports = {}
  const js = ts.transpileModule(src, { compilerOptions: { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.CommonJS } }).outputText
  Function(
    'exports',
    'require',
    js
  )(exports, (name) => {
    if (name === 'vue') return Vue
    if (name === '/@/theme/hanwu.scss') return {}
    throw Error(name)
  })
  return exports
}
const { navigation, matching, domains } = load(read('layout/navigation.ts'))
const leaf = (path, title, meta = {}) => ({ path, meta: { title, ...meta } })
test('仅投影可见授权，隐藏整棵目录，排除动态参数、跳转、外链、空目录和已取消模块', () => {
  const sample = [
    { ...leaf('/root', '隐藏', { isHide: true }), children: [leaf('/nested', '下级')] },
    leaf('/platform/workbench', '工作台'),
    leaf('/platform/workbench', '重复'),
    leaf('/marketing/:id', '详情'),
    leaf('/ab', '路径', { isDynamic: true }),
    leaf('/x', '渠道政策'),
    leaf('/void', '目录', { isDir: true }),
    leaf('/ext', '外链', { isLink: 'https://invalid.example' }),
    leaf('/f', '内嵌', { isIframe: true }),
    { ...leaf('/to', '重定向'), redirect: '/platform/workbench' },
  ]
  const before = JSON.stringify(sample)
  assert.deepEqual(
    navigation(sample).pages.map((p) => p.title),
    ['工作首页']
  )
  assert.equal(JSON.stringify(sample), before)
  assert.deepEqual(navigation([]), { pages: [], tree: [] })
})
test('五域映射与新增菜单、普通和演示路径保持一致，撤权后搜索无残留', () => {
  const nodes = [
    '/platform/workbench',
    '/marketing/new-page',
    '/production/plan',
    '/platform/system/g1-unified',
    '/platform/auth/org',
    '/data01/unified',
    '/g1/center',
    '/platform/system/campaign-design',
    '/platform/system/catalog',
  ].map((p) => leaf(p, p))
  const { pages, tree } = navigation(nodes)
  assert.deepEqual(
    tree.map((n) => n.meta.title),
    domains
  )
  assert.deepEqual(
    pages.slice(5).map((x) => x.domain),
    [domains[3], domains[3], domains[1], domains[3]]
  )
  assert.equal(matching(pages, 'NEW-Page', (s) => s).length, 1)
  assert.equal(matching(navigation(nodes.slice(2)).pages, 'NEW-page', (s) => s).length, 0)
})
test('保留多级子菜单，长标题与翻译均可检索', () => {
  const title = '授权功能'.repeat(30)
  const { tree, pages } = navigation([{ ...leaf('/x', '配置'), children: [leaf('/x/new', title)] }])
  assert.equal(tree[0].children[0].children[0].meta.title, title)
  assert.equal(matching(pages, 'translated', () => 'Translated').length, 1)
})
async function render(file, props, slots = {}) {
  const { descriptor } = parse(read('components/hanwu/' + file + '.vue'))
  const c = load(compileScript(descriptor, { id: 'ui01', inlineTemplate: true }).content).default
  const app = Vue.createSSRApp({ render: () => Vue.h(c, props, slots) })
  for (const name of ['ElSkeleton', 'ElResult', 'ElEmpty', 'ElButton'])
    app.component(name, {
      props: ['title', 'description'],
      setup:
        (p, { slots }) =>
        () =>
          Vue.h('div', [p.title, p.description, slots.extra?.(), slots.default?.()]),
    })
  return renderToString(app)
}
test('公共容器正确渲染工具栏、来源、时间和失败重试，拒绝时不渲染默认内容', async () => {
  const slots = { default: () => '业务内容', toolbar: () => '操作', pagination: () => '分页' }
  const page = (state) => render('WorkspacePage', { title: '标题', source: '测试来源', updatedAt: '今天', state }, slots)
  assert.match(await page('ready'), /操作.*业务内容.*分页.*测试来源.*今天/)
  for (const state of ['loading', 'empty', 'denied', 'error']) assert.doesNotMatch(await page(state), /业务内容/)
  assert.match(await page('error'), /重试/)
  assert.match(await page('denied'), /无权查看/)
})
test('概览卡区分零值和未接入且支持附加说明', async () => {
  const html = await render(
    'OverviewStrip',
    { caption: '标题', title: '概览', items: [{ label: '授权', value: 0 }, { label: '消息' }] },
    { default: () => '来源' }
  )
  assert.match(html, /来源.*授权.*>0.*消息.*未接入/)
})

test('新装主题使用汉武默认值，已有配置和并行专用预设保持原样', () => {
  const { applyHanwuDefaults } = load(read('theme/hanwu.ts'))
  const stock = { primary: '#6954f0', globalTitle: '后台管理系统', layout: 'columns', isDark: true }
  const fresh = { ...stock }
  applyHanwuDefaults(fresh, null)
  assert.equal(fresh.primary, '#B4232C')
  assert.equal(fresh.layout, 'defaults')
  const saved = { ...stock }
  applyHanwuDefaults(saved, { ...stock })
  assert.deepEqual(saved, stock)
  const custom = { ...stock, primary: '#315477' }
  applyHanwuDefaults(custom, null)
  assert.equal(custom.layout, 'columns')
})
