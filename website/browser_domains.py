"""Build the domain-only subscription on the mirror. Never execute upstream rules."""
import re
import sys
from pathlib import Path
from sync_feeds import PROTECTED, RAW, load, store

EASY = 'https://easylist.to/easylist/easylist.txt'
RU = RAW + 'easylist/ruadlist/master/advblock/'
PSL = 'https://publicsuffix.org/list/public_suffix_list.dat'
HEADER = """! ByteDozor domains v1
! Domain-only adaptation, deduplicated and filtered for exceptions. CC BY-SA 3.0
! https://creativecommons.org/licenses/by-sa/3.0/
! The EasyList authors (https://easylist.to/) https://easylist.to/easylist/easylist.txt
! RU AdList: denis-ovs, Akuma, Radik245, Lain_13, dimisa. CC BY 3.0
! https://github.com/easylist/ruadlist https://creativecommons.org/licenses/by/3.0/
"""
LABEL = r'[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?'
RULE = re.compile(r'\|\|(' + LABEL + r'(?:\.' + LABEL + r')+)\^')
SAFE = PROTECTED | {'ya.ru', 'selectel.ru', 'vk.ru', 'ok.ru', 'yandex.net', 'windowsupdate.com',
                    'live.com', 'gosuslugi.ru', 'sberbank.ru', 'ozon.ru', 'wildberries.ru', 'rutube.ru',
                    'github.io', 'cloudfront.net', 'amazonaws.com', 'googleapis.com', 'googleusercontent.com'}


def suffixes(host):
    parts = host.split('.')
    return {'.'.join(parts[i:]) for i in range(len(parts) - 1)}


def extract(sources, psl):
    suffix = set(psl.splitlines())
    reserved = set(SAFE)
    exception = set()
    candidates = set()
    for text in sources:
        for line in text.lower().splitlines():
            # Conditional allows and path exceptions cannot be checked in a PAC.
            # Omit overlapping domain rules instead of widening their scope.
            if line.startswith('@@') or '$badfilter' in line:
                exception.update(re.findall(r'[a-z0-9-]+(?:\.[a-z0-9-]+)+', line))
            elif match := RULE.fullmatch(line):
                host = match[1]
                if (len(host) <= 253 and host.split('.')[-1] in suffix and host not in suffix
                        and '*.' + host.split('.', 1)[1] not in suffix):
                    candidates.add(host)
    for host in exception | SAFE:
        reserved.update(suffixes(host))
    return sorted(host for host in candidates if host not in reserved and suffixes(host).isdisjoint(exception))


def sync(folder):
    easy = load(EASY, 6000000)
    russian = load(RU + 'adservers.txt', 1000000)
    whitelist = load(RU + 'whitelist.txt', 2000000)
    psl = load(PSL, 1000000)
    if ('! Title: EasyList' not in easy or easy.count('\n@@') < 300 or whitelist.count('\n@@') < 400
            or '// ===END PRIVATE DOMAINS===' not in psl or len(RULE.findall(russian)) < 900):
        raise ValueError('Incomplete or unexpected input')
    domains = extract([easy, russian, whitelist], psl)
    target = folder / 'browser-domains.txt'
    count = len(domains)
    if not 30000 <= count <= 65000 or sum(h.endswith('.ru') for h in domains) < 150:
        raise ValueError('Unexpected domain count')
    if target.exists():
        previous = len(target.read_text(encoding='utf-8').splitlines()) - HEADER.count('\n')
        if not previous * .8 <= count <= previous * 1.2:
            raise ValueError('Unexpected change in domain count')
    store(target, HEADER + '\n'.join(domains) + '\n')
    print('browser-domains', count, 'ru', sum(h.endswith('.ru') for h in domains))


if __name__ == '__main__':
    sync(Path(sys.argv[1]))
