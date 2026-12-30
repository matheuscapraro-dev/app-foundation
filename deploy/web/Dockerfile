# Imagem do front: nginx sem privilégio servindo o build do Vite.
# Contexto: a pasta montada por deploy/web/prepare-context.sh (dist/ + nginx.conf + cabeçalhos).
FROM nginxinc/nginx-unprivileged:1.30-alpine
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY security-headers.conf /etc/nginx/security-headers.conf
COPY dist/ /usr/share/nginx/html/
EXPOSE 8080
