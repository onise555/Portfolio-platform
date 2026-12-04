"""Points the seed portfolio's notifications at the verify sinks: a Telegram chat on the stub, a
phone on the stub's Twilio, and one rule per kind. Owner API only.

    python3 messages_setup.py [channels=Telegram,Email,Sms] [--quiet 23:00-08:00] [--floor Normal] [--off]
"""
import json, sys
from messages_api import Api

CHAT = '424242'
PHONE = '+995555123456'
KINDS = ['NewFeedback', 'HighIntentVisitor', 'ShareLinkOpened', 'CvRequested', 'ChatHandoff',
         'BuildFailed', 'LinkRotted', 'WeeklyDigest', 'NewDeviceSignIn']

args = sys.argv[1:]
channels = next((a.split('=', 1)[1].split(',') for a in args if a.startswith('channels=')), ['Telegram', 'Email', 'Sms'])
quiet = args[args.index('--quiet') + 1].split('-') if '--quiet' in args else [None, None]
floor = args[args.index('--floor') + 1] if '--floor' in args else 'Low'
kinds = next((a.split('=', 1)[1].split(',') for a in args if a.startswith('kinds=')), KINDS)

api = Api().login()
pid = api.portfolio()['id']
base = f'/api/v1/portfolios/{pid}/notifications'
if '--off' in args:
    for k in kinds:
        api.delete(f'{base}/{k}', expect=[204, 404, 409, 400])
else:
    api.put(f'{base}/telegram', {'chatId': CHAT})
    api.put(f'{base}/phone', {'phoneNumber': PHONE})
    for k in kinds:
        api.put(f'{base}/{k}', {'channels': channels, 'quietFrom': quiet[0], 'quietTo': quiet[1], 'minimumUrgency': floor})
print(json.dumps(api.get(base), indent=1))
