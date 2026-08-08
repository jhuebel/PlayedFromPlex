define(['baseView', 'loading', 'emby-input', 'emby-button', 'emby-select', 'emby-checkbox', 'emby-scroller'],
    function (BaseView, loading) {
        'use strict';

        var pluginId = 'fe747a98-6620-4f40-9a27-53a44f3bd32f';

        function View(view, params) {
            BaseView.apply(this, arguments);

            this.state = { mappings: [], embyUsers: [], plexUsers: [] };

            var self = this;

            view.querySelector('form').addEventListener('submit', function (e) {
                e.preventDefault();
                self.save();
                return false;
            });

            view.querySelector('.btnTestConnection').addEventListener('click', function () {
                self.testConnection();
            });

            view.querySelector('.btnAddMapping').addEventListener('click', function () {
                self.appendMappingRow({ PlexUserId: '', EmbyUserId: '' });
            });

            view.querySelector('.btnSyncNow').addEventListener('click', function () {
                self.syncNow();
            });
        }

        Object.assign(View.prototype, BaseView.prototype);

        View.prototype.onResume = function (options) {
            BaseView.prototype.onResume.apply(this, arguments);
            this.loadConfiguration();
        };

        View.prototype.plexUserOptions = function (selectedId) {
            var html = '<option value="">-- select Plex user --</option>';
            this.state.plexUsers.forEach(function (u) {
                var tag = u.IsHomeUser ? ' (Home user)' : (u.IsFriend ? ' (Friend)' : '');
                html += '<option value="' + u.Id + '"' + (u.Id === selectedId ? ' selected' : '') + '>' +
                    u.Username + tag + '</option>';
            });
            return html;
        };

        View.prototype.embyUserOptions = function (selectedId) {
            var html = '<option value="">-- select Emby user --</option>';
            this.state.embyUsers.forEach(function (u) {
                html += '<option value="' + u.Id + '"' + (u.Id === selectedId ? ' selected' : '') + '>' + u.Name + '</option>';
            });
            return html;
        };

        // Only ever called once, at initial page load, to seed rows from the saved
        // configuration. After that, rows are appended/removed directly (see appendMappingRow)
        // so an already-rendered row's live DOM selection is never clobbered by a rebuild.
        View.prototype.renderMappings = function () {
            var self = this;
            var container = this.view.querySelector('.mappingsContainer');
            container.innerHTML = '';
            this.state.mappings.forEach(function (mapping) {
                self.appendMappingRow(mapping);
            });
        };

        // Deliberately compact: no per-row "Plex user:"/"Emby user:" labels (the header row in
        // configPage.html covers that once) and an icon-only remove button, so a long mapping
        // list stays one line per row instead of wrapping into 3+ lines each.
        View.prototype.appendMappingRow = function (mapping) {
            var container = this.view.querySelector('.mappingsContainer');
            var html = '<div class="mappingRow" style="display:flex;align-items:center;gap:0.75em;' +
                'padding:0.3em 0;border-bottom:1px solid rgba(255,255,255,0.07);flex-wrap:nowrap;">' +
                '<div style="flex:1;min-width:0;">' +
                '<select is="emby-select" class="selectPlexUser" aria-label="Plex user">' +
                this.plexUserOptions(mapping.PlexUserId) + '</select></div>' +
                '<div style="flex:1;min-width:0;">' +
                '<select is="emby-select" class="selectEmbyUser" aria-label="Emby user">' +
                this.embyUserOptions(mapping.EmbyUserId) + '</select></div>' +
                '<div style="width:32px;flex-shrink:0;">' +
                '<button is="emby-button" type="button" class="btnRemoveMapping" title="Remove mapping" ' +
                'style="min-width:auto;padding:0.2em 0.5em;">&#10005;</button></div>' +
                '</div>';

            container.insertAdjacentHTML('beforeend', html);
            var row = container.lastElementChild;
            row.querySelector('.btnRemoveMapping').addEventListener('click', function () {
                row.remove();
            });
        };

        // Refreshes the option list in every already-rendered Plex-user select (e.g. after
        // Test Connection re-fetches the Plex user list) while preserving each row's current
        // selection, instead of rebuilding rows from scratch.
        View.prototype.refreshPlexUserSelectOptions = function () {
            var self = this;
            this.view.querySelectorAll('.selectPlexUser').forEach(function (select) {
                var current = select.value;
                select.innerHTML = self.plexUserOptions(current);
            });
        };

        View.prototype.collectMappingsFromDom = function () {
            var self = this;
            var rows = this.view.querySelectorAll('.mappingRow');
            var mappings = [];

            rows.forEach(function (row) {
                var plexId = row.querySelector('.selectPlexUser').value;
                var embyId = row.querySelector('.selectEmbyUser').value;
                if (!plexId || !embyId) {
                    return;
                }

                var plexUser = self.state.plexUsers.filter(function (u) { return u.Id === plexId; })[0];
                var embyUser = self.state.embyUsers.filter(function (u) { return u.Id === embyId; })[0];

                mappings.push({
                    PlexUserId: plexId,
                    PlexUsername: plexUser ? plexUser.Username : '',
                    IsHomeUser: plexUser ? plexUser.IsHomeUser : false,
                    IsFriend: plexUser ? plexUser.IsFriend : false,
                    EmbyUserId: embyId,
                    EmbyUserName: embyUser ? embyUser.Name : ''
                });
            });

            return mappings;
        };

        View.prototype.loadPlexUsers = function () {
            var view = this.view;
            var self = this;
            var serverUrl = view.querySelector('.txtServerUrl').value;
            var token = view.querySelector('.txtToken').value;

            if (!serverUrl || !token) {
                self.state.plexUsers = [];
                return Promise.resolve();
            }

            // Pass the currently-entered server URL/token explicitly rather than relying on the
            // saved plugin configuration, since the user may not have clicked Save yet. Note this
            // only updates self.state.plexUsers - it does not touch already-rendered rows. Callers
            // decide whether to build fresh rows (initial load) or just refresh option lists
            // in-place (refreshPlexUserSelectOptions), so an in-progress selection is never lost.
            return ApiClient.ajax({
                type: 'GET',
                url: ApiClient.getUrl('PlayedFromPlex/PlexUsers', { ServerUrl: serverUrl, Token: token }),
                dataType: 'json'
            }).then(function (users) {
                self.state.plexUsers = users || [];
            }).catch(function (err) {
                self.state.plexUsers = [];
                var resultEl = view.querySelector('.testConnectionResult');
                if (resultEl) {
                    resultEl.textContent = 'Could not load Plex users: ' +
                        (err && err.message ? err.message : 'check the server URL/token and try Test Connection again.');
                }
            });
        };

        View.prototype.loadStatus = function () {
            var view = this.view;
            ApiClient.ajax({
                type: 'GET',
                url: ApiClient.getUrl('PlayedFromPlex/Status'),
                dataType: 'json'
            }).then(function (status) {
                var el = view.querySelector('.syncStatus');
                if (status && status.LastSuccessfulSyncUtc) {
                    el.textContent = 'Last sync: ' + new Date(status.LastSuccessfulSyncUtc).toLocaleString() +
                        ' — ' + status.LastSyncSummary;
                } else {
                    el.textContent = 'No sync has run yet.';
                }
            });
        };

        View.prototype.loadConfiguration = function () {
            var view = this.view;
            var self = this;
            loading.show();

            ApiClient.getPluginConfiguration(pluginId).then(function (config) {
                view.querySelector('.txtServerUrl').value = config.PlexServerUrl || '';
                view.querySelector('.txtToken').value = config.PlexToken || '';
                view.querySelector('.chkSyncResumePosition').checked = config.SyncResumePosition !== false;
                view.querySelector('.chkSyncPlayCount').checked = config.SyncPlayCount !== false;
                view.querySelector('.chkOverwriteUnwatched').checked = !!config.OverwriteUnwatchedOnEmby;
                view.querySelector('.chkTitleYearFallback').checked = config.UseTitleYearFallbackMatch !== false;
                self.state.mappings = config.UserMappings || [];

                ApiClient.getUsers().then(function (users) {
                    self.state.embyUsers = users;
                    return self.loadPlexUsers();
                }).then(function () {
                    self.renderMappings();
                    self.loadStatus();
                    loading.hide();
                });
            });
        };

        View.prototype.save = function () {
            var view = this.view;
            var self = this;
            loading.show();

            ApiClient.getPluginConfiguration(pluginId).then(function (config) {
                config.PlexServerUrl = view.querySelector('.txtServerUrl').value;
                config.PlexToken = view.querySelector('.txtToken').value;
                config.SyncResumePosition = view.querySelector('.chkSyncResumePosition').checked;
                config.SyncPlayCount = view.querySelector('.chkSyncPlayCount').checked;
                config.OverwriteUnwatchedOnEmby = view.querySelector('.chkOverwriteUnwatched').checked;
                config.UseTitleYearFallbackMatch = view.querySelector('.chkTitleYearFallback').checked;
                config.UserMappings = self.collectMappingsFromDom();

                ApiClient.updatePluginConfiguration(pluginId, config).then(function (result) {
                    loading.hide();
                    Dashboard.processPluginConfigurationUpdateResult(result);
                });
            });
        };

        View.prototype.testConnection = function () {
            var view = this.view;
            var self = this;
            var resultEl = view.querySelector('.testConnectionResult');
            resultEl.textContent = 'Testing...';

            ApiClient.ajax({
                type: 'POST',
                url: ApiClient.getUrl('PlayedFromPlex/TestConnection'),
                data: JSON.stringify({
                    ServerUrl: view.querySelector('.txtServerUrl').value,
                    Token: view.querySelector('.txtToken').value
                }),
                contentType: 'application/json',
                dataType: 'json'
            }).then(function (result) {
                if (result.Success) {
                    resultEl.textContent = 'Connected to Plex server (version ' + result.Version + ').';
                    self.loadPlexUsers().then(function () {
                        self.refreshPlexUserSelectOptions();
                    });
                } else {
                    resultEl.textContent = 'Connection failed: ' + result.Error;
                }
            }).catch(function () {
                resultEl.textContent = 'Connection failed.';
            });
        };

        View.prototype.syncNow = function () {
            var view = this.view;
            var self = this;
            var btn = view.querySelector('.btnSyncNow');
            var resultEl = view.querySelector('.syncNowResult');
            btn.disabled = true;
            resultEl.textContent = 'Syncing...';

            ApiClient.ajax({
                type: 'POST',
                url: ApiClient.getUrl('PlayedFromPlex/SyncNow'),
                dataType: 'json'
            }).then(function (result) {
                resultEl.textContent = result.Summary +
                    (result.Warnings && result.Warnings.length ? ' — Warnings: ' + result.Warnings.join('; ') : '');
                btn.disabled = false;
                self.loadStatus();
            }).catch(function () {
                resultEl.textContent = 'Sync failed.';
                btn.disabled = false;
            });
        };

        return View;
    });
