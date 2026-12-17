"""Refresh static feeds as the site user. No client-supplied destinations."""
from pathlib import Path
from urllib.request import Request, urlopen
import argparse
import os
import re
import tempfile
import sys

RAW = 'https://raw.githubusercontent.com/'
MALWARE = 'https://gitlab.com/malware-filter/urlhaus-filter/-/raw/main/'
LICENSES = {
    'nocoin': RAW + 'hoshsadiq/adblock-nocoin-list/master/LICENSE',
    'phishing': RAW + 'Phishing-Database/Phishing.Database/master/LICENSE',
    'urlhaus': MALWARE + 'LICENSE'
}
SOURCES = {
    'adaway': (RAW + 'AdAway/adaway.github.io/master/hosts.txt', 2_000_000, 3000, 18000),
    'lowe': ('https://pgl.yoyo.org/adservers/serverlist.php?hostformat=hosts&showintro=0&mimetype=plaintext', 3_000_000, 150, 16000),
    'nocoin': (RAW + 'hoshsadiq/adblock-nocoin-list/master/hosts.txt', 3_000_000, 30, 16000),
    'urlhaus': ('https://malware-filter.gitlab.io/malware-filter/urlhaus-filter-domains-online.txt', 3_000_000, 150, 16000),
    'phishing': (RAW + 'Phishing-Database/Phishing.Database/master/phishing-domains-ACTIVE.txt', 24_000_000, 1000, 900000),
}
PROTECTED = {'bytedozor.ru','speedtest.selectel.ru','common.dot.dns.yandex.net','github.com','raw.githubusercontent.com',
             'google.com','yandex.ru','microsoft.com','youtube.com','mail.ru','vk.com','apple.com','cloudflare.com'}

def load(url, limit):
    with urlopen(Request(url, headers={'User-Agent':'ByteDozor/1.0 (+https://bytedozor.ru/)'}), timeout=45) as response:
        data = response.read(limit + 1)
        if response.status != 200 or not response.url.startswith('https://') or len(data) > limit:
            raise ValueError('Invalid response')
    text = data.decode('utf-8-sig')
    if '<html' in text.lower() or '\0' in text:
        raise ValueError('Not a text list')
    return text

def store(path, text):
    with tempfile.NamedTemporaryFile('w', dir=path.parent, encoding='utf-8', delete=False) as out:
        out.write(text)
    os.chmod(out.name, 0o644)
    os.replace(out.name, path)

def sync(folder, name, source, limit, low, high):
    path = folder / (name + '.txt')
    text = load(source, limit)
    domains = set()
    for line in text.splitlines():
        parts = line.split('#',1)[0].split()
        if not parts:
            continue
        if len(parts) == 2 and parts[0] in ('127.0.0.1','0.0.0.0','::1'):
            host = parts[1]
        elif len(parts) == 1 and name != 'adaway':
            host = parts[0]
        else:
            raise ValueError('Invalid feed line')
        if re.fullmatch(r'[a-zA-Z0-9.-]{4,253}',host) and '.' in host:
            domains.add(host.lower().rstrip('.'))
    if (not low <= len(domains) <= high or PROTECTED.intersection(domains)
        or name == 'adaway' and ('AdAway' not in text or 'doubleclick.net' not in domains)
        or path.exists() and len(text.encode()) < path.stat().st_size * 0.45):
        raise ValueError('Validation failed, keeping last known good file')
    if name in LICENSES:
        notice = load(LICENSES[name], 100000)
        if 'ermission is hereby granted' not in notice:
            raise ValueError('Missing license')
        store(folder/(name+'-license.txt'),notice)
    store(path,text)
    print(name, len(domains))

if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('folder', type=Path)
    folder = parser.parse_args().folder
    folder.mkdir(exist_ok=True)
    failed = False
    for key, params in SOURCES.items():
        try:
            sync(folder, key, *params)
        except Exception as ex:
            print(key, type(ex).__name__, str(ex)[:180],file=sys.stderr)
            failed = True
    sys.exit(int(failed))
