const fs=require('fs'), sharp=require('sharp'), esbuild=require('esbuild')
async function build(){
 const root='../MazandashtInvoiceStudio/Assets/'
 const logo=await sharp(root+'Logo_MazanDasht.png').resize({width:192}).webp({quality:90}).toBuffer()
 const fonts=fs.readdirSync(root+'Fonts')
 const ttf=fonts.find(x=>/regular.*ttf$/i.test(x))||fonts.find(x=>/ttf$/i.test(x))
 const font=fs.readFileSync(root+'Fonts/'+ttf).toString('base64')
 const js=esbuild.buildSync({entryPoints:['app.jsx'],bundle:true,minify:true,write:false,target:'chrome100',legalComments:'inline',define:{'process.env.NODE_ENV':'"production"'}}).outputFiles[0].text
 const licenses=['react','react-dom','scheduler','lottie-web','gsap'].map(pkg=>{
   const dir='node_modules/'+pkg+'/'
   const name=fs.readdirSync(dir).find(f=>/^licen[cs]e/i.test(f))
   return pkg+'\n'+(name?fs.readFileSync(dir+name,'utf8'):'https://gsap.com/standard-license/')
 }).join('\n')+fs.readFileSync(root+'Fonts/OFL.txt','utf8')
 const html='<!doctype html><html dir="rtl" lang="fa"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta http-equiv="Content-Security-Policy" content="default-src \'none\'; img-src data:; font-src data:; style-src \'unsafe-inline\'; script-src \'unsafe-inline\'; base-uri \'none\'; form-action \'none\'"><title>گزارش عملیات | مازندشت</title><style>@font-face{font-family:Vazir;src:url(data:font/ttf;base64,'+font+')}'+fs.readFileSync('theme.css','utf8')+'</style><body><div id="root"></div><script>window.logo="data:image/webp;base64,'+logo.toString('base64')+'";window.snapshot="__MZN_SNAPSHOT__";</script><script>'+js.replace(/<\/script/gi,'<\\/script')+'</script><pre hidden>'+licenses.replaceAll('&','&amp;').replaceAll('<','&lt;')+'</pre></body></html>'
 fs.writeFileSync('Report.html',html)
}
build().catch(e=>{console.error(e);process.exit(1)})
