// Presentation only. Never register routes or infer access from a group.
export const domains = ['我的工作', '营销中台', '生产中台', '数据统计中台', '系统管理'] as const
export interface MenuNode {
  path: string
  name?: unknown
  redirect?: unknown
  meta?: { title?: string; icon?: string; isDir?: boolean; isHide?: boolean; isDynamic?: boolean; isLink?: string; isIframe?: boolean }
  children?: MenuNode[]
}
export type Entry = { path: string; title: string; icon: string; domain: (typeof domains)[number]; section: string }
const icons = ['Grid', 'Promotion', 'OfficeBuilding', 'TrendCharts', 'Setting']
const retired = new Set([
  '生产批次追溯',
  '生产批次追溯页',
  '独立勾兑',
  '勾兑',
  '勾兑单',
  '渠道政策',
  '经营分析中心',
  '经营明细分析',
  '待确认口径清单',
])
function classify(path: string, inherited: number) {
  if (/^\/(platform\/)?(workbench|work|inbox|todo|messages|alerts|favorites)(\/|$)/i.test(path)) return 0
  if (/^\/(platform\/)?(marketing|mkt|channel)(\/|$)|^\/platform\/system\/(campaign-|mkt-)/i.test(path)) return 1
  if (/^\/(platform\/)?(production|prd)(\/|$)/i.test(path)) return 2
  if (/^\/(platform\/)?(nd|g1|g0|data\d*|report|statistics|public\/catalog)(\/|$)|^\/platform\/system\/(g1-|catalog$)/i.test(path)) return 3
  return inherited
}
export function menuTitle(item: MenuNode) {
  return item.name === 'admin/workbench' || item.path === '/platform/workbench' ? '工作首页' : item.meta?.title || ''
}
export function navigation(nodes: MenuNode[]) {
  const pages: Entry[] = []
  const seen = new Set<string>()
  const branches = domains.map(() => [] as MenuNode[])
  function visit(items: MenuNode[], inherited: number, parents: MenuNode[]) {
    for (const item of items) {
      const { path, meta, children } = item
      if (!meta || meta.isHide) continue
      const title = menuTitle(item)
      const named = domains.findIndex((label) => label === title)
      const index = named < 0 ? classify(path, inherited) : named
      if (children?.length) {
        visit(children, index, [...parents, item])
        continue
      }
      const link = meta.isLink || meta.isIframe
      if ((meta.isDir && !link) || !title || retired.has(title) || seen.has(path)) continue
      if (!link && (item.redirect || meta.isDynamic || !/^\/[a-z0-9][a-z0-9_/-]*$/i.test(path) || path.includes('//'))) continue
      seen.add(path)
      const icon = meta.icon || 'ele-Document'
      // Keep functional submenus, drop redundant technical roots within a domain.
      const levels = parents.filter(
        (n) => !['/platform', '/platform/system', '/platform/marketing', '/marketing'].includes(n.path) && menuTitle(n) !== domains[index]
      )
      let list = branches[index]
      for (const level of levels) {
        const key = 'group-' + index + level.path
        let folder = list.find((n) => n.path === key)
        if (!folder) {
          folder = { path: key, meta: { ...level.meta, isDir: true }, children: [] }
          list.push(folder)
        }
        list = folder.children!
      }
      list.push({ ...item, meta: { ...meta, title, icon } })
      if (!link) pages.push({ path, title, icon, domain: domains[index], section: levels.at(-1)?.meta?.title || '' })
    }
  }
  visit(nodes, 4, [])
  const tree = branches
    .map((children, i) => ({ path: 'domain-' + i, meta: { title: domains[i], icon: 'ele-' + icons[i], isDir: true }, children }))
    .filter((n) => n.children.length)
  return { tree, pages }
}
export function matching(pages: Entry[], query: string, translate: (s: string) => string) {
  const q = query.trim().toLowerCase()
  return pages.filter((p) => [p.title, p.path, p.domain, p.section, translate(p.title)].some((v) => v.toLowerCase().includes(q)))
}
// Group keys belong to Element Plus only. Only leaf paths can be passed to the router.
export function branchFor<T extends MenuNode>(tree: T[], path: string): T | undefined {
  function includes(n: MenuNode): boolean {
    return n.path === path || !!n.children?.some(includes)
  }
  return tree.find(includes)
}
