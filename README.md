<p align="center">
  <img src="doc/logo.png" width="128" alt="Watchlist logo" />
</p>

<h1 align="center">Jellyfin Watchlist Plugin</h1>

Add **upcoming TV series** to a Jellyfin Shows library — no downloaded files, no manual placeholder
tricks. Search for a show in the plugin's admin page and click **Add**; the plugin creates a
lightweight anchor so the series is visible, then its **own TMDb-backed fetcher** fills in the
seasons and episodes (with air dates). It does **not** depend on the TheTVDB plugin.

A small **REST API** lets external automation (for example a Telegram bot) add a series by name with
a single call.

## How it works

1. **Search** queries TMDb directly (localized name + original name + year + poster).
2. **Add** writes a minimal placeholder (`tvshow.nfo` with the provider ids + one `.strm` episode)
   into the target library and triggers a scan, so Jellyfin shows the series. (A real anchor file is
   required — Jellyfin does not display a series that has zero files.)
3. The plugin registers its own **"Watchlist Missing Episodes (TMDb)"** metadata fetcher. When you
   enable it for the library, it populates virtual seasons/episodes from TMDb on every refresh.
4. A scheduled task periodically re-refreshes the added series so newly aired episodes appear.

Virtual episodes are only *shown* when a user has **"Display missing episodes within seasons"**
enabled (Profile → Display → Libraries).

## Prerequisites

- Jellyfin **10.11.x**.
- A **Shows** (tvshows) library to hold the series.
- A free **TMDb API key (v3)** — themoviedb.org → Settings → API.
- The **"Watchlist Missing Episodes (TMDb)"** fetcher enabled for the target library
  (Dashboard → Libraries → *your library* → Metadata downloaders).

TheTVDB plugin is **not** required. If you prefer TheTVDB's own "Missing Episode Fetcher", enable
that one instead — pick a single missing-episode fetcher per library to avoid conflicts.

## Configuration

Dashboard → Plugins → **Watchlist** → **Settings**:

- **Target library name** — an existing Shows library (e.g. `Сериалы-Ожидаемое`).
- **Refresh interval (hours)** — how often the scheduled task re-scans added series.
- **TMDb API key (v3)** — used by the plugin's fetcher and search.

Then use the **Add a series** search box, pick a result, and click **Add**. Added series are listed
below with a **Remove** button (removal is manual only and also deletes the anchor files).

## REST API

All endpoints are under `/Plugin/Watchlist` and require elevation. Authenticate with a Jellyfin
**API key** (Dashboard → API Keys) via the `X-Emby-Token` header.

| Method | Path | Description |
| ------ | ---- | ----------- |
| `GET` | `/Plugin/Watchlist/Search?name=` | Search TMDb; returns results with provider ids. |
| `POST` | `/Plugin/Watchlist/Add` | Add by explicit body `{ Name, ProductionYear, ProviderIds }`. |
| `POST` | `/Plugin/Watchlist/AddByName?name=&year=` | Search + best match + add, in one call. |
| `GET` | `/Plugin/Watchlist/Items` | List series added by the plugin. |
| `DELETE` | `/Plugin/Watchlist/Items/{id}` | Remove an added series (and its anchor files). |

Example (a bot adding a show by name):

```bash
curl -X POST \
  -H "X-Emby-Token: <api-key>" \
  "http://jellyfin:8096/Plugin/Watchlist/AddByName?name=Andor&year=2022"
```

## Building

```bash
dotnet build --configuration Release
dotnet test
```

Package a plugin zip with [jprm](https://github.com/oddstr13/jellyfin-plugin-repository-manager),
or push a `v*` tag to run the release workflow.

## License

[GPL-3.0](LICENSE).
