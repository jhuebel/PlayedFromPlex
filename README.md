# Played From Plex

An Emby Server plugin that performs a one-way sync of played status, play
counts, and resume positions for Movies and TV Shows from a Plex Media
Server into Emby.

## Features

- Manual Plex connection (server URL + `X-Plex-Token`), with a "Test
  Connection" check in the settings page.
- Configurable mapping between Plex users (server owner, Home/managed
  users, and friends you've shared libraries with) and Emby users, so
  multi-person households and shared servers sync correctly.
- Imports played/unplayed status, play count, last-played date, and
  in-progress resume position.
- Matches Plex items to Emby items by external provider id (IMDb/TMDb/TVDb)
  first, falling back to normalized title + year matching when no provider
  id match exists.
- Additive by default: existing Emby watched history is never cleared just
  because Plex lacks watched data for an item. This can be changed in
  settings ("Allow Plex to mark items unwatched in Emby").
- Runs on a schedule (every 6 hours by default, editable from Emby's
  Scheduled Tasks dashboard) or on demand via the "Sync Now" button in
  settings.

## Installing

1. Download the latest release zip (`PlayedFromPlex-<version>.zip`) from
   [GitHub Releases](https://github.com/jhuebel/PlayedFromPlex/releases/latest).
2. Extract `PlayedFromPlex.dll` directly into your Emby Server's `plugins/`
   directory itself — not a subfolder (e.g. `/opt/emby-server/plugins/` or
   `%ProgramData%\Emby-Server\plugins\`). This matches Emby's own documented
   plugin install convention: a loose DLL straight in `plugins/`.
3. Restart Emby Server. The plugin should appear under
   **Dashboard → Plugins** as "Played From Plex", with a settings page
   reachable from there.

To update, repeat the same steps with a newer release's zip, overwriting
`PlayedFromPlex.dll`, then restart Emby Server again.

The release zip also contains a `meta.json` — you don't need it for this.
It's not read by Emby when loading a plugin from the `plugins/` folder;
Emby builds everything the Dashboard shows (name, version, description, id)
directly from the DLL itself via reflection (see `BasePlugin.GetPluginInfo()`
in the SDK). `meta.json`'s fields (`targetAbi`, `changelog`, etc.) instead
mirror `MediaBrowser.Model.Updates.PackageVersionInfo` — the schema used by
Emby's plugin *repository/catalog* feed (the in-Dashboard "Repositories"
install/update flow). It's included here only in case this plugin is ever
submitted to a repository like that; for a manual install it's inert and
safe to ignore or delete.

## Configuring

1. Open the plugin's settings page and enter your Plex server's URL (e.g.
   `http://192.168.1.10:32400`) and an `X-Plex-Token` for the server owner
   account.
2. Click **Test Connection** to confirm the URL/token work, and to load the
   list of Plex users (owner + Home/managed users + friends).
3. Under **User Mappings**, click **Add Mapping** for each Plex user whose
   watched status you want imported, and pick the corresponding Emby user.
4. Adjust **Sync Options** as needed, then **Save**.
5. Use **Sync Now** to run an immediate sync, or wait for the scheduled
   task (Dashboard → Scheduled Tasks → "Sync played status from Plex",
   default every 6 hours).

### A note on multi-user households and shared servers

Plex's `viewCount`/`viewOffset`/`lastViewedAt` fields are scoped to
whichever account token makes the request, so the plugin needs a
per-user token to see each mapped user's own watched data — it derives
this itself, from just the owner's token, no separate login needed from
anyone else:

- **Home/managed users**: exchanged for a per-user account token via
  Plex's Home-user switch, then exchanged again for a server-scoped
  access token (neither is persisted).
- **Friends** (separate Plex accounts you've shared a library with, not
  part of your Plex Home): their server-scoped access token is read
  directly from Plex's sharing records for this server — one step,
  since the owner already administers those grants.

## Building from source

Only needed if you want to build the plugin yourself instead of using a
release zip. Requires the .NET SDK (netstandard2.0-capable, e.g. .NET 8+
SDK).

```sh
dotnet build -c Release
```

This produces `src/PlayedFromPlex/bin/Release/PlayedFromPlex.dll`. The
plugin has no third-party runtime dependencies beyond the .NET BCL, so
`dotnet build` is sufficient — no `dotnet publish` step is needed. Use a
clean rebuild (delete `src/PlayedFromPlex/obj` and `bin` first) when
verifying a version bump — MSBuild's incremental build doesn't always
regenerate `AssemblyInfo.cs` from a changed `<AssemblyVersion>` alone.

To package it the same way the GitHub releases are built:

```sh
mkdir -p dist/PlayedFromPlex
cp src/PlayedFromPlex/bin/Release/PlayedFromPlex.dll dist/PlayedFromPlex/
cp meta.json dist/PlayedFromPlex/
```

Bump `version`/`changelog`/`timestamp` in [meta.json](meta.json) and the
`AssemblyVersion`/`FileVersion`/`Version` properties in
[src/PlayedFromPlex/PlayedFromPlex.csproj](src/PlayedFromPlex/PlayedFromPlex.csproj)
together before packaging a new release (`meta.json` isn't required for a
local install — see the note above — but keeping it in sync matters if this
is ever submitted to an Emby plugin repository). Install a self-built copy
the same way as a downloaded release: copy `dist/PlayedFromPlex/PlayedFromPlex.dll`
directly into Emby's `plugins/` directory and restart Emby Server.

## Project layout

```
src/PlayedFromPlex/
  Plugin.cs, ServerEntryPoint.cs      Plugin bootstrap
  Configuration/                      PluginConfiguration, user mapping model, settings page
  PlexClient/                         HTTP client for Plex Media Server + plex.tv account API
  Sync/                               Matching (provider id + title/year fallback) and the sync engine
  ScheduledTasks/                     Periodic sync task (IScheduledTask)
  Api/                                REST endpoints backing the settings page (test connection,
                                       list Plex users, sync now, status)
```

## Verification checklist

- [x] `dotnet build` / `dotnet build -c Release` succeed with no errors.
- [ ] Plugin loads on a real Emby Server (Dashboard → Plugins shows
      "Played From Plex" with a working settings page).
- [ ] Test Connection succeeds against a real Plex server/token and
      populates the user mapping dropdowns.
- [ ] Sync Now against a library with watched, in-progress, and unwatched
      items updates Emby's played status/play count/resume position to
      match Plex for the mapped user.
- [ ] Re-running sync with no Plex-side changes is a no-op (no redundant
      writes).
- [ ] The scheduled task appears in Dashboard → Scheduled Tasks with a
      6-hour default trigger.

The first checkbox has been verified in this environment. The remaining
items require a real Emby Server + Plex Server to exercise and haven't
been run here.
