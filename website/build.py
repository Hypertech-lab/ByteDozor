"""Build the public site from the checked installers and demo screenshots."""
import hashlib
import base64
import json
import re
import shutil
from html import escape
from pathlib import Path
from xml.etree import ElementTree as ET

from guides import GUIDES
from footer import render_footer
from notices import render_notices
from pack_extension import package

base = 'https://bytedozor.ru/'
here = Path(__file__).resolve().parent
repo = here.parent
version = ET.parse(repo / 'Directory.Build.props').findtext('.//Version')
if not re.fullmatch(r'\d+\.\d+\.\d+', version):
    raise ValueError('Invalid version')
artifacts = repo / 'artifacts'
out = artifacts / ('site-' + version)
release = f'releases/v{version}/'
(out / release).mkdir(parents=True, exist_ok=True)
setup = artifacts / f'ByteDozor-Setup-{version}.exe'
rollback = artifacts / version / 'ByteDozor-Rollback-0.15.0.exe'
metrika = (here / 'metrika.html').read_text(encoding='utf-8').strip()


def write(name, content):
    if name.endswith('.html'):
        body, = re.finditer(r'<body\b[^>]*>', content)
        content = content[:body.end()] + '\n' + metrika + content[body.end():]
    (out / name).write_text(content.strip() + '\n', encoding='utf-8', newline='\n')


def dump(data):
    return json.dumps(data, ensure_ascii=False, separators=(',', ':')).replace('<', r'\u003c')


for binary in [setup, rollback]:
    digest = hashlib.sha256(binary.read_bytes()).hexdigest()
    checksum = binary.with_name(binary.name + '.sha256')
    if checksum.read_text(encoding='ascii').strip() != digest + '  ' + binary.name:
        raise ValueError(binary.name)
    for item in (binary, checksum):
        shutil.copyfile(item, out / release / item.name)
for asset in ['site.js', 'site.css']:
    shutil.copyfile(here / asset, out / asset)
stylesheet = 'site.css?v=' + hashlib.sha256((out / 'site.css').read_bytes()).hexdigest()[:12]
shutil.copyfile(repo / 'src/ByteDozor.Windows/Assets/Owl.png', out / 'owl.png')
for shot in ('dashboard', 'map', 'live', 'shield', 'speed'):
    shutil.copyfile(repo / 'docs' / version / (shot + '.png'), out / (shot + '.png'))
update = json.loads(setup.with_suffix('.exe.update.json').read_text(encoding='utf-8'))
payload = json.loads(base64.b64decode(update['payload'], validate=True))
notes = json.loads((here / 'release.json').read_text(encoding='utf-8'))
if (payload['Version'] != version or notes['version'] != version or payload['Notes'] != notes['notes']
        or payload['Product'] != 'ByteDozor-win-x64' or payload['Size'] != setup.stat().st_size
        or payload['Sha256'].lower() != hashlib.sha256(setup.read_bytes()).hexdigest()
        or len(base64.b64decode(update['signature'], validate=True)) != 64):
    raise ValueError('Update metadata mismatch')
write('releases/index.json', dump([{'draft': False, 'tag_name': 'v' + version, 'update': update,
      'assets': [{'name': setup.name, 'state': 'uploaded'}]}]))
notice = (repo / 'NOTICE.md').read_text(encoding='utf-8-sig')
write('notice.txt', '\ufeff' + notice +
      '\n\nЛицензии списков\n' + '\n'.join(base + 'feeds/' + key + '-license.txt'
                                             for key in ('phishing', 'nocoin', 'urlhaus')))


def metadata(path, title, description, image, data):
    return f'''<link rel="canonical" href="{base}{path}">
  <meta property="og:locale" content="ru_RU">
  <meta property="og:site_name" content="БайтДозор">
  <meta property="og:type" content="{'article' if path else 'website'}">
  <meta property="og:title" content="{escape(title)}">
  <meta property="og:description" content="{escape(description)}">
  <meta property="og:url" content="{base}{path}">
  <meta property="og:image" content="{base}{image}.png">
  <meta name="twitter:card" content="summary_large_image">
  <script type="application/ld+json">{dump({'@context': 'https://schema.org', '@graph': data})}</script>'''


def links(except_slug=None, prefix=''):
    return '<div class="guides">' + ''.join(
        f'<a href="{prefix}{slug}/">{escape(title)}<span aria-hidden="true">→</span></a>'
        for slug, title, *_ in GUIDES if slug != except_slug) + '</div>'


shield_version, shield_zip = package(repo, out / 'extension')
home = (here / 'index.html').read_text(encoding='utf-8')
title = re.search('<title>(.*?)</title>', home)[1]
description = re.search('name="description" content="(.*?)"', home)[1]
seo = metadata('', title, description, 'dashboard', [
    {'@type': 'WebSite', 'name': 'БайтДозор', 'alternateName': 'ByteDozor', 'url': base, 'inLanguage': 'ru'},
    {'@type': 'SoftwareApplication', 'name': 'БайтДозор', 'url': base, 'inLanguage': 'ru',
     'description': description, 'applicationCategory': 'UtilitiesApplication', 'softwareVersion': version,
     'operatingSystem': 'Windows 10, Windows 11 (x64)', 'screenshot': base + 'dashboard.png',
     'downloadUrl': base + release + setup.name, 'author': {'@type': 'Organization', 'name': 'Hypertech-lab'}}
])
for key, value in dict(version=version, setup=release + setup.name, footer=render_footer(''), stylesheet=stylesheet,
                       extension=shield_zip.relative_to(out).as_posix(), shield_version=shield_version,
                       size=f'{setup.stat().st_size / 1e6:.1f}'.replace('.', ','), seo=seo, guides=links()).items():
    home = home.replace('{{' + key + '}}', value)
if '{{' in home:
    raise ValueError('Unresolved template')
write('index.html', home)
for slug, heading, desc, shot, alt, sections in GUIDES:
    path = slug + '/'
    (out / slug).mkdir(exist_ok=True)
    title = heading + ' — БайтДозор'
    graph = [{'@type': 'TechArticle', 'headline': heading, 'image': base + shot + '.png',
              'author': {'@type': 'Organization', 'name': 'Hypertech-lab'}, 'inLanguage': 'ru',
              'description': desc, 'url': base + path},
             {'@type': 'BreadcrumbList', 'itemListElement': [
                 {'@type': 'ListItem', 'position': 1, 'name': 'БайтДозор', 'item': base},
                 {'@type': 'ListItem', 'position': 2, 'name': heading, 'item': base + path}]}]
    content = ''.join(f'<h2>{escape(h)}</h2><p>{escape(p)}</p>' for h, p in sections)
    if slug == 'blokirovka-reklamy':
        content += '<p class="links"><a href="../#extension">Как скрывать баннеры в поиске Яндекса →</a></p>'
    write(path + 'index.html', f'''<!doctype html>
<html lang="ru"><head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width,initial-scale=1">
  <title>{escape(title)}</title>
  <meta name="description" content="{escape(desc)}">
  {metadata(path, title, desc, shot, graph)}
  <link rel="icon" href="../owl.png">
  <link rel="stylesheet" href="../{stylesheet}">
  <script src="../site.js" defer></script>
</head><body>
<header class="wrap"><a class="brand" href="../"><img src="../owl.png" alt="" width="44" height="44"><span><b>Байт</b>Дозор</span></a>
<a class="version" href="../#release">Скачать <span>↓</span></a></header>
<main class="wrap">
  <div class="reading">
    <a class="eyebrow" href="../#guides">← Все руководства</a>
    <h1>{escape(heading)}</h1><p>{escape(desc)}</p>
    <figure><a href="../{shot}.png"><img src="../{shot}.png" alt="{escape(alt)}"></a>
    <figcaption>{escape(alt)} · демонстрационные данные</figcaption></figure>
    {content}
    <a class="download" href="../#release">Скачать БайтДозор для Windows</a>
  </div>
  <section class="block"><h2>Другие руководства</h2>{links(slug, '../')}</section>
</main>
{render_footer(path)}
</body></html>''')

path = 'licenses/'
(out / path).mkdir(exist_ok=True)
heading = 'Компоненты и лицензии'
title = heading + ' — БайтДозор'
desc = 'Источники данных, библиотеки и списки фильтрации БайтДозора. Авторы и условия использования.'
graph = [{'@type': 'WebPage', 'name': title, 'description': desc, 'url': base + path, 'inLanguage': 'ru'}]
write(path + 'index.html', f'''<!doctype html>
<html lang="ru"><head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width,initial-scale=1">
  <title>{title}</title>
  <meta name="description" content="{desc}">
  {metadata(path, title, desc, 'dashboard', graph)}
  <link rel="icon" href="../owl.png">
  <link rel="stylesheet" href="../{stylesheet}">
</head><body id="top">
<header class="wrap"><a class="brand" href="../"><img src="../owl.png" alt="" width="44" height="44"><span><b>Байт</b>Дозор</span></a>
<a class="version" href="../#release">Скачать <span>↓</span></a></header>
<main class="wrap">
  <div class="reading notices">
    <a class="eyebrow" href="../">← На главную</a>
    <h1>{heading}</h1>
    <p>БайтДозор {version} · Для Windows 10 и 11</p>
    {render_notices(notice)}
  </div>
</main>
{render_footer(path)}
</body></html>''')

write('robots.txt', f'User-agent: *\nAllow: /\nDisallow: /feeds/\nDisallow: /releases/\n\nSitemap: {base}sitemap.xml')
urls = [base] + [base + slug + '/' for slug, *_ in GUIDES] + [base + 'licenses/']
write('sitemap.xml', '<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n' +
      ''.join(f'  <url><loc>{url}</loc></url>\n' for url in urls) + '</urlset>')
print(out)
