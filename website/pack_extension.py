"""Build the standalone Chromium extension from an explicit list of public files."""
from hashlib import sha256
import json
from pathlib import Path
import re
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

FILES = ('manifest.json', 'owl.png', 'popup.html', 'popup.css', 'popup.js', 'shield.css', 'shield.js')


def package(repo, folder):
    src = repo / 'extension'
    manifest = json.loads((src / 'manifest.json').read_text(encoding='utf-8'))
    version = manifest['version']
    if not re.fullmatch(r'\d+\.\d+\.\d+', version) or manifest['manifest_version'] != 3:
        raise ValueError('Invalid browser manifest')
    folder.mkdir(parents=True, exist_ok=True)
    target = folder / f'ByteDozor-Shield-{version}.zip'
    with ZipFile(target, 'w') as archive:
        for name in FILES:
            data = (src / name).read_bytes()
            if not name.endswith('.png'):
                data = data.replace(b'\r\n', b'\n')
            entry = ZipInfo(name)
            entry.create_system = 3
            entry.external_attr = 0o100644 << 16
            archive.writestr(entry, data, compress_type=ZIP_DEFLATED, compresslevel=9)
    digest = sha256(target.read_bytes()).hexdigest()
    target.with_suffix('.zip.sha256').write_text(f'{digest}  {target.name}\n', encoding='ascii', newline='\n')
    return version, target


if __name__ == '__main__':
    root = Path(__file__).resolve().parents[1]
    print(package(root, root / 'artifacts' / 'extension')[1].name)
