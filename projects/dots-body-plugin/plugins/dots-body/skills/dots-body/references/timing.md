# Selected-range timing and task markers

Use body_timing for cheap aggregate inspection of retained desktop/browser/action/dispatch metadata. It never activates capture, Hands or Net. Inspection APIs themselves (body_timing/body_activity/body_watcher/body_actions) are excluded from dispatcher telemetry to prevent observation feedback. Other MCP calls through the native dispatcher/helper are instrumented after this update, including read-only status calls. Calls outside this connector, cloud reasoning, shell execution, client image export and delivery latency are not measured.

## Time a task or iteration

Before task setup, send:
```json
{"action":"mark","kind":"start","label":"Badge iteration 1","marker_id":"badge1-start-unique"}
```
Save the returned marker.span_id. At the end of production, mark kind=end with that span_id and a unique marker_id. After inspecting actual output and confirming the saved artifact, mark kind=verified with the same span_id and another unique marker_id. Verification is your claim based on evidence, not automatic certification by the tool.

Record toolkit-development time as a separate span, ideally outside the per-iteration execution span. Overlapping/nested spans are allowed but their elapsed durations must not be added without checking overlap. A span has one start/end/verified endpoint each, plus optional note markers. Keep marker IDs and reuse identical IDs/arguments after uncertain responses; changed arguments reject. A repeated start without its original ID is not idempotent. Markers use the app's UTC clock and existing bounded metadata storage; they do not create an unbounded new journal. Missing/evicted starts reject later markers explicitly.

Measure artifact work with named spans for saving, verification, and transfer when those phases matter to the study. Begin and end each span around the actual phase. Record screenshots used for visual review separately from document saves or file transfers. Follow every `next` page for the intended range when exporting a long run.

```json
{"action":"measure","span_id":"<returned span>","until":"verified"}
```
Default until=verified. until=end selects the production endpoint. Missing endpoint returns an explicitly open selection through now, not a completed-task duration. Query markers with action=markers, optional span_id/UTC bounds and limit1..100/offset; follow next verbatim. Older endpoints can expire with metadata retention.

## Highlight a section of logs

```json
{"action":"measure","from_action_id":"<first ID>","through_action_id":"<last ID>"}
```
Uses the first action's source start through the last action's recorded completion. Both endpoints must be retained and complete at the end boundary. It does not prove the artifact was verified. Do not combine ID-pair/span selectors with UTC boundaries.

Other selectors:
```json
{"action":"measure","start_utc":"2026-11-22T21:00:00Z","end_utc":"2026-11-22T21:10:00Z"}
{"action":"measure","run_id":"<run ID>"}
{"action":"measure","function_name":"<saved function>","revision":1}
```
Choose one span, ID pair, run or function selector. UTC bounds can restrict a run/function query. With no selector, default last1hour. Runs/functions use their retained record boundaries, not the flow's moving updatedUtc field or an assumed end-to-end completion. Inputs are attributed to the nearest recipe invocation. `grouping=legacy_run_revision` means an older group may combine several calls. Parameters and workloads can differ even for the same revision. The response returns up to 100 invocation summaries and the total group count. Use `dispatches_by_tool_action` to distinguish tool work such as chain starts, status checks, and reviews.

## Interpret the metrics

- elapsed_ms: selected start→end. Explicit markers capture user-defined task boundaries; raw action/function spans do not include unrecorded preparation or later verification.
- recorded_input_ms: union of clipped input intervals. Parent sequences and child steps do not add their durations twice.
- explicit_wait_ms: union of recorded wait intervals. Input and waits can overlap; input_and_wait_overlap_ms makes that overlap explicit.
- recorded_dispatch_ms: union of instrumented MCP dispatcher start→return intervals, including local routing/server waits but excluding client export/model time. This overlaps the action/wait layer; do not add them.
- unattributed_gap_ms: selected time outside the union of input/wait/dispatch intervals. It is not identified as reasoning, network latency, intentional waiting or waste. Old logs lack new dispatcher telemetry; eviction can also create gaps.
- input_calls, direct_input_calls, function_input_calls, retained step counts, dispatch_calls/by-tool, failed/uncertain counts, incomplete and estimated-completion records clarify coverage. Successful submission is not application success.

Aggregate unions clip to the selection. Invocation summaries describe original retained record bounds and may extend beyond a clipped selection. Ranges crossing clock corrections, app restarts or missing records need interpretation. Timings use one UTC clock; dispatcher_elapsed_ms in raw telemetry is also captured by a local monotonic stopwatch. No engine can reconstruct missing baseline endpoints retroactively.

## Ranked highlights

Timing reports and body_watcher expose priority, priority_score, question and ready body_timing/body_activity review requests. Priority combines recurrence, recorded duration and failure impact; it is a deterministic heuristic, not predicted savings.

- direct_sequence/composition_gap: repeated setup or function combinations from the existing matcher.
- repeated_failures: similar source/context/action/function failures; not automatically labelled retries or safe to replay.
- status_polling: at least5 recorded status requests for the same tool/run in a30second UTC chunk. Consider a less frequent/bounded wait, but polling may be necessary.
- function_slowdown: at least4 recorded invocation groups with the same source/context/revision/action shape; later-half median span at least1.5× and1second longer. Span includes observation gaps; different inputs can explain it. Compare evidence before changing code.
- unattributed_gap: intervals >=15s with no retained completed timing coverage, ranked low. These include legitimate planning, waiting, offline time and eviction; investigate rather than blaming the agent.

At checkpoints select high-value candidates, inspect exact evidence, change one useful function/composition or polling strategy, then measure a comparable verified run. Preserve necessary observations and report development time separately. Dismiss unrelated/necessary activity; resolve only after testing a linked function revision. Do not force every slowdown into a macro.

Bounds: <=10000retained records/16MiB/1024chunk files per timing/watcher scan; truncation/read errors set partial_coverage. Missing older records and pre-update telemetry cannot always be detected. Up to20 timing highlights,40 watcher candidates,128review decisions/7days and1MiB watcher cache. Dispatcher records and markers share the existing flow partition of bounded activity metadata; no new unlimited log or images. Markers/telemetry appear in body_activity details; the input/wait overview excludes them so they are not counted as injected actions.

The owner can select action rows in Activity and choose Time selection to inspect the aggregate; Automations → Automation opportunities shows ranked review candidates. These panels do not execute actions.
