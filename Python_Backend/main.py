"""FastAPI bridge between the Unity simulation and the VLM (Sprint 1: stub response only).

Run from this folder:
    python -m uvicorn main:app --host 127.0.0.1 --port 8000 --reload
"""
import base64
import binascii
import logging
import time
from pathlib import Path

from fastapi import FastAPI, HTTPException
from pydantic import BaseModel

logging.basicConfig(level=logging.INFO, format="%(asctime)s | %(levelname)s | %(message)s")
logger = logging.getLogger("rover-bridge")

FRAMES_DIR = Path(__file__).resolve().parent / "frames"
FRAMES_DIR.mkdir(exist_ok=True)

SAVE_FRAMES = True       # set to False to stop writing frames to disk
MAX_SAVED_FRAMES = 300   # oldest frames are deleted beyond this limit

app = FastAPI(title="Cognitive Rover Bridge", version="0.1.0")


class Collision(BaseModel):
    obstacle_name: str
    impact_speed: float
    time: float
    contact_point: list[float] = []


class AnalyzePayload(BaseModel):
    image_base64: str
    mime_type: str = "image/jpeg"
    width: int
    height: int
    timestamp: float
    position: list[float]
    heading_deg: float
    speed: float
    collisions: list[Collision] = []


class AnalyzeResponse(BaseModel):
    status: str
    decision: str
    reasoning: str
    saved_frame: str


def prune_frames() -> None:
    frames = sorted(FRAMES_DIR.glob("frame_*.jpg"))
    for old_frame in frames[:-MAX_SAVED_FRAMES]:
        old_frame.unlink(missing_ok=True)


@app.get("/health")
def health() -> dict[str, str]:
    return {"status": "ok"}


@app.post("/analyze", response_model=AnalyzeResponse)
def analyze(payload: AnalyzePayload) -> AnalyzeResponse:
    try:
        image_bytes = base64.b64decode(payload.image_base64, validate=True)
    except (binascii.Error, ValueError):
        raise HTTPException(status_code=400, detail="image_base64 is not valid Base64.")

    file_name = ""
    if SAVE_FRAMES:
        file_name = f"frame_{int(time.time() * 1000)}.jpg"
        (FRAMES_DIR / file_name).write_bytes(image_bytes)
        prune_frames()

    logger.info(
        "t=%.1fs | %.1f KB | pos=%s | heading=%.0f | speed=%.2f | collisions=%s",
        payload.timestamp,
        len(image_bytes) / 1024,
        [round(v, 2) for v in payload.position],
        payload.heading_deg,
        payload.speed,
        [c.obstacle_name for c in payload.collisions],
    )

    # Sprint 2: the Gemini call replaces this stub.
    return AnalyzeResponse(
        status="ok",
        decision="STOP",
        reasoning="Stub response (Gemini not connected yet).",
        saved_frame=file_name,
    )