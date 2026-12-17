"""Install a staged build as the site owner. Keep feeds and previous versions intact."""
import hashlib
import base64
import json
import os
from pathlib import Path
import re
import shutil
import sys
import tempfile
from xml.etree import ElementTree as ET

stage, root = [Path(arg).resolve(strict=True) for arg in sys.argv[1:]]
catalog = Path('releases/index.json')
entry, = json.loads((stage / catalog).read_text())
tag = entry['tag_name']
if not re.fullmatch(r'v\d+\.\d+\.\d+', tag):
    raise ValueError(tag)
setup = 'ByteDozor-Setup-' + tag[1:] + '.exe'
if entry['draft'] or entry['assets'] != [{'name': setup, 'state': 'uploaded'}]:
    raise ValueError('Invalid release index')
payload = json.loads(base64.b64decode(entry['update']['payload'], validate=True))
if (payload['Version'] != tag[1:] or payload['Product'] != 'ByteDozor-win-x64'
        or len(base64.b64decode(entry['update']['signature'], validate=True)) != 64):
    raise ValueError('Invalid update metadata')
if (root / catalog).exists():
    previous = json.loads((root / catalog).read_text())[0]['tag_name']
    if tuple(map(int, previous[1:].split('.'))) > tuple(map(int, tag[1:].split('.'))):
        raise ValueError('Refusing to downgrade the live site')

files = []
zip_links = re.findall(r'href="(extension/ByteDozor-Shield-\d+\.\d+\.\d+\.zip)"',
                        (stage / 'index.html').read_text(encoding='utf-8'))
if len(zip_links) != 1:
    raise ValueError('Missing extension archive')
archive = Path(zip_links[0])
signature = archive.with_suffix('.zip.sha256')
digest = hashlib.sha256((stage / archive).read_bytes()).hexdigest()
if (stage / signature).read_text().strip() != digest + '  ' + archive.name:
    raise ValueError('Wrong extension checksum')
if (root / archive).exists() and hashlib.sha256((root / archive).read_bytes()).hexdigest() != digest:
    raise ValueError('Extension version already exists with different content')
files.extend([archive, signature])
for name in (setup, 'ByteDozor-Rollback-0.15.0.exe'):
    binary = Path('releases', tag, name)
    checksum = binary.with_suffix('.exe.sha256')
    digest = hashlib.sha256((stage / binary).read_bytes()).hexdigest()
    if name == setup and (payload['Sha256'].lower() != digest or payload['Size'] != (stage / binary).stat().st_size):
        raise ValueError('Installer differs from update metadata')
    if (stage / checksum).read_text().strip() != digest + '  ' + name:
        raise ValueError(name)
    if (root / binary).exists() and hashlib.sha256((root / binary).read_bytes()).hexdigest() != digest:
        raise ValueError('Existing version differs')
    files.extend([binary, checksum])
files.extend(map(Path, ('owl.png', 'dashboard.png', 'map.png', 'live.png', 'shield.png', 'speed.png',
                        'site.css', 'site.js', 'robots.txt', 'notice.txt')))
for item in ET.parse(stage / 'sitemap.xml').findall('.//{*}loc'):
    if item.text == 'https://bytedozor.ru/':
        continue
    slug = re.fullmatch(r'https://bytedozor\.ru/([a-z0-9-]+)/', item.text)[1]
    files.append(Path(slug, 'index.html'))
files.extend([Path('sitemap.xml'), Path('index.html'), catalog])
for file in files:
    if not (stage / file).is_file() or not (root / file).resolve().is_relative_to(root):
        raise ValueError(file)
for file in files:
    target = root / file
    target.parent.mkdir(parents=True, exist_ok=True, mode=0o755)
    with tempfile.NamedTemporaryFile(dir=target.parent, delete=False) as tmp:
        with (stage / file).open('rb') as src:
            shutil.copyfileobj(src, tmp)
    os.chmod(tmp.name, 0o644)
    os.replace(tmp.name, target)
print(tag, len(files), 'files published')
