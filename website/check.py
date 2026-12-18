"""Validate public paths, page metadata and the release catalog after build.py."""
import json
import re
import sys
from html.parser import HTMLParser
from hashlib import sha256
from zipfile import ZipFile
from pack_extension import FILES
from footer import SUPPORT_URL
from pathlib import Path
from urllib.parse import urljoin, urlsplit
from xml.etree import ElementTree as ET

root = Path(sys.argv[1])
site = 'https://bytedozor.ru/'
stylesheet = site + 'site.css?v=' + sha256((root / 'site.css').read_bytes()).hexdigest()[:12]
pixel = 'https://mc.yandex.ru/watch/115161191'
pages = [loc.text for loc in ET.parse(root / 'sitemap.xml').findall('.//{*}loc')]
assert len(pages) == len(set(pages)) >= 6 and site + 'licenses/' in pages
assert site + 'sitemap.xml' in (root / 'robots.txt').read_text()
catalog, = json.loads((root / 'releases/index.json').read_text())
tag = catalog['tag_name']
installer = f"releases/{tag}/ByteDozor-Setup-{tag[1:]}.exe"
assert catalog['assets'] == [{'name': Path(installer).name, 'state': 'uploaded'}]
assert (root / installer).is_file()
assert set(catalog['update']) == {'payload', 'signature'}


class Scan(HTMLParser):
    def __init__(self):
        super().__init__()
        self.tags = []

    def handle_starttag(self, tag, attrs):
        self.tags.append((tag, dict(attrs)))


titles, descriptions, ids, links = set(), set(), {}, []
for url in pages:
    assert url.startswith(site) and url.endswith('/')
    html = (root / url[len(site):] / 'index.html').read_text(encoding='utf-8')
    page = Scan()
    page.feed(html)
    assert [urljoin(url, attrs['href']) for tag, attrs in page.tags
            if tag == 'link' and attrs.get('rel') == 'stylesheet'] == [stylesheet], url
    assert html.count('<h1>') == 1
    assert html.count('https://mc.yandex.ru/metrika/tag.js?id=115161191') == 1
    assert html.count("ym(115161191, 'init'") == 1 and 'webvisor:true' in html
    assert html.count(pixel) == 1 and pixel in re.search('<noscript>(.*?)</noscript>', html, re.S)[1]
    footer = re.search('<footer.*?</footer>', html, re.S)[0]
    assert '© БайтДозор' in footer and 'Hypertech-lab' not in re.sub('<[^>]+>', '', footer)
    footer_scan = Scan()
    footer_scan.feed(footer)
    anchors = [attrs for t, attrs in footer_scan.tags if t == 'a']
    github, = [a for a in anchors if a.get('class') == 'github']
    assert github['href'] == 'https://github.com/Hypertech-lab/ByteDozor'
    assert 'GitHub' in github['aria-label'] and '<svg' in footer
    assert [a['href'] for a in anchors if a.get('class') == 'support'] == ([SUPPORT_URL] if SUPPORT_URL else [])
    for a in anchors:
        if a.get('class') in ('github', 'support'):
            assert a['target'] == '_blank' and 'noopener' in a['rel'].split()
    assert 'ByteDozor-Rollback-' not in html and 'Вернуться к версии' not in html
    if url == site + 'licenses/':
        assert 'Компоненты и лицензии' in html and 'Permission is hereby granted' in html
        assert '](' not in html and '\ufffd' not in html
    title, = re.findall('<title>(.*?)</title>', html)
    titles.add(title)
    ids[url] = {attrs['id'] for _, attrs in page.tags if 'id' in attrs}
    desc, = [attrs['content'] for _, attrs in page.tags if attrs.get('name') == 'description']
    descriptions.add(desc)
    assert [attrs['href'] for _, attrs in page.tags if attrs.get('rel') == 'canonical'] == [url]
    graph = json.loads(re.search(r'<script type="application/ld\+json">(.*?)</script>', html)[1])['@graph']
    if url == site:
        assert '<meta name="yandex-verification" content="7de53580b7d15d11" />' in html.split('</head>')[0]
        assert 'Предварительная версия без цифровой подписи' not in html
        archive, = re.findall(r'href="(extension/ByteDozor-Shield-[0-9.]+\.zip)"', html)
        package = root / archive
        assert package.with_suffix('.zip.sha256').read_text().strip() == sha256(package.read_bytes()).hexdigest() + '  ' + package.name
        with ZipFile(package) as zipped:
            assert tuple(zipped.namelist()) == FILES and zipped.testzip() is None
            manifest = json.loads(zipped.read('manifest.json'))
            assert package.name == 'ByteDozor-Shield-' + manifest['version'] + '.zip'
            assert manifest['permissions'] == ['storage'] and manifest['manifest_version'] == 3
            assert manifest['content_scripts'][0]['matches'] == ['https://*/*', 'http://*/*']
        assert 'href="licenses/"' in footer
        assert graph[1]['downloadUrl'] == site + installer
        assert any(a.get('href') == installer for t, a in page.tags if t == 'a')
    for tag_name, attrs in page.tags:
        if tag_name == 'img':
            assert 'alt' in attrs
        if 'data-screen' in attrs:
            assert (root / (attrs['data-screen'] + '.png')).is_file()
        for field in ('href', 'src'):
            if field in attrs:
                link = urljoin(url, attrs[field])
                if tag_name == 'a' and field == 'href' and link in (github['href'], SUPPORT_URL):
                    continue
                if tag_name == 'img' and field == 'src' and link == pixel:
                    continue
                if url == site + 'licenses/' and tag_name == 'a':
                    if link.startswith('https://') and urlsplit(link).hostname != 'bytedozor.ru':
                        continue
                    if link in (site + 'feeds/nocoin-license.txt', site + 'feeds/urlhaus-license.txt'):
                        continue
                links.append(link)
assert len(titles) == len(descriptions) == len(pages)
for link in links:
    assert link.startswith(site), link
    dest = urlsplit(link)
    if dest.path.endswith('/'):
        target = site + dest.path[1:]
        assert target in pages and (not dest.fragment or dest.fragment in ids[target]), link
    else:
        assert (root / dest.path[1:]).is_file(), link
print('PASS:', len(pages), 'pages,', len(links), 'links, schema, canonical URLs and', tag)
