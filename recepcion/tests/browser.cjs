const {chromium}=require('playwright-core');
(async()=>{
const browser=await chromium.launch({executablePath:process.env.CHROME||'/usr/bin/google-chrome',headless:true});
try{
 const p=await browser.newPage({viewport:{width:1280,height:820}});
 p.on('pageerror',e=>{console.error(e);process.exitCode=1;});
 p.on('dialog',d=>d.accept());
 p.setDefaultTimeout(5000);
 await p.goto(process.env.BASE);
 const click=async s=>p.locator(s).first().click();
 const wait=async s=>p.locator(s).first().waitFor();
 await p.fill('[name=username]','admin');await p.fill('[name=password]',process.env.DEMO);
 await click('#signin button');
 await click('[data-act=walk][data-id="5"]');
 await p.fill('[name=g0_name]','Prueba Navegador');await p.fill('[name=g0_doc]','CC123');
 await p.fill('[name=total]','125000');await click('[data-act=add]');
 await p.fill('[name=g1_name]','Acompañante Ficticio');await p.fill('[name=g1_doc]','9999');
 await p.check('[name=g1_foreign]');await wait('[name=g1_birth]');
 await click('#saveBtn');await wait('text=Prueba Navegador');
 if(process.env.SHOTS){await p.screenshot({path:process.env.SHOTS+"/desk.png"});await click("[data-act=edit][data-id=\"5\"]");await wait("#stay");await p.screenshot({path:process.env.SHOTS+"/editor.png"});await click("[data-act=close]");}
 for(const [name,selector] of [['reservas','.cal'],['huespedes','#results'],['reportes','[data-act=report]'],['informes','.metrics'],['importar','#upload'],['equipo','[data-act=backup]'],['hoy','.rooms']]){
   await click('a[href="#'+name+'"]');await wait(selector);
   await p.setViewportSize({width:375,height:810});
   if(await p.evaluate(()=>document.documentElement.scrollWidth>innerWidth))throw Error('Overflow '+name);
   await p.setViewportSize({width:1280,height:820});
 }
 await click('[data-act=bye]');await wait('[data-act=clean]');
 await click('#exit');await wait('#signin');
 console.log('OK Chrome desktop, narrow screen, check-in, navigation, departure, sign-out');
}finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
