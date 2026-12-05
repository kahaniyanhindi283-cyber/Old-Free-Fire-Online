# Island Royale — store pages (privacy policy URL required by the Google Play listing).
#
# The game itself is a native Android/PC title: Godot 4 cannot export C# projects to
# the web, so what AppJet hosts here is the public store documentation site in web/.
FROM node:26-alpine

RUN echo "os-refresh 2026-12-05" && apk upgrade --no-cache

WORKDIR /app
COPY web/server.js ./
COPY web/public ./public

ENV PORT=3000
ENV NODE_ENV=production
EXPOSE 3000

USER node
CMD ["node", "server.js"]
