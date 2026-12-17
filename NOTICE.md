# Сторонние компоненты

- Доменная база БайтДозора (BrowserDomains.txt.gz, browser-domains.txt) — производный список под [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/). Исходники — The EasyList authors (https://easylist.to/), [EasyList](https://easylist.to/easylist/easylist.txt), [CC BY-SA 3.0](https://easylist.to/pages/licence.html), и [RU AdList](https://github.com/easylist/ruadlist), denis-ovs, Akuma, Radik245, Lain_13, dimisa, [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/). В адаптации оставлены безусловные доменные правила, удалены дубли, публичные суффиксы, служебные адреса и правила, пересекающиеся с распознанными исключениями. Код преобразования — website/browser_domains.py. Лицензия относится к этой базе.

- [QRCoder 1.9.0](https://github.com/codebude/QRCoder) используется для создания QR-кода на компьютере. © Raffael Herrmann и Shane Krueger. Лицензия MIT включена в каталог licenses.
- По запросу пользователя проверка связи направляет запросы к системному DNS, Яндекс DNS, Яндексу, Mail.ru и Selectel. Пользовательские домены из истории трафика в эти запросы не включаются.

- [IEEE Registration Authority, OUI / MA-L](https://standards-oui.ieee.org/oui/oui.csv). Локальная таблица производителей подготовлена 17 декабря 2026 года. В ней оставлены префикс и имя организации, адреса исключены. Название организации относится к владельцу префикса и может отличаться от марки устройства.
- Сервер bytedozor.ru получает списки у их авторов. Клиент загружает дополнительные списки с этого сервера по выбору пользователя. Источники — [Peter Lowe](https://pgl.yoyo.org/adservers/), [NoCoin](https://github.com/hoshsadiq/adblock-nocoin-list) и [URLhaus от abuse.ch](https://urlhaus.abuse.ch/) через [malware-filter](https://malware-filter.gitlab.io/malware-filter/). В установщике этих списков нет.
- Для замера скорости и определения IP программа обращается к [Selectel Speedtest](https://selectel.ru/speedtest/). Программа использует свой алгоритм замера. Страна определяется локально.

- [AdAway default blocklist](https://github.com/AdAway/adaway.github.io/blob/master/hosts.txt), авторы Kicelo, Dominik Schuermann и [участники AdAway](https://github.com/AdAway/adaway.github.io/commits/master), лицензия [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/). Исходный список встроен с указанием авторства. «Щит» исключает localhost, дубликаты, пользовательские исключения и занятые имена, добавляет собственные правила и применяет нулевые адреса для IPv4 и IPv6. Разделение на рекламу и трекеры выполняет БайтДозор.

- [.NET и WPF](https://github.com/dotnet/wpf), [Microsoft.Data.Sqlite](https://github.com/dotnet/efcore), [TraceEvent](https://github.com/microsoft/perfview) и компоненты Microsoft распространяются на условиях соответствующих лицензий. В комплект входят тексты лицензий и уведомления из пакетов времени выполнения. Copyright Microsoft Corporation and .NET Foundation contributors.
- [SQLitePCLRaw](https://github.com/ericsink/SQLitePCL.raw) — Apache License 2.0. Copyright 2014–2024 SourceGear, LLC. Используется библиотека winsqlite3 из Windows.
- IP Geolocation by [DB-IP](https://db-ip.com/db/lite.php). DB-IP Country Lite — [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). База стран DB-IP Country Lite за декабрь 2026 года встроена в программу в исходном виде. Страны определяются локально, без сетевых запросов к DB-IP. Обновление данных происходит вместе с выпуском программы. Программа группирует коды стран и объединяет смежные диапазоны для локальных правил.

- Контуры стран и центры подписей на карте подготовлены из [Natural Earth 1:50m Admin 0](https://www.naturalearthdata.com/), public domain. Геометрия упрощена для отображения в приложении.

- Установщик создан с помощью [Inno Setup](https://jrsoftware.org/), © Jordan Russell и Martijn Laan.

Тексты лицензий сторонних зависимостей находятся в папке licenses.

## DB-IP ASN Lite · December 2026
IP to ASN Lite by DB-IP (https://db-ip.com/db/download/ip-to-asn-lite), CC BY 4.0 https://creativecommons.org/licenses/by/4.0/ . Original CSV.gz.

## Phishing.Database (optional download)
https://github.com/Phishing-Database/Phishing.Database

MIT License

Copyright (c) 2018-2025 Mitchell Krog - github.com/mitchellkrogza
Copyright (c) 2018-2025 Nissar Chababy - github.com/funilrys
Copyright (c) 2018-2025 Phishing.Database Contributors - github.com/Phishing-Database

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

