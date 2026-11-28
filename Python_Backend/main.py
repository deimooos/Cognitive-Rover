"""Cognitive Rover - FastAPI bridge (Sprint 1).

Receives camera frames and telemetry from Unity, saves the frames for debugging
and returns a stub decision. The Gemini VLM call will replace the stub in Sprint 2.

Run from the Python_Backend folder:
    uvicorn main:app --host 127.0.0.1 --port 8000 --reload
"""
import base64
import binascii
import logging
import time
from pathlib import Path

from fastapi import FastAPI, HTTPException
from pydantic import BaseModel, Field

logging.basicConfig(level=logging.INFO, format="%(asctime)s | %(levelname)s | %(message)s")
logger = logging.getLogger("rover-bridge")

FRAMES_DIR = Path(__file__).resolve().parent / "frames"
FRAMES_DIR.mkdir(exist_ok=True)

app = FastAPI(title="Cognitive Rover Bridge", version="0.1.0")


class Collision(BaseModel):
    obstacle_name: str
    impact_speed: float
    time: float
    contact_point: list[float] = Field(default_factory=list)


class AnalyzePayload(BaseModel):
    image_base64: str
    mime_type: str = "image/jpeg"
    width: int
    height: int
    timestamp: float
    position: list[float]
    heading_deg: float
    speed: float
    collisions: list[Collision] = Field(default_factory=list)


class AnalyzeResponse(BaseModel):
    status: str
    decision: str
    reasoning: str
    saved_frame: str


@app.get("/health")
def health() -> dict[str, str]:
    return {"status": "ok"}


@app.post("/analyze", response_model=AnalyzeResponse)
def analyze(payload: AnalyzePayload) -> AnalyzeResponse:
    try:
        image_bytes = base64.b64decode(payload.image_base64, validate=True)
    except (binascii.Error, ValueError):
        raise HTTPException(status_code=400, detail="image_base64 is not valid Base64.")

    file_name = f"frame_{int(time.time() * 1000)}.jpg"
    (FRAMES_DIR / file_name).write_bytes(image_bytes)

    logger.info(
        "t=%.1fs | %.1f KB | pos=%s | heading=%.0f | speed=%.2f | collisions=%s",
        payload.timestamp,
        len(image_bytes) / 1024,
        [round(v, 2) for v in payload.position],
        payload.heading_deg,
        payload.speed,
        [c.obstacle_name for c in payload.collisions],
    )

    # Sprint 2: replace this stub with the Gemini VLM call.
    return AnalyzeResponse(
        status="ok",
        decision="STOP",
        reasoning="Stub response (Gemini not connected yet).",
        saved_frame=file_name,
    )