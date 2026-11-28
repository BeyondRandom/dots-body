# Dots Body changelog

## 0.45.15 · 2026-11-27

- Adds a branded Windows setup wizard, optional Codex registration, and a checksum-verified unattended installer. Sign-in capture is an explicit setup choice.

## 0.45.14 · 2026-11-27

- Ships a searchable experimental Microsoft Paint brush-fill recipe from the Terra Director study. It accepts current window anchors and caller-planned strokes, with a settled end view for checking gaps and edge overlap.

## 0.45.13 · 2026-11-27

- Directors can read a shared session's chain state, paired image, activity and recipe changes through a separate read-only MCP connection.
- Recipe creation guidance asks for the observed app or system. Program filters accept partial names and preserve common aliases. Saves report missing program metadata and search tags.
- Dots Body ships six procedures adapted from the guided Terra Paint run and the bucket-fill recipe used by the closed-contour procedure.
- Agents can save and roll back local revisions of bundled recipes under the same name. The original shipped revision stays available.

## 0.45.12 · 2026-11-27

- A program-scoped recipe search shows ranked partial matches when the full query has no match.
- Recover a rejected click by choosing its intended target in the new image. Dots Body maps the point and returns a resume request for the exact visible window or popup and current pause.
- Check desktop-route readiness before timed work, and recover a retained flow by its run ID or original request ID after a connection interruption.
- A checkpoint can wait for a selected region to change from the input frame and settle before returning the comparison image.
- Invalid execution regions report the allowed desktop rectangle. Timing reports count each sequence invocation once.

## 0.45.11 · 2026-11-27

- Agents can pin a task-supplied JPEG or PNG and attach the labeled reference alongside the current image at each chain boundary.
- References are selected per chain. New chains can switch to another pinned image while existing chains retain their original reference ID.

## 0.45.10 · 2026-11-27

- Starting or resuming a chain returns one ready observation by default. Reuse its frame and view IDs to plan the next chain.
- A desktop chain can return a close-up of a specific area, such as the active tool and color controls. Full views use the configured capture size.
- Activity timelines show input rejections and partial-input recovery alongside the separate visual reviews.

## 0.45.9 · 2026-11-27

- Recipe and function searches accept Microsoft Paint, MS Paint, Paint, and the Paint executable name as equivalent desktop program filters.
- The Dots Body skill starts app-specific work with a program-filtered recipe search and explains how to label newly saved procedures.

## 0.45.8 · 2026-11-27

- The changelog opens in a larger, resizable window that fits the display and keeps the heading readable at high display scaling.

## 0.45.7 · 2026-11-27

- Activity queries and the watcher can hold a stable archive snapshot while actions replace the current chunk.
- Updating a full activity chunk serializes each record once and trims the oldest entries using their UTF-8 byte sizes.

## 0.45.6 · 2026-11-27

- The automation watcher skips unchanged activity until the lookback window advances past a record. Manual scans still run immediately, and unreadable or truncated archives remain eligible for retries.
- Opportunity analysis keeps successive invocations and revisions of the same recipe distinct. Status checks reuse parsed opportunity summaries.

## 0.45.5 · 2026-11-27

- The Environment toolkits panel refreshes definitions when maps change or the library scope switches. A refresh preserves the historical revision being inspected.
- Browsing toolkits through MCP loads map definitions only for the requested page. Exact reads open the selected revision directly.

## 0.45.4 · 2026-11-27

- The Automations panel keeps validation and comparison output visible across run refreshes.
- The panel reloads recipes when they change, tracks run choices without re-serializing complete histories, and opens recipe definitions without loading retained evidence.
- Deleting a recipe checks references regardless of filename casing. Recipe and toolkit deletion preserve unrelated files in their folders.

## 0.45.3 · 2026-11-27

- Benchmark recording imports changed browser activity chunks after browser calls and at benchmark operations. Unrelated MCP calls skip that scan.
- Benchmark recording checks metadata quotas once per batch and accounts for replaced records by their size difference. Updates can complete at the record limit, and a retained image remains valid after its original expires.

## 0.45.2 · 2026-11-27

- Timing reports distinguish repeated calls to the same recipe within a chain. Older records are labelled as grouped by run and revision.
- Dispatch timing includes a breakdown by tool and action with failed or uncertain counts, and interval rounding no longer produces negative overlap.

## 0.45.1 · 2026-11-27

- A chain retry with the same request ID accepts reordered JSON fields. Changed actions and array ordering still trigger a conflict.
- Repeated calls to the same recipe revision now report one pin. The flow journal avoids a duplicate serialization and checks its size in UTF-8 bytes.
- `body_flow` accepts `action=templates` where agents build and validate chains.

## 0.45.0 · 2026-11-27

- Search bundled and learned recipes by everyday terms with `body_recipes`. Authors can add `search_tags` when saving a recipe. Results show required inputs, verification guidance, and a revision-pinned flow request in one call.
- Preparing a chain or listing recipe revisions skips the retained evidence files. Pinned saved revisions open directly, and unrelated JSON files no longer interrupt revision discovery.

## 0.44.0 · 2026-11-27

- The main header shows the installed version on every tab. Click the version to read the changelog.
- `body_changelog` lets agents read the bundled release history through MCP, even when the desktop companion is closed.

## 0.43.0

- `body_activity` can align archived images with action records, chain reviews, and recipe revisions for a time range or chain ID.
- Desktop flows can group launch, focus, and app actions into one chain. A final checkpoint completes the chain and offers an observation for review.
- Reusable functions can be listed by program type and program. Bundled recipes include native Windows launch and Microsoft Paint operations.
