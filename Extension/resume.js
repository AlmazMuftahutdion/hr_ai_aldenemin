function scanResume(){
  const sections=[['Желаемая должность','[data-qa="resume-block-title-position"]'],['Опыт работы','[data-qa="resume-block-experience"]'],['Ключевые навыки','[data-qa="resume-block-skills"]'],['Образование','[data-qa="resume-block-education"]']];
  const lines=[];
  for(const [label,selector] of sections){const el=document.querySelector(selector);const text=el?.innerText?.trim();if(text)lines.push(label+':\n'+text);}
  if(lines.length<2)return null;
  const path=location.origin+location.pathname.replace(/\/$/,'');
  return {name:'Резюме HH · '+location.pathname.split('/').filter(Boolean).pop().slice(-8),source:path,text:lines.join('\n\n').slice(0,60000),vacancyId:null};
}
