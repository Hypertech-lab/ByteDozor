const screenImage = document.querySelector('#screen');
const controls = Array.from(document.querySelectorAll('[data-screen]'));
for (const control of controls) {
    control.addEventListener('click', () => {
        for (const item of controls) item.setAttribute('aria-pressed', String(item === control));
        const src = control.dataset.screen + '.png';
        screenImage.src = src;
        screenImage.alt = 'БайтДозор — ' + control.textContent;
        screenImage.parentElement.href = src;
    });
}

// Native modal keeps keyboard focus inside the viewer and restores it on close.
const preview = document.querySelector('a.frame, figure > a');
if (preview && typeof HTMLDialogElement !== 'undefined' && HTMLDialogElement.prototype.showModal) {
    const dialog = document.createElement('dialog');
    dialog.className = 'viewer';
    dialog.setAttribute('aria-label', 'Просмотр снимков БайтДозора');
    dialog.innerHTML = `
        <div class="viewer-toolbar">
            <span aria-live="polite"></span>
            <button class="viewer-zoom" aria-label="Увеличить" title="Увеличить">+</button>
            <button class="viewer-close" aria-label="Закрыть" title="Закрыть (Esc)" autofocus>×</button>
        </div>
        <div class="viewer-stage"><img alt="" draggable="false"></div>
        <button class="viewer-prev" aria-label="Предыдущий снимок">‹</button>
        <button class="viewer-next" aria-label="Следующий снимок">›</button>`;
    document.body.append(dialog);
    preview.setAttribute('aria-haspopup', 'dialog');
    const stage = dialog.querySelector('.viewer-stage');
    const photo = stage.querySelector('img');
    const label = dialog.querySelector('span');
    const zoom = dialog.querySelector('.viewer-zoom');
    const original = preview.querySelector('img');
    const previous = dialog.querySelector('.viewer-prev');
    const next = dialog.querySelector('.viewer-next');
    let start = null;
    let index = 0;

    function magnify(enabled) {
        stage.classList.toggle('magnified', enabled);
        zoom.textContent = enabled ? '−' : '+';
        zoom.title = enabled ? 'Вписать в окно' : 'Увеличить';
        zoom.setAttribute('aria-label', zoom.title);
        stage.scrollLeft = (stage.scrollWidth - stage.clientWidth) / 2;
        stage.scrollTop = (stage.scrollHeight - stage.clientHeight) / 2;
    }
    function display() {
        magnify(false);
        photo.src = preview.href;
        photo.alt = original.alt;
        label.textContent = controls.length
            ? (index + 1) + ' / ' + controls.length + '  ·  ' + controls[index].textContent
            : original.alt;
    }
    function move(step) {
        if (controls.length < 2) return;
        index = (index + step + controls.length) % controls.length;
        controls[index].click();
        display();
    }
    preview.addEventListener('click', event => {
        if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
        event.preventDefault();
        index = controls.findIndex(item => item.getAttribute('aria-pressed') === 'true');
        start = null;
        display();
        dialog.showModal();
        document.documentElement.classList.add('viewing');
        if (photo.animate && !matchMedia('(prefers-reduced-motion: reduce)').matches) {
            const from = original.getBoundingClientRect();
            const to = photo.getBoundingClientRect();
            if (to.width && to.height) {
                const x = from.left + from.width / 2 - to.left - to.width / 2;
                const y = from.top + from.height / 2 - to.top - to.height / 2;
                const scale = Math.min(from.width / to.width, from.height / to.height);
                photo.animate([{transform: `translate(${x}px,${y}px) scale(${scale})`}, {transform: 'none'}],
                              {duration: 250, easing: 'cubic-bezier(.2,.8,.25,1)'});
            }
        }
    });
    dialog.addEventListener('close', () => document.documentElement.classList.remove('viewing'));
    dialog.querySelector('.viewer-close').addEventListener('click', () => dialog.close());
    dialog.addEventListener('click', event => {
        if (event.target === stage || event.target === dialog) dialog.close();
        if (event.target === photo || event.target === zoom) magnify(!stage.classList.contains('magnified'));
    });
    previous.hidden = next.hidden = controls.length < 2;
    previous.addEventListener('click', () => move(-1));
    next.addEventListener('click', () => move(1));
    dialog.addEventListener('keydown', event => {
        if (event.key === 'ArrowLeft' || event.key === 'ArrowRight') {
            event.preventDefault();
            move(event.key === 'ArrowLeft' ? -1 : 1);
        }
    });
    stage.addEventListener('touchstart', event => {
        start = event.touches.length === 1 && !stage.classList.contains('magnified') ? event.touches[0] : null;
    }, {passive: true});
    stage.addEventListener('touchend', event => {
        if (!start || controls.length < 2) return;
        const dx = event.changedTouches[0].clientX - start.clientX;
        const dy = event.changedTouches[0].clientY - start.clientY;
        start = null;
        if (Math.abs(dx) > 50 && Math.abs(dx) > Math.abs(dy)) {
            if (event.cancelable) event.preventDefault();
            move(dx < 0 ? 1 : -1);
        }
    }, {passive: false});
}
