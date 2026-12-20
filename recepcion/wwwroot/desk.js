'use strict';
const $=q=>document.querySelector(q), screenView=$('#screen'), modal=$('#panel'), editor=$('#editor');
let db,admin=false,account='',page,week,from,to,query='',inbox=[],focusDay,flashTimer;
const esc=x=>String(x??'').replace(/[&<>"']/g,k=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[k]));
const money=x=>x==null?'Sin precio':'$ '+Number(x).toLocaleString('es-CO');
const date=x=>x?new Date(x+'T12:00:00Z').toLocaleDateString('es-CO',{day:'numeric',month:'short',timeZone:'UTC'}):'—';
const shift=(x,n)=>new Date(Date.parse(x)+86400000*n).toISOString().slice(0,10);
const nights=(a,b)=>Math.round((Date.parse(b)-Date.parse(a))/86400000);
const room=x=>String(x).padStart(2,'0');
const end=s=>s.departure?s.departure.slice(0,10):s.end;
const paid=id=>db.payments.filter(x=>x.stayId===id).reduce((a,p)=>a+p.amount,0);
const states={reserved:'Reservada',active:'En el hotel',history:'Histórica',closed:'Finalizada',cancelled:'Cancelada'};
const channels=['Presencial','WhatsApp','Booking.com','Airbnb','Teléfono','Sitio web','Convenio empresa','Oficina de turismo','Instagram','Google','Otro'];
const sources=['Recomendación','Google','Ya había venido','Booking.com','Airbnb','Al pasar','Instagram','Oficina de turismo','Convenio empresa','Otro'];
const btn=(text,act,id='',cls='')=>`<button type="button" class="${cls}" data-act="${act}" data-id="${esc(id)}">${esc(text)}</button>`;
const field=(label,key,v='',type='text',extra='')=>`<label>${label}<input type="${type}" name="${key}" value="${esc(v)}" ${extra}></label>`;
const select=(label,key,v,list,empty='')=>`<label>${label}<select name="${key}">${empty?`<option value="">${empty}</option>`:''}${[...new Set([...list,...(v?[v]:[])])].map(x=>`<option ${x===v?'selected':''}>${esc(x)}</option>`).join('')}</select></label>`;
function flash(text,bad=false){
 const el=$('#flash');el.textContent=text;el.className=bad?'error':'';el.hidden=false;clearTimeout(flashTimer);flashTimer=setTimeout(()=>el.hidden=true,6800);
}
function error(e){
 if(modal.open){let msg=$('#error');msg.textContent=e.message;msg.hidden=false;msg.scrollIntoView({block:'center'});}
 else flash(e.message,true);
}
async function api(path,data){
 const opts={headers:{'X-Casa-Lili':'1'}};
 if(data!==undefined){opts.method='POST';if(data instanceof FormData)opts.body=data;else{opts.headers['Content-Type']='application/json';opts.body=JSON.stringify(data);}}
 let res;try{res=await fetch(path,opts);}catch{throw Error('Sin conexión al equipo de recepción. Comprueba el registro antes de volver a guardar.');}
 if(res.status===401){login();throw Error(path==='/login'?'Usuario o contraseña incorrectos.':'Inicia sesión para continuar.');}
 if(res.status===429)throw Error('Espera un minuto antes de volver a entrar.');
 const obj=await res.json().catch(()=>null);
 if(!res.ok)throw Error(obj?.error||'No se pudo completar la operación.');
 return obj;
}
function login(){
 modal.close();editor.innerHTML='';db=null;inbox=[];$('#nav').innerHTML='';$('#exit').hidden=true;
 screenView.innerHTML=`<form class="box sign" id="signin"><div class="mini">RECEPCIÓN</div><h1>Bienvenido a Casa Lili</h1>${field('Usuario','username','','text','autocomplete="username" required')}${field('Contraseña','password','','password','autocomplete="current-password" required')}<button class="main">Entrar</button></form>`;
}
async function refresh(){
 const r=await api('/api/desk');db=r.data;admin=r.admin;account=r.user;
 week??=db.today;from??=db.today.slice(0,8)+'01';to??=db.today;
 page=location.hash.slice(1)||'hoy';
 const tabs={hoy:'Hoy',reservas:'Reservas',huespedes:'Huéspedes',reportes:'Reportes'};
 if(admin)Object.assign(tabs,{informes:'Negocio',importar:'Importar'+(db.pending?' ('+db.pending+')':''),equipo:'Sistema'});
 if(!Object.hasOwn(tabs,page))page='hoy';
 $('#nav').innerHTML=Object.entries(tabs).map(([k,v])=>`<a href="#${k}" class="${page===k?'current':''}">${v}</a>`).join('');
 $('#exit').hidden=false;$('#exit').textContent='Salir · '+account;
 await ({hoy:today,reservas:calendar,huespedes:historyList,reportes:tasks,informes:reports,importar:imports,equipo:system})[page]();
}
function topbar(title,actions=''){return `<div class="bar"><h1>${esc(title)}</h1><div class="row">${actions}</div></div>`;}
function line(s,actions,info){
 return `<div class="item"><span class="room">${room(s.room)}</span><div class="copy"><b>${esc(s.names[0])}${s.names.length>1?' +'+(s.names.length-1):''}</b><div class="hint">${esc(info??(date(s.start)+' – '+date(end(s))+' · '+s.channel))}</div></div>${actions}</div>`;
}
const list=(arr,fn,empty)=>arr.map(fn).join('')||`<p class="hint">${esc(empty)}</p>`;
function available(r,d){return db.stays.find(s=>s.status!=='cancelled'&&s.room===r&&s.start<=d&&end(s)>d);}
function today(){
 const arrivals=db.stays.filter(s=>s.status==='reserved'&&s.start<=db.today&&s.end>db.today);
 const occupied=db.stays.filter(s=>s.status==='active');
 const due=occupied.filter(s=>s.end<=db.today);
 const later=occupied.filter(s=>s.end>db.today);
 const missed=db.stays.filter(s=>s.status==='reserved'&&s.end<=db.today);
 const late=missed.length?`<h2>Reservas por aclarar</h2>${missed.map(s=>line(s,btn('Revisar','edit',s.id))).join('')}`:'';
 const count=pending().length;
 screenView.innerHTML=topbar('Hoy, '+new Date(db.today+'T12:00Z').toLocaleDateString('es-CO',{day:'numeric',month:'long',timeZone:'UTC'}),btn('Nueva reserva','new')+btn('Llegó sin reserva','walk','','main'))+
 `<div class="split"><div><h2>Llegadas de hoy</h2>${list(arrivals,s=>line(s,btn('Ver','edit',s.id)+btn('Registrar llegada','arrive',s.id,'main')),'No quedan llegadas previstas.')}
 <h2>Salidas previstas</h2>${list(due,s=>line(s,btn('Extender','edit',s.id)+btn('Ya salió','bye',s.id),'Saldo '+money(s.total-paid(s.id))+' · '+date(s.end)),'No hay salidas pendientes.')}
 <h2>En el hotel</h2>${list(later,s=>line(s,btn('Ver estadía','edit',s.id)+btn('Ya salió','bye',s.id),'Sale el '+date(s.end)+' · Saldo '+money(s.total-paid(s.id))),'No hay más huéspedes alojados.')}${late}</div>
 <div><h2>Habitaciones</h2><div class="rooms">${db.rooms.map((label,i)=>{
   const r=i+1,s=occupied.find(x=>x.room===r)||available(r,db.today),dirty=db.cleaning.includes(r);
   const cls=dirty||s?.status==='reserved'?'pending':s?'occupied':'';
   const state=dirty?'Confirmar limpieza':s?states[s.status]:[6,8].includes(r)?'Libre · última opción':'Libre';
   return `<button class="${cls}" data-act="${dirty?'clean':s?'edit':'walk'}" data-id="${dirty?r:s?.id||r}"><strong>${room(r)} · ${label}</strong><small>${state}</small></button>`;
 }).join('')}</div>${count?`<div class="alert"><a href="#reportes">Reportes pendientes (${count})</a></div>`:''}${admin&&db.pending?`<div class="soft"><a href="#importar">Revisar importaciones (${db.pending})</a></div>`:''}</div></div>`;
}
function calendar(){
 const days=Array.from({length:7},(_,i)=>shift(week,i));
 screenView.innerHTML=topbar('Reservas',btn('Nueva reserva','new','','main'))+`<div class="pair">${btn('← 7 días','week',-7)}${btn('Hoy','week',0)}${btn('7 días →','week',7)}${field('Desde','week',week,'date')}</div>
 <div class="scroll"><table class="cal"><thead><tr><th>Habitación</th>${days.map(d=>`<th class="${d===db.today?'now':''}">${date(d)}</th>`).join('')}</tr></thead>
 <tbody>${db.rooms.map((name,i)=>`<tr><th>${i+1} · ${name}</th>${days.map(d=>{
 const s=available(i+1,d);return `<td>${s?btn(s.names[0],'edit',s.id,s.status):btn('+','slot',(i+1)+'|'+d,'free')}</td>`;
 }).join('')}</tr>`).join('')}</tbody></table></div><p>Selecciona una noche libre (+) para reservar. La fecha de salida queda libre para la siguiente llegada.</p>
 <h2>Próximas reservas</h2>${list(db.stays.filter(s=>s.status==='reserved'&&s.end>db.today).sort((a,b)=>a.start.localeCompare(b.start)),s=>line(s,btn('Ver','edit',s.id)),'Sin reservas futuras.')}`;
}
function historyList(){
 screenView.innerHTML=topbar('Huéspedes')+field('Busca por nombre, código o habitación','query',query,'search')+'<div class="space"></div><div id="results"></div>';search();
}
function search(){
 const norm=x=>x.normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLowerCase();
 $('#results').innerHTML=list(db.stays.filter(s=>norm([...s.names,s.reference,s.room].join(' ')).includes(norm(query))),s=>line(s,btn(states[s.status],'edit',s.id),s.start+' · '+s.channel+' · '+money(s.total)),'Sin resultados.');
}
function pending(){
 const rows=[];
 for(const s of db.stays.filter(s=>['active','closed'].includes(s.status))){
    const kinds=['TRA'];if(s.foreign){kinds.push('Entrada');if(s.status==='closed')kinds.push('Salida');}
    for(const k of kinds)if(!db.marks.some(x=>x.stayId===s.id&&x.kind===k))rows.push({s,k});
 }
 return rows;
}
function tasks(){
 screenView.innerHTML=topbar('Reportes pendientes',btn('Actualizar','refresh'))+
 `<p>Prepara los datos, envíalos en el portal correspondiente y confirma aquí. El hotel no envía información automáticamente.</p>
 <div class="alert">SIRE · Revisa las entradas y salidas de personas extranjeras el mismo día.</div>
 ${list(pending(),({s,k})=>line(s,btn('Preparar','report',s.id+'|'+k),k==='TRA'?'TRA · Registro de alojamiento':'SIRE · '+k+' · '+(k==='Salida'?s.departure:s.arrival).slice(0,10)),'Al día. No hay registros pendientes.')}
 <h2>Envíos confirmados por recepción</h2>${db.marks.map(m=>`<p>${esc(m.at.slice(0,16))} · Reserva ${m.stayId} · ${esc(m.kind)} · ${esc(m.actor)}</p>`).join('')}`;
}
function openBox(title,content){
 editor.innerHTML=`<div class="bar"><h1 id="title">${esc(title)}</h1>${btn('Cerrar','close')}</div><div id="error" class="error" role="alert" hidden></div>${content}`;
 if(!modal.open)modal.showModal();modal.scrollTop=0;
}
async function report(key){
 const [id,k]=key.split('|'),s=await api('/api/stay/'+id);
 const guests=k==='TRA'?s.guests:s.guests.filter(g=>g.foreign);
 let missing=false;
 const cards=guests.map(g=>{
   const fields={'Nombre':g.name,'Documento':g.docType+' '+g.doc,'Procedencia':g.origin,'Entrada':s.arrival.slice(0,10),'Salida':s.departure.slice(0,10)||s.end};
   Object.assign(fields,k==='TRA'?{'Residencia':g.residence,'Motivo':s.purpose,'Habitación':s.room,'Acomodación':db.rooms[s.room-1],'Acompañantes':s.guests.length-1,'Pagado (grupo)':paid(s.id)}:
    {'Consecutivo':g.registry,'Nacionalidad':g.nationality,'Nacimiento':g.birth,'Género':g.gender,'Profesión':g.occupation,'Destino':g.destination});
   return `<h2>${esc(g.name)}</h2>${Object.entries(fields).map(([name,v])=>{if(v==='')missing=true;return `<div class="item"><div class="copy">${name}<b>${esc(v===''?'Falta completar':v)}</b></div>${v!==''?btn('Copiar','copy',v):''}</div>`;}).join('')}`;
 }).join('');
 openBox(k==='TRA'?'TRA · Datos de apoyo':'SIRE · '+k,cards+`<footer>${btn('Editar datos','edit',id)}${missing?'Faltan datos':btn('Ya lo envié al portal','mark',key,'main')}</footer>`);
}
function reports(){
 const stays=db.stays.filter(s=>s.status!=='cancelled'&&s.start>=from&&s.start<=to);
 const actual=stays.filter(s=>['closed','active'].includes(s.status));
 const collected=db.payments.filter(p=>p.at.slice(0,10)>=from&&p.at.slice(0,10)<=to).reduce((a,p)=>a+p.amount,0);
 const sum=(rows,key)=>rows.reduce((a,s)=>a+(s[key]||0),0);
 const used=db.stays.filter(s=>['closed','active'].includes(s.status)).reduce((n,s)=>n+Math.max(0,nights(s.start>from?s.start:from,[s.status==='active'?db.today:end(s),shift(to,1)].sort()[0])),0);
 const nightsAvailable=Math.max(0,nights(from,[db.today,shift(to,1)].sort()[0]))*db.rooms.length;
 const metrics={'Ocupación':nightsAvailable?(100*used/nightsAvailable).toFixed(1)+' %':'—','Valor reservado':money(sum(stays,'total')),'Estadías iniciadas':actual.length,'Cobros del período':money(collected),'Noches ocupadas':used};
 const group=key=>[...new Set(stays.map(s=>s[key]||'Sin dato'))].map(x=>{
 const items=stays.filter(s=>(s[key]||'Sin dato')===x);
 return `<tr><td>${esc(x)}</td><td>${items.length}</td><td>${money(sum(items,'total'))}</td><td>${money(sum(items,'commission'))}</td></tr>`;
 }).join('');
 screenView.innerHTML=topbar('Negocio',btn('Imprimir','print'))+`<div class="pair">${field('Desde','from',from,'date')}${field('Hasta','to',to,'date')}</div>
 <div class="metrics">${Object.entries(metrics).map(([k,v])=>`<div class="metric"><small>${k}</small><b>${v}</b></div>`).join('')}</div>
 <p class="hint">Reservas por fecha de entrada, sin cancelaciones. Los cobros se cuentan por fecha de pago. Solo se cuentan noches ya transcurridas con llegada confirmada. Las comisiones son las registradas.</p>
 ${[['channel','¿Por dónde reservaron?'],['source','¿Cómo nos conocieron?']].map(([k,t])=>`<h2>${t}</h2><div class="scroll"><table><tr><th>Origen</th><th>Reservas</th><th>Valor</th><th>Comisión</th></tr>${group(k)}</table></div>`).join('')}
 <h2>Descargar todo el historial</h2><div class="row"><a class="button main" href="/api/admin/export/xlsx">Libro Excel</a><a class="button" href="/api/admin/export/stays">Reservas CSV</a><a class="button" href="/api/admin/export/guests">Huéspedes CSV</a><a class="button" href="/api/admin/export/json">Datos JSON</a></div>`;
}
async function imports(){
 inbox=await api('/api/admin/inbox');
 screenView.innerHTML=topbar('Importar reservas',btn('Revisar correo','mail')+btn('Actualizar','refresh'))+
 `<form id="upload" class="box"><div class="pair">${select('Origen','provider','Auto',['Auto','Booking.com','Airbnb','Casa Lili'])}${field('Archivo de reservas o correo','file','','file','required accept=".csv,.xlsx,.xls,.eml"')}<button class="main">Leer archivo</button></div>
 <p class="hint">CSV, Excel o un mensaje EML · Máximo 9 MB. Solo se guardan borradores. <a href="/plantilla.csv" download>Descargar plantilla</a></p></form>
 <h2>Por revisar · ${db.pending}</h2><p>Compara las fechas y el valor con el original. Una cancelación recibida requiere tu confirmación.</p><div class="space"></div>
 ${list(inbox,d=>{
 const s=d.stay;
 return `<div class="item"><div class="copy"><small>${esc(d.origin)} · ${esc(s.platform)} · ${esc(s.reference||'Sin referencia')}</small><b>${esc(s.guests[0].name||s.booker||'Sin nombre')}</b>
 <p>${esc(s.start)} – ${esc(s.end)} · ${money(s.total)} ${esc(s.currency)}</p><small>${esc(d.warning)}</small>
 ${d.match?'<p class="alert">Ya existe la reserva '+d.match+'. Compara los cambios.</p>':''}</div>
 ${btn('Descartar','ignore',d.id)}${btn(d.match?'Comparar':'Revisar','draft',d.id,'main')}</div>`;
 },'No hay importaciones pendientes.')}${db.pending>200?'<p>Mostrando los primeros 200 resultados.</p>':''}`;
}
async function system(){
 const h=await api('/api/admin/health');
 screenView.innerHTML=topbar('Sistema',btn('Actualizar','refresh'))+
 `<div class="item"><div class="copy"><b>Copia cifrada más reciente</b>${esc(h.backup)}</div>${btn('Crear copia','backup')}</div>
 <div class="item"><div class="copy"><b>Correo de reservas · ${h.configured?'Activo':'Sin configurar'}</b>${esc(h.last)}</div>${h.configured?btn('Revisar correo','mail'):''}</div>
 <h2>Actividad reciente</h2>${h.activity.map(c=>`<div class="item"><small>${esc(c.at.slice(0,16))}</small><b>${esc(c.actor)}</b>${esc(c.action)} ${c.stayId?'· Reserva '+c.stayId:''}</div>`).join('')}`;
}
let current,draftId,mode,original;
function guestFields(g,i){
 const k='g'+i+'_',f=(label,name,type,attrs='')=>field(label,k+name,g[name],type,attrs);
 return `<section class="box person"><div class="bar"><b>${i?'Acompañante '+i:'Huésped principal'}</b>${i?btn('Quitar','remove',i):''}</div>
 ${f('Nombre y apellidos','name','text','required maxlength="150"')}
 <div class="fields two">${select('Tipo de documento',k+'docType',g.docType||'CC',['CC','TI','CE','PAS','PPT','RC','OTRO'])}${f('N.º de documento','doc','text',mode==='active'?'required':'')}
 ${f('¿Dónde vive? · Ciudad y país','residence')}${f('¿De dónde viene? · Ciudad y país','origin')}
 ${f('Nacionalidad','nationality')}${f('Teléfono','phone','tel')}</div>
 <label><input type="checkbox" name="${k}foreign" ${g.foreign?'checked':''}> Es extranjero/a · Datos para SIRE</label>
 <div class="fields" data-foreign="${i}" ${g.foreign?'':'hidden'}>${f('Fecha de nacimiento','birth','date')}${f('Género','gender')}${f('Profesión','occupation')}${f('Lugar de destino','destination')}</div>
 <details><summary>Correo y datos adicionales</summary>${f('Correo','email','email')}</details></section>`;
}
function openForm(s,status,draft=0,prior=null){
 current=s;mode=status;draftId=draft;original=prior;
 const locked=['active','closed'].includes(s.status);
 const imported=draft?inbox.find(x=>x.id===draft):null;
 const label=mode==='active'&&s.status!=='active'?'Registrar llegada':draft?'Revisar importación':s.id?'Estadía · '+s.id:'Nueva reserva';
 const rooms=db.rooms.map((n,i)=>`<option value="${i+1}" ${s.room===i+1?'selected':''}>${i+1} · ${n}${[5,7].includes(i)?' (última opción)':''}</option>`).join('');
 const disabled=['history','cancelled'].includes(s.status);
 const incoming=imported?.stay;
 const payments=db.payments.filter(p=>p.stayId===s.id);
 openBox(label,`<form id="stay">
 ${imported?`<div class="alert">${esc(imported.warning)}<p>Importado · ${esc(incoming.guests[0].name)} · ${esc(incoming.start)} – ${esc(incoming.end)} · ${money(incoming.total)} ${esc(incoming.currency)}</p>
 ${prior?`<b>Se muestran los datos actuales del hotel. Corrige solo lo que cambió.</b>`:''}</div>`:''}
 ${s.booker?`<p>Reservó: ${esc(s.booker)}</p>`:''}
 <fieldset ${disabled?'disabled':''}>
 <div class="fields"><label>Habitación<select name="room" required ${locked?'disabled':''}><option value="">Seleccionar</option>${rooms}</select></label>
 ${field('Llegada','start',s.start,'date','required '+(locked?'disabled':''))}${field('Salida prevista','end',s.end,'date','required '+(s.status==='closed'?'disabled':''))}</div>
 <div class="row">${s.status==='closed'?esc('Salida real: '+s.departure.slice(0,16)):btn('1 noche','night',1)+btn('2 noches','night',2)+btn('3 noches','night',3)}</div>
 <div id="warning" class="alert" hidden></div>
 <div class="fields">${select('¿Por dónde reservó?','channel',s.channel,channels,'Seleccionar')}
 ${field('Precio en COP','total',s.currency==='COP'?s.total:'','number','min="0" required step="1"')}
 ${select('El precio es','priceMode','Total',['Total','Por noche'])}</div>
 <div class="soft" id="recap" aria-live="polite"></div>
 <div id="people">${s.guests.map(guestFields).join('')}</div>
 <div class="space"></div>${btn('+ Agregar acompañante','add')}
 <div class="fields two">${select('¿Cómo nos conoció?','source',s.source,sources,'No se sabe')}${select('Motivo del viaje','purpose',s.purpose,['Vacaciones','Trabajo','Visita familiar','Salud','Estudios','Tránsito','Otro'],'Seleccionar')}</div>
 <details ${draft?'open':''}><summary>Referencia, comisión y notas</summary>
 <div class="fields">${field('Código de reserva','reference',s.reference,'text',prior?'readonly':'')}${field('Comisión (COP)','commission',s.commission,'number','min="0"')}${field('Fecha de reserva','booked',s.booked,'date')}</div>
 <label>Notas<textarea name="note" rows="2" maxlength="1200">${esc(s.note)}</textarea></label></details>
 <details ${payments.length?'open':''}><summary>Pagos y abonos · ${money(paid(s.id))}</summary>
 ${payments.map(p=>`<p>${p.at.slice(0,10)} · ${esc(p.method)} · ${money(p.amount)}</p>`).join('')}
 <div class="fields two">${field('Nuevo abono (COP)','payment','','number',admin?'':'min="0"')}${select('Medio de pago','method','Efectivo',['Efectivo','Transferencia','Tarjeta','Plataforma','Otro'])}</div>
 ${admin?'<small>Para registrar una devolución, escribe un valor negativo.</small>':''}</details>
 </fieldset>
 ${disabled?'<p>Registro de solo lectura.</p>':`<footer>${s.id&&s.status==='reserved'&&mode==='reserved'?btn('Cancelar reserva','cancel',s.id,'danger'):''}
 <button class="main" id="saveBtn">${mode==='active'&&s.status!=='active'?'Guardar llegada':'Guardar'}</button></footer>`}</form>`);
 recap();
}
const ctrl=n=>$('#stay').elements.namedItem(n);
function recap(){
 const a=ctrl('start').value,b=ctrl('end').value,r=+ctrl('room').value,n=nights(a,b);
 const total=+ctrl('total').value*(ctrl('priceMode').value==='Total'?1:n);
 $('#recap').textContent=n>0?`${n} noche${n===1?'':'s'} · Total ${money(total)} · Saldo ${money(total-paid(current.id)-Number(ctrl('payment').value))}`:'Revisa las fechas de ingreso y salida.';
 let warning='';
 if(r&&a&&b){
 const free=i=>!db.stays.some(s=>s.id!==current.id&&s.status!=='cancelled'&&s.room===i&&s.start<b&&end(s)>a);
 if(!free(r))warning='Esta habitación ya tiene una reserva para esas fechas.';
 else if([6,8].includes(r)&&db.rooms.some((_,i)=>i+1!==r&&(r===8||i+1!==8)&&free(i+1)))warning='Todavía hay otras habitaciones libres. Usa esta como última opción.';
 }
 $('#warning').hidden=!warning;$('#warning').textContent=warning;
 if($('#saveBtn')&&draftId&&!current.id)$('#saveBtn').textContent=b&&b<=db.today?'Guardar como historial':'Guardar reserva';
 return total;
}
function readGuests(){
 return current.guests.map((g,i)=>{
 const out={...g};for(const k of ['name','doc','docType','residence','origin','birth','nationality','phone','email','gender','occupation','destination'])out[k]=ctrl('g'+i+'_'+k).value.trim();
 out.foreign=ctrl('g'+i+'_foreign').checked;return out;
 });
}
async function saveForm(){
 const s={...current,guests:readGuests(),total:recap(),currency:'COP',status:mode,room:+ctrl('room').value};
 for(const k of ['channel','source','purpose','reference','booked','start','end','note'])s[k]=ctrl(k).value.trim();
 if(draftId&&!s.id&&s.end<=db.today&&Number(ctrl('payment').value))throw Error('Importa el historial sin registrar pagos de hoy.');
 if(!s.channel)throw Error('Selecciona el canal de reserva.');
 if(current.status==='active'&&current.guests.some(g=>g.foreign)&&!s.guests.some(g=>g.foreign)&&!confirm('¿Confirmas que no hay huéspedes extranjeros?'))return;
 s.commission=ctrl('commission').value===''?null:+ctrl('commission').value;
 if(!s.imported&&!draftId)s.platform=s.channel;
 if(original)s.externalStatus=inbox.find(d=>d.id===draftId).stay.externalStatus;
 const history=!!draftId&&!s.id&&s.end<=db.today;
 if(history)s.status='history';
 if(draftId&&/cancel|anula/i.test(s.externalStatus)&&!confirm('El origen indica cancelación. ¿Guardar sin cancelar de todas formas?'))return;
 $('#saveBtn').disabled=true;
 try{
 await api('/api/save',{stay:s,payment:+ctrl('payment').value,method:ctrl('method').value,draft:draftId,history});
 await success('Guardado · Habitación '+s.room);
 }finally{if($('#saveBtn'))$('#saveBtn').disabled=false;}
}
async function success(text){modal.close();editor.innerHTML='';await refresh();flash(text);}
async function action(a,id){
 if(a==='close'){modal.close();return;}
 if(a==='refresh')return refresh();
 if(a==='add'||a==='remove'){
 const g=readGuests();if(a==='add')g.push({residence:g[0].residence,origin:g[0].origin});else g.splice(+id,1);
 current.guests=g;$('#people').innerHTML=g.map(guestFields).join('');return;
 }
 if(a==='night'){if(ctrl('start').value)ctrl('end').value=shift(ctrl('start').value,+id);recap();return;}
 if(a==='week'){week=+id?shift(week,+id):db.today;calendar();return;}
 if(['slot','walk','new'].includes(a)){
 const [r,start=db.today]=id.split('|'),walk=a==='walk';
 return openForm({room:+r,start,end:shift(start,1),guests:[{}],channel:walk?'Presencial':'',currency:'COP'},walk?'active':'reserved');
 }
 if(a==='draft'){
 const d=inbox.find(x=>x.id===+id);
 if(d.match){const s=await api('/api/stay/'+d.match);return openForm(s,s.status,+id,s);}
 return openForm(structuredClone(d.stay),'reserved',+id);
 }
 if(a==='edit'||a==='arrive'){const s=await api('/api/stay/'+id);return openForm(s,a==='arrive'?'active':s.status);}
 if(a==='bye'||a==='cancel'){
 const s=a==='cancel'?current:await api('/api/stay/'+id);
 const balance=s.total-paid(s.id);
 if(!confirm(a==='bye'?`¿Ya salió ${s.guests[0].name}? Habitación ${s.room}. Saldo: ${money(balance)}. Quedará pendiente de limpieza.`:`¿Cancelar la reserva de ${s.guests[0].name}? Pagos registrados: ${money(paid(s.id))}.`))return;
 await api('/api/save',{stay:{...s,status:a==='bye'?'closed':'cancelled'},draft:a==='cancel'?draftId:0});
 return success(a==='bye'?'Salida registrada.':'Reserva cancelada.');
 }
 if(['clean','ignore'].includes(a)){
 if(!confirm(a==='clean'?'¿La habitación '+id+' ya está lista?':'¿Descartar este borrador?'))return;
 await api('/api/action/'+a+'/'+id,{});return success(a==='clean'?'Habitación lista.':'Borrador descartado.');
 }
 if(a==='report')return report(id);
 if(a==='copy'){await navigator.clipboard.writeText(id);return;}
 if(a==='mark'){
 if(!confirm('Confirma que ya completaste el envío en el portal oficial.'))return;
 const [sid,k]=id.split('|');await api('/api/action/'+k+'/'+sid,{});return success('Envío registrado.');
 }
 if(a==='mail'||a==='backup'){const r=await api('/api/admin/'+a,{});return success(r.message||'Copia creada · '+r.at);}
 if(a==='print')window.print();
}
document.addEventListener('click',e=>{
 const b=e.target.closest('[data-act]');if(!b)return;
 b.disabled=true;action(b.dataset.act,b.dataset.id).then(()=>{if(b.dataset.act==='copy')b.textContent='Copiado';}).catch(error).finally(()=>{b.disabled=false;});
});
document.addEventListener('submit',async e=>{
 e.preventDefault();const f=e.target;
 try{
 if(f.id==='signin'){await api('/login',Object.fromEntries(new FormData(f)));$('#flash').hidden=true;await refresh();}
 if(f.id==='stay')await saveForm();
 if(f.id==='upload'){const r=await api('/api/admin/import',new FormData(f));await success(`${r.added} nuevos · ${r.duplicates} repetidos`);}
 }catch(e){error(e);}
});
document.addEventListener('change',e=>{
 const n=e.target.name,v=e.target.value;
 if(n==='week'&&v){week=v;calendar();}
 if(n==='from'&&v){from=v;if(to<from)to=v;reports();}
 if(n==='to'&&v){to=v;if(from>to)from=v;reports();}
 if(n?.endsWith('_foreign'))$('[data-foreign="'+n.slice(1,-8)+'"]').hidden=!e.target.checked;
});
document.addEventListener('input',e=>{
 if(e.target.name==='query'){query=e.target.value;search();}
 if(e.target.closest('#stay'))recap();
});
$('#exit').onclick=async()=>{try{await api('/api/logout',{});login();}catch(e){error(e);}};
window.onhashchange=()=>{if(db){modal.close();refresh().catch(error);}};
window.addEventListener('focus',()=>{if(db&&page==='hoy'&&!modal.open)refresh().catch(error);});
refresh().catch(e=>{if(db||!$('#signin'))error(e);});
