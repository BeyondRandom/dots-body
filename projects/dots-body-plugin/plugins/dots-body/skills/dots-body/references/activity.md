# Automatic activity review

Use body_activity summary first. Default last120seconds; source all/hands/browser/flow, seconds or start_utc/end_utc (full timestamps with timezone), limit1..100 and offset. Follow next verbatim. Records are grouped into fixed30s UTC intervals; local time is also supplied. Adjacent empty chunks collapse. Empty/expired history means no retained records, not proof no action ever occurred.

Summary separates tool calls from attempted input steps. A sequence containing six strokes is one call plus six step records, not thousands of interpolated movements. submitted_input_steps distinguishes submission from uncertain outcomes. Submission does not prove application success. Starts count once; long actions/waits overlap later chunks without becoming new actions. Explicit wait duration and time with no recorded activity are interval unions, not double-counted sums. No physical input hooks are installed. Screenshots may show owner changes; do not attribute them to Dot solely from pixels.

Call a flow’s action_history_request to see what it submitted, newest first. You can also call body_activity with action=details and run_id, action_id, chunk_id or function_name. Use order=newest_first when working backward and follow next for more pages. Exact action/run/function lookups default to metadata retention when no time range is provided. Paths, requested coordinates, step times, outcomes, parent action ID and flow/function/revision linkage are retained. Primitive keyboard text is represented by length, not saved plaintext. Retain needed literal parameters explicitly in a task-authorized function definition; logs are not a keystroke recorder.

Records/evidence are collected automatically, independent of named flow runs. Per-source activity_session_id groups nearby records without AI labels (60s inactivity; explicit Hands stop closes its session). Run links are additional context. Wait intervals from body_flow and browser_wait are explicit. Unrecorded thinking/network time is not classified as an intentional wait.

Evidence descriptors retain original source identity, capture time, display/tab and original geometry when available. Parent actions have before/during/after evidence from existing buffers: no second screenshot utility is used. Intermediate capture is at most1/sec/action; after evidence requires source capture later than completion. Captures can be missing, late, evicted or omitted under queue/load limits. Details mark available=false and image requests fail explicitly after eviction. Use the ready body_activity image request; optional x/y/width/height are fractions of the full archived original and return a historical crop. No archived image is registered as a live input frame.

Use `body_activity` with `action=timeline` to line up the action log with archived images for any `start_utc`/`end_utc`, explicit `seconds`, or `run_id`. `source=hands` limits the query to desktop input. The response includes action and recipe tags, chain names and recorded reviews, and up to six chronological images. Each image links to its exact capture and the corresponding action IDs, with before/during/after labels. Set `include_image=true` for a contact sheet and use `details_request` to inspect the full action list. If images have been evicted, the time range can still return retained action records.

Default recording cache: images896MiB/24h and metadata128MiB/7days; oldest evicted on age OR size. Independent per-source partitions enforce these combined ceilings across the C# and browser processes: Hands/browser each half the image allowance; metadata Hands3/8, browser1/2, flow1/8. Unused partition space is not borrowed. Config/active atomic writes have small bounded overhead; abandoned temporary files are swept. Read status for actual bytes/errors. Read-only review never arms Hands or starts Dots Net.

Configure through body_settings scope=activity action=update:
- image_cache_mib0..8192 (0 disables/removes disposable images)
- metadata_cache_mib8..1024
- image_retention_hours1..168
- metadata_retention_days1..90
- function_warning_mib1..65536

All fields validate before any change; settings survive app updates. Lower quotas immediately prune eligible records/images, not saved functions.

To explicitly preserve useful evidence, body_activity action=retain with evidence_id, function_name and optional revision copies it outside the disposable cache and associates it with that function revision. body_functions get returns retained_evidence and ready retained_image requests. Saved functions, revisions and retained evidence are never automatically evicted. Their default1GiB limit is a SOFT warning reported by library storage, configurable above. Disk errors reject writes without deleting previous revisions. Function list/get versions use offset/limit pagination (max100); no fixed function/revision count ceilings. Existing functions.json migrates to immutable per-revision files, preserving the original as a migration backup.

Improvement procedure: query summary → inspect relevant details and exact available images → identify preconditions/target geometry → reuse or revise a small function → test on disposable content → save a new revision with evidence. Old coordinates describe history, not the current location of a button. Prefer current DOM selectors in Dots Net and observed app-relative targets for desktop UI. Never blindly replay a historical input or count a failed attempt as proven application success.
