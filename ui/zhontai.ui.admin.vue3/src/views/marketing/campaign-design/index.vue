<template>
  <section class="layout-padding">
    <el-config-provider :empty-values="['', null, undefined]">
      <main v-loading="w.busy" class="layout-padding-auto layout-padding-view m02">
        <div class="m02-top">
          <div>
            <h2>
              <el-button v-if="w.current" circle icon="ele-ArrowLeft" aria-label="返回列表" @click="w.back" />{{ w.current?.name || '活动设计' }}
              <el-tag type="warning" effect="plain" size="small">本机演练</el-tag>
            </h2>
            <p class="hint">
              <template v-if="w.current"
                >{{ kinds[w.current.kind] }} {{ w.current.id }} · V{{ w.current.revision }} · {{ w.current.ruleVersion }} ·
                {{ states[w.current.status] }} · {{ w.mine ? '本人经办' : '组织内查看' }}</template
              >
              <template v-else>模板、可复用方案与单场活动独立管理，候选复核后仍不发布。</template>
              <template v-if="w.scope"> · 演示组织 {{ w.scope.orgId.slice(-4) }} · 成员 {{ w.scope.userId.slice(-4) }}</template>
            </p>
          </div>
          <div v-if="w.current" class="actions">
            <el-tag v-if="w.dirty" type="warning" effect="plain">尚未保存</el-tag>
            <el-button @click="w.back">返回列表</el-button>
            <el-button v-if="w.can('trial')" icon="ele-DataAnalysis" @click="trial">试算校验</el-button>
            <el-button v-if="w.mine && w.can('preview')" :disabled="w.dirty" icon="ele-View" @click="show(w.current)">演示预览</el-button>
            <el-button v-if="w.editable" type="primary" :disabled="!w.name.trim()" @click="w.run(w.save)">保存草稿</el-button>
          </div>
          <div v-else class="actions">
            <el-button icon="ele-Refresh" @click="w.reload">重新载入</el-button>
            <el-button v-if="w.can('edit')" type="primary" icon="ele-Plus" @click="w.create('template')">新建模板</el-button>
          </div>
        </div>
        <el-alert v-if="w.error" type="error" show-icon :title="w.error" :closable="false">
          <el-button link type="primary" @click="w.reload">重新载入工作台</el-button>
        </el-alert>
        <div v-if="w.scope && !w.current" class="m02-scroll">
          <div class="split-line library-line">
            <nav aria-label="业务清单" class="collections">
              <template v-if="w.can('list')">
                <button v-for="(label, k) in libraries" :key="k" :class="{ on: w.tab === k }" @click="w.switchTab(k)">{{ label }}</button>
              </template>
              <button v-if="w.can('inbox')" :class="{ on: w.tab === 'inbox' }" @click="w.switchTab('inbox')">授权给我</button>
            </nav>
            <form v-if="w.tab !== 'inbox'" class="actions" @submit.prevent="w.run(() => w.list())">
              <el-input v-model="w.keyword" placeholder="名称或编号" aria-label="名称或编号" style="width: 174px" maxlength="64" clearable />
              <el-select v-model="w.status" clearable placeholder="全部状态" style="width: 130px">
                <el-option v-for="(label, k) in states" :key="k" :value="k" :label="label" />
              </el-select>
              <el-button icon="ele-Search" native-type="submit">查询</el-button>
            </form>
          </div>
          <div v-if="w.tab === 'template' && w.can('edit')" class="starters">
            <button v-for="(label, k) in examples" :key="k" :class="k" @click="w.create('template', undefined, k)">
              <span class="emblem"
                ><el-icon><component :is="icons[k]" /></el-icon
              ></span>
              <span
                ><b>{{ label }}</b
                ><small>{{ descriptions[k] }}</small></span
              >
              <el-icon class="launch"><ArrowRight /></el-icon>
            </button>
          </div>
          <p v-if="w.tab === 'inbox'" class="hint">仅列出授权给当前账号的有效内部预览。换版、撤权或到期即失效。</p>
          <el-table :data="w.rows" row-key="id" class="m02-table">
            <template #empty>
              <el-empty :image-size="76" :description="emptyText">
                <el-button v-if="w.tab !== 'template' && w.can('edit')" @click="w.switchTab('template')">回到模板库</el-button>
              </el-empty>
            </template>
            <el-table-column label="名称 / 编号" min-width="235">
              <template #default="{ row }"
                ><b>{{ row.name }}</b> <el-tag v-if="row.kind === 'template' && !row.enabled" size="small" type="info">已停用</el-tag>
                <small v-if="w.tab === 'inbox'">{{ row.id }} · 截止 {{ localTime(row.until) }}</small>
                <small v-else>{{ row.id }} · {{ w.own(row) ? '本人经办' : '组织内' }}</small>
              </template>
            </el-table-column>
            <el-table-column label="版本" width="86"
              ><template #default="{ row }">V{{ row.revision }}</template></el-table-column
            >
            <el-table-column label="状态" width="116">
              <template #default="{ row }"
                ><el-tag :type="row.status === 'approved' ? 'success' : row.status === 'pending' ? 'warning' : 'info'" effect="light">{{
                  stateLabel(row)
                }}</el-tag></template
              >
            </el-table-column>
            <el-table-column v-if="w.tab !== 'inbox'" label="最后修改（北京）" min-width="168"
              ><template #default="{ row }">{{ localTime(row.updatedAt) }}</template></el-table-column
            >
            <el-table-column label="操作" :width="w.tab === 'inbox' ? 154 : w.tab === 'template' && w.can('edit') ? 355 : 236" fixed="right">
              <template #default="{ row }">
                <div v-if="w.tab === 'inbox'" class="actions"><el-button link type="primary" @click="show(row)">演示预览</el-button></div>
                <div v-else class="actions">
                  <el-button v-if="w.can('detail')" link type="primary" @click="w.run(() => w.load(row.id))">{{
                    w.own(row) && row.status === 'draft' ? '编辑' : '查看'
                  }}</el-button>
                  <el-button v-if="w.canCopy(row)" link type="primary" @click="w.create(row.kind, row)">复制</el-button>
                  <template v-if="w.canCopy(row) && row.status === 'approved'">
                    <el-button v-if="row.kind === 'template'" link type="primary" @click="w.create('plan', row)">新建方案</el-button>
                    <el-button v-if="row.kind !== 'campaign'" link type="primary" @click="w.create('campaign', row)">新建活动</el-button>
                    <el-button v-if="w.own(row)" link type="primary" @click="w.edit(row, 'revise')">修订</el-button>
                  </template>
                  <el-button
                    v-if="w.can('edit') && w.own(row) && row.kind === 'template' && row.status === 'approved'"
                    link
                    :type="row.enabled ? 'danger' : 'success'"
                    @click="w.edit(row, row.enabled ? 'disable' : 'enable')"
                    >{{ row.enabled ? '停用' : '启用' }}</el-button
                  >
                </div>
              </template>
            </el-table-column>
          </el-table>
          <el-pagination
            v-if="w.tab !== 'inbox' && w.total"
            :total="w.total"
            :current-page="w.page"
            :page-size="w.size"
            layout="total, prev, pager, next"
            @current-change="pageChanged"
          />
        </div>
        <template v-if="w.current && w.c && w.scope">
          <div class="summary">
            <span
              >适用清册 <b>{{ rosters }}</b></span
            >
            <span
              >本期已用 <b>{{ w.current.used }} 次</b></span
            >
            <span
              >申请 <b>{{ yuan(w.c.requestedCents) }}</b></span
            >
            <span
              >试算余量 <b>{{ w.trial ? yuan(w.trial.budget.remainingCents) : '待重算' }}</b></span
            >
            <span v-if="w.trial?.budget.gapCents" class="risk">余额缺口 {{ yuan(w.trial.budget.gapCents) }}</span>
            <el-button v-if="w.editable" link type="primary" @click="w.fill">填入合成条件</el-button>
            <el-button v-if="w.mine && w.can('authorize')" link type="primary" :disabled="w.dirty" @click="w.sharing = true">预览授权</el-button>
            <el-button link type="primary" @click="jump(8)">版本历史</el-button>
          </div>
          <div class="m02-body">
            <nav aria-label="配置步骤" class="steps">
              <button v-for="(label, i) in steps" :key="i" :class="{ on: w.step === i }" @click="jump(i)">
                <span>0{{ i + 1 }}</span
                >{{ label }}<em v-if="w.trial?.issues.some((x) => stepFor(x.field) === i)"></em>
              </button>
            </nav>
            <div ref="body" class="step-body">
              <section v-if="w.conflict !== undefined">
                <h3>保存冲突</h3>
                <p>原稿已更新。核对差异后重新载入，当前输入不会覆盖其他版本。</p>
                <el-table :data="w.conflict" empty-text="仅版本已更新">
                  <el-table-column prop="label" label="字段" /><el-table-column prop="original" label="原值" /><el-table-column
                    prop="latest"
                    label="现值"
                  /><el-table-column prop="mine" label="本人输入" />
                </el-table>
                <el-button type="primary" @click="loadLatest">放弃输入并载入最新稿</el-button>
              </section>
              <EditorFields
                v-if="w.step < 7"
                v-model="w.c"
                v-model:name="w.name"
                :step="w.step"
                :capabilities="w.scope.capabilities"
                :readonly="!w.editable"
              />
              <template v-else>
                <div v-if="w.step === 7" class="split-line">
                  <p class="hint">{{ w.dirty ? '先保存草稿，再试扫当前版本。' : '试扫只读已保存版本，合成样例不产生真实权益。' }}</p>
                  <el-button v-if="w.mine && w.can('preview')" type="primary" plain :disabled="w.dirty" @click="show(w.current)"
                    >预览并试扫</el-button
                  >
                </div>
                <section v-else class="review">
                  <div class="split-line">
                    <h3>候选复核 · {{ states[w.current.status] }}</h3>
                    <div class="actions">
                      <el-button v-if="w.editable" type="primary" :disabled="w.dirty || !w.trial?.valid" @click="w.edit(w.current, 'submit')"
                        >提交复核</el-button
                      >
                      <el-button v-if="w.can('edit') && w.mine && w.current.status === 'pending'" @click="w.edit(w.current, 'withdraw')"
                        >撤回复核</el-button
                      >
                      <template v-if="!w.mine && w.can('review') && w.current.status === 'pending'">
                        <el-button @click="w.review('reject')">退回修改</el-button>
                        <el-button type="primary" :disabled="!w.trial?.valid" @click="w.review('approve')">通过并冻结</el-button>
                      </template>
                    </div>
                  </div>
                  <p class="hint">配置校验通过并保存后由另一位复核人办理。冻结仅保留本机候选快照，正式发布、资金占用及交易均关闭。</p>
                  <p v-if="w.current.templateVersion" class="hint">引用模板 {{ w.current.templateId }} · V{{ w.current.templateVersion }}</p>
                  <p v-if="w.current.sourceRevision" class="hint">
                    {{ w.current.sourceId === w.current.id ? '前序版本' : '复制来源' }} {{ w.current.sourceId }} · V{{ w.current.sourceRevision }}
                  </p>
                  <p v-if="w.current.basisRevision" class="hint">候选复核依据 V{{ w.current.basisRevision }}</p>
                  <h3>版本历史</h3>
                  <div class="versions">
                    <button
                      v-for="v in w.current.history"
                      :key="v.revision"
                      :class="{ on: w.previous?.revision === v.revision }"
                      @click="version(v.revision)"
                    >
                      <b>V{{ v.revision }}</b> · {{ operations[v.operation] || states[v.status] }} <small>{{ localTime(v.updatedAt) }}</small>
                    </button>
                  </div>
                  <div v-if="w.previous" class="deck">
                    <h4>V{{ w.previous.revision }} · {{ w.previous.name }} · {{ states[w.previous.status] }}</h4>
                    <p>
                      申请 {{ yuan(w.previous.config.requestedCents) }} · {{ w.previous.config.authorization || '待补依据' }} ·
                      {{ w.previous.config.start || '待补开始' }} 至 {{ w.previous.config.end || '待补结束' }}
                    </p>
                    <el-table :data="w.comparison" empty-text="与当前已保存版本内容一致" max-height="260">
                      <el-table-column prop="label" label="字段" /><el-table-column
                        prop="original"
                        :label="'所选 V' + w.previous.revision"
                      /><el-table-column prop="latest" :label="'当前 V' + w.current.revision" />
                    </el-table>
                  </div>
                </section>
                <TrialPanel v-if="w.trial" :trial="w.trial" @jump="jump" />
                <el-empty v-else :image-size="62" description="尚无当前配置的试算结果">
                  <el-button v-if="w.can('trial')" type="primary" @click="w.run(w.check)">重新试算</el-button>
                </el-empty>
              </template>
              <div class="step-footer">
                <el-button :disabled="w.step === 0" @click="jump(w.step - 1)">上一步</el-button>
                <el-button v-if="w.step < 8" type="primary" plain @click="jump(w.step + 1)">下一步 · {{ steps[w.step + 1] }}</el-button>
              </div>
            </div>
          </div>
        </template>
      </main>
      <el-dialog
        v-if="w.start"
        :model-value="true"
        append-to-body
        class="m02"
        :title="(w.start.source?.kind === w.start.kind ? '复制' : '新建') + kinds[w.start.kind]"
        width="min(480px,95vw)"
        :close-on-click-modal="false"
        @close="w.start = undefined"
      >
        <el-form label-position="top" @submit.prevent="w.run(w.saveStart)">
          <el-form-item v-if="!w.start.source" label="选择底稿">
            <el-select v-model="w.start.example" @change="rename"
              ><el-option v-for="(label, k) in examples" :key="k" :value="k" :label="label"
            /></el-select>
          </el-form-item>
          <p v-else>
            来源 {{ w.start.source.name }} · V{{
              w.start.source.revision
            }}。将使用独立编号，需重选区域、清册、时段、预算、账户和授权，不继承历史资格与次数。
          </p>
          <el-form-item label="名称"><el-input v-model="w.start.name" maxlength="40" show-word-limit placeholder="仅填写演示名称" /></el-form-item>
        </el-form>
        <template #footer>
          <el-button @click="w.start = undefined">取消</el-button
          ><el-button type="primary" :loading="w.busy" :disabled="!w.start.name.trim()" @click="w.run(w.saveStart)">创建草稿</el-button>
        </template>
      </el-dialog>
      <el-dialog
        v-if="w.current && w.sharing && w.scope"
        :model-value="true"
        title="内部预览授权"
        class="m02"
        width="min(540px,95vw)"
        append-to-body
        @close="w.sharing = false"
      >
        <p>仅授权 V{{ w.current.revision }}。试用人在「授权给我」中访问，改版或到期后需重新授权。</p>
        <el-form label-position="top" @submit.prevent>
          <el-form-item label="试用人"
            ><el-select v-model="w.recipient"><el-option v-for="x in w.scope.recipients" :key="x.id" :value="x.id" :label="x.label" /></el-select
          ></el-form-item>
          <el-form-item label="截止时刻（北京时间）"
            ><el-date-picker v-model="w.until" type="datetime" value-format="YYYY-MM-DDTHH:mm:ss" value-on-clear=""
          /></el-form-item>
          <el-button
            type="primary"
            :loading="w.busy"
            :disabled="!w.recipient || !w.until || expired(w.until + '+08:00')"
            @click="w.run(() => w.authorize('grant', w.recipient, w.until + '+08:00'))"
            >授权试用</el-button
          >
        </el-form>
        <h3>当前授权</h3>
        <p v-if="!w.current.grants.length">尚无有效授权</p>
        <div v-for="g in w.current.grants" :key="g.userId" class="split-line">
          成员 {{ g.userId.slice(-4) }} · {{ localTime(g.until) }}
          <el-button link type="danger" @click="w.run(() => w.authorize('revoke', g.userId, g.until))">撤销授权</el-button>
        </div>
      </el-dialog>
      <el-dialog
        v-if="w.preview && w.scope"
        :model-value="true"
        title="演示预览"
        class="m02 preview-dialog"
        width="min(1050px,95vw)"
        top="5vh"
        append-to-body
        :show-close="!w.busy"
        :close-on-click-modal="false"
        :close-on-press-escape="!w.busy"
        @close="w.dismissPreview"
      >
        <PreviewPane v-loading="w.busy" :data="w.preview" :allowed="w.scope.samples" :size="w.device" @resize="resize" @scan="scan" />
      </el-dialog>
    </el-config-provider>
  </section>
</template>
<script setup lang="ts" name="MarketingCampaignDesign">
import { computed, nextTick, ref } from 'vue'
import { ArrowRight, Present, Tickets, Goblet, Grid } from '@element-plus/icons-vue'
import type { Row } from '/@/api/marketing/model'
import { kinds, states, examples, yuan, localTime, stepFor, expired, steps } from './display'
import { useWorkspace } from './workspace'
import EditorFields from './EditorFields.vue'
import TrialPanel from './TrialPanel.vue'
import PreviewPane from './PreviewPane.vue'
const w = useWorkspace()
const body = ref<HTMLDivElement>()
const icons: Record<string, unknown> = { cash: Present, coupon: Tickets, bottle: Goblet, combo: Grid }
const descriptions: Record<string, string> = { cash: '面额与数量', coupon: '券期与门店', bottle: '实物与核销', combo: '多组与奖池' }
const libraries = { template: '模板库', plan: '可复用方案', campaign: '单场活动' }
const operations: Record<string, string> = {
  create: '创建',
  copy: '复制',
  save: '暂存',
  submit: '提交',
  withdraw: '撤回',
  approve: '通过',
  reject: '退回',
  revise: '修订',
  disable: '停用',
  enable: '启用',
}
const stateLabel = (row: Row) => states[row.status]
const rosters = computed(() => [...new Set(w.c?.groups.map((g) => g.roster || '待选'))].join('、') || '待选')
const emptyText = computed(() =>
  w.keyword || w.status
    ? '没有符合条件的记录'
    : w.tab === 'inbox'
      ? '暂无有效的授权预览'
      : w.tab === 'template'
        ? w.can('edit')
          ? '从上方选择一份合成底稿开始'
          : '暂无模板'
        : '从已通过复核的模板创建' + libraries[w.tab]
)
function rename(id: string) {
  if (w.start) w.start.name = examples[id] + '演示模板'
}
function pageChanged(n: number) {
  void w.run(() => w.list(n))
}
function jump(i: number) {
  w.step = i
  void nextTick(() => body.value?.scrollTo(0, 0))
}
function version(revision: number) {
  void w.run(() => w.history(revision))
}
function trial() {
  jump(7)
  void w.run(w.check)
}
function show(row: Row) {
  void w.run(() => w.present(row))
}
function resize(size: string) {
  if (w.preview) void w.run(() => w.present(w.preview!, size))
}
function scan(k: string) {
  if (w.preview) void w.run(() => w.present(w.preview!, w.device, k))
}
function loadLatest() {
  if (w.current) void w.run(() => w.load(w.current!.id))
}
</script>
<style lang="scss" src="./studio.scss"></style>
