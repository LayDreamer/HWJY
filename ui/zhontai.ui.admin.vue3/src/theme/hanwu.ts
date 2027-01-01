// The settings drawer and layout are lazy-loaded. Either can mount first.
// Only replace the stock theme, never a saved theme or another package's preset.
export function applyHanwuDefaults(config: ThemeConfigState['themeConfig'], saved: unknown) {
  if (saved || config.primary !== '#6954f0' || config.globalTitle !== '后台管理系统') return
  Object.assign(config, {
    primary: '#B4232C',
    isDark: false,
    menuBar: '#212534',
    layout: 'defaults',
    globalTitle: '汉武数智运营平台',
    globalViceTitle: '汉武数智运营平台',
  })
}
