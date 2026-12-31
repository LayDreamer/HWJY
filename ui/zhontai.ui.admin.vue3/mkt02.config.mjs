import vue from '@vitejs/plugin-vue'
export default { plugins:[vue()],publicDir:false,build:{outDir:'../../artifacts/mkt02-web',emptyOutDir:false,rollupOptions:{input:'mkt02.html'}} }
