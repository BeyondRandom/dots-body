# Persistent agent settings

Dots Body0.24.0 and plugin/helper0.1.6 expose application configuration through `body_settings`. Native MCP and the installed local helper use the same settings store.

| Scope | Adjustable values | Persistence |
| --- | --- | --- |
| all | interval_ms, retention_seconds, max_edge | Shared desktop/browser defaults; saved until changed/reset |
| desktop / browser | Same capture values | Saved scoped overrides, or expiring when override_seconds is supplied |
| tab | Same capture values plus exact tab_id | Requires override_seconds; tab IDs are session identities |
| app | startup_enabled, agent_access, window_focus_enabled, capture_enabled, display_id, hands_timeout_seconds | Saved across process restarts and installer updates |
| library | max_saved_images, saved_memory_mib | Saved in the library database |

All scopes support get/update/reset. `get scope=all` includes capture, app and library configuration. For compatibility, `reset scope=all` resets capture configuration only. App/library resets require those explicit scopes. Settings calls never arm Hands. The existing `hands_control` timeout, `screen_capture` start/pause and `screen_select_display` operations now also save their corresponding preferences. Omit seconds from Hands start to use the saved timeout.

Example persistent application change:

```json
{"action":"update","scope":"app","startup_enabled":true,"capture_enabled":true,"hands_timeout_seconds":120}
```

Example persistent capture change:

```json
{"action":"update","scope":"all","interval_ms":500,"retention_seconds":300,"max_edge":1600}
```

Settings are available even when app agent access is disabled, allowing an explicit authorized `scope=app, agent_access=true` to restore it. The Codex connector toggle is managed by Codex and cannot be enabled by the app. Restoring permission leaves Hands stopped. A browser paused by access disable requires an explicit browser_session resume; permission changes do not resume a manual pause.

Storage is outside installation directories: `~/.dots-screen/settings.json`, `capture-policy.json`, and the saved-image SQLite library. Preference writes use atomic replacement. Existing startup opt-out wins over the installer's startup task on upgrades. Capture-paused state and selected monitor preference survive upgrades; disconnected monitors fall back to primary without erasing the preference. Input activation and orange indicators are session state and are never restored armed.

Library limits accept1..500 saved images and10..1024MiB. Lowering limits can evict oldest unpinned saves and reports those IDs; pinned images are retained or the update rejects. Rolling-memory ceilings, transfer boundaries and input freshness limits are fixed limits rather than configuration settings. Temporary overrides preserve their absolute expiry across restart and should also be reset at task end.

See verification/persistent-settings-installed.json for the installed restart/upgrade acceptance run.

## Runtime pause and lifecycle (Body0.25)

`screen_capture action=pause persist=false` pauses runtime without changing capture_enabled. Default persist=true retains the saved-preference behavior. Restore preference and runtime independently: for true/false, set the preference true, then pause with persist=false. `body_session action=restart` preserves that runtime pause and saved preferences, leaves Hands disarmed and requires fresh desktop identities afterward. Status does not launch Body. Start follows the saved preference. Stop/restart gracefully target only this installed Body process and do not close browser tabs.

Browser-panel polling attaches an existing session and never launches Net. Request browser_session start explicitly to create it. See verification/ROUND-THREE-QA.md and round-three-installed.json for the owner report and targeted regressions.


## Activity archive and saved functions (Body0.32)

body_settings scope=activity exposes image_cache_mib (default896,0..8192), metadata_cache_mib (128,8..1024), image_retention_hours (24,1..168), metadata_retention_days (7,1..90), function_warning_mib (1024,1..65536). Validation is atomic. Settings live at ~/.dots-screen/activity/settings.json outside installation directories. Invalid externally edited configuration falls back to safe bounded defaults with an error; it never disables quotas. Defaults represent a1GiB disposable review budget plus small configuration/atomic-write overhead. Existing live capture memory and recovery journals are separate bounded stores.

Saved procedures use ~/.dots-screen/automations/functions/<name>/<revision>.json; old functions.json migrates with a preserved backup. No fixed count limit or automatic eviction applies. Explicitly retained function evidence lives under automations/evidence. The usage threshold is a soft warning, not a cache quota. Definition size and per-run execution limits still apply.
