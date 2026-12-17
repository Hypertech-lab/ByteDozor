// Node 20+ with jsdom 26. Run from the repository root.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const {JSDOM} = require('jsdom');
const read = name => fs.readFileSync('extension/' + name, 'utf8');
const manifest = JSON.parse(read('manifest.json'));
assert.equal(manifest.manifest_version, 3);
assert.deepEqual(manifest.permissions, ['storage']);
assert(!manifest.host_permissions && !manifest.background);
assert.deepEqual(manifest.content_scripts[0].matches, ['https://*/*','http://*/*']);
assert(!/fetch\(|XMLHttpRequest|sendBeacon|WebSocket/.test(read('shield.js') + read('popup.js')));
const page = '<form><label>Реклама</label></form><div class="content__left"><ul id="search-result">' +
    '<li class="serp-item" id="first"><h2>Реклама</h2><div class="OrganicText"><span>Реклама</span></div></li>' +
    '<li class="serp-item" id="promo"><div><b>Может заинтересовать</b><span>ре<span>кла</span>ма</span></div>' +
    '<a href="/offer">Предложение</a></li>' +
    '<li class="serp-item" id="title"><h2>Может заинтересовать</h2><a href="/topic">Тема</a></li>' +
    '<li class="serp-item" id="direct"><div class="RsyaOrganic"></div></li>' +
    '<li class="serp-item" id="label"><span class="AdvLabel"></span></li>' +
    '<li class="serp-item" id="last"><a href="/organic">Найденный сайт</a></li></ul></div>' +
    '<aside class="content__right"><section id="banner"><video muted></video><div><span>Реклама</span>' +
    '<a href="/example">Узнать больше</a></div></section><article id="weather"><img><a>Погода</a></article></aside>';
const wait = (ms = 0) => new Promise(resolve => setTimeout(resolve, ms));
async function run(host) {
    const url = 'https://' + host + '/search/?text=test';
    const dom = new JSDOM('<style>' + read('shield.css') + '</style><body>' + page, {url, runScripts:'outside-only'});
    const win = dom.window;
    const doc = win.document;
    const q = s => doc.querySelector(s);
    let receive, changed, enabled = true;
    const storage = {
        onChanged:{addListener: fn => {changed = fn;}},
        local:{
            get: (_, fn) => fn ? fn({enabled}) : Promise.resolve({enabled}),
            set: async data => {
                assert.deepEqual(Object.keys(data), ['enabled']);
                enabled = data.enabled;
                changed({enabled: {newValue: enabled}}, 'local');
            }
        }
    };
    win.chrome = {storage,runtime:{id:'local',onMessage:{addListener: fn => {receive = fn;}}}};
    win.eval(read('shield.js'));
    const message = (type, extra = {}) => {
        let answer;
        receive({type, ...extra}, {id:'local'}, value => {answer = value;});
        return answer;
    };
    const hidden = id => win.getComputedStyle(q('#'+id)).display === 'none';
    for (const ad of ['banner','promo','direct','label']) assert(hidden(ad),ad);
    for (const ok of ['search-result','weather','title','first','last']) assert(!hidden(ok),ok);
    assert(!q('aside').hasAttribute('data-bytedozor-hidden'));
    assert.equal(message('status').count,4);
    const unusual = doc.createElement('section');
    unusual.id = 'unusual';
    unusual.innerHTML = '<div><video></video><div><span>Реклама</span><button>Узнать больше</button></div></div>';
    doc.body.append(unusual);
    await wait(220);
    assert(unusual.firstElementChild.hasAttribute('data-bytedozor-hidden'));
    unusual.remove();
    q('#last').innerHTML = '<div class="OrganicSubtitle"><span>Ре\u200bклaма</span></div>';
    await wait(220);
    assert(hidden('last'));
    q('#last').innerHTML = '<a href="/organic">Найденный сайт</a>';
    await wait(220);
    assert(!hidden('last'));
    message('pick');
    win.dispatchEvent(new win.KeyboardEvent('keydown', {key:'Escape'}));
    assert(!q('[data-bytedozor-prompt]'));
    message('pick');
    const link = q('#last a');
    link.dispatchEvent(new win.MouseEvent('mouseover',{bubbles:true}));
    assert(q('#last').hasAttribute('data-bytedozor-select'));
    assert(!link.dispatchEvent(new win.MouseEvent('click',{cancelable:true,bubbles:true})));
    assert(hidden('last'));
    assert.equal(message('status').manual,1);
    message('reset');
    assert(!hidden('last'));
    message('pick');
    link.click();
    win.history.pushState({},'', '/search/?text=another');
    q('#first').append('!');
    await wait(220);
    assert(!hidden('last'));
    const popup = new JSDOM(read('popup.html'),{runScripts:'outside-only'});
    const ui = selector => popup.window.document.querySelector(selector);
    popup.window.chrome = {storage,tabs:{
        query:async () => [{id:123}],
        sendMessage: async (id, data) => {assert.equal(id,123);return message(data.type,data);}
    }};
    popup.window.eval(read('popup.js'));
    await wait();
    assert.equal(ui('#count').textContent,'4');
    ui('#enabled').click();
    await wait();
    assert(!enabled && !q('[data-bytedozor-hidden]'));
    ui('#enabled').click();
    await wait();
    assert(enabled && hidden('banner'));
    win.history.pushState({},'', '/maps/');
    win.dispatchEvent(new win.Event('popstate'));
    await wait(220);
    assert(!q('[data-bytedozor-hidden]'));
    popup.window.close();
    win.close();
    console.log('PASS',host,'banner, recommendations, organic results, updates, picker, reset, navigation, popup and toggle');
}
async function generic(url) {
    const dom = new JSDOM('<style>'+read('shield.css')+'</style><body><main><h1>Реклама</h1>'+
        '<article class="Mkb"><a href="/yabs/">Обычная статья</a></article>'+
        '<form class="ad-slot"><input></form><div class="ad-container"><textarea></textarea></div>'+
        '<div id="adfox_123"></div><ins class="adsbygoogle"></ins>'+
        '<iframe src="https://ads.doubleclick.net/banner"></iframe>'+
        '<iframe src="https://doubleclick.net.example.org/"></iframe>'+
        '<article id="promo"><b class="sponsored-label">Sponsored</b><img><a>Visit</a></article>'+
        '<article id="story"><span>Реклама</span><a>Новости</a></article></main>',{url,runScripts:'outside-only'});
    const w=dom.window, doc=w.document;
    let listener;
    w.chrome={storage:{local:{get:(_,cb)=>cb({enabled:true})},onChanged:{addListener(){}}},
        runtime:{id:'test',onMessage:{addListener:fn=>{listener=fn;}}}};
    w.eval(read('shield.js'));
    const marked=()=>[...doc.querySelectorAll('[data-bytedozor-hidden]')].map(n=>n.id || n.tagName);
    assert.deepEqual(marked(),['adfox_123','INS','IFRAME','promo']);
    assert(!doc.querySelectorAll('iframe')[1].hasAttribute('data-bytedozor-hidden'));
    const node=doc.createElement('div');
    doc.body.append(node);
    node.dataset.adSlot='123';
    await wait(230);
    assert.equal(marked().length,5);
    delete node.dataset.adSlot;
    await wait(230);
    assert.equal(marked().length,4);
    const send = data=>listener(data,{id:'test'},()=>{});
    send({type:'pick'});doc.querySelector('#story a').click();
    assert(marked().includes('story'));
    send({type:'configure',enabled:false});
    assert.equal(marked().length,0);
    w.close();
    console.log('PASS',url,'slots, frames, labels, organic content, dynamic changes, picker and switch');
}
(async () => {
    for (const host of ['yandex.ru','ya.ru']) await run(host);
    for (const url of ['https://news.example.org/search/','http://shop.example.org/','https://yandex.ru/maps/']) await generic(url);
})().catch(e => {console.error(e);process.exitCode=1;});
