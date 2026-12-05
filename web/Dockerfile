# Store pages for Island Royale (privacy policy URL required by Google Play).
FROM node:26-alpine

RUN echo "os-refresh 2026-12-05" && apk upgrade --no-cache

WORKDIR /app
COPY server.js ./
COPY public ./public

ENV PORT=3000
ENV NODE_ENV=production
EXPOSE 3000

USER node
CMD ["node", "server.js"]
