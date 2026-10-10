"""A local SMTP mailbox for the VERIFY server: accepts every message on 127.0.0.1:2525 and saves it
as mailbox/<time>-<n>.eml. Nothing is relayed anywhere. Plain SMTP, no TLS, no auth."""
import asyncio, datetime, os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
BOX = os.path.join(HERE, 'mailbox')
os.makedirs(BOX, exist_ok=True)
PORT = int(sys.argv[1]) if len(sys.argv) > 1 else 2525
count = 0


async def session(reader, writer):
    global count
    send = lambda line: (writer.write((line + '\r\n').encode()), None)[1]
    send('220 folio-mail-sink ready')
    await writer.drain()
    sender, rcpts = None, []
    while True:
        raw = await reader.readline()
        if not raw:
            break
        line = raw.decode('utf-8', 'replace').rstrip('\r\n')
        verb = line[:4].upper()
        if verb in ('EHLO', 'HELO'):
            send('250-folio-mail-sink' if verb == 'EHLO' else '250 folio-mail-sink')
            if verb == 'EHLO':
                send('250-8BITMIME')
                send('250-SMTPUTF8')
                send('250 SIZE 52428800')
        elif verb == 'MAIL':
            sender, rcpts = line[10:].strip(), []
            send('250 OK')
        elif verb == 'RCPT':
            rcpts.append(line[8:].strip())
            send('250 OK')
        elif verb == 'DATA':
            send('354 End data with <CR><LF>.<CR><LF>')
            await writer.drain()
            body = []
            while True:
                chunk = await reader.readline()
                if not chunk or chunk in (b'.\r\n', b'.\n'):
                    break
                body.append(chunk[1:] if chunk.startswith(b'..') else chunk)
            count += 1
            stamp = datetime.datetime.now().strftime('%Y%m%d-%H%M%S')
            path = os.path.join(BOX, f'{stamp}-{count:03d}.eml')
            with open(path, 'wb') as f:
                f.write(f'X-Sink-From: {sender}\r\nX-Sink-To: {", ".join(rcpts)}\r\n'.encode())
                f.write(b''.join(body))
            print('saved', path, 'to', rcpts, flush=True)
            send('250 OK: saved')
        elif verb == 'QUIT':
            send('221 Bye')
            await writer.drain()
            break
        elif verb in ('RSET', 'NOOP'):
            send('250 OK')
        else:
            send('502 Command not implemented')
        await writer.drain()
    writer.close()


async def main():
    server = await asyncio.start_server(session, '127.0.0.1', PORT)
    print(f'mail sink on 127.0.0.1:{PORT}, saving to {BOX}', flush=True)
    async with server:
        await server.serve_forever()

asyncio.run(main())
