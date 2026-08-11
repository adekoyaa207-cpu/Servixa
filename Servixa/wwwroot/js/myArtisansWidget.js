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
            // Update floating panel cache
            const item = artisansCache.find(a => a.id === id);
            if (item) item.pinned = data.pinned;
            artisansCache.sort((a, b) => (b.pinned ? 1 : 0) - (a.pinned ? 1 : 0));
            renderArtisansList();

            // ── Sync Profile/Edit static list if on that page ──
            syncStaticPinButton(id, data.pinned);
        });
}

function refreshStaticArtisansList() {
    fetch('/Job/GetSavedArtisans')
        .then(r => r.json())
        .then(data => {
            const list = document.getElementById('saved-artisans-static-list');
            if (!list) return;
            list.innerHTML = data.map(a => `
                <div class="artisan-static-item">
                    <a href="/Profile/View/${a.id}" style="display:flex;align-items:center;gap:14px;flex:1;text-decoration:none;color:white;">
                        <img src="${a.avatar}" onerror="this.src='/images/default.png'"
                             style="width:50px;height:50px;border-radius:50%;object-fit:cover;background:#333;" />
                        <div>
                            <div style="font-weight:600;font-size:15px;display:flex;align-items:center;gap:6px;">
                                ${a.name} ${a.pinned ? '<span style="font-size:13px;">📌</span>' : ''}
                            </div>
                            ${a.skill ? `<div style="font-size:13px;color:#0095f6;">${a.skill}</div>` : ''}
                            ${a.location ? `<div style="font-size:12px;color:#888;">📍 ${a.location}</div>` : ''}
                        </div>
                    </a>
                    <div style="display:flex;gap:8px;align-items:center;flex-shrink:0;">
                        <button onclick="pinArtisanStatic(event, ${a.id})"
                                style="background:#1a1a1a;border:1px solid #2a2a2a;color:${a.pinned ? '#f5c518' : '#888'};
                                       border-radius:8px;padding:7px 14px;cursor:pointer;font-size:13px;font-weight:600;">
                            📌 ${a.pinned ? 'Unpin' : 'Pin'}
                        </button>
                        <a href="/Message/Chat/${a.id}"
                           style="background:#0095f6;color:white;border-radius:8px;padding:7px 14px;
                                  text-decoration:none;font-size:13px;font-weight:600;">
                            💬 Message
                        </a>
                        <button onclick="removeArtisanStatic(event, ${a.id})"
                                style="background:transparent;border:1px solid #ff444450;color:#ff6b6b;
                                       border-radius:8px;padding:7px 14px;cursor:pointer;font-size:13px;font-weight:600;">
                            Remove
                        </button>
                    </div>
                </div>
            `).join('');
        });
}

function pinArtisanStatic(e, id) {
    e.preventDefault();
    e.stopPropagation();
    fetch('/Job/TogglePinArtisan', {
        method: 'POST',
        headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
        body: `artisanId=${id}`
    })
        .then(r => r.json())
        .then(() => {
            // Refresh both the static list and the floating panel cache
            artisansLoaded = false;
            loadSavedArtisans();
            refreshStaticArtisansList();
        });
}

function removeArtisanStatic(e, id) {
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

function syncStaticPinButton(artisanId, isPinned) {
    // Find the pin button in the static saved artisans list
    const staticBtn = document.querySelector(
        `button[onclick="togglePinArtisan(${artisanId}, this)"]`
    );
    if (!staticBtn) return;

    const svg = staticBtn.querySelector('svg');
    const label = staticBtn.querySelector('span');
    const card = staticBtn.closest('.saved-artisan-card');

    if (isPinned) {
        staticBtn.classList.add('pinned');
        if (svg) svg.setAttribute('fill', '#f5a623');
        if (label) label.textContent = 'Unpin';
        staticBtn.title = 'Unpin artisan';
        if (card) card.classList.add('pinned');
    } else {
        staticBtn.classList.remove('pinned');
        if (svg) svg.setAttribute('fill', 'none');
        if (label) label.textContent = 'Pin';
        staticBtn.title = 'Pin artisan';
        if (card) card.classList.remove('pinned');
    }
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