"""A stand-in for api.telegram.org for the VERIFY server only: answers the Bot API calls Folio makes
(getMe, sendMessage, setWebhook, getWebhookInfo, answerCallbackQuery, editMessageText) and saves
each call as telegram/<time>-<n>-<method>.json. Nothing reaches Telegram."""
import datetime, json, os, sys
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

HERE = os.path.dirname(os.path.abspath(__file__))
BOX = os.path.join(HERE, 'telegram')
os.makedirs(BOX, exist_ok=True)
PORT = int(sys.argv[1]) if len(sys.argv) > 1 else 2526
count = 0
webhook = {'url': '', 'pending_update_count': 0}


class Handler(BaseHTTPRequestHandler):
    def do_POST(self):
        global count
        if 'chunked' in (self.headers.get('Transfer-Encoding') or '').lower():
            raw = b''
            while True:
                size = int(self.rfile.readline().strip().split(b';')[0] or b'0', 16)
                if size == 0:
                    self.rfile.readline()
                    break
                raw += self.rfile.read(size)
                self.rfile.readline()
        else:
            length = int(self.headers.get('Content-Length') or 0)
            raw = self.rfile.read(length) if length else b'{}'
        try:
            body = json.loads(raw or b'{}')
        except ValueError:
            body = {'raw': raw.decode('utf-8', 'replace')}
        method = self.path.rstrip('/').split('/')[-1]
        count += 1
        stamp = datetime.datetime.now().strftime('%Y%m%d-%H%M%S')
        with open(os.path.join(BOX, f'{stamp}-{count:03d}-{method}.json'), 'w', encoding='utf-8') as f:
            json.dump({'method': method, 'body': body}, f, ensure_ascii=False, indent=1)
        if method == 'getMe':
            result = {'id': 1, 'is_bot': True, 'first_name': 'Folio', 'username': 'folio_verify_bot'}
        elif method == 'setWebhook':
            webhook['url'] = body.get('url', '')
            result = True
        elif method == 'getWebhookInfo':
            result = webhook
        elif method == 'sendMessage':
            result = {'message_id': count, 'chat': {'id': body.get('chat_id')}, 'text': body.get('text')}
        else:
            result = True
        out = json.dumps({'ok': True, 'result': result}).encode()
        self.send_response(200)
        self.send_header('Content-Type', 'application/json')
        self.send_header('Content-Length', str(len(out)))
        self.end_headers()
        self.wfile.write(out)
        print(method, flush=True)

    do_GET = do_POST

    def log_message(self, *args):
        pass


print(f'telegram stub on 127.0.0.1:{PORT}, saving to {BOX}', flush=True)
ThreadingHTTPServer(('127.0.0.1', PORT), Handler).serve_forever()
