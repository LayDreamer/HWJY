import { createApp } from 'vue'
import ElementPlus from 'element-plus'
import zh from 'element-plus/es/locale/lang/zh-cn'
import 'element-plus/dist/index.css'
import Center from '../src/views/data01/Center.vue'
createApp(Center).use(ElementPlus, { locale: zh }).mount('#app')
