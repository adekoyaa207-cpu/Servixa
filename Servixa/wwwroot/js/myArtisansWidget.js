let artisansLoaded = false;
let artisansCache = [];

function toggleArtisansPanel(e) {
    e.stopPropagation();
    const panel = document.getElementById('myArtisansPanel');
    if (!panel) return;
    const showing = panel.classList.contains('show');
    panel.classList.toggle('show');

    if (!showing && !artisansLoaded) {
        loadSavedArtisans();
    }
}

function loadSavedArtisans() {
    fetch('/Job/GetSavedArtisans')
        .then(r => r.json())
        .then(data => {
            artisansLoaded = true;
            artisansCache = data;
            renderArtisansList();

            const pillAvatars = document.getElementById('pillAvatars');
            if (pillAvatars) {
                pillAvatars.innerHTML = data.slice(0, 3).map(a =>
                    `<img src="${a.avatar}" onerror="this.src='/images/default.png'" />`
                ).join('');
            }
        });
}

function renderArtisansList() {
    const list = document.getElementById('panelList');
    if (!list) return;

    if (!artisansCache.length) {
        list.innerHTML = '<div class="panel-empty">No saved artisans yet</div>';
        return;
    }

    list.innerHTML = artisansCache.map(a => `
        <div class="panel-item">
            <a href="/Profile/View/${a.id}" style="display:flex; align-items:center; gap:12px; flex:1; text-decoration:none; color:white; min-width:0;">
                <img src="${a.avatar}" onerror="this.src='/images/default.png'" />
                <div class="panel-item-info">
                    <span class="panel-item-name">${a.name} ${a.pinned ? '<span class="pin-icon">📌</span>' : ''}</span>
                    <span class="panel-item-skill">${a.skill || ''}</span>
                </div>
            </a>
            <button class="panel-item-more" onclick="toggleItemDropdown(event, ${a.id})">⋯</button>
            <div class="item-dropdown" id="dropdown-${a.id}">
                <button onclick="pinArtisan(event, ${a.id})">📌 ${a.pinned ? 'Unpin' : 'Pin'}</button>
                <button onclick="messageArtisan(event, ${a.id})">💬 Message artisan</button>
                <button class="danger" onclick="removeArtisan(event, ${a.id})">✕ Remove artisan</button>
            </div>
        </div>
    `).join('');
}

function toggleItemDropdown(e, id) {
    e.preventDefault();
    e.stopPropagation();
    document.querySelectorAll('.item-dropdown').forEach(d => {
        if (d.id !== 'dropdown-' + id) d.classList.remove('show');
    });
    document.getElementById('dropdown-' + id).classList.toggle('show');
}

function pinArtisan(e, id) {
    e.preventDefault();
    e.stopPropagation();
    fetch('/Job/TogglePinArtisan', {
        method: 'POST',
        headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
        body: `artisanId=${id}`
    })
        .then(r => r.json())
        .then(data => {
            const item = artisansCache.find(a => a.id === id);
            if (item) item.pinned = data.pinned;
            artisansCache.sort((a, b) => (b.pinned ? 1 : 0) - (a.pinned ? 1 : 0));
            renderArtisansList();
        });
}

function messageArtisan(e, id) {
    e.preventDefault();
    e.stopPropagation();
    window.location.href = '/Message/Chat/' + id;
}

function removeArtisan(e, id) {
    e.preventDefault();
    e.stopPropagation();
    if (!confirm('Remove this artisan from your saved list?')) return;

    const form = document.createElement('form');
    form.method = 'post';
    form.action = '/Job/RemoveArtisanContact';
    const input = document.createElement('input');
    input.type = 'hidden';
    input.name = 'artisanId';
    input.value = id;
    form.appendChild(input);
    document.body.appendChild(form);
    form.submit();
}

document.addEventListener('DOMContentLoaded', () => {
    const pill = document.getElementById('myArtisansPill');
    if (pill) loadSavedArtisans();
});

document.addEventListener('click', function (e) {
    const panel = document.getElementById('myArtisansPanel');
    const pill = document.getElementById('myArtisansPill');
    if (panel && panel.classList.contains('show') && !panel.contains(e.target) && !pill.contains(e.target)) {
        panel.classList.remove('show');
    }
    document.querySelectorAll('.item-dropdown').forEach(d => d.classList.remove('show'));
});