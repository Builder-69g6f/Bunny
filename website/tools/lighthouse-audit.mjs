import lighthouse from 'lighthouse';
import desktopConfig from 'lighthouse/core/config/desktop-config.js';
import { launch } from 'chrome-launcher';
import { mkdir, writeFile } from 'node:fs/promises';
const stage=process.argv[2]??'final';
const origin=process.env.AUDIT_ORIGIN??'http://127.0.0.1:4323';
const base=(process.env.WEBSITE_BASE_PATH??'/Bunny').replace(/\/$/,'');
const routes=stage==='baseline'?[['home','/'],['gemini-guide','/docs/google-gemini/']]:[['home','/'],['docs','/docs/'],['gemini-guide','/docs/google-gemini/'],['download','/docs/download/']];
const folder='audit-reports/'+stage;await mkdir(folder,{recursive:true});
const chrome=await launch({chromePath:process.env.AUDIT_BROWSER_PATH,chromeFlags:['--headless=new','--no-sandbox','--disable-dev-shm-usage']});
const summary=[];
try{
 for(const [name,path] of routes)for(const mode of ['mobile','desktop']){
  const result=await lighthouse(origin+base+path,{port:chrome.port,logLevel:'error',output:['html','json']},mode==='desktop'?desktopConfig:undefined);
  if(!result)throw new Error('Lighthouse returned no result');
  const {lhr,report}=result;
  await writeFile(folder+'/'+name+'-'+mode+'.html',report[0]);
  await writeFile(folder+'/'+name+'-'+mode+'.json',report[1]);
  const scores=Object.fromEntries(Object.entries(lhr.categories).map(([key,value])=>[key,Math.round((value.score??0)*100)]));
  const findings=Object.values(lhr.audits).filter(a=>a.score!==null&&a.score<1&&!['notApplicable','manual','informative'].includes(a.scoreDisplayMode)).map(a=>({id:a.id,title:a.title,score:a.score,displayValue:a.displayValue,details:a.details}));
  const metrics=Object.fromEntries(['first-contentful-paint','largest-contentful-paint','total-blocking-time','cumulative-layout-shift','speed-index'].map(key=>[key,lhr.audits[key]?.numericValue]));
  summary.push({name,mode,url:lhr.finalDisplayedUrl,scores,metrics,warnings:lhr.runWarnings,error:lhr.runtimeError,findings});
  await writeFile(folder+'/summary.json',JSON.stringify(summary,null,2));
  console.log(summary.length+'/'+routes.length*2+' '+name+' '+mode+' '+JSON.stringify(scores)+' CLS='+metrics['cumulative-layout-shift']);
 }
}finally{await Promise.resolve(chrome.kill());}