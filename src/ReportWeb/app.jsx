import React,{useEffect,useRef,useState} from 'react'
import {createRoot} from 'react-dom/client'
import {gsap} from 'gsap'
import {ScrollTrigger} from 'gsap/ScrollTrigger'
import lottie from 'lottie-web/build/player/lottie_light'
gsap.registerPlugin(ScrollTrigger)
const data=JSON.parse(new TextDecoder().decode(Uint8Array.from(atob(window.snapshot),x=>x.charCodeAt(0))))
const [brand,period,unit,stamp,...amounts]=data[0][0]
const labels=['خرید','فروش','پرداخت','دریافت','مطالبات','بدهی','وزن خالص خرید','سبد خرید']
const captions=['اسناد اخیر','پیش‌نویس‌ها','در انتظار وصول یا پرداخت','محصولات']
const fa=s=>String(s).replace(/[0-9]/g,x=>'۰۱۲۳۴۵۶۷۸۹'[+x])
function amount(s){const [whole,fraction]=String(s).split('.');return fa(whole.replace(/\B(?=(\d{3})+(?!\d))/g,'٬')+(fraction?'٫'+fraction:''))}
const norm=s=>fa(s).replace(/ي/g,'ی').replace(/ك/g,'ک').toLowerCase()
function Signal({motion}){
 const ref=useRef()
 useEffect(()=>{
  if(!motion)return
  const a=lottie.loadAnimation({container:ref.current,renderer:'svg',loop:false,autoplay:true,animationData:{
    v:'5.7.4',fr:30,ip:0,op:45,w:72,h:44,assets:[],layers:[9,17,28,21,34].map((h,i)=>({
    ty:4,ind:i+1,nm:'bar',ip:0,op:45,st:0,sr:1,ks:{o:{k:100},r:{k:0},p:{k:[9+i*13,41,0]},a:{k:[0,0,0]},s:{a:1,k:[{t:i*3,s:[100,10,100],e:[100,100,100],i:{x:[.2],y:[1]},o:{x:[.2],y:[.3]}},{t:22+i*3,s:[100,100,100]}]}},
    shapes:[{ty:'rc',p:{k:[0,-h/2]},s:{k:[8,h]},r:{k:4},d:1},{ty:'fl',c:{k:[.45,.94,.79,1]},o:{k:100},r:1}]
    }))}})
  return ()=>a.destroy()
 },[motion])
 return <span aria-hidden="true" ref={ref} className="signal"/>
}
function Report(){
 const [tab,setTab]=useState(0),[query,setQuery]=useState(''),[page,setPage]=useState(0)
 const [dark,setDark]=useState(false),[motion,setMotion]=useState(!matchMedia('(prefers-reduced-motion: reduce)').matches&&data[5][0][0]!=='0')
 const [headers,...rows]=data[tab+1]
 const matches=rows.filter(row=>norm(row.join(' ')).includes(norm(query.trim())))
 useEffect(()=>{
   if(!motion)return
   const ctx=gsap.context(()=>{
    gsap.from('.metric',{y:15,opacity:0,duration:.46,stagger:.05,ease:'power2.out'})
    gsap.from('.bar',{scaleX:0,transformOrigin:'right',duration:.8,stagger:.09,scrollTrigger:{trigger:'.plot',start:'top 95%',once:true}})
    gsap.from('.ledger',{y:20,opacity:0,duration:.45,scrollTrigger:{trigger:'.ledger',start:'top 98%',once:true}})
   })
   return ()=>ctx.revert()
 },[motion])
 function change(i){setTab(i);setQuery('');setPage(0)}
 return <main className={dark?'night':''} style={{'--duration':motion?'180ms':'0ms'}}>
 <div className="shell">
 <header><img src={window.logo} alt=""/><div><b>{brand}</b><small>گزارش ذخیره‌شده · {fa(stamp)}</small></div>
 <nav><button onClick={()=>setMotion(!motion)} aria-pressed={motion}>حرکت {motion?'روشن':'خاموش'}</button><button onClick={()=>setDark(!dark)}>{dark?'تم روشن':'تم تیره'}</button><button className="cta" onClick={()=>print()}>چاپ گزارش</button></nav></header>
 <article><div><Signal motion={motion}/><h1>گزارش عملیات</h1><p>{period} · مبالغ به {unit}</p></div>
 <div className="plot">{amounts.slice(0,4).map((v,i)=><div className="series" key={i}><span>{labels[i]}</span><div className="track"><div className="bar" style={{width:Math.abs(Number(v))/Math.max(1,...amounts.slice(0,4).map(x=>Math.abs(Number(x))))*100+'%'}}/></div><bdi>{amount(v)}</bdi></div>)}</div></article>
 <section className="metrics">{amounts.slice(4).map((v,i)=><div className="metric" key={i}><small>{labels[i+4]}</small><strong>{amount(v)}</strong><small>{i<2?unit:i===2?'کیلوگرم':'عدد'}</small></div>)}</section>
 <section className="ledger"><div className="rail">{captions.map((label,i)=><button key={i} aria-pressed={i===tab} onClick={()=>change(i)}>{label} <em>{fa(data[i+1].length-1)}</em></button>)}</div>
 <div className="tools"><input type="search" aria-label="جست‌وجو" placeholder="جست‌وجو در جدول…" value={query} onChange={e=>{setQuery(e.target.value);setPage(0)}}/><small>{fa(matches.length)} ردیف</small></div>
 <div className="table"><table><thead><tr>{headers.map(x=><th key={x}>{x}</th>)}</tr></thead><tbody>{matches.map((row,i)=><tr className={Math.floor(i/20)===page?'shown':'hidden'} key={i}>{row.map((v,j)=><td key={j}>{/^(مبلغ|مانده|تعداد سبد|باسکول|خالص)/.test(headers[j])?amount(v):v}</td>)}</tr>)}</tbody></table>
 {!matches.length&&<p>ردیفی برای نمایش وجود ندارد.</p>}</div>
 {matches.length>20&&<nav><button disabled={!page} onClick={()=>setPage(page-1)}>قبلی</button>{fa(page+1)} / {fa(Math.ceil(matches.length/20))}<button disabled={20*(page+1)>=matches.length} onClick={()=>setPage(page+1)}>بعدی</button></nav>}
 </section><footer>{data[5][0][1]}<br/>این فایل حاوی اطلاعات مالی است. فقط جدول انتخاب‌شده و نتایج جست‌وجوی آن چاپ می‌شوند.</footer>
 </div></main>
}
createRoot(document.getElementById('root')).render(<Report/>)
