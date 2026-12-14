const {chromium}=require('playwright-core')
;(async()=>{
 const b=await chromium.launch({channel:'msedge',headless:true})
 try{
 const page=await b.newPage({viewport:{width:1366,height:768}})
 page.on('pageerror',console.error)
 await page.goto(require('url').pathToFileURL(process.argv[2]).href)
 await page.waitForSelector('tbody td',{timeout:10000})
 if(await page.locator('.metric').count()!==4)throw Error('Missing metrics')
 for(let i=0;i<4;i++){await page.locator('.rail button').nth(i).click();await page.waitForSelector('thead th')}
 }finally{await b.close()}
})().catch(e=>{console.error(e);process.exit(1)})
