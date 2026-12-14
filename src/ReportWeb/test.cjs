const fs=require('fs'),{chromium}=require('playwright-core'),{pathToFileURL}=require('url')
;(async()=>{
 const b=await chromium.launch({channel:'msedge',headless:true})
 try{
 const page=await b.newPage({locale:'fa-IR'}),errors=[]
 page.on('pageerror',e=>errors.push(String(e)))
 page.on('request',req=>{if(/^https?:/.test(req.url()))errors.push(req.url())})
 const row=['شماره','طرف حساب','مبلغ']
 const sample=[[['مجموعهٔ آزمایشی','ماه جاری','ریال','1405/09/23','180000','120000','62000','82000','38000','118000','450','36']],[row,['001','<b>نمونه</b>','9007199254740993']],[row],[row],[row],[['2','اطلاعات آزمایشی']]]
 const report=fs.readFileSync('Report.html','utf8').replace('__MZN_SNAPSHOT__',Buffer.from(JSON.stringify(sample)).toString('base64'))
 fs.writeFileSync('check.html',report)
 await page.goto(pathToFileURL(require('path').resolve('check.html')).href)
 await page.waitForSelector('tbody td',{timeout:8000})
 await page.waitForSelector('.signal svg',{timeout:6000})
 for(const width of [1366,1092,390]){
  await page.setViewportSize({width,height:768})
  await page.evaluate(()=>document.fonts.ready)
  if(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth))throw Error('overflow '+width)
 }
 if(await page.locator('tbody b').count()||!(await page.locator('tbody').innerText()).includes('۹٬۰۰۷٬۱۹۹٬۲۵۴٬۷۴۰٬۹۹۳'))throw Error('data encoding')
 await page.locator('input').fill('ناشناخته')
 if(await page.locator('tbody tr').count())throw Error('filter')
 await page.locator('.rail button').nth(1).click()
 await page.getByText('تم تیره').click()
 await page.locator('header button').first().click()
 if(errors.length)throw Error(errors.join(';'))
 }finally{await b.close()}
})().catch(e=>{console.error(e);process.exit(1)})
