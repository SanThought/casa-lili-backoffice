"""Disposable TLS IMAP fixture. Fails if the client requests read-write access."""
import pathlib, socketserver, ssl, subprocess, threading
def start(root):
    cert,key=root/'cert.crt',root/'key.pem'
    subprocess.run(['openssl','req','-x509','-newkey','rsa:2048','-nodes','-days','1','-keyout',key,'-out',cert,'-subj','/CN=localhost','-addext','subjectAltName=DNS:localhost,IP:127.0.0.1'],check=True,stderr=subprocess.DEVNULL)
    ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER);ctx.load_cert_chain(cert,key)
    events=[]
    msg=b'From: test@booking.com\r\nSubject: New reservation\r\nContent-Type: text/plain\r\n\r\nBooking number: IMAP678\r\nGuest name: Mail Test\r\n'
    class Handler(socketserver.StreamRequestHandler):
        def handle(self):
            send=self.wfile.write
            send(b'* OK [CAPABILITY IMAP4rev1] local test\r\n')
            while line:=self.rfile.readline():
                tag,op,*args=line.strip().split(b' ')
                events.append(op)
                if op==b'CAPABILITY':send(b'* CAPABILITY IMAP4rev1\r\n')
                elif op==b'LOGIN':pass
                elif op==b'LIST':
                    if args[-1]==b'""':send(b'* LIST (\\Noselect) "/" ""\r\n')
                    else:send(b'* LIST (\\HasNoChildren) "/" "INBOX"\r\n* LIST (\\HasNoChildren) "/" "Reservas"\r\n')
                elif op==b'EXAMINE':
                    send(b'* FLAGS (\\Seen)\r\n* 1 EXISTS\r\n* OK [UIDVALIDITY 5] valid\r\n'+tag+b' OK [READ-ONLY] selected\r\n')
                    continue
                elif op==b'FETCH':
                    send(b'* 1 FETCH (UID 1 RFC822.SIZE '+str(len(msg)).encode()+b')\r\n')
                elif op==b'UID' and args[0]==b'FETCH':
                    send(b'* 1 FETCH (UID 1 BODY[] {'+str(len(msg)).encode()+b'}\r\n'+msg+b')\r\n')
                elif op==b'LOGOUT':
                    send(b'* BYE goodbye\r\n'+tag+b' OK done\r\n');break
                else:
                    send(tag+b' BAD unknown\r\n');continue
                send(tag+b' OK done\r\n')
    server=socketserver.ThreadingTCPServer(('127.0.0.1',0),Handler)
    server.socket=ctx.wrap_socket(server.socket,server_side=True)
    threading.Thread(target=server.serve_forever,daemon=True).start()
    return str(cert),server.server_address[1],events

