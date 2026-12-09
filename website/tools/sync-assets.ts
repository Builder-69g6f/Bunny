import { cpSync, existsSync, mkdirSync, readdirSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { resolve } from 'node:path';
import sharp from 'sharp';

const root = fileURLToPath(new URL('../', import.meta.url));
const repository = resolve(root, '..');
const logo = resolve(repository, 'src/Bunny.App/Assets/bunny-logo.png');
const images = resolve(repository, 'docs/images');
if (!existsSync(logo) || !existsSync(images)) throw new Error('Build the website from the Bunny repository so the shared mascot and documentation images are available.');
mkdirSync(resolve(root, 'public'), { recursive: true });
cpSync(logo, resolve(root, 'public/bunny-logo.png'));
const screenshotNames = ['bunny-api-keys', 'bunny-keyboard', 'bunny-dictation-toolkit'];
const screenshotDirectory = resolve(root, 'public/images');
mkdirSync(screenshotDirectory, { recursive: true });
const screenshots: string[] = [];
for (const name of screenshotNames) {
  for (const light of [false, true]) {
    const filename = name + (light ? '-light' : '') + '.png';
    const source = light ? resolve(root, 'assets/screenshots', filename) : resolve(images, filename);
    const destination = resolve(screenshotDirectory, filename);
    cpSync(source, destination);
    screenshots.push(destination);
  }
}

// Web-sized delivery assets preserve the original mascot and alpha channel.
for (const width of [48,96,192]) await sharp(logo).resize(width,width,{fit:'inside',withoutEnlargement:true}).webp({quality:92,alphaQuality:100,effort:6}).toFile(resolve(root,'public/bunny-logo-'+width+'.webp'));
await sharp(logo).resize(32, 32, { fit: 'inside', withoutEnlargement: true }).png({ compressionLevel: 9 }).toFile(resolve(root, 'public/favicon.png'));

const licenseDirectory = resolve(root, 'public/licenses');
mkdirSync(licenseDirectory, { recursive: true });
cpSync(resolve(root, 'node_modules/@fontsource-variable/inter-tight/LICENSE'), resolve(licenseDirectory, 'inter-tight.txt'));
console.log('Synced Bunny assets, optimized logo/favicon copies, and the font license.');

// Responsive, lossless screenshot copies keep text clear and originals untouched.
for (const original of screenshots) {
  const name = original.split(/[\\/]/).pop()!;
  const metadata=await sharp(original).metadata();
  if(!metadata.width) throw new Error('Missing screenshot width: '+name);
  const widths=[480,640,832,1040,1300,1560,1820,metadata.width].filter((width,index,all)=>width<=metadata.width!&&all.indexOf(width)===index);
  for (const width of widths) {
    // Preserve WPF's text rasterization at common Windows scales instead of resampling it.
    const native = resolve(root, 'assets/screenshots', name.slice(0, -4) + '-' + width + '.png');
    if (width >= 1040 && width !== metadata.width && !existsSync(native)) throw new Error('Missing native-density screenshot: ' + native);
    const source = existsSync(native) ? native : original;
    await sharp(source).resize({width,withoutEnlargement:true}).webp({lossless:true,effort:6}).toFile(resolve(screenshotDirectory,name.slice(0,-4)+'-'+width+'.webp'));
  }
}

// Record real intrinsic sizes so Markdown images reserve space before decoding.
const imageFiles = [
  ...readdirSync(resolve(root, 'public')).filter(name => /[.](png|webp)$/i.test(name)).map(name => resolve(root, 'public', name)),
  ...readdirSync(resolve(root, 'public/images')).filter(name => /[.](png|webp|jpe?g|avif|gif)$/i.test(name)).map(name => resolve(root, 'public/images', name)),
];
const dimensions: Record<string, { width: number; height: number }> = {};
for (const path of imageFiles.sort()) {
  const metadata = await sharp(path).metadata();
  if (!metadata.width || !metadata.height) throw new Error('Missing intrinsic image dimensions: ' + path);
  dimensions[path.split(/[\\/]/).pop()!] = { width: metadata.width, height: metadata.height };
}
writeFileSync(resolve(root, 'src/data/image-dimensions.json'), JSON.stringify(dimensions, null, 2) + '\n');
