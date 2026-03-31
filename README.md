# SpoilerGuard — Jellyfin Plugin

Hides or blurs episode thumbnails for unwatched TV episodes so you don't get spoiled just by opening a series page.

---

## Features

- Replaces thumbnails for **unwatched episodes** with a spoiler-safe placeholder
- Configurable per series — protect only the shows you care about
- Works for any user; each user's watch progress is tracked independently
- No client changes needed — works at the server image level

---

## Requirements

| Requirement | Version |
|---|---|
| Jellyfin Server | 10.11.0 or newer |
| .NET | 9.0 (bundled with Jellyfin) |

---

## Installation

### Via Plugin Repository (recommended)

1. Open your Jellyfin dashboard
2. Go to **Admin → Plugins → Repositories**
3. Click **+** and add this URL:
   ```
   https://raw.githubusercontent.com/SarahUrsula/jellyfin-plugin-spoilerguard/main/manifest.json
   ```
4. Go to **Admin → Plugins → Catalog**
5. Find **SpoilerGuard** and click **Install**
6. Restart Jellyfin when prompted

### Manual installation

1. Download the latest `Jellyfin.Plugin.SpoilerGuard_x.x.x.x.zip` from the [Releases](https://github.com/SarahUrsula/jellyfin-plugin-spoilerguard/releases) page
2. Extract the zip and copy all `.dll` files into a `SpoilerGuard` folder inside your Jellyfin plugins directory:
   - **Docker / Linux:** `/config/plugins/SpoilerGuard/`
   - **Windows:** `%LOCALAPPDATA%\jellyfin\plugins\SpoilerGuard\`
3. Restart Jellyfin

---

## Configuration

After installing and restarting:

1. Go to **Admin → Plugins → SpoilerGuard → Settings**
2. Enter the names of series you want to protect (one per line)
3. Save — protection takes effect immediately, no restart needed

---

## How it works

SpoilerGuard intercepts Jellyfin's image requests at the server level using an MVC action filter. When a request comes in for an episode thumbnail, it checks whether the requesting user has watched that episode. If not, it substitutes a neutral placeholder image instead of the real thumbnail.

Because this operates server-side, it works with every Jellyfin client (web, mobile, TV apps) without any client-side modifications.

---

## License

[GPLv3](LICENSE)
