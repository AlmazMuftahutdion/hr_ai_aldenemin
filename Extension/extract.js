// Self-contained function injected only into the active tab after a click.
function scanVacancy() {
  const clean = v => typeof v === 'string' ? v.replace(/\u00a0/g,' ').replace(/\r/g,'').split('\n').map(l=>l.trim()).filter(Boolean).join('\n') : '';
  const visible = el => el && el.getClientRects().length && getComputedStyle(el).visibility !== 'hidden';
  const get = (...sels) => {for(const sel of sels){for(const el of document.querySelectorAll(sel)){if(visible(el)){const t=clean(el.innerText);if(t)return t;}}}return '';};
  const host=location.hostname.toLowerCase();
  const hh=host==='hh.ru'||host.endsWith('.hh.ru');
  const doska=host==='doska.fi'||host.endsWith('.doska.fi');
  const asText = value => {
    if(typeof value!=='string')return '';
    const doc=new DOMParser().parseFromString(value,'text/html');
    doc.querySelectorAll('script,style,template,noscript').forEach(e=>e.remove());
    doc.querySelectorAll('br').forEach(e=>e.replaceWith('\n'));
    doc.querySelectorAll('p,div,li,h1,h2,h3,h4').forEach(e=>e.append('\n'));
    return clean(doc.body.textContent);
  };
  const jobs=[];
  function visit(v, depth=0){if(!v||typeof v!=='object'||depth>20)return;if(Array.isArray(v)){v.forEach(x=>visit(x,depth+1));return;}if([v['@type']].flat().some(t=>typeof t==='string'&&/(^|[/#])JobPosting$/.test(t)))jobs.push(v);for(const x of Object.values(v))if(x&&typeof x==='object')visit(x,depth+1);}
  for(const node of document.querySelectorAll('script[type="application/ld+json"]')){try{visit(JSON.parse(node.textContent));}catch{}}
  const heading=get('[data-qa="vacancy-title"]','main h1','article h1','h1');
  const matches=jobs.filter(j=>clean(j.title).toLowerCase()===heading.toLowerCase()&&heading);
  const job=jobs.length===1?jobs[0]:matches.length===1?matches[0]:{};
  const selected=clean(window.getSelection()?.toString());
  function content(el){
    if(!visible(el))return '';
    // Exclude navigation and interaction without modifying the original page.
    const parts=[];
    function walk(node){if(node.nodeType===3){parts.push(node.nodeValue);return;}if(node.nodeType!==1||!visible(node)||node.matches('nav,header,footer,aside,form,button,script,style,noscript,template,iframe,[hidden],[aria-hidden="true"],[role="navigation"],[role="banner"],[role="contentinfo"]'))return;const block=/^(P|DIV|LI|H[1-6]|BR|TR|SECTION|ARTICLE|MAIN|TABLE|UL|OL|DD|DT|BLOCKQUOTE)$/.test(node.tagName);if(block)parts.push('\n');for(const child of node.childNodes)walk(child);if(block)parts.push('\n');}
    walk(el);return clean(parts.join(''));
  }
  let description='', method='';
  if(selected){description=selected;method='Выделенный текст';}
  else if(hh&&(description=get('[data-qa="vacancy-description"]'))){method='HH.ru';}
  else if(job.description&&(description=asText(job.description))){method='JSON-LD JobPosting';}
  else {
    const selectors=['[itemprop="description"]','[data-testid="job-description"]','#job-description','#jobDescriptionText','.job-description','.vacancy-description'];
    if(doska)selectors.push('.post-description','.post-text','.post-content','.post-body','.post_description','.post_text','#post-description','#post-text','#post-content','#post_body');
    for(const sel of selectors){const el=document.querySelector(sel);const t=content(el);if(t.length>=25){description=t;method=doska?'Doska.fi · эвристика':'Блок описания';break;}}
    if(!description){
      const blocks=[...document.querySelectorAll('main,article,[role="main"],#content,.content')].map(e=>({e,t:content(e)})).filter(x=>x.t.length>=25);
      // Prefer the block enclosing the main heading, with the most substantial text.
      const h=document.querySelector('h1');const near=blocks.filter(x=>h&&x.e.contains(h));
      const candidates=near.length?near:blocks;
      candidates.sort((a,b)=>b.t.length-a.t.length);
      description=candidates[0]?.t||content(document.body);method='Общий текст страницы · проверьте';
    }
  }
  const metaTitle=document.querySelector('meta[property="og:title"]')?.content;
  const title=(hh?get('[data-qa="vacancy-title"]'):'')||clean(job.title)||heading||clean(metaTitle)||clean(document.title);
  const scalar = v=>typeof v==='string'||typeof v==='number'?String(v):'';
  function salaryText(s){if(typeof s==='string')return clean(s);if(!s||typeof s!=='object')return '';const v=s.value??s;const min=scalar(v.minValue),max=scalar(v.maxValue),value=scalar(v.value)||scalar(v);const amount=value||(min&&max?`${min}–${max}`:min?`от ${min}`:max?`до ${max}`:'');return amount?[amount,scalar(s.currency),scalar(v.unitText)].filter(Boolean).join(' '):'';}
  const places=[job.jobLocation||[]].flat().map(x=>{const a=x?.address||{};return typeof a==='string'?a:[a.addressLocality,a.addressRegion,a.addressCountry].map(scalar).filter(Boolean).join(', ');}).filter(Boolean);
  const skills=[...new Set([...(hh?[...document.querySelectorAll('[data-qa="skills-element"], [data-qa="vacancy-skill"], [data-qa="bloko-tag__text"]')].filter(visible).map(e=>clean(e.innerText)):[]),...[job.skills||[]].flat().filter(x=>typeof x==='string').map(clean)].filter(Boolean))].slice(0,100).map(s=>s.slice(0,500));
  const source=new URL(location.href);source.hash='';source.username='';source.password='';
  for(const key of [...source.searchParams.keys()])if(/^(utm_.*|hhtm.*|searchRid|gclid|fbclid|token|access_token|auth|session|sessionid|api_key|key|password|signature)$/i.test(key))source.searchParams.delete(key);
  if(hh||doska){source.search='';source.pathname=source.pathname.replace(/\/$/,'');}
  return {method, multipleJobs:jobs.length>1&&!Object.keys(job).length, truncated:description.length>60000,
    data:{title:title.slice(0,300),company:(get('[data-qa="vacancy-company-name"]','[data-qa="vacancy-company"]','[itemprop="hiringOrganization"]')||clean(job.hiringOrganization?.name)).slice(0,300),salary:(get('[data-qa="vacancy-salary"]','[data-qa="vacancy-salary-compensation-type-net"]','[data-qa="vacancy-salary-compensation-type-gross"]','[itemprop="baseSalary"]')||salaryText(job.baseSalary)).slice(0,300),experience:(get('[data-qa="vacancy-experience"]','[data-qa="vacancy-view-experience"]')||clean(job.experienceRequirements)|| (job.experienceRequirements?.monthsOfExperience!=null?`${job.experienceRequirements.monthsOfExperience} мес.`:'')).slice(0,300),location:(get('[data-qa="vacancy-view-location"]','[data-qa="vacancy-view-raw-address"]')||places.join('; ')).slice(0,300),url:source.href,description:description.slice(0,60000),skills}};
}
