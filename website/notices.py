"""Render the project's attribution file without changing the bundled notices."""
from html import escape
import re


def inline(text):
    # Accept only HTTPS links. No raw HTML or embedded resources.
    return re.sub(r'\[([^\]]+)\]\((https://[^\s)]+)\)|(https://[^\s)]+)',
                  lambda m: f'<a href="{m[2] or m[3]}">{m[1] or m[3]}</a>', escape(text))


def render_notices(text):
    intro, license_text = text.split('\nMIT License\n', 1)
    groups = {
        'Списки Щита': ('Доменная база', '[AdAway', 'Сервер bytedozor.ru', 'Phishing.Database'),
        'Карты и справочники': ('IP Geolocation', 'DB-IP ASN', '[IEEE', 'Контуры стран'),
        'Проверка связи': ('По запросу', 'Для замера'),
        'Библиотеки и установщик': ()
    }
    sections = {key: [] for key in groups}
    for item in re.split(r'(?m)^(?:- |## )', intro)[1:]:
        group = next((key for key, starts in groups.items() if item.startswith(starts)),
                     'Библиотеки и установщик')
        paragraphs = item.strip().split('\n\n')
        sections[group].append(''.join(f'<p>{inline(p)}</p>' for p in paragraphs))
    result = []
    for name, items in sections.items():
        result.append(f'<section><h2>{name}</h2>' + ''.join(items))
        if name == 'Списки Щита':
            result.append('<div class="links">' + ''.join(
                f'<a href="../feeds/{slug}-license.txt">Лицензия {label}</a>'
                for slug, label in [('nocoin', 'NoCoin'), ('urlhaus', 'URLhaus')]) + '</div>')
            result.append('<details><summary>Лицензия MIT для Phishing.Database</summary>'
                          f'<pre lang="en">MIT License\n{escape(license_text.strip())}</pre></details>')
        result.append('</section>')
    return '\n'.join(result)
