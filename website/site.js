const screenImage = document.querySelector('#screen');
const controls = document.querySelectorAll('[data-screen]');
for (const control of controls) {
    control.addEventListener('click', () => {
        for (const item of controls) item.setAttribute('aria-pressed', String(item === control));
        const src = control.dataset.screen + '.png';
        screenImage.src = src;
        screenImage.alt = 'БайтДозор — ' + control.textContent;
        screenImage.parentElement.href = src;
    });
}
