using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
namespace ByteDozor.Windows;

internal static class Labels
{
    internal static bool English;
    private const string DictionaryText="""
Центр управления|Control center
Сохранить PNG|Save PNG
Интернет в цифрах|Internet usage
Топ приложений|Top apps
Все страны|All countries
Всего за месяц|Monthly total
Реклама и прочее|Ads and other
Обновлено|Updated
трафика|of traffic
Не удалось обновить данные|Refresh failed
За этот месяц данных пока нет|No data for this month yet
Пока нет данных по странам|No country data yet
Выберите страну на карте, чтобы увидеть её приложения|Select a country to see its apps
Выбрана страна. Нажмите ещё раз, чтобы снять фильтр|Click the country again to clear the filter
Без локальной сети  ·  Карта Natural Earth|Excludes LAN  ·  Map by Natural Earth
Изображение сохранено|Image saved
Умный дозор|Insights
Хранить смены IP до 30 дней|Keep IP changes for up to 30 days
Очистить|Clear
Стабильность связи|Connection stability
Проверить сейчас|Test now
Сети и лимиты|Networks and limits
Профиль|Profile
Тип|Type
Расход|Usage
Лимит, ГБ|Limit, GB
Сохранить лимит|Save limit
0 отключает уведомления|0 disables alerts
Пауза 5 мин|Pause 5 min
15 мин|15 min
30 мин|30 min
Возобновить|Resume
Расширенный список трекеров|Extended tracker list
Предупреждать о фишинговых доменах|Warn about phishing domains
Семейное расписание|Family schedule
Соцсети|Social networks
Видео|Video
Игры|Games
Ограничить интернет для приложения|Restrict app access
Убрать|Remove
Закрыть с|Block from
до|to
Применить защиту|Apply protection
На 10 минут|For 10 minutes
Разрешить выбранный|Allow selected
Журнал блокировок на этот сеанс|Log blocks in this session
Последние 60 ответов. При отключении список очищается.|Last 60 replies. Disabling logging clears this list.
Время|Time
Домен|Domain
Фоновые загрузки за сеанс|Background downloads this session
Ресурсы компьютера|System resources
Программа|Program
ОЗУ|RAM
Диск|Disk
Предлагать режим при запуске известных игр|Suggest game mode for known games
Показывать виджет поверх окон|Show overlay
Скрыть обычные уведомления БайтДозора|Mute regular notifications
Повысить сетевой приоритет игры через QoS Windows|Raise the game's network priority with Windows QoS
Выбрать свою игру|Choose game
Сбросить|Reset
Выбрать фоновую программу|Select background app
Сохранить|Save
Включить режим|Start game mode
Виджет рабочего стола|Desktop widget
Показывать поверх окон|Always on top
Непрозрачность|Opacity
Масштаб|Scale
Уведомления и обновления|Notifications and updates
Сохранить настройки|Save settings
Отмена|Cancel
Настройки учёта|Usage settings
Зарубежный трафик, ГБ в месяц|International traffic, GB per month
День начала периода (1–28)|Cycle start day (1–28)
Цена 1 ГБ зарубежного трафика в ₽ (0 — скрыть)|International price in ₽/GB (0 hides costs)
Ночная|Night
Светлая|Light
Тема оформления|Theme
Проверять обновления при запуске и каждые 6 часов|Check for updates at startup and every 6 hours
Показывать ночной отчёт после 07:00|Show overnight usage after 07:00
Показывать скорость при наведении на сову в трее|Show speed in the tray tooltip
Скрыть IP в шапке и отключить просмотр адресов в эфире|Hide IP and disable live address display
При закрытии сворачивать окно в трей|Minimize to tray on close
Уведомлять о новых зарубежных странах у программ|Notify of new international destinations per app
Показывать внешний IP через Selectel и страну по локальной базе|Show public IP via Selectel and country from the offline database
Отдача программы во всех сетях|App upload across networks
Применить QoS…|Apply QoS…
Снять QoS…|Remove QoS…
Исключить из блокировок БайтДозор|Exclude from blocking
Проверить и заблокировать зарубежные подключения…|Review and block international connections…
Правила брандмауэра|Firewall rules
Показать|Show
Снять все правила БайтДозор|Remove all ByteDozor rules
Мой дозор|My watch
Сводка|Overview
Карта|Map
Ночной дозор|Overnight
Связь|Connection
Профили|Profiles
Система|System
Щит|Shield
Что изменилось сегодня|Changes today
Где можно сэкономить|Ways to save
Зарубежный трафик за 35 дней|International usage over 35 days
Сегодня|Today
7 дней|7 days
30 дней|30 days
По странам|By country
↓ Приём|↓ Download
↑ Отдача|↑ Upload
Зарубежный|International
Всего|Total
Проверить связь|Test connection
Качество связи|Connection quality
Расписание|Schedule
Применить|Apply
Замерить загрузку · 10 МБ|Test download · 10 MB
Проверить отдачу на сайте Selectel|Test upload on Selectel
Устройства рядом|Nearby devices
Очистить журнал…|Clear history…
Копировать отчёт|Copy report
Журнал проверок|Test history
Местное время|Local time
Результат|Result
ICMP · ответы|ICMP replies
Сетевые адаптеры|Network adapters
Адаптер|Adapter
За сеанс|Session
Изменения сети за сеанс|Network changes this session
Экономия|Savings
Игра|Game
Работа|Work
Мобильная сеть|Mobile network
Ограничить зарубежные подключения|Restrict international access
Сохранить подборку|Save selection
Включить…|Enable…
Снять профиль…|Remove profile…
Обновления|Updates
Проверить версию|Check version
Открыть выпуски на bytedozor.ru|View releases on bytedozor.ru
Резервная копия|Backup
Создать копию|Create backup
Запуск при входе в Windows|Launch at sign-in
Включить автозапуск…|Enable startup…
Отключить автозапуск|Disable startup
Включить защиту|Enable protection
Блокировок сегодня|Blocked today
За этот месяц|This month
Трекеры за день ≈|Trackers today ≈
Убрать старый блок БайтДозора из hosts|Remove legacy ByteDozor entries from hosts
Обновить базу|Update lists
Базы рекламы|Ad blocking lists
EasyList и RU AdList — блокировать рекламные домены и их поддомены|EasyList and RU AdList — block advertising domains and their subdomains
Проверять обновления раз в сутки при включённой защите|Update daily while protection is active
Всегда разрешать|Always allow
Блокировать дополнительно|Also block
Проверить домен|Check domain
Мини|Mini
Все программы|All programs
Обнулить замер|Reset sample
В эфире|Live
60 с|60 s
Поиск|Search
Приложения|Applications
Адреса и порты|Addresses and ports
Только зарубежный|International only
Приложение|Application
Удалённый IP|Remote IP
Страна|Country
За замер|Sample
Весь трафик|All traffic
Россия|Russia
Локальный|Local
Не определён|Unknown
За выбранный период|Selected period
Изменение расхода|Change in usage
Больше всего трафика|Top usage
Новые|New
↓ Получено|↓ Received
↑ Отдано|↑ Sent
Ранее|Previous
Разница|Difference
Лимит и правила|Limit and rules
Выберите период|Select period
Начало|Start
Конец|End
Разобрать расход|Analyze usage
Копировать путь|Copy path
Завершить процесс…|End process…
Запустить|Start
Остановить|Stop
Остановлен|Stopped
Сбор трафика|Monitoring
Проверить|Check
Настройки|Settings
В трей|To tray
Подготовка…|Preparing…
Разбор|Report
Зарубежный трафик|International traffic
Изменить|Edit
Лимит за месяц|Monthly limit
Этот месяц|This month
Вся история|All time
Вчера|Yesterday
Прошлый месяц|Last month
По лимиту|Billing cycle
Прошлая неделя|Last week
Выбрать даты…|Custom dates…
С зарубежным трафиком|International traffic
Страны и направления|Destinations
↑ Отпр.|↑ Sent
↓ Пол.|↓ Received
Все приложения|All applications
Центр|Center
Выключен|Off
Внешний IP|Public IP
Мои сети|My networks
Защита|Protection
Ресурсы|Resources
Игровой режим|Game mode
Виджет и система|Widget & system
Щит и проверка|Shield & checks
Скорость|Speed
Домашняя сеть|Home network
Уведомления|Notifications
3D-глобус|3D globe
Проверка браузера|Browser test
Проверить браузер|Test browser
Копировать ссылку|Copy link
Подписки|Subscriptions
Применить и обновить|Apply and update
Временное исключение|Temporary exception
Разрешить на 10 минут|Allow for 10 minutes
Диагностика|Diagnostics
Проверить и исправить|Check and repair
Скорость интернета|Internet speed
Тариф, Мбит/с|Plan, Mbps
Начать замер|Start test
История по дням и часам|History by date and time
Отчёт для провайдера|Provider report
Обновить сейчас|Refresh now
Знакомые устройства|Known devices
Задать имя|Rename
Имя|Name
Производитель|Vendor
Впервые|First seen
Замечено|Last seen
Визиты|Visits
Центр уведомлений|Notification center
Очистить историю|Clear history
Раздел|Category
Событие|Event
Описание|Details
Лимиты интернета|Internet limits
День, ГБ|Day, GB
Неделя|Week
Месяц|Month
Сохранить лимиты и цену|Save limits and price
Расписание программ|App schedule
Выбрать программу|Select program
Снять|Remove
Самые затратные программы|Most expensive apps
География интернета|Internet geography
Вращение / пауза|Rotate / pause
Программы страны|Apps by country
Ограничить весь зарубежный трафик|Block all international traffic
Снять ограничение|Unblock
Профиль игры|Game profile
История сессий|Session history
Внешний вид|Appearance
Тема|Theme
Акцент|Accent
Язык|Language
Масштаб главной страницы|Dashboard scale
Компактная главная страница|Compact dashboard
Мини-график приёма и передачи вместо значка в трее|Show a traffic chart in the tray
Вернуть порядок карточек|Reset card order
Проверять кэш раз в минуту и сообщать о новых устройствах|Read neighbor cache every minute and notify of new devices
Только при раздаче с телефона, весь день|Mobile hotspot only, all day
Настройки сохранены.|Settings saved.
Пауза|Paused
Завершить режим|End game mode
Сетевой экран|Firewall
Анализ трафика|Traffic insights
Диагностика сети|Network diagnostics
Приватность|Privacy
Телефон|Phone
Обслуживание|Maintenance
Фильтры Щита|Shield filters
↓ / ↑ Мбит/с|↓ / ↑ Mbps
₽ / ГБ за рубеж|₽ / GB abroad
0 Б|0 B
Автозагрузка|Startup
Автоматически включать сохранённый профиль при обнаружении|Start the saved profile when this game appears
Автоматический анализ|Automatic analysis
Аналитика|Analytics
Без маркировки|Unmarked
Без ответа|No response
Блокировать|Block
Блокировки за 30 дней|Blocks in 30 days
Буфер обмена занят.|Clipboard busy.
Вернуть настройки|Restore settings
Восстановить сейчас|Restore now
Выберите один из запущенных процессов|Select a running process
Выберите программу или запрос из списка.|Select a program or pending request.
Выбрать EXE|Choose EXE
Выполняется…|Working…
Высокий · AF41|High · AF41
Готово.|Done.
График FPS и пинга|FPS and ping chart
Дата|Date
Длительность|Duration
Ежедневные и еженедельные отчёты в уведомлениях|Daily and weekly reports in notifications
Заблокировать|Block access
Завершить процесс|End process
Завершить процесс?|End process?
Закрыть доступ|Stop sharing
Запрашивать решение при обнаружении новой программы|Ask when a new app is detected
Запустите проверку, чтобы сравнить ответы DNS и HTTPS.|Run a test to compare DNS and HTTPS responses.
Игровой режим включён.|Game mode enabled.
Изменение режима…|Switching mode…
Изменения отменены.|Changes canceled.
Измеряем задержку, приём и передачу…|Testing latency, download and upload…
Импорт настроек|Import settings
История сбоев и восстановления|Outages and recovery
Как работает сопряжение|Pairing instructions
Камера|Camera
Камера, микрофон и автозагрузка|Camera, microphone and startup
Компонент|Component
Лимит обновлён.|Limit updated.
Локальный обмен TCP и UDP, база истории, правила доступа и прокси Windows.|Loopback TCP and UDP, history, access rules and Windows proxy.
Маски поддоменов, по одной на строку. Например, *.ads.example. Сам корневой домен не блокируется.|One wildcard per line, e.g. *.ads.example. The root domain stays available.
Мбит/с (0 — без лимита)|Mbps (0 for unlimited)
Микрофон|Microphone
Назначение|Destination
Недоступен|Unavailable
Нет данных за выбранный период|No data for this period
Нет доступных событий DXGI.|No DXGI events available.
Новые подключения|New connections
Обе даты входят в отчёт. За один день график покажет часы.|Both dates are included. A single day shows hourly values.
Обновить|Refresh
Обновление и возврат|Update and rollback
Обновлять ежедневно|Daily updates
Обычный расход и отклонения|Usage compared to baseline
Ограничения сняты.|Restrictions removed.
Определяем…|Detecting…
Отключено в режиме презентации.|Disabled in presentation mode.
Отменено.|Canceled.
Отправлено|Sent
Получено|Received
Оценка по приросту загрузок вне активного окна каждые 12 секунд.|Estimated from transfers outside the active window every 12 seconds.
Ошибка запуска. Проверьте журнал.|Startup failed. See log.
Панель выключена.|Sharing is off.
Пауза на 60 секунд|Pause for 60 seconds
Пик CPU / GPU|Peak CPU / GPU
Пинг / Δ мс|Ping / jitter ms
Пинг от 150 мс, падение потока загрузки и крупные загрузки от 1 ГБ|Alert for ping over 150 ms, speed drops and downloads over 1 GB
Подождите…|Please wait…
Подписки и исключения|Lists and exceptions
Подробности|Details
Подробный виджет|Detailed widget
Пока нет данных|No data yet
Показатели игры недоступны|No game data
Показать записи|Show records
Показать правила|Show rules
Показывать сову на рабочем столе|Show desktop owl
Полупрозрачное главное окно|Translucent main window
Поминутная история|Minute history
Правила не запрашивались|Rules not loaded
Правило для программы|Application rule
Предупреждать о всплесках отправки|Alert on upload spikes
Применить срок|Apply retention
Применить фильтры|Apply filters
Проверить адрес|Check address
Проверить и обновить|Check and update
Проверить подписи|Verify signatures
Проверить сеть|Run diagnostics
Проверяем выпуски…|Checking releases…
Проверять обновления при запуске и устанавливать подписанные при выходе|Check at startup and install signed releases on exit
Проверять связь с yandex.ru раз в минуту во время игры|Test yandex.ru once a minute during the game
Проверяю…|Checking…
Процесс будет завершён принудительно. Несохранённые изменения могут быть потеряны.|The process will be forced to close. Unsaved changes may be lost.
Путь|Path
Путь к программе|Program path
Разрешить всегда|Always allow
Разрешить до выхода|Allow this session
Режим презентации · скрывать адреса и отключать панель телефона|Presentation mode · hide addresses and stop phone access
Резервная копия и перенос|Backup and transfer
С|From
Сайт не работает|Site troubleshooting
Сбросить решения|Reset permissions
Сведения скрыты в приватном режиме.|Hidden in privacy mode.
Светлая тема с 07:00 до 20:00|Light theme from 07:00 to 20:00
Сводка браузеров за сеанс основана на User-Agent. Для некоторых запросов браузер определить нельзя.|Session counts use the User-Agent header. Some clients do not identify themselves.
Скопировано|Copied
Снять выбранное|Remove selected
Снять правила для этого EXE|Remove rules for this EXE
Собственные фильтры|Custom filters
Создать QR-код|Generate QR code
Сообщать о новых сетевых программах без подписи|Notify about new unsigned network apps
Состояние|Status
Сохранить отчёт|Save report
Статус|Status
Стоимость|Cost
Стриминг · скрыть обычные уведомления и показывать скорость отдачи|Streaming · mute notifications and show upload speed
Тариф|Plan
Телеметрия|Telemetry
Телефон в домашней сети|Phone on your home network
Укажите обе даты.|Select both dates.
Установлена актуальная версия.|You have the latest version.
Фоновый · CS1|Background · CS1
Хранение истории|History retention
Щит недоступен|Shield unavailable
Экспорт настроек|Export settings
Экстренная пауза|Emergency pause
FPS ср. / мин.|Avg / min FPS
Частная|Private
Общедоступная|Public
Все сети|All networks
Все адреса|All addresses
Все события|All events
Сеть|Network
Лимиты|Limits
Программы|Programs
Устройства|Devices
Отчёты|Reports
Тёмная|Dark
Мята|Mint
Голубой|Blue
Сирень|Lilac
Янтарь|Amber
Роза|Rose
Классика|Classic
Лёд|Ice
Текущий месяц|Current month
Без ограничения|Unlimited
90 дней|90 days
180 дней|180 days
365 дней|365 days
Ожидаем запуска игры|Waiting for a game
Автоматическое распознавание|Automatic detection
Фоновые программы без ограничений|No limits on background apps
Нет новых программ|No new apps
Замеров пока нет|No results yet
БайтДозор — Центр управления|ByteDozor — Control center
БайтДозор — монитор трафика|ByteDozor — Network monitor
F11 · полный экран. Esc · выход. Перетаскивайте карточки трафика мышью. Нажмите на сову, чтобы открыть рекомендации.|F11 enters full screen. Esc exits. Drag usage cards to reorder. Select the owl for tips.
Запрос появляется после первого обнаруженного обмена. Решение влияет на следующие подключения. Разрешение отключает запросы БайтДозора и сохраняет другие правила Windows.|A prompt follows the first detected transfer. Rules affect future connections. Allowing an app silences prompts and preserves other Windows rules.
На 60 секунд заблокировать исходящие интернет-подключения всех программ. Не используйте во время удалённого управления компьютером.|Block outbound Internet connections for 60 seconds. Avoid this during remote access.
До трёх HTTPS-ссылок на списки доменов или hosts. Загрузка только с российских IP по встроенной базе. Не указывайте ссылки с ключами доступа.|Up to three HTTPS URLs for domain or hosts lists. Russian IPs only, according to the offline database. Never include access tokens.
Только для доверенной сети. Панель доступна до 30 минут, пока открыт Центр. БайтДозор не создаёт разрешающих правил брандмауэра. Выберите локальный адрес компьютера.|Use a trusted network. The panel runs for up to 30 minutes with this window open. No incoming firewall exceptions are created. Choose your local address.
Отсканируйте код обычной камерой. Сертификат создаётся для одного сеанса, поэтому браузер может показать предупреждение. Не устанавливайте сертификат в систему. Подтвердите устройство на компьютере. При перезагрузке страницы понадобится новый код.|Scan with your camera. Browsers may warn about the temporary certificate. Do not install it. Confirm the phone on the computer. Reloading requires a new code.
Поминутная статистика хранится семь дней. Срок основной истории можно ограничить. Перед первой очисткой создаётся копия.|Minute history is kept for seven days. You can limit total history. A backup is made before the first cleanup.
Копия включает базу трафика и настройки. Файл переноса содержит настройки, пути программ и списки Щита. Храните его в защищённом месте.|Backups include usage and settings. The transfer file contains preferences, app paths and filter lists. Store it securely.
Для возврата на 0.15.0 используйте мастер ByteDozor-Rollback-0.15.0.exe из выпуска вашей версии. Сохраните настройки заранее. Новые функции не будут доступны в предыдущей версии.|To return to 0.15.0, back up your settings and run ByteDozor-Rollback-0.15.0.exe from your installed release. New features will be unavailable.
""";
    private static readonly Dictionary<string,string> dictionary=DictionaryText.Split('\n').Select(row=>row.Trim().Split('|')).ToDictionary(x=>x[0],x=>x[1]);
    private static readonly Dictionary<string,string> russian=dictionary.DistinctBy(x=>x.Value).ToDictionary(x=>x.Value,x=>x.Key);
    internal static string T(string text)=>English?dictionary.GetValueOrDefault(text,text):text;
    private sealed class LabelValue:System.Windows.Data.IValueConverter
    {
        public object Convert(object value,Type target,object parameter,System.Globalization.CultureInfo culture)
        {
            if(value is not string s)return value;
            if(English && s.Length>5 && s[^5..^2]==" · " && s[^2..].All(char.IsAsciiLetter))
                try{return new System.Globalization.RegionInfo(s[^2..]).EnglishName+s[^5..];}catch(ArgumentException){}
            return T(s);
        }
        public object ConvertBack(object value,Type target,object parameter,System.Globalization.CultureInfo culture)=>System.Windows.Data.Binding.DoNothing;
    }
    internal static void Apply(DependencyObject parent,bool en)
    {
        string Translate(string value)=>(en?dictionary:russian).GetValueOrDefault(value,value);
        if(parent is Window window)window.Title=Translate(window.Title);
        if(parent is ComboBox combo && combo.ItemsSource is string[])
        {
            if(en)
            {
                var text=new FrameworkElementFactory(typeof(TextBlock));
                text.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
                text.SetValue(TextBlock.TextWrappingProperty,TextWrapping.NoWrap);
                text.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding{Converter=new LabelValue()});
                combo.ItemTemplate=new DataTemplate{VisualTree=text};
            }
            else combo.ClearValue(ItemsControl.ItemTemplateProperty);
            return;
        }
        if(parent is TextBlock t)
        {
            if(t.Inlines.Count<=1 && !System.Windows.Data.BindingOperations.IsDataBound(t,TextBlock.TextProperty) && Translate(t.Text) is string translated && translated!=t.Text)t.Text=translated;
            return;
        }
        if(parent is DataGrid grid)
        {
            foreach(var c in grid.Columns)if(c.Header is string header)c.Header=Translate(header);
            return;
        }
        if(parent is TextBox || parent is ListBox)return;
        if(parent is ContentControl box && box.Content is string content && (box is ButtonBase || box is ComboBoxItem))
        {box.Content=Translate(content);return;}
        foreach(var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>().ToArray())Apply(child,en);
    }
}
