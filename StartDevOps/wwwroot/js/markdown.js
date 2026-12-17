// ===== Markdown content: копирование блоков кода / консоли =====
(function () {
    function flashCopied(btn) {
        var original = btn.innerHTML;
        btn.innerHTML = '<i class="fas fa-check"></i> Скопировано';
        btn.classList.add('copied');
        setTimeout(function () {
            btn.innerHTML = original;
            btn.classList.remove('copied');
        }, 1500);
    }

    function copyText(text, btn) {
        if (navigator.clipboard && navigator.clipboard.writeText) {
            navigator.clipboard.writeText(text).then(function () {
                flashCopied(btn);
            }).catch(function () {
                fallbackCopy(text, btn);
            });
        } else {
            fallbackCopy(text, btn);
        }
    }

    function fallbackCopy(text, btn) {
        var ta = document.createElement('textarea');
        ta.value = text;
        ta.style.position = 'fixed';
        ta.style.opacity = '0';
        document.body.appendChild(ta);
        ta.select();
        try {
            document.execCommand('copy');
            flashCopied(btn);
        } catch (e) { /* ignore */ }
        document.body.removeChild(ta);
    }

    // Делегирование: работает и для динамически отрисованного Blazor-контента
    document.addEventListener('click', function (ev) {
        var btn = ev.target.closest ? ev.target.closest('.md-copy-btn') : null;
        if (!btn) return;
        ev.preventDefault();
        var block = btn.closest('.md-code-block');
        if (!block) return;
        var code = block.querySelector('pre code') || block.querySelector('pre');
        if (!code) return;
        copyText(code.innerText, btn);
    });
})();
