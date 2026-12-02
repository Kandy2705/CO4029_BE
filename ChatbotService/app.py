"""Agentic AR assistant: answers campus questions from the data managed on the admin page.

No language model. Each question is matched with BM25 (rank_bm25) against the support questions that have an
answer, the buildings (name + "Mô tả") and the rooms; the best match is the reply when it contains at least half of the question's meaningful words.

Contract used by the Backend (ChatbotApiService):
    POST /chat?format=tmp   header X-API-Key   body {message, history_id, user_id}
    -> {"type": "text", "content": {"role": "assistant", "content": "<reply>"}}
"""

import hmac
import os
import re
import time
import unicodedata

import httpx
from fastapi import FastAPI, Header, HTTPException
from pydantic import BaseModel
from rank_bm25 import BM25Okapi

SUPABASE_URL = os.environ.get("SUPABASE_URL", "").rstrip("/")
SUPABASE_KEY = os.environ.get("SUPABASE_SERVICE_ROLE_KEY", "")
API_KEY = os.environ.get("CHATBOT_API_KEY", "")
CACHE_SECONDS = int(os.environ.get("CACHE_SECONDS", "300"))
MIN_COVERAGE = float(os.environ.get("MIN_COVERAGE", "0.5"))

# Question words that say nothing about the topic (accents removed).
STOPWORDS = set(
    "o dau the nao la gi toi minh ban co khong ko may bao nhieu cho hoi xin vui long a ah nhe nha di den toi "
    "lam sao nhu can duoc va voi cua cac nhung mot thi ma nay do".split()
)

FALLBACK = (
    "Mình chưa có thông tin cho câu hỏi này. Bạn có thể hỏi về một tòa nhà (ví dụ \"Tòa B9 ở đâu?\"), "
    "một phòng (ví dụ \"Phòng B9-104 ở tầng mấy?\") hoặc cách dùng ứng dụng, "
    "hoặc gửi câu hỏi tới trung tâm hỗ trợ trong phần Cài đặt."
)

app = FastAPI(title="Agentic AR assistant")


class ChatRequest(BaseModel):
    message: str
    history_id: str | None = None
    user_id: str | None = None


def tokenize(text: str) -> list[str]:
    """Lower case, Vietnamese accents removed (đ -> d), split into words."""
    text = unicodedata.normalize("NFD", (text or "").lower().replace("đ", "d"))
    text = "".join(c for c in text if unicodedata.category(c) != "Mn")
    return re.findall(r"[a-z0-9]+(?:-[a-z0-9]+)*", text)


def fetch(table: str, select: str) -> list[dict]:
    response = httpx.get(
        f"{SUPABASE_URL}/rest/v1/{table}",
        params={"select": select},
        headers={"apikey": SUPABASE_KEY, "Authorization": f"Bearer {SUPABASE_KEY}"},
        timeout=10,
    )
    response.raise_for_status()
    return response.json()


def build_documents() -> list[tuple[str, str]]:
    """(text to match, reply) for every answerable item."""
    docs: list[tuple[str, str]] = []

    answers: dict[str, str] = {}
    for a in fetch("answer", "question_id,content,create_date"):
        if a.get("question_id") and a.get("content"):
            answers[a["question_id"]] = a["content"]  # several answers: the last one read wins
    for q in fetch("question", "id,content"):
        if q.get("id") in answers:
            docs.append((q["content"], answers[q["id"]]))

    buildings = {b["id"]: b for b in fetch("building", "id,name,content")}
    for b in buildings.values():
        name, about = (b.get("name") or "").strip(), (b.get("content") or "").strip()
        if name:
            docs.append((f"toa {name} {name} {about}", f"{name}: {about}" if about else f"{name} có trong bản đồ khuôn viên."))

    floors = {f["id"]: f for f in fetch("floor", "id,building_id,floor_number,name")}
    for r in fetch("room", "floor_id,room_code,name,description"):
        code = (r.get("room_code") or "").strip()
        floor = floors.get(r.get("floor_id")) or {}
        building = buildings.get(floor.get("building_id")) or {}
        if not code:
            continue
        bname = building.get("name") or ""
        label = (r.get("name") or "").strip() or f"Phòng {code}"
        where = f"tầng {floor.get('floor_number')}" if floor.get("floor_number") is not None else ""
        if bname:
            where = f"{where} tòa {bname}".strip()
        reply = label + (f" nằm ở {where}." if where else ".")
        if r.get("description"):
            reply += f" {r['description']}"
        reply += " Bạn có thể chọn phòng này trong ô điểm đến của trang AR để được dẫn đường."
        docs.append((f"phong {code} {bname} {bname}-{code} {label} {r.get('description') or ''}", reply))
    return docs


_cache: dict = {"at": 0.0, "docs": [], "bm25": None}


def index():
    if _cache["bm25"] is None or time.time() - _cache["at"] > CACHE_SECONDS:
        docs = build_documents()
        _cache.update(at=time.time(), docs=docs, bm25=BM25Okapi([tokenize(text) for text, _ in docs]) if docs else None)
    return _cache["docs"], _cache["bm25"]


def answer(message: str) -> str:
    docs, bm25 = index()
    words = [w for w in tokenize(message) if w not in STOPWORDS]
    if not docs or not words:
        return FALLBACK
    scores = bm25.get_scores(words)
    best = max(range(len(docs)), key=lambda i: scores[i])
    matched = set(tokenize(docs[best][0]))
    coverage = sum(w in matched for w in words) / len(words)
    return docs[best][1] if scores[best] > 0 and coverage >= MIN_COVERAGE else FALLBACK


@app.get("/health")
def health():
    return {"ok": True}


@app.post("/chat")
def chat(request: ChatRequest, x_api_key: str = Header(default="")):
    if not API_KEY or not hmac.compare_digest(x_api_key, API_KEY):
        raise HTTPException(status_code=401, detail="Invalid API key")
    try:
        reply = answer(request.message)
    except httpx.HTTPError:
        raise HTTPException(status_code=503, detail="Campus data unavailable")
    return {"type": "text", "content": {"role": "assistant", "content": reply}}
