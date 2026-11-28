# Cognitive Rover

A simulated autonomous rover whose decisions come from a Vision-Language Model instead of a
remote operator. The goal is to work around the Earth-Mars signal delay: the rover looks at its
own camera feed, reacts to collisions, and chooses its next move on its own.

```
Unity 3D (physics + camera)  <-- HTTP / JSON -->  FastAPI bridge  <-->  Google Gemini API
```

Graduation project. Work is split into two-week sprints.

## Status

| Sprint | Focus | State |
|--------|-------|-------|
| 1 | Unity-to-Python bridge, first image loop | Done |
| 2 | Gemini integration, structured decisions, closed control loop | Planned |

### Sprint 1 (done)
- Rover moves with `Rigidbody.MovePosition` / `MoveRotation` (gravity on, X/Z rotation locked).
- Obstacle collisions are detected with `OnCollisionEnter` and buffered as reports.
- A rover-mounted camera is captured every 3 s into a `RenderTexture`, encoded as JPG/Base64.
- Frame, telemetry (position, heading, speed) and collision reports are POSTed to `/analyze`.
- The backend validates the payload, stores recent frames and returns a stub decision.

## Repository layout

```
Cognitive-Rover/
├── Unity_Simulation/            Unity 6.3 LTS project
│   └── Assets/Scripts/
│       ├── RoverController.cs
│       └── RoverCameraStreamer.cs
└── Python_Backend/
    ├── main.py                  FastAPI bridge
    └── requirements.txt
```

## Requirements
- Unity 6.3 LTS
- Python 3.13

## Running

1. Start the backend:
   ```bash
   cd Python_Backend
   pip install -r requirements.txt
   python -m uvicorn main:app --host 127.0.0.1 --port 8000 --reload
   ```
2. Open `Unity_Simulation` in Unity and set
   `Edit > Project Settings > Player > Other Settings > Allow downloads over HTTP` to **Always allowed**.
3. Press Play. Drive with WASD or the arrow keys.

The Unity console should print a `[Streamer] Response` line every ~3 s and the backend should log
the matching `/analyze` request. Saved frames appear in `Python_Backend/frames/` (the newest 300 are kept).

## API

`POST /analyze` receives:

| Field | Type | Description |
|-------|------|-------------|
| image_base64 | string | JPG frame, Base64 encoded |
| width, height | int | Frame size in pixels |
| timestamp | float | Unity `Time.time` |
| position | float[3] | World position |
| heading_deg | float | Yaw in degrees |
| speed | float | Current speed in m/s |
| collisions | array | Collisions since the previous request (`obstacle_name`, `impact_speed`, `time`, `contact_point`) |

It currently answers with `{"status", "decision", "reasoning", "saved_frame"}`.
`GET /health` returns `{"status": "ok"}`.

## Known limitations
- Pushing into an obstacle with `MovePosition` can cause slight jitter.
- The ground plane is finite; the rover can drive off its edge.
- Obstacles are visually uniform, which will make them hard for the VLM to tell apart.

## Roadmap (Sprint 2)
- Gemini API call replacing the stub, with the key kept in an untracked `.env` file.
- Structured JSON decision (`move`, `turn`, `reasoning`) applied through `RoverController.SetCommand()`.
- Reverse manoeuvre after a collision.
- Persistent log of key decisions (frame + decision JSON) for the thesis evaluation.
