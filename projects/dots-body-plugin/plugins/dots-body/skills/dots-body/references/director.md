# Director sessions

Use an authorized Dots Body connector on the target Windows desktop. The director can call `body_director` in its own chat when the direct connector is exposed. The supported owner helper can also call it. Direct MCP returns image blocks. The helper returns local image paths. The worker chat is independent of either route.

## Worker setup

1. Before starting timed work, call `body_flow` with `{"action":"director_open","worker":"<worker chat label>","program":"Microsoft Paint"}`. Share the returned private `session_id` with the authorized director. The worker label is supplied by the caller.
2. Pass it as `director_session_id` on each new `body_flow start` and each `body_functions save` or `rollback`. Resume inherits the chain's session. If the task uses a pinned reference, also pass its `reference_id` on each new chain.
3. Close after final evidence and review with `body_flow {"action":"director_close","director_session_id":"<session ID>"}`. The director can continue reading retained evidence until the session expires 24 hours after opening. Only explicitly linked chains and recipe changes are included.

## Director reads

Call `body_director` with the exact `session_id` and one action.

- `snapshot` shows the declared worker, active chain, pending steps, latest completion and visual review.
- `image` returns the latest retained settled desktop chain image with the pinned reference. When no settled image is retained, it may return a completed chain image with its actual settling status. Provide `x`, `y`, `width` and `height` together as fractions of the original image for a crop.
- `activity` returns completed actions, rejections, recoveries and chain boundaries. Use `since_utc` for a delta and follow `next` to finish the page sequence. Carry forward `next_since_utc` and deduplicate overlapping action IDs. Recorded input, waits and dispatch timing can overlap. Unattributed gaps have unknown causes.
- `recipes` shows the starting inventory and tagged additions or revisions with program and tag metadata. Use `since_utc` to request only changes past a previous cutoff. Invocation counts are based on actual recorded recipe calls. Good chain reviews count worker-verified chains using a revision.
- `evidence` takes exactly one `run_id`, `action_id` or `frame_id` from the same session. Read its `status`, including explicit `evidence_unavailable` and `evidence_expired` responses. An optional crop uses the same four fields as `image`. Add `limit` to list matching evidence metadata, follow `next` for more, and use an entry's `image_request` to attach that frame.

Director images are historical and carry no input coordinates. Reads use the existing Windows owner permissions and the private session ID. They do not activate Hands, renew the lease, switch windows or tabs, or cancel a worker. Use the app's normal permissions for any other operation.
