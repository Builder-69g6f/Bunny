import { writeFile } from 'node:fs/promises';
const repository = 'Builder-69g6f/Bunny';
const response = await fetch('https://api.github.com/repos/' + repository + '/releases/latest', { headers: { Accept: 'application/vnd.github+json', 'User-Agent': 'Bunny-website-build' } });
if (!response.ok) throw new Error('GitHub release lookup failed: ' + response.status + '. Existing download metadata was left unchanged.');
const release = await response.json() as { tag_name: string; html_url: string; assets: { name: string; browser_download_url: string }[] };
const installer = release.assets.find(a => /^Bunny-Setup-\d+\.\d+\.\d+-win-x64\.exe$/.test(a.name));
if (!installer) throw new Error('No Windows x64 installer found. Existing metadata was left unchanged.');
const prefix = 'https://github.com/' + repository + '/releases/download/';
if (!installer.browser_download_url.startsWith(prefix)) throw new Error('Unexpected installer URL.');
const checksum = release.assets.find(a => a.name === installer.name + '.sha256');
let sha256 = '';
if (checksum) {
  if (!checksum.browser_download_url.startsWith(prefix)) throw new Error('Unexpected checksum URL.');
  const check = await fetch(checksum.browser_download_url);
  if (!check.ok) throw new Error('Could not read release checksum. Existing metadata was left unchanged.');
  const match = (await check.text()).match(/\b[a-fA-F0-9]{64}\b/);
  if (!match) throw new Error('Invalid release checksum.');
  sha256 = match[0].toUpperCase();
}
const data = { version: release.tag_name.replace(/^v/, ''), tag: release.tag_name, installerUrl: installer.browser_download_url, checksumUrl: checksum?.browser_download_url ?? '', releaseUrl: release.html_url, sha256 };
await writeFile(new URL('../src/data/release.json', import.meta.url), JSON.stringify(data, null, 2) + '\n');
console.log('Download metadata updated to ' + data.version + '.');
