const toggle = document.querySelector('#enabled');
const count = document.querySelector('#count');
const statusText = document.querySelector('#status');
const pick = document.querySelector('#pick');
const reset = document.querySelector('#reset');
const hint = document.querySelector('#hint');
let tabId;

function update(state) {
    count.textContent = state?.enabled ? state.count : '—';
    statusText.textContent = !toggle.checked ? 'Скрытие рекламы выключено'
        : !state ? 'Обновите вкладку или разрешите доступ к сайту' : 'Скрыто блоков на этой странице';
    pick.disabled = !toggle.checked || !state?.enabled;
    reset.hidden = !state?.manual;
    hint.textContent = state && toggle.checked
        ? 'Ручное скрытие действует до смены адреса или перезагрузки. Для отмены выбора нажмите Esc.'
        : 'Работает на сайтах HTTP и HTTPS с разрешения браузера. Историю не сохраняет.';
}

async function request(type = 'status') {
    let state;
    try {
        if (tabId !== undefined) state = await chrome.tabs.sendMessage(tabId, {type, enabled:toggle.checked});
    } catch { /* No content script on this page. */ }
    if (type === 'pick' && state?.enabled) window.close();
    else update(state);
}

toggle.addEventListener('change', async () => {
    toggle.disabled = true;
    try {
        await chrome.storage.local.set({enabled: toggle.checked});
        await request('configure');
    } finally { toggle.disabled = false; }
});
pick.addEventListener('click', () => request('pick'));
reset.addEventListener('click', () => request('reset'));

(async () => {
    const state = await chrome.storage.local.get({enabled: true});
    toggle.checked = state.enabled;
    const [tab] = await chrome.tabs.query({active:true, currentWindow:true});
    tabId = tab?.id;
    toggle.disabled = false;
    await request();
})();
