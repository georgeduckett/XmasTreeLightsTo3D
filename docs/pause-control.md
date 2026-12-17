# Pause / Next / Previous Controls

This PR adds UI and API controls for pausing the tree lights showcase, advancing to the next animation, going previous, and unpausing.

## Features

- **Pause** – Stops the timer while the current animation continues playing.
- **Next** – Advances to the next animation in the sequence.
- **Previous** – Goes to the previous animation (reverse order of `next`).
- **Unpause** – Re‑enables the timer.

## UI Buttons

Add the following buttons to the showcase UI:

- `<button onclick="location.href='/api/pause'">Pause</button>`
- `<button onclick="location.href='/api/next'">Next</button>`
- `<button onclick="location.href='/api/previous'">Previous</button>`
- `<button onclick="location.href='/api/unpause'">Unpause</button>`

## GET API Endpoints

| Endpoint | Description |
|---|---|
| `GET /api/pause` | Toggles pause state. When paused, the animation timer is stopped. |
| `GET /api/next` | Moves to the next animation. |
| `GET /api/previous` | Moves to the previous animation (reverse order of `next`). |
| `GET /api/unpause` | Re‑enables the animation timer. |

## Implementation Notes

- The back‑end should store a boolean `paused` flag and an integer `animationIndex`.
- `previous` simply decrements the index (wrapping around) opposite to `next`.
- State can be persisted in memory, a database, or query parameters as needed.
