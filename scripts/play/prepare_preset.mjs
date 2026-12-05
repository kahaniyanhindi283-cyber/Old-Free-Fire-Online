#!/usr/bin/env node
// Inject Google Play release signing into the Godot export preset.
//
// Godot never receives key material from this repository: the CI job (or a local
// `./scripts/export.sh play`) supplies it through environment variables and this
// script writes it only into files that are git-ignored:
//
//   * game/.godot/export_credentials.cfg  — the encrypted-credential store Godot 4
//     reads keystore passwords from (keyed by preset index *and* preset name, so
//     either lookup style works across Godot 4.x point releases).
//   * game/export_presets.cfg             — keystore *path* + alias, version code,
//     version name (no secrets: passwords live in the credentials file only).
//
// Environment:
//   ANDROID_KEYSTORE_PATH        path to the release .keystore/.jks (required)
//   ANDROID_KEY_ALIAS            key alias inside it (required)
//   ANDROID_KEYSTORE_PASSWORD    store password (required)
//   ANDROID_KEY_PASSWORD         key password (defaults to the store password)
//   PLAY_VERSION_CODE            integer versionCode, must increase every upload
//   PLAY_VERSION_NAME            human version, e.g. 1.0.0
//   PLAY_PRESET                  preset name (default "Android (Play)")
import fs from 'node:fs';
import path from 'node:path';
import process from 'node:process';
import { fileURLToPath } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const PRESET_NAME = (process.env.PLAY_PRESET || '').trim() || 'Android (Play)';
const escapeRe = (s) => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

function fail(msg) {
  console.error(`prepare_preset: error: ${msg}`);
  process.exit(1);
}

function requireEnv(name) {
  const value = (process.env[name] || '').trim();
  if (!value) fail(`${name} is not set (see docs/PLAY_STORE.md)`);
  return value;
}

const keystore = path.resolve(
  requireEnv('ANDROID_KEYSTORE_PATH').replace(/^~(?=$|\/)/, process.env.HOME || ''),
);
if (!fs.existsSync(keystore) || !fs.statSync(keystore).isFile()) {
  fail(`keystore not found at ${keystore}`);
}
const alias = requireEnv('ANDROID_KEY_ALIAS');
const storePass = requireEnv('ANDROID_KEYSTORE_PASSWORD');
const keyPass = (process.env.ANDROID_KEY_PASSWORD || '').trim() || storePass;
const versionCode = requireEnv('PLAY_VERSION_CODE');
if (!/^\d+$/.test(versionCode)) {
  fail(`PLAY_VERSION_CODE must be an integer, got ${JSON.stringify(versionCode)}`);
}
const versionName = (process.env.PLAY_VERSION_NAME || '1.0.0').trim();

const cfgPath = path.join(ROOT, 'game', 'export_presets.cfg');
const text = fs.readFileSync(cfgPath, 'utf8');

// Locate the preset block by its name= line, then its options section.
const presetRe = new RegExp(
  `^\\[preset\\.(\\d+)\\]\\n(?:(?!\\[).*\\n)*?name="${escapeRe(PRESET_NAME)}"`,
  'm',
);
const match = text.match(presetRe);
if (!match) fail(`preset "${PRESET_NAME}" not found in ${cfgPath}`);
const index = match[1];
const optionsHeader = `[preset.${index}.options]\n`;
const splitAt = text.indexOf(optionsHeader);
if (splitAt < 0) fail(`missing ${optionsHeader.trim()} in ${cfgPath}`);

const values = {
  'keystore/release': keystore,
  'keystore/release_user': alias,
  'version/code': versionCode,
  'version/name': versionName,
};
const head = text.slice(0, splitAt);
let tail = text.slice(splitAt + optionsHeader.length);
for (const [key, value] of Object.entries(values)) {
  const line = `${key}="${value}"`;
  const keyRe = new RegExp(`^${escapeRe(key)}=.*$`, 'm');
  tail = keyRe.test(tail) ? tail.replace(keyRe, () => line) : `${line}\n${tail}`;
}
fs.writeFileSync(cfgPath, head + optionsHeader + tail, 'utf8');

// Godot 4 reads keystore passwords from the credentials file, not the preset.
const credDir = path.join(ROOT, 'game', '.godot');
fs.mkdirSync(credDir, { recursive: true });
const credPath = path.join(credDir, 'export_credentials.cfg');
let existing = fs.existsSync(credPath) ? fs.readFileSync(credPath, 'utf8') : '';
if (!existing.trim()) {
  existing = '; Godot export credentials — generated at build time, never committed.\n';
}
for (const section of [`preset.${index}`, PRESET_NAME]) {
  const block =
    `[${section}]\n\n` +
    `keystore/release_password="${storePass}"\n` +
    `keystore/debug_password="${storePass}"\n`;
  const sectionRe = new RegExp(`^\\[${escapeRe(section)}\\]\\n(?:(?!\\[).*\\n?)*`, 'm');
  existing = sectionRe.test(existing) ? existing.replace(sectionRe, () => block) : `${existing}\n${block}`;
}
fs.writeFileSync(credPath, existing, 'utf8');

console.log(
  `prepare_preset: preset ${index} "${PRESET_NAME}" -> versionCode ${versionCode} ` +
    `(${versionName}), alias ${alias}, keystore ${path.basename(keystore)}`,
);
console.log(`prepare_preset: credentials written to ${path.relative(ROOT, credPath)}`);
void keyPass;
