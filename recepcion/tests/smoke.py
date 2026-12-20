"""Run from recepcion/ after dotnet build. All guests and credentials are temporary."""
import datetime as dt, http.cookiejar, json, os, pathlib, secrets, socket, subprocess, tempfile, time, urllib.request as url, urllib.error, zipfile, io
from concurrent.futures import ThreadPoolExecutor

dll=pathlib.Path(os.getenv('LILI_TEST_DLL','bin/Debug/net10.0/CasaLili.dll')).resolve()
def client():
    return url.build_opener(url.HTTPCookieProcessor(http.cookiejar.CookieJar()))
owner=client()
def req(path,data=None,expect=200,who=owner,headers=None):
    body=data if isinstance(data,bytes) else json.dumps(data).encode() if data is not None else None
    h={'X-Casa-Lili':'1','Content-Type':'application/json'} if headers is None else headers
    try:r=who.open(url.Request(base+path,body,headers=h),timeout=15)
    except urllib.error.HTTPError as e:r=e
    b=r.read()
    assert r.code==expect,(path,r.code,b[:350])
    return json.loads(b) if b and 'json' in r.headers.get('Content-Type','') else b
def upload(name,payload,expect=200):
    content=b'--boundary\r\nContent-Disposition: form-data; name="provider"\r\n\r\nAuto\r\n--boundary\r\nContent-Disposition: form-data; name="file"; filename="'+name.encode()+b'"\r\nContent-Type: application/octet-stream\r\n\r\n'+payload+b'\r\n--boundary--\r\n'
    return req('/api/admin/import',content,expect,headers={'X-Casa-Lili':'1','Content-Type':'multipart/form-data; boundary=boundary'})
def book():
    out=io.BytesIO()
    with zipfile.ZipFile(out,'w') as z:
        z.writestr('_rels/.rels','<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="book" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>')
        z.writestr('xl/workbook.xml','<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Reservas" sheetId="1" r:id="a"/><sheet name="Huespedes" sheetId="2" r:id="b"/></sheets></workbook>')
        z.writestr('xl/_rels/workbook.xml.rels','<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'+''.join(f'<Relationship Id="{key}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet{i}.xml"/>' for i,key in enumerate('ab',1))+'</Relationships>')
        for n,rows in enumerate([[['ID','Fecha ingreso','Fecha salida','Titular','Habitación','Valor total (COP)'],['EXL11','2025-01-02','2025-01-04','Casa Demo','1','240000']],[['ID reserva','Nombre completo','Tipo doc','Nº documento'],['EXL11','Persona A','CC','000123'],['EXL11','Persona B','PAS','AA45']]],1):
            data=''
            for i,row in enumerate(rows,1):
                data+=f'<row r="{i}">'+''.join(f'<c r="{chr(65+j)}{i}" t="inlineStr"><is><t>{v}</t></is></c>' for j,v in enumerate(row))+'</row>'
            z.writestr(f'xl/worksheets/sheet{n}.xml',f'<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>{data}</sheetData></worksheet>')
    return out.getvalue()
def run():
    assert b'Casa Lili' in req('/')
    assert b'refresh' in req('/desk.js')
    req('/api/desk',expect=401)
    req('/login',auth,403,headers={'Content-Type':'application/json'})
    req('/login',auth)
    staff=client();req('/login',{**auth,'username':'desk'},who=staff)
    req('/api/admin/health',expect=403,who=staff)
    day=dt.date.fromisoformat(req('/api/desk')['data']['today'])
    def d(n):return (day+dt.timedelta(days=n)).isoformat()
    s={'start':d(0),'end':d(2),'room':2,'total':360000,'channel':'Booking.com','reference':'BK10234','guests':[{'name':'Ejemplo Uno','doc':'D1'},{'name':'Prueba Dos','doc':'D2','foreign':True}]}
    save='/api/save'
    saved=req(save,{'stay':s})
    req(save,{'stay':{**s,'reference':'DUPLICATE'}},400)
    req(save,{'stay':{**s,'room':5}},400)
    active=req(save,{'stay':{**saved,'status':'active'},'payment':100000,'method':'Efectivo'},who=staff)
    assert active['guests'][1]['registry']==1
    req(save,{'stay':saved},400)
    req('/api/action/Entrada/1',{})
    req(save,{'stay':{**s,'reference':'NEXT','start':d(2),'end':d(3)}})
    req(save,{'stay':{**active,'status':'closed'}})
    check=req('/api/desk')['data']
    assert check['cleaning']==[2] and len(check['payments'])==1 and check['marks']
    req('/api/action/clean/2',{})
    def concurrent(i):
        try:return req(save,{'stay':{**s,'room':3,'reference':'R'+str(i)}})['id']
        except AssertionError as e:
            if e.args[0][1]!=400:raise
            return None
    with ThreadPoolExecutor(2) as pool:assert sum(bool(x) for x in pool.map(concurrent,[1,2]))==1
    print('OK auth, roles, concurrent reservations, arrival, checkout, payments, registry')
    csv=b'Book_nr,Guest_names,Arrival,Departure,Total,Commission,Status\nBK10234,Demo,2027-01-04,2027-01-06,"COP 310,000",45000,Modified'
    assert upload('r.csv',csv)['added']==1 and upload('r.csv',csv)['duplicates']==1
    upload('t.csv',pathlib.Path('wwwroot/plantilla.csv').read_bytes())
    upload('air.csv',b'Confirmation code,Guest name,Start date,End date,Earnings\nABCDE,Ficticio,2027-02-01,2027-02-02,99900')
    upload('book.xlsx',book())
    upload('legacy.xls',b'<table><tr><th>FECHA</th><th>NOMBRES Y APELLIDOS</th><th>DOCUMENTO</th><th>VALOR</th></tr><tr><td>2025-01-01</td><td>Persona</td><td>CC.005</td><td>80000</td></tr></table>')
    eml=b'From: test@example.com\r\nSubject: Cancellation reservation BK10234\r\nContent-Type: text/plain; charset=utf-8\r\n\r\nBooking number: BK10234\r\nGuest name: Ana Demo\r\nArrival: 2027-01-04\r\nTotal: $250.000\r\n'
    upload('change.eml',eml)
    upload('msg.eml',b'From: demo@booking.com\r\nSubject: New reservation\r\nContent-Type: text/html; charset=utf-8\r\n\r\n<table><tr><td>Reservation number</td><td>777111</td></tr><tr><td>Guest name</td><td>Persona Ficticia</td></tr></table>')
    upload('unknown.eml',b'Subject: testing\r\n\r\nUnrecognized',400)
    drafts=req('/api/admin/inbox')
    assert len(drafts)==7,len(drafts)
    assert drafts[0]['match']==1 and drafts[0]['stay']['total']==310000
    assert drafts[2]['stay']['platform']=='Airbnb'
    x=drafts[3]
    assert len(x['stay']['guests'])==2 and x['stay']['guests'][0]['doc']=='000123',x
    req(save,{'stay':{**x['stay'],'status':'history'},'draft':x['id'],'history':True})
    assert drafts[4]['stay']['guests'][0]['doc']=='005'
    assert drafts[5]['stay']['externalStatus']=='Cancelación' and drafts[5]['stay']['total']==250000
    assert drafts[6]['stay']['reference']=='777111'
    assert req('/api/stay/1')['status']=='closed'
    assert len(req('/api/admin/export/json')['stays'])==4
    assert b'Persona A' in req('/api/admin/export/guests')
    req('/api/admin/health')
    print('OK Booking, Airbnb, Casa Lili CSV/XLS/XLSX and plain/HTML mail, duplicate and update review')
    req('/api/admin/backup',{})
    backup=sorted(root.glob('copias/*.lili'))[-1]
    assert b'Persona A' not in backup.read_bytes()
    subprocess.run(['dotnet',dll,'restore',backup,root/'recovery.key',root/'restored.db'],check=True,env=env)
    import sqlite3
    with sqlite3.connect(root/'restored.db') as con:assert con.execute('select count(*) from stays').fetchone()[0]==4
    print('OK encrypted restore')
    workbook=req('/api/admin/export/xlsx')
    with zipfile.ZipFile(io.BytesIO(workbook)) as z:
        assert z.testzip() is None and b'100000' in z.read('xl/worksheets/sheet3.xml')
    assert upload('reimport.xlsx',workbook)['added']>=1
    assert any(len(row['stay']['guests'])==2 and row['stay']['guests'][0]['doc']=='000123' and row['stay']['guests'][1]['doc']=='AA45' and row['origin']=='XLSX' for row in req('/api/admin/inbox'))
    print('OK native Excel export, payments, group re-import and leading zeros')
    if os.getenv('LILI_TEST_IMAP'):
        (root/'imap.json').write_text(json.dumps(dict(host='127.0.0.1',port=mailport,user='fixture',password='example',folder='Reservas')))
        for expected in ('1 nuevos','0 nuevos'):
            result=req('/api/admin/mail',{})
            assert expected in result['message'],(result,events)
        assert b'EXAMINE' in events and b'SELECT' not in events and b'STORE' not in events
        assert req('/api/admin/inbox')[-1]['stay']['reference']=='IMAP678'
        print('OK IMAP TLS read-only and repeat poll')
    if os.getenv('LILI_BROWSER_TEST'):
        subprocess.run(['node',os.environ['LILI_BROWSER_TEST']],env={**env,'BASE':base,'DEMO':auth['password']},check=True)
with tempfile.TemporaryDirectory() as folder:
    root=pathlib.Path(folder)
    with socket.socket() as sock:
        sock.bind(('127.0.0.1',0));port=sock.getsockname()[1]
    base='http://127.0.0.1:'+str(port)
    auth={'username':'admin','password':secrets.token_hex(16)}
    env={**os.environ,'LILI_DATA':folder,'LILI_BACKUP':str(root/'copias'),'LILI_PORT':str(port)}
    if os.getenv('LILI_TEST_IMAP'):
        import mail_test
        env['SSL_CERT_FILE'],mailport,events=mail_test.start(root)
    for role in ('admin','desk'):subprocess.run(['dotnet',dll,'user',role,role],input=auth['password']+'\n',text=True,env=env,check=True)
    p=subprocess.Popen(['dotnet',dll],env=env)
    try:
        for i in range(70):
            if p.poll()!=None:raise RuntimeError('startup failed')
            try:url.urlopen(base).read();break
            except OSError:time.sleep(.15)
        run()
    finally:p.terminate();p.wait()

