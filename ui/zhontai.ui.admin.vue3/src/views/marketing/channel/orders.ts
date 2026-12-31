export const actions: Record<string, string> = {
  opening: '候选期初',
  ship: '发货',
  receive: '分行签收',
  refuse: '拒收在途',
  back: '确认退回',
  reverse: '撤回发货',
  sale: '零售',
  return: '顾客退货',
  open: '开瓶',
}
export const draft = (line: string) => ({ line, taskId: '', version: 1, refOrder: '', refLine: '', codes: '' })

export function prepare(kind: string, lines: ReturnType<typeof draft>[]) {
  if (!lines.length || lines.length > 50 || new Set(lines.map((x) => x.line)).size !== lines.length) throw new Error('限 1 至 50 行，行号不能重复')
  return lines.map(({ codes, ...row }) => {
    const aliases = kind === 'opening' ? [] : codes.trim().split(/[,，\s]+/)
    if (!row.line || !/^[1-9]\d*$/.test(row.taskId) || !row.version) throw new Error('请补齐行号、任务和核准版')
    if (kind === 'opening') return { ...row, refOrder: '', refLine: '', aliases }
    if (!row.refOrder || !row.refLine || !aliases[0] || new Set(aliases).size !== aliases.length) throw new Error('请核对原单、原行与逐瓶码')
    return { ...row, aliases }
  })
}