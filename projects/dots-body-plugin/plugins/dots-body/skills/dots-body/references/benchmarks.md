# Controlled RWI benchmarks (Body 0.38 / helper 0.1.19)

Read this for explicitly requested Paint/Dots Net learning, transfer or A/B studies. `body_benchmark` controls experiments; it never drives the application or calls a model. Discover the live schema. Use native tools or this skill's bundled helper. If Body is offline, explicitly `body_session start`; status does not launch it.

## Lock the experiment

`create` requires a unique `study_id` (safe name, <=24 characters), `domain` (`paint` or `browser`), a `protocol` object and an optional `baseline` array of **exact** `{name,revision}` references. `model` records selected model/effort/speed as supplied, not independently verified identity. Protocol should state scoring, order, starting UI state, measurement boundaries, interventions, stopping policy, permitted primitives and known prior knowledge. The API persists it and all100 generated task specifications immutably; it does not certify experimental design.

Example arguments (replace primitives with deliberately selected real entries):

```json
{"action":"create","study_id":"luna_paint_01","domain":"paint","model":"Luna / medium / Standard (selected)","baseline":[],"protocol":{"purpose":"Learning then fresh-worker transfer and matched A/B","starting_state":"New blank document; record launch, zoom and remembered tool options","checks":"Generated task specification plus actual saved PNG inspection","order":"Five learning tasks; freeze; transfer; five matched A/B pairs with alternating order","interventions":"Record all parent/owner guidance","tokens":"Unmeasured unless supported external telemetry is available"}}
```

Starting references and their transitive dependencies are copied to a separate baseline store. Original definitions, maps and evidence are not modified. Baseline maps start empty: inspect the exact dependency manifest for embedded task knowledge before locking it. Empty baseline means no saved functions, not no automation primitives. Generic inline chains, keyboard/mouse batching and browser semantic tools remain available in every condition.

## Trial lifecycle

1. `begin` with exact study/trial IDs, condition, task_index1..100, optional scenario and model. Conditions: `baseline` (read-only starting snapshot), `learning` (mutable study store), `frozen` and `transfer` (read-only frozen store), and `native_c` (empty read-only toolkit, native worker tools only). It returns the locked task specification and server-clock start, **before** application setup. One active trial across the app; lifecycle switches reject live/paused flows or busy Hands. It does not reset the UI or start Hands/Net.
2. Complete the returned specification through ordinary observed UI/DOM. `mark kind=development_start/development_end`, `recovery_start/recovery_end`, `correction_start/correction_end`, `approval_start/approval_end`, `coordination_start/coordination_end`, `intervention`, or `note` records explicit intervals/context. Pair starts/ends and keep costs inside inclusive elapsed time. Notes are bounded to200/trial. New studies use measurement_contract3 (exact artifact seals plus common monotonic timing and external telemetry); existing contract2 studies retain their original specifications. Paint `saved` requires `path` to the saved PNG: exact canvas dimensions and PNG format are checked, the file is copied with its SHA256 and source mtime, and an immutable export is written immediately. A changed file becomes another retained artifact revision; no earlier revision/report is overwritten. Browser saved seals the committed server confirmation. `verified` requires the latest sealed hash to match the inspected file (optional `path`, default original source); browser verification also checks the server result. It remains a **caller assertion** about visual correctness, not automatic geometry certification. First legacy marker timestamps remain available; explicit report selections use the final sealed revision. Existing0.37 studies retain their original marker contract. Other marks append, so do not blindly replay an uncertain note request.
3. `attach` copies an exact local PNG/JPEG/JSON/Markdown file with a label; it accepts regular files <=16MiB. Attach the saved PNG, post-save screenshot and written checks immediately, before temporary images expire. A copy does not certify source capture time; preserve frame/action metadata separately.
4. Browser: call read-only `verify` and inspect its actual fields. Paint: inspect the actual PNG, dimensions, colors, geometry and text; attach the checks. UI success receipts alone are insufficient.
5. Stop Hands and finish any flows. `end` stops only the owned fixture, records the final library manifest and restores the ordinary library context. Missing verified endpoint produces `incomplete`; preserve it. Existing artwork and Net tabs are not closed. `export` with study/trial IDs writes an immutable `exports/report-<timestamp>-<id>.json` with original trial metadata, measured intervals/counts, coverage, function invocations, browser verification and evidence manifest. Export after every trial. Export is repeatable and never repeats application input. Use `until=saved/verified/ended/now` or timezone-qualified `end_utc` to align comparisons. Reports expose one interval, record-set hash, total/task/control accounting identity and labelled intervals. Export history is bounded to128 snapshots/32MiB per trial.

Example begin/mark/end/export arguments:

```json
{"action":"begin","study_id":"luna_paint_01","trial_id":"learn01","condition":"learning","task_index":1}
{"action":"mark","study_id":"luna_paint_01","trial_id":"learn01","kind":"saved","path":"C:\\absolute\\saved-badge.png"}
{"action":"attach","study_id":"luna_paint_01","trial_id":"learn01","path":"C:\\absolute\\saved-badge.png","label":"Actual saved PNG"}
{"action":"mark","study_id":"luna_paint_01","trial_id":"learn01","kind":"verified","note":"Record detailed checks in attached report"}
{"action":"end","study_id":"luna_paint_01","trial_id":"learn01"}
{"action":"export","study_id":"luna_paint_01","trial_id":"learn01"}
```

Exact repeated `begin` returns the same active trial; changed condition/task/scenario under that ID rejects. Ended IDs cannot be restarted. After an ambiguous call inspect status/files before retrying. An active trial survives app restart as measurement/library context, but live flows retain their normal `interrupted_unknown` semantics. Restart does not resume input or a fixture. If a used fixture is interrupted, preserve the trial and start another; do not reset away evidence.

## Learning, freeze and transfer

During learning save new functions/maps under `bench.<study_id>.…`. Baseline primitives cannot be edited in place; compose/wrap them or create a new prefixed procedure. Within-prefix revisions work normally. Deletion is disabled during all benchmark conditions. Existing library APIs, nested compiler lookups and UI library access use the condition's store, including exact version lookup. Old owner procedures cannot be fetched by guessing names/revisions through these interfaces.

After ending the learning trials, `freeze` once snapshots learned functions/maps. No overwriting a frozen toolkit. Use fresh conversations for `transfer` and A/B; do not pass learning transcripts or give procedure hints. Frozen trials cannot edit procedures: if repair is required, record it as a limitation/incomplete frozen result and conduct a separately labelled learning/repair trial. Do not silently unlock B.

Watcher state is separated by study/condition and scans only post-study activity. Automatic opportunities remain advisory. Raw historical activity, filesystem access and prior agent knowledge are **not** sandboxed. The coordinator controls lifecycle; a full-access agent could end a trial or read owner files. Such changes are protocol deviations. Do not claim adversarial isolation.

## Local browser fixture

In a browser trial call `fixture_start` to get a loopback-only, tokenized URL. It does not launch Net. A/B open it via Dots Net; C opens it in Codex’s built-in browser using native tools. Use the returned task's product IDs, quantities and delivery data. Products P1/P2/P3 have stable accessible names. Search/add each item, enter details, review the total, submit once, download and inspect the receipt using supported Files tools. Direct POST/backend mutations and worker network clients are excluded. A/B use only supported Dots Net tools; C may use the ordinary documented Codex browser tool surface, including its normal DOM/accessibility interactions, without Dots tools. Do not restrict C to pixels or access hidden fixture/backend state. Read-only fixture `verify` is allowed to assess the result.

`verify` compares server cart/delivery to the task, reports attempted submissions, committed orders, total and receipt requests. A receipt HTTP request is **not** proof the downloaded file was inspected. Attach independent receipt/PNG evidence. Duplicate submit attempts remain visible even when a stable token prevents duplicate committed orders. Starting a used fixture after restart rejects; new trial IDs supply clean state rather than erasing previous evidence.

Scenarios are fixed at begin: `normal`, `delay` (750ms review response), `validation` (first review asks confirmation of postal code), `layout` (catalog/cart order changes), `dialog` (native confirm before submission). Keep perturbation trials separate from ordinary trials and apply matched scenarios to both conditions. The first validation retry uses the same visible form; inspect the error and recover. Listener accepts loopback Host, token path and same-origin bounded POSTs; it has no reset/admin/mutation MCP endpoint. This is a disposable fixture, not an Internet-facing service or anti-cheat system.

## Metrics and retention

Activity rows are mirrored while a trial is active, with available action-linked evidence copied before archive eviction. Trial limits: 20000 metadata records /32MiB and128MiB evidence; explicit attachments <=16MiB each. Omissions are reported, not silently replaced/evicted. Studies<=50, trials<=100/study. Evidence is explicit experiment retention outside the rolling log cache; export/prune owned studies deliberately. Functions in the owner library are untouched. No continuous video recorder, physical input recorder or model calls were added.

`report.json` reuses ActivityTiming interval unions; overlapping input/wait/dispatcher layers are not additive. `task_dispatch_calls` separates instrumented task calls from `benchmark_control_dispatch_calls`; the raw timing dispatch total includes both. Dispatches cover the instrumented harness calls specified by timing metadata, not every shell/client/export/model action. Invocation summaries group nearest-recorded function by run/revision; repeated calls inside one run may be combined. Keep exact run evidence for a detailed call audit. Counts do not establish application correctness or classify mistakes. Mark and review incorrect edits, safe guard rejections, transport uncertainty and external assistance separately. Missing token telemetry stays unmeasured.

Sequential learning differences describe improvement over time; they do not isolate causality. Fresh-worker transfer tests retained knowledge. Matched A/B, with equivalent tasks/verification/start state and recorded order, estimates toolkit efficiency. Report failures and learning/repair costs alongside savings. Prior Sol results must retain their corrected model attribution and original metric definitions.

## Preserve documents between trials

After final save, inspect the retained PNG rather than reopening it into the active document and trying correction strokes. If a correction is necessary, perform it, save again, mark saved with its final path, inspect and verify that new hash. Do not call an earlier file revision the final edited document.

Use `body_benchmark action=transition` for a read-only preservation checklist and post-save input warning. It cannot certify an in-memory document is clean and never discards/saves/closes anything. Cancel unexpected prompts without save/discard, preserve the previous window and open a **separate** Paint window through observed UI. Verify a distinct document/window and blank canvas before the next trial. Record transition, approval and recovery costs. Historical inputs after a save are evidence to inspect, not automatic proof of a dirty file.

Original0.37 experiments remain diagnostic records. New exports do not overwrite their original reports or retroactively change their endpoint definitions. Missing independent pixel verification, physical Escape or fresh-model transfer cannot be inferred from package tests.


## Unscored frozen-toolkit adoption diagnostics

Outside an ACTIVE benchmark trial, function APIs use the owner library. A study-prefixed function returning Unknown function there does not establish that frozen-condition workers lacked access. Mount the intended context before discovery. Never begin a new trial in the original scored study just to work around this.

Coordinator-only setup is provided by `scripts/prepare-frozen-diagnostic.py` (Python3, bundled helper). It reads a source study's recorded frozen manifest, verifies its file set and hashes, creates a NEW study explicitly labelled unscored in its protocol, and copies the frozen revisions with original names/bytes. The source study and owner library are not changed. The diagnostic baseline/learning stores start empty; only its frozen store contains the copied snapshot. This is deliberate, auditable coordinator preparation, not worker permission to read or mount excluded filesystem stores.

```powershell
python '<skill-directory>/scripts/prepare-frozen-diagnostic.py' --source-study luna40b1125 --study <new-unique-diagnostic-id>
```

Preparation requires no active trial/flows and starts no fixture, worker or input. It refuses destination overwrite and modified/missing source manifest files. Read the returned ready begin arguments. Begin the NEW study's trial with condition=frozen BEFORE worker discovery; existing read-only function guards apply. Then list/get the permitted functions through their normal API. Do not rename functions to the diagnostic prefix or save their definitions into the owner library.

For the currently prepared copy, use study `adopt40b1125`, a NEW trial such as `two-products-luna016`, condition `frozen`, task_index1. `access-check` is already ended; it only qualified discovery/retrieval, with no fixture/input. Start a new dedicated fixture for two-products and give the fresh worker the active context. Test two product/quantity combinations, record exact invocation IDs and checkpoint overhead, verify DOM/cart values, and stop without order submission. End/export the diagnostic and retain its own written outcome. Because it intentionally does not complete all generated order requirements, the normal trial may end incomplete; that is not an adoption-test failure. Do not mark saved/verified for a full order that was not performed. No result from this study belongs in the original24-trial aggregate.

The original frozen function remains immutable. If repair is needed, report it and use a separately labelled learning copy later. This diagnostic establishes accessibility/adoption, not a causal speedup or historical cause of non-use.


## Native Codex comparison support (Body0.41 / helper0.1.22)

`create source_study_id=<source>` creates a NEW study with exact hash-verified copies of both the source baseline and frozen library, original function names/revisions preserved. It requires a frozen same-domain source, rejects simultaneous nonempty baseline references and refuses destination overwrite. Its freeze records source provenance. Source manifests/files and the owner library are unchanged. Do not use this to expose a counterpart's results to workers. Active contexts restrict status to that study and export to that exact trial. Source task specs are NOT imported: new studies lock the current specifications. Confirm/hash identical specs within each new matched A/B/C block.

`begin condition=native_c` mounts an empty read-only library. Public MCP/Body API Dots input, frame/DOM observations, functions, flows, maps, timing/history and browser tools reject with NATIVE_C_TOOL_RESTRICTED before input/auto-arming. Coordinator benchmark lifecycle, fixture, evidence and verification APIs remain available, plus health status and emergency Hands stop. This is a protocol guard, not an OS sandbox or role-based credential system: the coordinator must not feed Dots screenshots/history/recipes to C, and the worker must not call coordinator APIs or inspect excluded files. Owner UI/manual actions are not sandboxed.

C uses native Codex desktop computer use for Paint and Codex’s built-in browser/native browser tools for the browser fixture. Dots Net’s spectator UI is not the C browser. Preflight in the actual fresh Luna environment: verify tool availability AND reachability of the same disposable loopback fixture. If unavailable or unreachable, record capability-blocked; do not silently swap model, browser or harness. Record actual native tools/versions. No Dots browser input in C.

Common clock: coordinator marks worker_start immediately before dispatch and worker_end on return, identically in A/B/C. Provision before worker_start; attach/independently verify the actual saved artifact, then mark verified. New exports include common_measurement.worker_to_verified_ms and worker_elapsed_ms from the server's monotonic clock, independent of Dots input logs. Latest artifact revision's verification is authoritative. Missing/duplicate worker markers or a runtime restart make the relevant duration unavailable. A verification_end note alone does not certify correctness. setup_start/end, cleanup_start/end and verification_start/end can label extra work. Inclusive worker-to-verified time still includes waits, worker setup/recovery, scheduling and verification; do not subtract unknown gaps.

Native telemetry is NOT auto-collected. worker_telemetry explicitly distinguishes missing native measurements from zero. Coordinator may attach trace evidence and submit supported measured fields with external_measurement. It is immutable/idempotent per measurement_id; changed payload under that ID rejects. It records source plus numeric metrics (worker_dispatch_calls, observations, input_attempts, input_submissions, failures, guard_rejections, worker_elapsed_ms, tokens_input, tokens_output). Omit unknowns. Explicit caller telemetry is not independently certified; report its source. Never sum multiple snapshots or mix abstraction levels without defining the method.

```json
{"action":"create","study_id":"compare_browser_01","domain":"browser","source_study_id":"luna40b1125","model":"actual selected Luna/settings with source","protocol":{"purpose":"NEW preregistered A/B/C comparison; preserve old study","order":"Lock task indexes and ABC order before outcomes","native":"Codex built-in browser only; no Dots worker tools"}}
{"action":"begin","study_id":"compare_browser_01","trial_id":"c11","condition":"native_c","task_index":11}
{"action":"fixture_start","study_id":"compare_browser_01","trial_id":"c11"}
{"action":"mark","study_id":"compare_browser_01","trial_id":"c11","kind":"worker_start"}
```

After worker return, record worker_end; retain/inspect the receipt or PNG; use saved, read-only verify, verified only when their actual checks pass; end/export even failures. Attach the native trace before ending if available. Example telemetry (illustrative only, never submit invented values):

```json
{"action":"external_measurement","study_id":"compare_browser_01","trial_id":"c11","measurement_id":"trace-summary-01","source":"retained native trace filename/hash and counting method","metrics":{"worker_dispatch_calls":42}}
```

Baseline/frozen A/B use the SAME common markers and correctness rubric; retain Dots counters separately. Freeze definitions before scored work. Availability versus actual invocation are different results. Native capability smoke/software QA is not a scored model outcome. Do not append C to historical A/B tables after runtime and endpoint changes; run new matched blocks.
