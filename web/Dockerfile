FROM node:24-alpine AS build
WORKDIR /src
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npm run build

FROM nginx:stable-alpine
# Installs security fixes that are newer than the base image, then prepares nginx to run without
# root. A ready-made unprivileged image exists, but it lagged behind on fixes for critical vulnerabilities.
RUN apk upgrade --no-cache \
 && sed -i -e '/^user /d' -e 's#^pid .*#pid /tmp/nginx.pid;#' /etc/nginx/nginx.conf \
 && chown -R nginx:nginx /etc/nginx/conf.d /var/cache/nginx
USER nginx
COPY nginx.conf.template /etc/nginx/templates/default.conf.template
# No proxy is trusted unless the deployment names one.
ENV API_ADDRESS=api:8080 TRUSTED_PROXY=127.0.0.1/32 NGINX_ENVSUBST_FILTER=^(API_ADDRESS|TRUSTED_PROXY)$
COPY --from=build /src/dist/web/browser /usr/share/nginx/html
