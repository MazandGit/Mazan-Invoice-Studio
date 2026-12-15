const {chromium}=require('playwright-core')
;(async()=>{
 const b=await chromium.launch({channel:'msedge',headless:true})
 try{
 const page=await b.newPage({viewport:{width:1366,height:768}})
 page.on('pageerror',console.error)
 await page.goto(require('url').pathToFileURL(process.argv[2]).href)
 await page.waitForSelector('tbody td',{timeout:10000})
 if(await page.locator('.metric').count()!==4)throw Error('Missing metrics')
 const snapshot=JSON.parse(Buffer.from(await page.evaluate(()=>window.snapshot),'base64').toString('utf8'))
 for(let i=0;i<4;i++){
   await page.locator('.rail button').nth(i).click()
   await page.waitForFunction(i=>document.querySelectorAll('.rail button')[i].getAttribute('aria-pressed')==='true',i)
   const headers=await page.locator('thead th').allTextContents()
   if(JSON.stringify(headers)!==JSON.stringify(snapshot[i+1][0]) ||
      await page.locator('tbody tr').count()!==snapshot[i+1].length-1)
     throw Error('WPF report table mismatch '+i)
 }
 console.log('Verified four report tables against the embedded WPF snapshot')
 }finally{await b.close()}
})().catch(e=>{console.error(e);process.exit(1)})
