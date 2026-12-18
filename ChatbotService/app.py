"""Agentic AR assistant: answers campus questions from the data managed on the admin page.

Retrieval-augmented generation (RAG):
1. Retrieve (hybrid): the question is matched against the support questions that have an answer, the buildings
   (name + "Mô tả") and the rooms in two ways:
   - BM25 (rank_bm25) on words, accents removed: items with a positive score, best first;
   - semantic search on Jina embeddings (jina-embeddings-v3, 1024 dimensions): items whose cosine similarity to the
     question is at least MIN_SIMILARITY, best first.
   The two rankings are fused with Reciprocal Rank Fusion, score = sum(weight / (RRF_K + rank)), and the TOP_K best
   items are the context. Without JINA_API_KEY, or when Jina fails, only the BM25 ranking is used.
2. Generate: the question and that context go to a language model through an OpenAI-compatible chat
   completions API (default: Groq, free plan, model openai/gpt-oss-120b), told to answer only from the context.
Without LLM_API_KEY, or when the model fails, is rate limited or times out, the reply is the best BM25 match as before
(used when it contains at least half of the question's meaningful words), so the assistant always answers.

Navigation: a request for directions ("chỉ đường tới B9", "dẫn tôi đến thư viện", "take me to C6") is recognised by
rules, without calling the model. The destination is a room or building named in the question, else the one building
whose own description states it outright ("Dãy nhà B9, nơi đặt Khoa Môi trường..." for "đường tới khoa môi trường").
The reply then carries "navigation" and the app shows a "Chỉ đường" button that opens AR guidance there. A request
whose destination is not found gets NAVIGATION_UNKNOWN, without the model (which could guess a building from a mere
mention), unless it matches a support question ("không hiện mũi tên chỉ đường"), which is answered as usual.

Contract used by the Backend (ChatbotApiService):
    POST /chat?format=tmp   header X-API-Key   body {message, history_id, user_id}
    -> {"type": "text", "content": {"role": "assistant", "content": "<reply>"},
        "navigation": {"building_id", "building", "room", "label"} or null}
    GET /stats              header X-API-Key   -> usage since start (counts, tokens, Groq rate limits, latency)
Usage is kept in memory and starts over when the service restarts; it never contains a question or an answer.
"""

import hmac
import os
import re
import time
import unicodedata
from collections import deque
from datetime import datetime, timedelta, timezone

import httpx
import numpy as np
from fastapi import FastAPI, Header, HTTPException
from pydantic import BaseModel
from rank_bm25 import BM25Okapi

SUPABASE_URL = os.environ.get("SUPABASE_URL", "").rstrip("/")
SUPABASE_KEY = os.environ.get("SUPABASE_SERVICE_ROLE_KEY", "")
API_KEY = os.environ.get("CHATBOT_API_KEY", "")
CACHE_SECONDS = int(os.environ.get("CACHE_SECONDS", "300"))
MIN_COVERAGE = float(os.environ.get("MIN_COVERAGE", "0.5"))
TOP_K = int(os.environ.get("TOP_K", "5"))
LLM_KEY = os.environ.get("LLM_API_KEY", "")
LLM_URL = os.environ.get("LLM_URL", "https://api.groq.com/openai/v1").rstrip("/")
LLM_MODEL = os.environ.get("LLM_MODEL", "openai/gpt-oss-120b")
LLM_REASONING_EFFORT = os.environ.get("LLM_REASONING_EFFORT", "low")  # gpt-oss reasons before answering; keep it short
LLM_TIMEOUT = float(os.environ.get("LLM_TIMEOUT", "8"))  # the app gives up after 15 s
JINA_KEY = os.environ.get("JINA_API_KEY", "")
JINA_URL = os.environ.get("JINA_URL", "https://api.jina.ai/v1/embeddings")
JINA_MODEL = os.environ.get("JINA_MODEL", "jina-embeddings-v3")
EMBED_TIMEOUT = float(os.environ.get("EMBED_TIMEOUT", "4"))  # with LLM_TIMEOUT stays under the app's 15 s
EMBED_BATCH = 64
MIN_SIMILARITY = float(os.environ.get("MIN_SIMILARITY", "0.25"))
RRF_K = int(os.environ.get("RRF_K", "60"))
BM25_WEIGHT = float(os.environ.get("BM25_WEIGHT", "1.0"))
VECTOR_WEIGHT = float(os.environ.get("VECTOR_WEIGHT", "1.0"))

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

SYSTEM_PROMPT = """Bạn là trợ lý của ứng dụng Agentic AR, ứng dụng dẫn đường bằng thực tế tăng cường trong khuôn viên \
Trường Đại học Bách khoa - ĐHQG-HCM.

QUY TẮC
1. Chỉ trả lời dựa trên phần DỮ LIỆU được cung cấp. Không tự thêm vị trí, số phòng, giờ mở cửa, số liệu hay thông tin \
nào không có trong dữ liệu.
2. Đọc dữ liệu cẩn thận: chỉ nói một khoa, phòng ban hay đơn vị nằm ở tòa nào khi dữ liệu khẳng định rõ, ví dụ \
"Dãy nhà B9, nơi đặt Khoa X" hoặc "Nhà A4 có Văn phòng Y". Một tên chỉ được nhắc tới (ví dụ "Xưởng Cơ khí C1 của Khoa \
Cơ khí" là nói về xưởng, không cho biết Khoa Cơ khí ở đâu; tên ngành học không cho biết vị trí) thì không suy ra vị trí.
3. Nếu dữ liệu không đủ để trả lời, nói rõ bạn chưa có thông tin và gợi ý gửi câu hỏi tới trung tâm hỗ trợ trong \
phần Cài đặt.
4. Nếu người dùng muốn được dẫn đường mà chưa rõ điểm đến, gợi ý ghi tên tòa hoặc phòng (ví dụ "Chỉ đường tới B9") \
hoặc chọn điểm đến trên trang AR.

CÁCH TRẢ LỜI
- Mặc định trả lời bằng tiếng Việt; người dùng hỏi bằng tiếng Anh thì trả lời bằng tiếng Anh.
- Thân thiện, ngắn gọn, tối đa 3 câu.
- Khi liệt kê nhiều mục, mỗi mục một dòng bắt đầu bằng "- ".
- Không dùng định dạng Markdown khác (không in đậm, không tiêu đề, không bảng)."""

NAVIGATION_REPLY = "Mình sẽ dẫn bạn tới {label}. Bấm nút \"Chỉ đường\" bên dưới để mở dẫn đường AR."
NAVIGATION_REPLY_EN = "I can guide you to {label}. Tap the \"Chỉ đường\" (Directions) button below to start AR navigation."
NAVIGATION_UNKNOWN = (
    "Mình chưa biết địa điểm này ở tòa nào nên chưa chỉ đường được. Bạn thử ghi tên tòa hoặc phòng, "
    "ví dụ \"Chỉ đường tới B9\", hoặc chọn điểm đến trên trang AR."
)

# Requests for directions (accents removed). "X ở đâu?" is a question, not a request: it is answered from the data.
NAVIGATION_PATTERNS = [re.compile(p) for p in (
    r"\bchi duong\b",
    r"\bdan (?:(?:toi|minh|em|tui|anh|chi|ban|giup)\s+){0,2}(?:di\s+)?(?:den|toi|ra|vao|qua)\b",
    r"\b(?:di|duong|lo trinh)\s+(?:den|toi|ra|qua|vao)\b",
    r"\b(?:lam sao|cach)\s+(?:de\s+)?(?:di\s+)?(?:den|toi)\b",
)]
NAVIGATION_PATTERNS_EN = [re.compile(r"\b(?:navigate|directions?|route|way|take me|guide me|get)\s+to\b")]
# Words of a request that are not part of the place's name.
REQUEST_WORDS = set(
    "chi duong dan den toi di ra vao qua lo trinh giup minh em tui anh ban nhe nha lam sao cach de cho xin hoi vui long "
    "navigate directions direction route way take me guide get to the please how do i you".split()  # not "can" (căn)
)
NAVIGATION_WORDS = REQUEST_WORDS | {"toa", "phong", "khu"}
# A description states where a unit is only when its name follows one of these words: "Dãy nhà B9, nơi đặt Khoa X",
# "Nhà A4 có Văn phòng Y", "... và Trung tâm Z". "Xưởng Cơ khí C1 của Khoa Cơ khí" does not place the faculty.
STATING_WORDS = {"dat", "co", "va"}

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


def build_documents() -> tuple[list[tuple[str, str, str]], list[dict]]:
    """(text to match, reply, context line for the language model) for every answerable item, and the places
    (buildings and rooms) a request for directions can lead to."""
    docs: list[tuple[str, str, str]] = []
    places: list[dict] = []

    answers: dict[str, str] = {}
    for a in fetch("answer", "question_id,content,create_date"):
        if a.get("question_id") and a.get("content"):
            answers[a["question_id"]] = a["content"]  # several answers: the last one read wins
    for q in fetch("question", "id,content"):
        if q.get("id") in answers:
            docs.append((q["content"], answers[q["id"]], f"Hỏi: {q['content']} Đáp: {answers[q['id']]}"))

    buildings = {b["id"]: b for b in fetch("building", "id,name,content")}
    for b in buildings.values():
        name, about = (b.get("name") or "").strip(), (b.get("content") or "").strip()
        if name:
            text = f"{name}: {about}" if about else f"{name} có trong bản đồ khuôn viên."
            docs.append((f"toa {name} {name} {about}", text, f"Tòa {text}"))
            places.append(building_place(b["id"], name, about))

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
        docs.append((f"phong {code} {bname} {bname}-{code} {label} {r.get('description') or ''}", reply, reply))
        if bname:
            places.append(room_place(building.get("id"), bname, code, r.get("name")))
    return docs, places


def is_code(word: str) -> bool:
    """A building code such as "b9", "c6", "a4"."""
    return re.fullmatch(r"[a-z]\d+[a-z]?", word) is not None


def stated_in(about: list[str], part: list[str]) -> bool:
    """True when the description opens with part or states it: part follows one of STATING_WORDS."""
    n = len(part)
    return n > 0 and any(about[i : i + n] == part and (i == 0 or about[i - 1] in STATING_WORDS)
                         for i in range(len(about) - n + 1))


def building_place(building_id: str, name: str, about: str) -> dict:
    words = tokenize(name)
    keys = [words]
    if len(words) > 1 and is_code(words[0]):
        keys.append(words[:1])  # "C1 - Xưởng" is also "C1"
    code = bool(words) and is_code(words[0])
    return {"building_id": building_id, "building": name, "room": None,
            "label": f"tòa {name}" if code else name, "label_en": f"building {name}" if code else name,
            "keys": keys, "about": tokenize(about)}


def room_place(building_id: str | None, building: str, code: str, name: str | None) -> dict:
    full = code if code.lower().startswith(building.lower()) else f"{building}-{code}"
    keys = [tokenize(full)]
    if any(c.isalpha() for c in code):
        keys.append(tokenize(code))
    if name and any(re.search(r"[a-z]", w) and re.search(r"\d", w) for w in tokenize(name)):
        keys.append(tokenize(name))  # "Phòng B9-202", "Phòng máy PM5"; not "Phòng 509", which two buildings have
    shown = name.strip() if name and len(keys) > 1 + any(c.isalpha() for c in code) else f"phòng {full}"
    return {"building_id": building_id, "building": building, "room": full, "label": f"{shown} (tòa {building})",
            "label_en": f"room {full} (building {building})", "keys": [k for k in keys if k], "about": []}


def contains(words: list[str], part: list[str]) -> bool:
    """True when part appears in words as consecutive words."""
    n = len(part)
    return n > 0 and any(words[i : i + n] == part for i in range(len(words) - n + 1))


def wants_directions(message: str) -> tuple[bool, bool]:
    """(asks for directions, asked in English)."""
    text = " ".join(tokenize(message))
    english = any(p.search(text) for p in NAVIGATION_PATTERNS_EN)
    return english or any(p.search(text) for p in NAVIGATION_PATTERNS), english


def find_destination(message: str, places: list[dict]) -> dict | None:
    """The place a request for directions leads to: the room or building it names (the longest name wins, rooms
    before buildings), else the only building whose own description contains the rest of the request word for word
    ("khoa moi truong" in "... nơi đặt Khoa Môi trường ..."). None when there is no such place or several."""
    words = tokenize(message)
    best: dict[tuple, dict] = {}
    best_size = 0
    for place in places:
        for key in place["keys"]:
            size = len(key) + (100 if place["room"] else 0)
            if size >= best_size and contains(words, key):
                if size > best_size:
                    best, best_size = {}, size
                best[(place["building"], place["room"])] = place
    if len(best) == 1:
        return next(iter(best.values()))
    if best:
        return None  # the same name in several places
    # A room of a known building that the data does not list yet ("B10-101"): its building, with the room.
    for word in words:
        code = re.fullmatch(r"([a-z]\d+[a-z]?)-([a-z0-9]+)", word)
        building = next((p for p in places if not p["room"] and [code.group(1)] in p["keys"]), None) if code else None
        if building:
            return {**building, "room": word.upper(), "label": f"phòng {word.upper()} (tòa {building['building']})",
                    "label_en": f"room {word.upper()} (building {building['building']})"}
    # The unit the request names, as stated in one building's description.
    start, end = 0, len(words)
    while start < end and words[start] in REQUEST_WORDS:
        start += 1
    while end > start and (words[end - 1] in REQUEST_WORDS or words[end - 1] in STOPWORDS):
        end -= 1
    rest = words[start:end]
    if len(rest) == 1 and is_code(rest[0]):  # a building code the map lacks ("A2"): the one place it is part of
        found = [p for p in places if not p["room"] and contains(p["about"], rest)]
    elif len(rest) >= 2:  # one ordinary word says too little
        found = [p for p in places if not p["room"] and stated_in(p["about"], rest)]
    else:
        found = []
    return found[0] if len(found) == 1 else None

_cache: dict = {"at": 0.0, "docs": [], "bm25": None, "places": []}
_llm: dict = {"last_error": None, "last_ok": None}  # what /health reports about the model (never the key)
_embedding: dict = {"last_error": None, "last_ok": None}  # same for Jina
_vectors: dict[str, np.ndarray] = {}  # context line -> embedding; only new or edited items are embedded again

# Usage since start, for the admin page (GET /stats). Counts and numbers only, never a question or an answer.
ICT = timezone(timedelta(hours=7))
DAYS_KEPT = 14
# Who wrote the reply: the language model, BM25, the fallback text, the directions rule; or the data was unavailable.
OUTCOMES = ("model", "bm25", "guide", "navigation", "error")
RATE_LIMIT_HEADERS = {  # sent by Groq with every reply: requests per day, tokens per minute
    "requests_limit": "x-ratelimit-limit-requests",
    "requests_remaining": "x-ratelimit-remaining-requests",
    "requests_reset": "x-ratelimit-reset-requests",
    "tokens_limit": "x-ratelimit-limit-tokens",
    "tokens_remaining": "x-ratelimit-remaining-tokens",
    "tokens_reset": "x-ratelimit-reset-tokens",
}
_usage: dict = {}
_daily: dict[str, dict] = {}
_latencies: deque = deque(maxlen=500)
_rate_limit: dict = {}


def reset_usage():
    _usage.clear()
    _usage.update(started_at=now(), questions=0, **{o: 0 for o in OUTCOMES}, llm_calls=0, llm_failures=0,
                  llm_prompt_tokens=0, llm_completion_tokens=0, embedding_calls=0, embedding_tokens=0)
    _daily.clear()
    _latencies.clear()
    _rate_limit.clear()


def today() -> dict:
    day = datetime.now(ICT).strftime("%Y-%m-%d")
    if day not in _daily:
        _daily[day] = {"date": day, "questions": 0, **{o: 0 for o in OUTCOMES}, "llm_tokens": 0, "embedding_tokens": 0}
        for old in sorted(_daily)[:-DAYS_KEPT]:
            del _daily[old]
    return _daily[day]


def count(**amounts: int):
    day = today()
    for name, amount in amounts.items():
        _usage[name] = _usage.get(name, 0) + amount
        daily = {"llm_prompt_tokens": "llm_tokens", "llm_completion_tokens": "llm_tokens"}.get(name, name)
        if daily in day:
            day[daily] += amount


def record_rate_limit(response: httpx.Response):
    values = {name: response.headers.get(header) for name, header in RATE_LIMIT_HEADERS.items()}
    if any(v is not None for v in values.values()):
        for name, value in values.items():
            _rate_limit[name] = int(value) if value is not None and value.isdigit() else value
        _rate_limit["updated_at"] = now()


def now() -> str:
    return time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())


def failure(error: Exception) -> str:
    status = getattr(getattr(error, "response", None), "status_code", None)
    return f"{type(error).__name__}{f' {status}' if status else ''} at {now()}"


reset_usage()


def index():
    if _cache["bm25"] is None or time.time() - _cache["at"] > CACHE_SECONDS:
        docs, places = build_documents()
        _cache.update(at=time.time(), docs=docs, places=places,
                      bm25=BM25Okapi([tokenize(doc[0]) for doc in docs]) if docs else None)
    return _cache["docs"], _cache["bm25"]


def embed(texts: list[str], task: str) -> np.ndarray:
    """Unit-length Jina embeddings of the texts, one row each; raises on any failure."""
    rows = []
    for start in range(0, len(texts), EMBED_BATCH):
        batch = texts[start : start + EMBED_BATCH]
        response = httpx.post(
            JINA_URL,
            headers={"Authorization": f"Bearer {JINA_KEY}"},
            json={"model": JINA_MODEL, "task": task, "normalized": True, "embedding_type": "float", "input": batch},
            timeout=EMBED_TIMEOUT,
        )
        response.raise_for_status()
        body = response.json()
        count(embedding_calls=1, embedding_tokens=int((body.get("usage") or {}).get("total_tokens") or 0))
        data = sorted(body["data"], key=lambda d: d["index"])
        if len(data) != len(batch):
            raise ValueError("embedding count mismatch")
        rows.extend(d["embedding"] for d in data)
    matrix = np.asarray(rows, dtype=np.float32)
    return matrix / np.maximum(np.linalg.norm(matrix, axis=1, keepdims=True), 1e-12)


def semantic_ranking(message: str, docs: list) -> list[int]:
    """Items whose embedding is close to the question's (cosine >= MIN_SIMILARITY), best first; [] if Jina fails."""
    if not JINA_KEY or not docs:
        return []
    try:
        lines = [doc[2] for doc in docs]
        missing = [line for line in dict.fromkeys(lines) if line not in _vectors]
        if missing:
            _vectors.update(zip(missing, embed(missing, "retrieval.passage")))
        for stale in set(_vectors) - set(lines):  # items deleted or edited on the admin page
            del _vectors[stale]
        query = embed([message], "retrieval.query")[0]
        similarity = np.stack([_vectors[line] for line in lines]) @ query
        _embedding["last_ok"] = now()
    except Exception as error:  # Jina down, slow, rate limited or malformed: BM25 alone
        _embedding["last_error"] = failure(error)
        print(f"Jina unavailable, using BM25 only: {_embedding['last_error']}", flush=True)
        return []
    order = np.argsort(-similarity, kind="stable")
    matches = [int(i) for i in order if similarity[i] >= MIN_SIMILARITY]
    # Numbers only (no question, no item), to calibrate MIN_SIMILARITY from /health.
    _embedding["last_top_similarity"] = [round(float(similarity[i]), 3) for i in order[:3]]
    _embedding["last_matches"] = len(matches)
    return matches


def rrf(rankings: list[list[int]], weights: list[float]) -> list[int]:
    """Reciprocal Rank Fusion: each item scores sum(weight / (RRF_K + rank)) over the rankings it is in (rank from 1)."""
    score: dict[int, float] = {}
    for ranking, weight in zip(rankings, weights):
        for rank, item in enumerate(ranking, start=1):
            score[item] = score.get(item, 0.0) + weight / (RRF_K + rank)
    return sorted(score, key=lambda item: score[item], reverse=True)


def retrieve(message: str) -> tuple[str, list[str]]:
    """The BM25 reply (or FALLBACK) and the context lines of the TOP_K best items after fusing BM25 and Jina."""
    docs, bm25 = index()
    if not docs:
        return FALLBACK, []
    words = [w for w in tokenize(message) if w not in STOPWORDS]
    reply, lexical = FALLBACK, []
    if words:
        scores = bm25.get_scores(words)
        lexical = [i for i in sorted(range(len(docs)), key=lambda i: scores[i], reverse=True) if scores[i] > 0]
        if lexical:
            matched = set(tokenize(docs[lexical[0]][0]))
            if sum(w in matched for w in words) / len(words) >= MIN_COVERAGE:
                reply = docs[lexical[0]][1]
    fused = rrf([lexical, semantic_ranking(message, docs)], [BM25_WEIGHT, VECTOR_WEIGHT])
    return reply, [docs[i][2] for i in fused[:TOP_K]]


def generate(message: str, context: list[str]) -> str:
    """The language model's answer to the question from the context; raises on any failure."""
    data = "\n".join(f"- {line}" for line in context)
    response = httpx.post(
        f"{LLM_URL}/chat/completions",
        headers={"Authorization": f"Bearer {LLM_KEY}"},
        json={
            "model": LLM_MODEL,
            "messages": [
                {"role": "system", "content": SYSTEM_PROMPT},
                {"role": "user", "content": f"DỮ LIỆU:\n{data}\n\nCÂU HỎI: {message}"},
            ],
            "reasoning_effort": LLM_REASONING_EFFORT,
            "include_reasoning": False,  # only the answer comes back
            "temperature": 0.2,
            "max_completion_tokens": 1000,  # reasoning tokens count here too
        },
        timeout=LLM_TIMEOUT,
    )
    record_rate_limit(response)  # also on 429, so the admin page shows the quota is used up
    response.raise_for_status()
    body = response.json()
    used = body.get("usage") or {}
    count(llm_prompt_tokens=int(used.get("prompt_tokens") or 0),
          llm_completion_tokens=int(used.get("completion_tokens") or 0))
    text = body["choices"][0]["message"]["content"].strip()
    if not text:
        raise ValueError("empty reply")
    return text


def navigate(message: str) -> tuple[str, dict] | None:
    """(reply, navigation) for a request for directions to a known place; None otherwise."""
    asks, english = wants_directions(message)
    if not asks:
        return None
    index()
    place = find_destination(message, _cache["places"])
    if not place:
        return None
    navigation = {k: place[k] for k in ("building_id", "building", "room", "label")}
    if english:
        return NAVIGATION_REPLY_EN.format(label=place["label_en"]), navigation
    return NAVIGATION_REPLY.format(label=place["label"]), navigation


def is_support_answer(reply: str) -> bool:
    """True when the BM25 reply is the answer to one of the support questions."""
    return any(doc[1] == reply and doc[2].startswith("Hỏi:") for doc in _cache["docs"])


def answer(message: str) -> tuple[str, str]:
    """The reply and who wrote it: "model", "bm25" or "guide" (the fallback text)."""
    asks_directions = wants_directions(message)[0]
    # "chỉ đường tới hồ bơi": search for the place, not for "chỉ đường" (which a support answer may contain).
    query = " ".join(w for w in tokenize(message) if w not in NAVIGATION_WORDS) if asks_directions else message
    reply, context = retrieve(query)
    retrieved = "guide" if reply == FALLBACK else "bm25"
    if asks_directions and not is_support_answer(reply):
        # Directions to a place no rule could find: say so instead of letting the model guess a building from a
        # mention ("Xưởng C1 của Khoa Cơ khí" is not where the faculty is). A support answer that happens to say
        # "chỉ đường" ("không hiện mũi tên chỉ đường") is still answered.
        return NAVIGATION_UNKNOWN, "guide"
    if not LLM_KEY or not context:
        return reply, retrieved
    count(llm_calls=1)
    try:
        text = generate(message, context)
        _llm["last_ok"] = now()
        return text, "model"
    except Exception as error:  # model down, slow, rate limited or malformed: keep the BM25 reply
        count(llm_failures=1)
        _llm["last_error"] = failure(error)
        print(f"Language model unavailable, using BM25: {_llm['last_error']}", flush=True)
        return reply, retrieved


@app.get("/health")
def health():
    return {
        "ok": True,
        "llm": {"model": LLM_MODEL, "key_set": bool(LLM_KEY), **_llm},
        "embedding": {"model": JINA_MODEL, "key_set": bool(JINA_KEY), "cached": len(_vectors),
                      "min_similarity": MIN_SIMILARITY, **_embedding},
    }


@app.post("/chat")
def chat(request: ChatRequest, x_api_key: str = Header(default="")):
    if not API_KEY or not hmac.compare_digest(x_api_key, API_KEY):
        raise HTTPException(status_code=401, detail="Invalid API key")
    started = time.perf_counter()
    navigation = None
    try:
        directions = navigate(request.message)
        if directions:
            (reply, navigation), outcome = directions, "navigation"
        else:
            reply, outcome = answer(request.message)
    except httpx.HTTPError:
        count(questions=1, error=1)
        raise HTTPException(status_code=503, detail="Campus data unavailable")
    _latencies.append((time.perf_counter() - started) * 1000)
    count(questions=1, **{outcome: 1})
    return {"type": "text", "content": {"role": "assistant", "content": reply}, "navigation": navigation}


def percentile(values: list[float], share: float) -> float:
    ordered = sorted(values)
    return ordered[min(len(ordered) - 1, int(share * len(ordered)))]


@app.get("/stats")
def stats(x_api_key: str = Header(default="")):
    """Usage since start for the admin page; the Backend calls it with the same key as /chat."""
    if not API_KEY or not hmac.compare_digest(x_api_key, API_KEY):
        raise HTTPException(status_code=401, detail="Invalid API key")
    latencies = list(_latencies)
    return {
        "started_at": _usage["started_at"],
        "now": now(),
        "config": {
            "llm_model": LLM_MODEL, "embedding_model": JINA_MODEL, "top_k": TOP_K, "min_similarity": MIN_SIMILARITY,
            "rrf_k": RRF_K, "llm_timeout": LLM_TIMEOUT, "embedding_timeout": EMBED_TIMEOUT,
            "cache_seconds": CACHE_SECONDS, "items": len(_cache["docs"]),
        },
        "llm": {
            "key_set": bool(LLM_KEY), **_llm, "calls": _usage["llm_calls"], "failures": _usage["llm_failures"],
            "prompt_tokens": _usage["llm_prompt_tokens"], "completion_tokens": _usage["llm_completion_tokens"],
            "rate_limit": dict(_rate_limit) or None,
        },
        "embedding": {
            "key_set": bool(JINA_KEY), "cached": len(_vectors), **_embedding,
            "calls": _usage["embedding_calls"], "tokens": _usage["embedding_tokens"],
        },
        "answers": {"questions": _usage["questions"], **{o: _usage[o] for o in OUTCOMES}},
        "latency_ms": {
            "count": len(latencies),
            "avg": round(sum(latencies) / len(latencies)) if latencies else None,
            "p50": round(percentile(latencies, 0.5)) if latencies else None,
            "p95": round(percentile(latencies, 0.95)) if latencies else None,
            "max": round(max(latencies)) if latencies else None,
        },
        "daily": [_daily[day] for day in sorted(_daily)],
    }
