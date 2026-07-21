const pluginId = '933f23bf-ede9-46c1-b34a-4fa2b5e70f0e';

function parseTags(value) {
    if (!value) {
        return [];
    }
    return value.split(',').map(function (t) {
        return t.trim();
    }).filter(function (t) {
        return t.length > 0;
    });
}

function populateLibraries(view, selected) {
    return ApiClient.getVirtualFolders().then(function (folders) {
        const select = view.querySelector('#TargetLibraryName');
        clear(select);

        const shows = (folders || []).filter(function (f) {
            return f.CollectionType === 'tvshows';
        });

        if (!selected) {
            const placeholder = document.createElement('option');
            placeholder.value = '';
            placeholder.textContent = shows.length ? '— Select a Shows library —' : 'No Shows libraries found';
            select.appendChild(placeholder);
        }

        if (selected && !shows.some(function (f) { return f.Name === selected; })) {
            const orphan = document.createElement('option');
            orphan.value = selected;
            orphan.textContent = selected + ' (not a Shows library?)';
            select.appendChild(orphan);
        }

        shows.forEach(function (f) {
            const opt = document.createElement('option');
            opt.value = f.Name;
            opt.textContent = f.Name;
            select.appendChild(opt);
        });

        select.value = selected || '';
    });
}

function loadConfig(view) {
    Dashboard.showLoadingMsg();
    ApiClient.getPluginConfiguration(pluginId).then(function (config) {
        const defaultTags = (config.DefaultTags || []).join(', ');
        return populateLibraries(view, config.TargetLibraryName || '').then(function () {
            view.querySelector('#RefreshIntervalHours').value = config.RefreshIntervalHours || 24;
            view.querySelector('#TmdbApiKey').value = config.TmdbApiKey || '';
            view.querySelector('#SearchInstalledProviders').checked = config.SearchInstalledProviders || false;
            view.querySelector('#DefaultTags').value = defaultTags;
            view.querySelector('#AddTags').value = defaultTags;
            Dashboard.hideLoadingMsg();
        });
    }).catch(function () {
        Dashboard.hideLoadingMsg();
        Dashboard.alert('Failed to load configuration.');
    });
}

function saveConfig(view) {
    Dashboard.showLoadingMsg();
    ApiClient.getPluginConfiguration(pluginId).then(function (config) {
        config.TargetLibraryName = view.querySelector('#TargetLibraryName').value;
        config.RefreshIntervalHours = parseInt(view.querySelector('#RefreshIntervalHours').value, 10) || 24;
        config.TmdbApiKey = view.querySelector('#TmdbApiKey').value;
        config.SearchInstalledProviders = view.querySelector('#SearchInstalledProviders').checked;
        config.DefaultTags = parseTags(view.querySelector('#DefaultTags').value);
        ApiClient.updatePluginConfiguration(pluginId, config).then(function (result) {
            Dashboard.processPluginConfigurationUpdateResult(result);
        });
    }).catch(function () {
        Dashboard.hideLoadingMsg();
        Dashboard.alert('Failed to save configuration.');
    });
}

function clear(el) {
    while (el.firstChild) {
        el.removeChild(el.firstChild);
    }
}

function buildSourceUrl(result) {
    const ids = result.ProviderIds || {};
    const get = function (name) {
        for (const key in ids) {
            if (key.toLowerCase() === name) {
                return ids[key];
            }
        }
        return null;
    };

    const tmdb = get('tmdb');
    const kinopoisk = get('kinopoisk');
    const imdb = get('imdb');
    const tvdb = get('tvdb');
    const source = (result.SearchProviderName || '').toLowerCase();

    if ((source.indexOf('кино') >= 0 || source.indexOf('kino') >= 0) && kinopoisk) {
        return 'https://www.kinopoisk.ru/series/' + kinopoisk + '/';
    }
    if (source === 'tmdb' && tmdb) {
        return 'https://www.themoviedb.org/tv/' + tmdb;
    }

    if (tmdb) {
        return 'https://www.themoviedb.org/tv/' + tmdb;
    }
    if (kinopoisk) {
        return 'https://www.kinopoisk.ru/series/' + kinopoisk + '/';
    }
    if (imdb) {
        return 'https://www.imdb.com/title/' + imdb + '/';
    }
    if (tvdb) {
        return 'https://thetvdb.com/dereferrer/series/' + tvdb;
    }
    return null;
}

function renderResults(view, results) {
    const container = view.querySelector('#SearchResults');
    clear(container);

    if (!results.length) {
        container.className = '';
        const empty = document.createElement('p');
        empty.className = 'fieldDescription';
        empty.textContent = 'Nothing found.';
        container.appendChild(empty);
        return;
    }

    container.className = 'wl-grid';

    results.forEach(function (r) {
        const card = document.createElement('div');
        card.className = 'wl-card';

        const poster = document.createElement('div');
        poster.className = 'wl-poster';
        if (r.ImageUrl) {
            const img = document.createElement('img');
            img.loading = 'lazy';
            img.src = r.ImageUrl;
            poster.appendChild(img);
        } else {
            const noPoster = document.createElement('span');
            noPoster.className = 'wl-noposter';
            noPoster.textContent = 'No image';
            poster.appendChild(noPoster);
        }
        card.appendChild(poster);

        const sourceUrl = buildSourceUrl(r);
        let title;
        if (sourceUrl) {
            title = document.createElement('a');
            title.href = sourceUrl;
            title.target = '_blank';
            title.rel = 'noopener noreferrer';
        } else {
            title = document.createElement('div');
        }
        title.className = 'wl-title';
        title.textContent = r.Name;
        card.appendChild(title);

        if (r.OriginalName && r.OriginalName !== r.Name) {
            const orig = document.createElement('div');
            orig.className = 'wl-orig';
            orig.textContent = r.OriginalName;
            card.appendChild(orig);
        }

        if (r.ProductionYear) {
            const year = document.createElement('div');
            year.className = 'wl-year';
            year.textContent = r.ProductionYear;
            card.appendChild(year);
        }

        if (r.SearchProviderName) {
            const source = document.createElement('span');
            source.className = 'wl-source';
            source.textContent = r.SearchProviderName;
            card.appendChild(source);
        }

        const addButton = document.createElement('button');
        addButton.setAttribute('is', 'emby-button');
        addButton.className = 'raised wl-add';
        addButton.textContent = 'Add';
        addButton.addEventListener('click', function () {
            addSeries(view, r);
        });
        card.appendChild(addButton);

        container.appendChild(card);
    });
}

function search(view) {
    const name = view.querySelector('#SearchName').value;
    if (!name) {
        return;
    }

    Dashboard.showLoadingMsg();
    ApiClient.ajax({
        type: 'GET',
        url: ApiClient.getUrl('Plugin/Watchlist/Search', { name: name }),
        dataType: 'json'
    }).then(function (results) {
        renderResults(view, results);
        Dashboard.hideLoadingMsg();
    }).catch(function () {
        Dashboard.hideLoadingMsg();
        Dashboard.alert('Search failed.');
    });
}

function addSeries(view, result) {
    Dashboard.showLoadingMsg();
    ApiClient.ajax({
        type: 'POST',
        url: ApiClient.getUrl('Plugin/Watchlist/Add'),
        contentType: 'application/json',
        data: JSON.stringify({
            Name: result.Name,
            ProductionYear: result.ProductionYear,
            ProviderIds: result.ProviderIds,
            Tags: parseTags(view.querySelector('#AddTags').value)
        }),
        dataType: 'json'
    }).then(function (res) {
        Dashboard.hideLoadingMsg();
        Dashboard.alert(res.Message);
        loadItems(view);
    }).catch(function () {
        Dashboard.hideLoadingMsg();
        Dashboard.alert('Add failed. Check the target library setting.');
    });
}

function renderItems(view, items) {
    const container = view.querySelector('#AddedItems');
    clear(container);

    if (!items.length) {
        container.className = '';
        const empty = document.createElement('p');
        empty.className = 'fieldDescription';
        empty.textContent = 'No series added yet.';
        container.appendChild(empty);
        return;
    }

    container.className = 'wl-grid';

    items.forEach(function (item) {
        const card = document.createElement('div');
        card.className = 'wl-card';

        const poster = document.createElement('div');
        poster.className = 'wl-poster';
        const imageUrl = (item.Exists && item.Id)
            ? ApiClient.getImageUrl(item.Id, { type: 'Primary', maxHeight: 300 })
            : null;
        if (imageUrl) {
            const img = document.createElement('img');
            img.loading = 'lazy';
            img.src = imageUrl;
            img.addEventListener('error', function () {
                clear(poster);
                const noPoster = document.createElement('span');
                noPoster.className = 'wl-noposter';
                noPoster.textContent = 'No image';
                poster.appendChild(noPoster);
            });
            poster.appendChild(img);
        } else {
            const noPoster = document.createElement('span');
            noPoster.className = 'wl-noposter';
            noPoster.textContent = 'No image';
            poster.appendChild(noPoster);
        }
        card.appendChild(poster);

        const title = document.createElement('div');
        title.className = 'wl-title';
        title.textContent = (item.Name || item.Id) + (item.ProductionYear ? ' (' + item.ProductionYear + ')' : '');
        card.appendChild(title);

        const sub = document.createElement('div');
        sub.className = 'wl-orig';
        sub.textContent = item.Exists
            ? (item.SeasonCount + ' seasons, ' + item.EpisodeCount + ' episodes')
            : 'Missing from library';
        card.appendChild(sub);

        const tags = item.Tags || [];
        if (tags.length) {
            const tagsWrap = document.createElement('div');
            tagsWrap.className = 'wl-tags';
            tags.forEach(function (t) {
                const chip = document.createElement('span');
                chip.className = 'wl-tag';
                chip.textContent = t;
                tagsWrap.appendChild(chip);
            });
            card.appendChild(tagsWrap);
        }

        if (item.Exists && item.Id) {
            const editWrap = document.createElement('div');
            editWrap.className = 'wl-tags-edit';

            const editInput = document.createElement('input');
            editInput.setAttribute('is', 'emby-input');
            editInput.type = 'text';
            editInput.value = tags.join(', ');
            editInput.placeholder = 'tags';

            const saveButton = document.createElement('button');
            saveButton.setAttribute('is', 'emby-button');
            saveButton.className = 'raised';
            saveButton.textContent = 'Save tags';
            saveButton.addEventListener('click', function () {
                saveTags(view, item.Id, parseTags(editInput.value));
            });

            editWrap.appendChild(editInput);
            editWrap.appendChild(saveButton);
            card.appendChild(editWrap);
        }

        const removeButton = document.createElement('button');
        removeButton.setAttribute('is', 'emby-button');
        removeButton.className = 'raised button-delete wl-add';
        removeButton.textContent = 'Remove';
        removeButton.title = 'Deletes the series from the library and removes its placeholder files.';
        removeButton.addEventListener('click', function () {
            removeItem(view, item.Id);
        });
        card.appendChild(removeButton);

        container.appendChild(card);
    });
}

function loadItems(view) {
    ApiClient.ajax({
        type: 'GET',
        url: ApiClient.getUrl('Plugin/Watchlist/Items'),
        dataType: 'json'
    }).then(function (items) {
        renderItems(view, items);
    });
}

function removeItem(view, id) {
    Dashboard.showLoadingMsg();
    ApiClient.ajax({
        type: 'DELETE',
        url: ApiClient.getUrl('Plugin/Watchlist/Items/' + id)
    }).then(function () {
        Dashboard.hideLoadingMsg();
        loadItems(view);
    }).catch(function () {
        Dashboard.hideLoadingMsg();
        Dashboard.alert('Remove failed.');
    });
}

function saveTags(view, id, tags) {
    Dashboard.showLoadingMsg();
    ApiClient.ajax({
        type: 'PUT',
        url: ApiClient.getUrl('Plugin/Watchlist/Items/' + id + '/Tags'),
        contentType: 'application/json',
        data: JSON.stringify(tags)
    }).then(function () {
        Dashboard.hideLoadingMsg();
        loadItems(view);
    }).catch(function () {
        Dashboard.hideLoadingMsg();
        Dashboard.alert('Saving tags failed.');
    });
}

export default function (view) {
    view.addEventListener('viewshow', function () {
        loadConfig(view);
        loadItems(view);
    });

    view.querySelector('#WatchlistSettingsForm').addEventListener('submit', function (e) {
        e.preventDefault();
        saveConfig(view);
        return false;
    });

    view.querySelector('#SearchButton').addEventListener('click', function () {
        search(view);
    });

    view.querySelector('#SearchName').addEventListener('keydown', function (e) {
        if (e.key === 'Enter') {
            e.preventDefault();
            search(view);
        }
    });
}
