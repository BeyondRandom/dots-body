# Browser details

Use `tools browser_session`, `tools browser_action` and the tool for the operation in question to get current schemas. Browser actions use the exact session_id, tab_id, frame_id, observation_id and ref copied from an observation target. Observe after changes. Do not invent IDs or reuse references from another document/frame.

Semantic fill/click/key/scroll works on the owned browser pages without Chrome/Edge extensions. `browser_wait` waits for load/text; it is not evidence until the observed result matches the task. Use `browser_session action=frames` for child-frame discovery. Image-bound browser pointer actions require a current image_id and normalized offsets in the exact observed element; browser pixels must not be sent to desktop Hands.

Per-tab capture targets500ms. Originals are bounded by600 frames/five minutes per tab and192MiB globally, so actual history can be shorter. browser_history samples chronological panels and returns exact image view requests. Pass full-original normalized crop coordinates to browser_view with the same image_id for zoom. A historical image can be viewed after its10s input lifetime but cannot drive current pointer input.

Open dialogs are reported in observations/status; use exact session/tab/dialog_id plus a unique action_id and explicit accept decision. Never silently accept an unexpected page dialog. Uploads use staged copies: owner-selected files, or task-authorized generated files from agent_workspace.path through stage_agent_file. Do not call owner staging operations to access arbitrary files. Downloads remain in Downloads/Dots Net and never execute automatically.

On uncertain browser mutation, use `browser_session action=action_status` with its original action_id. A repeated identical ID is deduplicated; a new ID is a new action. Restarted/incomplete actions may remain unknown: inspect state and report uncertainty rather than replaying. Pausing blocks new actions; resuming requires fresh observations and does not replay queued input.


## DOM action preparation and timeout recovery (Net0.16)

Target preparation no longer depends on renderer animation/timer callbacks. Exact semantic observation/frame/identity/visibility/occlusion checks remain. Before/after review screenshots are best-effort, each bounded to1.5s; a compositor stall reports visuals.before/after.available=false and its reason rather than treating an image as present or blocking a valid DOM action indefinitely. Canvas pointer actions retain their separate exact fresh-image requirements. Verify real resulting field/cart state; submitted is not task success.

Browser action failures now include stage, command_method when known, and input_submitted. COMMAND_TIMEOUT identifies a transport/protocol wait, not proof that clear/fill itself failed. When input_submitted=false, reobserve and decide the pending action; when true or missing/unknown, inspect actual state and action_status before any retry. Never replay an uncertain input with a new ID without checking its outcome. A failed review screenshot does not authorize skipping DOM validation.

SESSION_EXPIRED means supplied session identity is invalid. Get current session/tabs and fresh observations of the same authorized task; do not copy old refs into a new session or silently act on another tab. Compare current identity with the diagnostic record before attributing the error to a restart. fill replaces using text; type inserts using text; clear empties the exact field. Inspect actual values, especially quantities and exact customer names, before adding/submitting.

Frozen revision4 was preserved. Installed developer QA on Net0.16 completed P1x2 and P2x3 through that unchanged function, reached/checked both checkpoints per invocation, and verified the99.48-dollar cart with zero order submissions. This is execution qualification, not Luna adoption/latency or a scored experiment. Preserve adopt40b1125/two-products (failed) and all original24 outcomes. For the fresh Luna follow-up use a NEW unscored trial ID, e.g. two-products-luna016, in adopt40b1125 with condition=frozen. Begin before worker discovery, start a dedicated fixture, inspect/list/get revision4, perform the same two combinations, and return checkpoint overhead and invocation evidence. No order submission or full benchmark rerun.


## Save an existing buffered picture (Net0.17 / Body0.42)

The500ms policy schedules attempts; actual coverage may be empty, delayed or evicted. Inspect visual_buffer in browser_session status/tabs, including capture_in_progress/age/stage and last_error. The sampler skips opening/loading tabs so it cannot strand capture on a temporary blank renderer during navigation. Native capture and screenshot fallback have bounded waits; unavailable evidence remains explicit.

browser_view normally uses the latest <=1s same-document buffered original. fresh=true explicitly requests a new image; image_id views an exact still-buffered original. To save a moment already in the buffer, use at_utc (full ISO timezone), tolerance_ms (default1000, max30000), retain=true. It selects only that tab's nearest frame, returns original capturedUtc and signed offset_from_requested_ms, and never takes a new screenshot or substitutes a frame outside the tolerance. No matching frame means BUFFER_FRAME_UNAVAILABLE. Do not combine fresh/image_id/at_utc. Inspect the actual returned image and timestamp; nearest is not proof of the intended application state.

```json
{"tab_id":"exact-tab-id","at_utc":"2026-11-26T09:00:00.000Z","tolerance_ms":1000,"retain":true,"max_edge":1280}
```

retained contains the original full-image path, SHA256, source_id, capturedUtc and an evidence_id/body_activity image request. A crop changes only the returned view; retention preserves full original bytes. The activity image archive is bounded by the existing settings/age quota (default24h), independent of the5-minute rolling buffer. For durable benchmark evidence immediately body_benchmark attach the retained.path with tab/time/source identity in its label, before ending/closing the owned tab. Attach the timestamp/ID/hash metadata too. Saving a picture is not saving browser/DOM state and does not create a replayable snapshot. Historical retrieval never renews input authorization. Capture/rendered-file export time must not replace capturedUtc.
