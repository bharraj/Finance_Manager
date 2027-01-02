for (const button of document.querySelectorAll('[data-open]')) {
    button.onclick = () => document.getElementById(button.dataset.open).showModal();
}
for (const button of document.querySelectorAll('[data-close]')) {
    button.onclick = () => button.closest('dialog').close();
}
for (const form of document.querySelectorAll('[data-confirm]')) {
    form.onsubmit = () => window.confirm(form.dataset.confirm);
}

const entry = document.querySelector('#entry form');
if (entry) {
    const fields = entry.querySelector('.fields');
    const preview = entry.querySelector('.preview');
    const showFields = () => {
        fields.hidden = false;
        preview.hidden = true;
    };
    entry.closest('dialog').onclose = showFields;
    entry.querySelector('[data-back]').onclick = showFields;
    entry.elements.kind.onchange = () => {
        entry.querySelector('.category').hidden = entry.elements.kind.value === 'Contribution';
    };
    entry.onsubmit = event => {
        if (!preview.hidden) return;
        event.preventDefault();
        const values = new FormData(entry);
        if (values.get('kind') === 'Contribution') values.set('category', '—');
        for (const field of preview.querySelectorAll('[data-value]')) {
            field.textContent = values.get(field.dataset.value);
        }
        fields.hidden = true;
        preview.hidden = false;
        preview.querySelector('.primary').focus();
    };
}

const filter = document.getElementById('filter');
if (filter) filter.onchange = () => {
    for (const row of document.querySelectorAll('[data-kind]')) {
        row.hidden = filter.value !== 'All types' && filter.value !== row.dataset.kind;
    }
};

for (const button of document.querySelectorAll('[data-copy]')) {
    button.onclick = async () => {
        const code = button.previousElementSibling;
        try {
            await navigator.clipboard.writeText(code.textContent);
            button.textContent = 'Copied';
        } catch {
            window.getSelection().selectAllChildren(code);
            button.textContent = 'Use your copy shortcut';
        }
    };
}

for (const field of document.querySelectorAll('input[type=password]')) {
    const wrap = document.createElement('span');
    wrap.className = 'password-field';
    field.after(wrap);
    wrap.append(field);
    const toggle = document.createElement('button');
    toggle.type = 'button';
    toggle.textContent = 'Show';
    toggle.setAttribute('aria-label', 'Show password');
    toggle.onclick = () => {
        field.type = field.type === 'password' ? 'text' : 'password';
        toggle.textContent = field.type === 'password' ? 'Show' : 'Hide';
        toggle.setAttribute('aria-label', toggle.textContent + ' password');
    };
    wrap.append(toggle);
}
