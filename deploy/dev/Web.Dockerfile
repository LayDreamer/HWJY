FROM nginx:stable-alpine@sha256:83cc137be6094da4a311e2882a048eb15d463ff06250f4c05dd611d27468bdce
COPY ui/zhontai.ui.admin.vue3/dist/ /usr/share/nginx/html/
COPY deploy/dev/nginx.conf /etc/nginx/conf.d/default.conf
RUN echo 'window.__ENV_CONFIG__ = {VITE_API_URL: window.location.origin}' > /usr/share/nginx/html/env.config.js
