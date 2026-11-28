# Environment discovery and reusable toolkits

Use this for unfamiliar desktop apps, Dots Net sites, or tasks with repeated UI procedures. Dot remains the planner and decision-maker. No additional model, key or autonomous execution engine is needed.

## Workflow

1. Inspect the actual app/page, document, layout and task. Search `body_toolkit list` by application/site or operation, then inspect relevant maps with `get`; search existing `body_functions` too. Reuse verified building blocks after checking their assumptions against current state.
2. In exploration mode, identify the tools required for this task and their access routes. Record an `exploring` map with `discovered` entries. Opening a tool can expose more controls; map those relationships through target descriptions and contracts. Do useful work without exhaustively mapping an entire application.
3. Build small parameterized functions: select a tool, configure its options, reveal a form, choose filters, set a value or save a document. Function definitions accept optional `contract` with purpose and string arrays preconditions/postconditions/verification/recovery/assumptions. These are instructions for your reasoning, not runtime assertions. Get existing flow templates and validate before running.
4. Test on disposable task content. Inspect real source pixels/results after input. Link exact saved function revisions and verification evidence to the control; mark it `verified` only after checking the intended outcome. Submission, a completed flow, or a valid schema alone does not prove success. Retain important images with body_activity retain linked to the tested function revision; recording an evidence_id in a map alone does not preserve the cached image.
5. Compose small functions inside larger flows using call/repeat/branch, typed parameters, waits and checkpoints. Compiling pins revisions. Read and satisfy the contracts returned with pinned functions; inspect state at transitions that can change layout or targets. Prefer state-based browser waits to arbitrary delays.
6. On an unexpected state, inspect the failed result, actual page/screen and relevant activity summary/details/images. Determine which actions completed. Resume the same paused run where supported; never replay uncertain actions blindly. Diagnose stale geometry, open popups, wrong selection, changed DOM, navigation or timing before changing code. Bound recovery to a few evidence-driven attempts, then report a concrete blocker if progress stops.
7. Save a revised function only after verifying its correction. Update the map to point to that exact tested revision. Preserve old revisions. On a layout/app/site change, mark affected entries `needs_revalidation`; rediscover anchors/targets and test affected functions. A failed attempt does not erase a working version. A fresh session must load and revalidate the map, not assume it matches current state.

## API and storage

`body_toolkit` supports `templates`, `list`, `get`, `save`, `delete`.

- list: optional query (searches map content), offset and limit1..100; follow next verbatim.
- get: name, optional exact revision, offset/limit for descending revision numbers. Missing revision selects latest.
- save: definition, expected_revision (0 new; current revision when editing), optional note. Atomic immutable revisions; conflicts reject without overwriting. Update is a whole map, so get the current definition first.
- delete: name and expected_revision; explicitly removes all revisions of that map. Functions remain. Functions linked by any retained map revision cannot be deleted until that map is explicitly removed.

Maps live under the same persistent automations root as functions, survive restarts/updates, share the library's storage soft warning, and are never automatically evicted. Map payload64KiB, up to200 controls per map, up to32 function/evidence links per control. Split large applications by task/workspace. The owner can inspect them under Automations → Environment toolkits. Toolkit calls never execute functions, arm Hands, or launch Net.

Environment fields: application (required), optional url_pattern, version, layout, assumptions (string array). url_pattern is descriptive, not an access rule. phase: exploring, ready, needs_revalidation. Map coverage is task-relative; ready does not mean the entire application was explored.

Controls use unique stable IDs. status: discovered, candidate, verified, needs_revalidation. Each requires label, target and contract. target has strategy desktop_relative/dom/visual, description, optional anchor/role/name/css. These describe how to locate a current target, not executable cached target IDs. Reobserve Dots Net and resolve unique current elements; duplicate matches stop for disambiguation. For desktop, map exact inspected view coordinates with screen_target and pass current geometry/parameters into functions. Do not save stale frame/window IDs in reusable procedures.

Evidence has checked_utc plus action_id, run_id or evidence_id, optionally note. verified requires at least one exact function revision and an evidence record. The API validates shape and linked function existence; verification is explicitly your claim based on inspected results, not independent certification by the app. Historical images can expire. Retain selected evidence separately when needed.

## Example map (after an actual test)

```json
{
  "action": "save",
  "expected_revision": 0,
  "note": "Verified on disposable content; see evidence",
  "definition": {
    "name": "editor.tools",
    "description": "Tools needed for the current document task",
    "kind": "desktop",
    "phase": "exploring",
    "environment": {"application": "Editor", "layout": "Toolbar above document", "assumptions": ["Resolve current toolbar geometry"]},
    "controls": [{
      "id": "configure_brush",
      "label": "Configure brush",
      "status": "candidate",
      "target": {"strategy": "desktop_relative", "description": "Brush controls in current toolbar", "anchor": "toolbar"},
      "contract": {
        "purpose": "Choose brush and size, then return to the document",
        "preconditions": ["Correct document visible", "No modal dialog"],
        "postconditions": ["Requested brush and size selected", "Picker closed"],
        "verification": ["Inspect selected tool and a disposable test stroke"],
        "recovery": ["Inspect and dismiss unexpected picker before remapping"],
        "assumptions": ["Parameter coordinates come from the current view"]
      },
      "functions": [],
      "evidence": []
    }]
  }
}
```

After testing your saved function, add `functions:[{"name":"editor.configure_brush","revision":1}]` and `evidence:[{"action_id":"<actual action ID>","checked_utc":"<actual ISO timestamp>","note":"Inspected selected state and test output"}]`, then mark verified and save against the current map revision. Use actual values, not these placeholders.

For Dots Net use kind browser, an environment URL description and target strategy dom with role/name or a locator description. A function can observe → reveal a menu → observe again → select its uniquely identified item → wait → verify. Reacquire targets after navigation or DOM replacement. Use browser pixels for canvas/custom controls where semantics do not expose the needed operation. No desktop-coordinate mixing with browser CSS coordinates.
