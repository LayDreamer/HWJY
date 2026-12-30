import { computed, onActivated, onBeforeUnmount, onDeactivated, onMounted, reactive, ref, watch } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { usePageLogin } from '/@/utils/pageLogin'
import type { Api, Detail, DesignConfig, Edit, Kind, Preview, Row, Scope, Status, TrialResult, Version } from '/@/api/marketing/model'
import { createApi, DesignFailure } from '/@/api/marketing/workbench'
import { applyExample, clone, comparable, diff, examples, expired, kinds, templateOf, ver } from './display'

type Collection = Kind | 'inbox'
type Delta = ReturnType<typeof diff>
export function useWorkspace() {
  const scope = ref<Scope>()
  const can = (permission: string) => scope.value?.permissions.includes(permission) === true
  const tab = ref<Collection>('template')
  const keyword = ref('')
  const status = ref<Status>()
  const page = ref(1)
  const size = 12
  const total = ref(0)
  const rows = ref<Row[]>([])
  const busy = ref(false)
  const error = ref('')
  const current = ref<Detail>()
  const c = ref<DesignConfig>()
  const name = ref('')
  const trial = ref<TrialResult>()
  const step = ref(0)
  const previous = ref<Detail>()
  const conflict = ref<Delta>()
  const start = ref<{ kind: Kind; name: string; source?: Row; example: string }>()
  const sharing = ref(false)
  const recipient = ref('')
  const until = ref('')
  const preview = ref<Preview>()
  const device = ref('pc')
  const own = (r: Row) => r.ownerId === scope.value?.userId
  const editable = computed(
    () => !!current.value && current.value.enabled && can('edit') && current.value.status === 'draft' && own(current.value) && !conflict.value
  )
  const dirty = computed(
    () => !!current.value && (current.value.name !== name.value || JSON.stringify(c.value) !== JSON.stringify(current.value.config))
  )
  const comparison = computed(() =>
    previous.value && current.value ? diff(comparable(previous.value, previous.value.config), comparable(current.value, current.value.config)) : []
  )
  const mine = computed(() => !!current.value && own(current.value))
  const canCopy = (r: Row) => can('edit') && (r.kind !== 'template' || r.enabled) && (r.status === 'approved' || (r.status === 'draft' && own(r)))
  let api = createApi()
  let epoch = 0
  let active = false
  let timer: number | undefined
  let deadline: number | undefined
  let previewVersion = 0
  const currentLogin = usePageLogin(() => {
    clear()
    error.value = '登录会话或权限已变化，请重新打开工作台。'
  })

  function dismissPreview() {
    ++previewVersion
    clearTimeout(deadline)
    preview.value = undefined
  }
  function resetEditor() {
    dismissPreview()
    current.value = undefined
    c.value = undefined
    name.value = ''
    trial.value = undefined
    previous.value = undefined
    conflict.value = undefined
    sharing.value = false
    start.value = undefined
    recipient.value = ''
    until.value = ''
  }
  function clear() {
    ++epoch
    api = createApi()
    busy.value = false
    scope.value = undefined
    rows.value = []
    total.value = 0
    keyword.value = ''
    status.value = undefined
    error.value = ''
    resetEditor()
  }
  function fail(e: unknown) {
    const failure = e instanceof DesignFailure ? e : new DesignFailure('Unavailable')
    if (failure.code === 'M02.Scope' || tab.value === 'inbox') clear()
    else {
      dismissPreview()
      sharing.value = false
      start.value = undefined
    }
    error.value = failure.message
  }
  // Serialize writes and dependent refreshes. Discard responses after navigation, logout or invalidation.
  async function run(action: () => Promise<void>) {
    if (busy.value || !active || !currentLogin()) return
    const capture = epoch
    error.value = ''
    busy.value = true
    try {
      await action()
    } catch (e) {
      if (capture === epoch && currentLogin()) fail(e)
    } finally {
      if (capture === epoch) busy.value = false
    }
  }
  async function get<K extends keyof Api>(route: K, data: Api[K][0]) {
    if (!active || !currentLogin()) throw new DesignFailure('M02.Scope')
    const capture = epoch
    try {
      const result = await api(route, data, scope.value?.orgId)
      if (capture !== epoch || !currentLogin()) throw new DesignFailure('M02.Scope')
      return result
    } catch (e) {
      if (capture !== epoch || !currentLogin()) throw new DesignFailure('M02.Scope')
      throw e
    }
  }
  async function list(n = 1) {
    resetEditor()
    rows.value = []
    page.value = n
    total.value = 0
    if (tab.value === 'inbox') {
      rows.value = await get('inbox', {})
      total.value = rows.value.length
    } else {
      const result = await get('list', { kind: tab.value, keyword: keyword.value.trim(), status: status.value || undefined, page: n, size })
      rows.value = result.items
      total.value = result.total
    }
  }
  function reload() {
    clear()
    return run(async () => {
      scope.value = await get('scope', undefined)
      if (!can('list')) tab.value = 'inbox'
      else if (tab.value === 'inbox' && !can('inbox')) tab.value = 'template'
      await list()
    })
  }
  function switchTab(k: Collection) {
    if (busy.value) return
    tab.value = k
    status.value = undefined
    keyword.value = ''
    void run(() => list())
  }
  async function check() {
    if (!current.value || !c.value || !can('trial')) return
    trial.value = undefined
    trial.value = await get('trial', { ...ver(current.value), config: c.value })
  }
  watch(
    c,
    () => {
      trial.value = undefined
    },
    { deep: true, flush: 'sync' }
  )
  watch(
    name,
    () => {
      trial.value = undefined
    },
    { flush: 'sync' }
  )
  async function load(id: string, nextStep?: number) {
    resetEditor()
    const latest = await get('detail', { id })
    current.value = latest
    c.value = clone(latest.config)
    name.value = latest.name
    tab.value = latest.kind
    step.value = nextStep ?? (editable.value ? 0 : 8)
    await check()
  }
  function create(kind: Kind, source?: Row, example = 'cash') {
    if (!can('edit')) return
    start.value = { kind, source, example, name: source ? source.name.slice(0, 31) + kinds[kind] + '副本' : examples[example] + '演示模板' }
  }
  async function saveStart() {
    const s = start.value
    if (!s?.name.trim() || !scope.value) return
    const input: Edit = s.source
      ? { ...ver(s.source), action: 'copy', kind: s.kind, name: s.name.trim() }
      : { action: 'create', kind: 'template', name: s.name.trim(), config: scope.value.examples[s.example] }
    const created = await get('edit', input)
    ElMessage.success('草稿已创建')
    page.value = 1
    keyword.value = ''
    status.value = undefined
    await load(created.id, s.source ? 1 : 0)
  }
  async function confirm(text: string, button: string) {
    const capture = epoch
    const accepted = await ElMessageBox.confirm(text, '操作确认', { confirmButtonText: button, cancelButtonText: '取消', type: 'warning' })
      .then(() => true)
      .catch(() => false)
    return accepted && epoch === capture && currentLogin()
  }
  async function back() {
    if (dirty.value && !(await confirm('未保存的修改将丢失。', '放弃修改'))) return
    await run(() => list(page.value))
  }
  async function fill() {
    if (!editable.value || !c.value || !scope.value) return
    const example = scope.value.examples[templateOf(c.value)]
    if (example && (await confirm('使用合成样例重新选择时段、区域、清册、门店、金额与申请依据。请逐项核对后保存。', '确认填入'))) {
      applyExample(c.value, example)
      step.value = 1
    }
  }
  async function history(revision: number) {
    if (!current.value) return
    previous.value = undefined
    previous.value = await get('detail', { id: current.value.id, revision })
  }
  async function save() {
    const original = current.value
    if (!editable.value || !original || !c.value || !name.value.trim()) return
    try {
      const result = await get('edit', { ...ver(original), action: 'save', name: name.value.trim(), config: c.value })
      ElMessage.success('已保存至 V' + result.revision)
      await load(result.id, step.value)
    } catch (e) {
      if (!(e instanceof DesignFailure) || e.code !== 'M02.Stale') throw e
      const latest = await get('detail', { id: original.id })
      if (!own(latest)) throw new DesignFailure('M02.Scope')
      conflict.value = diff(comparable(original, original.config), comparable(latest, latest.config), {
        ...comparable(original, c.value),
        name: name.value,
      })
      throw e
    }
  }
  async function edit(r: Row, action: 'enable' | 'disable' | 'revise' | 'submit' | 'withdraw') {
    const hints = {
      enable: ['允许用该模板创建新草稿。', '确认启用'],
      disable: ['停用后不能新建，历史版本仍可回查。', '确认停用'],
      revise: ['保留原编号和本期已用次数，创建修订稿。', '确认修订'],
      submit: ['提交当前已保存版本，由其他复核人独立审核。', '确认提交'],
      withdraw: ['退出复核并返回草稿。', '确认撤回'],
    }
    if (!(await confirm(hints[action][0], hints[action][1]))) return
    await run(async () => {
      const result = await get('edit', { ...ver(r), action })
      if (current.value || action === 'revise') await load(result.id, action === 'revise' ? 1 : 8)
      else await list(page.value)
    })
  }
  async function review(action: 'approve' | 'reject') {
    if (
      !current.value ||
      !(await confirm(
        action === 'approve' ? '将当前版本冻结为不可变候选，正式发布关闭。' : '退回经办人继续修改。',
        action === 'approve' ? '确认通过' : '确认退回'
      ))
    )
      return
    await run(async () => {
      const result = await get('review', { ...ver(current.value!), action })
      await load(result.id, 8)
    })
  }
  async function authorize(action: 'grant' | 'revoke', userId: string, expires: string) {
    if (!current.value || !userId || !expires) return
    const result = await get('authorize', { ...ver(current.value), action, userId, until: expires })
    ElMessage.success(action === 'grant' ? '已授予本版内部试用权限' : '已撤销预览权限')
    await load(result.id, step.value)
    sharing.value = true
  }
  async function present(v: Version, size = 'pc', sample?: string, heartbeat = false) {
    const version = previewVersion
    let next: Preview
    try {
      next = await get('preview', { id: v.id, revision: v.revision, sample })
    } catch (e) {
      if (version !== previewVersion) return
      throw e
    }
    if (version !== previewVersion) return
    if (next.id !== v.id || next.revision !== v.revision || expired(next.until ?? null)) throw new DesignFailure('M02.Expired')
    if (heartbeat && !preview.value) return
    if (!heartbeat) {
      dismissPreview()
      device.value = size
      preview.value = next
      if (next.until)
        deadline = window.setTimeout(
          () => {
            if (preview.value && expired(preview.value.until)) fail(new DesignFailure('M02.Expired'))
          },
          Math.min(Date.parse(next.until) - Date.now() + 25, 2147483647)
        )
    }
  }
  function revalidate() {
    if (!active || document.visibilityState !== 'visible' || !currentLogin()) return
    const p = preview.value
    if (p && expired(p.until ?? null)) {
      fail(new DesignFailure('M02.Expired'))
      return
    }
    if (p) void run(() => present(p, device.value, undefined, true))
    else if (tab.value === 'inbox' && can('inbox')) void run(() => list())
  }
  function mount() {
    if (active) return
    active = true
    // Refresh visible inbox grants even while no preview is open. Each action is also checked by the server.
    timer = window.setInterval(revalidate, 15000)
    document.addEventListener('visibilitychange', revalidate)
    void reload()
  }
  function unmount() {
    active = false
    clear()
    clearInterval(timer)
    document.removeEventListener('visibilitychange', revalidate)
  }
  onMounted(mount)
  onActivated(mount)
  onBeforeUnmount(unmount)
  onDeactivated(unmount)
  return reactive({
    scope,
    can,
    tab,
    keyword,
    status,
    page,
    size,
    total,
    rows,
    busy,
    error,
    current,
    c,
    name,
    trial,
    step,
    previous,
    conflict,
    start,
    sharing,
    recipient,
    until,
    preview,
    device,
    own,
    editable,
    dirty,
    comparison,
    mine,
    canCopy,
    run,
    list,
    reload,
    switchTab,
    check,
    load,
    create,
    saveStart,
    back,
    fill,
    history,
    save,
    edit,
    review,
    authorize,
    present,
    dismissPreview,
  })
}
