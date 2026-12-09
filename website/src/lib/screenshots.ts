import dimensions from '../data/image-dimensions.json';
const names = new Set(['bunny-api-keys.png','bunny-keyboard.png','bunny-dictation-toolkit.png']);
export function lightScreenshotUrl(src: string): string | undefined {
  const name = src.slice(src.lastIndexOf('/') + 1);
  return names.has(name) ? src.slice(0, -4) + '-light.png' : undefined;
}
function escape(value: string): string { return value.replace(/&/g,'&amp;').replace(/"/g,'&quot;'); }
export function themedScreenshotMarkup(markup: string, src: string): string {
  const light = lightScreenshotUrl(src);
  if (!light) return markup;
  const darkImage = markup.replace('<img ', '<img data-theme-image="dark" ');
  let lightImage = markup.replace('src="' + escape(src) + '"', 'src="' + escape(light) + '"').replace('<img ', '<img data-theme-image="light" ');
  const darkSources = responsiveScreenshotSources(src);
  const lightSources = responsiveScreenshotSources(light);
  if (darkSources && lightSources) lightImage = lightImage.replace(escape(darkSources), escape(lightSources));
  return '<picture class="themed-screenshot">' + darkImage + lightImage + '</picture>';
}
export function imageDimensions(src: string): { width:number; height:number } | undefined {
  const name = src.split('/').pop()?.split(/[?#]/)[0];
  return name ? dimensions[name as keyof typeof dimensions] : undefined;
}
export function responsiveScreenshotSources(src: string): string | undefined {
  const size = imageDimensions(src);
  const name = src.split('/').pop() ?? '';
  if (!size || !/^bunny-(api-keys|keyboard|dictation-toolkit)(-light)?[.]png$/.test(name)) return undefined;
  return [480,640,832,1040,1300,1560,1820,size.width].filter((width,index,values)=>width<=size.width&&values.indexOf(width)===index).map(width=>src.slice(0,-4)+'-'+width+'.webp '+width+'w').join(', ');
}