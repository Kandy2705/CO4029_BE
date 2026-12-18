import os

os.environ["CHATBOT_API_KEY"] = "test-key"
os.environ.pop("LLM_API_KEY", None)

from fastapi.testclient import TestClient  # noqa: E402

import httpx  # noqa: E402

import app as bot  # noqa: E402

TABLES = {
    "answer": [{"question_id": "q1", "content": "Hãy kiểm tra quyền camera và quét lại vị trí."}],
    "question": [
        {"id": "q1", "content": "Ứng dụng AR không hiển thị mũi tên chỉ đường thì tôi nên làm gì?"},
        {"id": "q2", "content": "Câu hỏi chưa có trả lời"},
    ],
    "building": [
        {"id": "b9", "name": "B9", "content": "Dãy nhà B9, cơ sở 1."},
        {"id": "lib", "name": "Thư viện", "content": None},
    ],
    "floor": [
        {"id": "f1", "building_id": "b9", "floor_number": 1, "name": "Tầng 1"},
        {"id": "f2", "building_id": "b9", "floor_number": 2, "name": "Tầng 2"},
    ],
    "room": [
        {"floor_id": "f1", "room_code": "B9-104", "name": None, "description": None},
        {"floor_id": "f2", "room_code": "202", "name": "Phòng B9-202", "description": None},
    ],
}


def setup_function():
    bot.fetch = lambda table, select: TABLES[table]
    bot._cache.update(at=0.0, docs=[], bm25=None)
    bot.LLM_KEY = ""
    bot.JINA_KEY = ""
    bot._vectors.clear()
    bot.reset_usage()


client = TestClient(bot.app)


def ask(message, key="test-key"):
    return client.post("/chat?format=tmp", json={"message": message, "history_id": "h"}, headers={"X-API-Key": key})


def reply(message):
    response = ask(message)
    assert response.status_code == 200
    body = response.json()
    assert body["type"] == "text" and body["content"]["role"] == "assistant"
    return body["content"]["content"]


def test_rejects_a_wrong_key():
    assert ask("B9", key="wrong").status_code == 401


def test_answers_a_support_question_without_accents():
    assert "quyền camera" in reply("ung dung khong hien mui ten")


def test_answers_a_building_and_a_room():
    assert reply("Tòa B9 ở đâu?").startswith("B9: Dãy nhà B9")
    assert "tầng 1 tòa B9" in reply("Phòng B9-104 ở tầng mấy?")
    assert reply("B9-202 ở đâu").startswith("Phòng B9-202 nằm ở tầng 2 tòa B9.")
    assert reply("phòng 202 tòa B9").startswith("Phòng B9-202")
    assert reply("thư viện").startswith("Thư viện có trong bản đồ")


def test_falls_back_when_nothing_matches():
    assert reply("giá vé xem phim hôm nay") == bot.FALLBACK
    assert reply("???") == bot.FALLBACK


class FakeModel:
    """Stands in for httpx.post to the language model API and records what was sent."""

    def __init__(self, reply="Tòa B9 nằm ở cơ sở 1.", fail=None):
        self.reply, self.fail, self.calls = reply, fail, []

    def __call__(self, url, headers, json, timeout):
        self.calls.append({"url": url, "headers": headers, "json": json, "timeout": timeout})
        if self.fail:
            raise self.fail
        request = httpx.Request("POST", url)
        return httpx.Response(200, json={"choices": [{"message": {"content": self.reply}}]}, request=request)


def use_model(monkeypatch, fake):
    bot.LLM_KEY = "gsk-test"
    monkeypatch.setattr(bot.httpx, "post", fake)
    return fake


def test_model_answers_from_the_retrieved_context(monkeypatch):
    fake = use_model(monkeypatch, FakeModel())
    assert reply("Tòa B9 ở đâu?") == "Tòa B9 nằm ở cơ sở 1."
    sent = fake.calls[0]
    assert sent["url"] == "https://api.groq.com/openai/v1/chat/completions"
    assert sent["headers"]["Authorization"] == "Bearer gsk-test"
    assert sent["json"]["model"] == "openai/gpt-oss-120b"
    assert sent["json"]["reasoning_effort"] == "low" and sent["json"]["include_reasoning"] is False
    system, user = sent["json"]["messages"]
    assert system["role"] == "system" and "Chỉ trả lời dựa trên phần DỮ LIỆU" in system["content"]
    assert "Tòa B9: Dãy nhà B9, cơ sở 1." in user["content"] and user["content"].endswith("CÂU HỎI: Tòa B9 ở đâu?")


def test_support_answers_reach_the_model_with_their_question(monkeypatch):
    fake = use_model(monkeypatch, FakeModel("Bạn hãy kiểm tra quyền camera."))
    reply("ung dung khong hien mui ten")
    assert "Hỏi: Ứng dụng AR không hiển thị mũi tên" in fake.calls[0]["json"]["messages"][1]["content"]


def test_context_is_limited_to_the_best_matches(monkeypatch):
    fake = use_model(monkeypatch, FakeModel())
    monkeypatch.setattr(bot, "TOP_K", 1)
    reply("B9-104")
    lines = [l for l in fake.calls[0]["json"]["messages"][1]["content"].splitlines() if l.startswith("- ")]
    assert len(lines) == 1 and "B9-104" in lines[0]


def test_no_model_call_when_nothing_is_retrieved(monkeypatch):
    fake = use_model(monkeypatch, FakeModel())
    assert reply("giá vé xem phim hôm nay") == bot.FALLBACK
    assert fake.calls == []


def test_falls_back_to_bm25_when_the_model_fails(monkeypatch):
    for error in (httpx.ConnectTimeout("slow"), httpx.ConnectError("down")):
        use_model(monkeypatch, FakeModel(fail=error))
        assert reply("Tòa B9 ở đâu?").startswith("B9: Dãy nhà B9")


def test_falls_back_to_bm25_on_an_error_status_or_empty_reply(monkeypatch):
    def rate_limited(url, headers, json, timeout):
        return httpx.Response(429, json={"error": "Rate limit reached"}, request=httpx.Request("POST", url))

    use_model(monkeypatch, rate_limited)
    assert reply("Tòa B9 ở đâu?").startswith("B9: Dãy nhà B9")
    health = client.get("/health").json()["llm"]
    assert health["key_set"] and health["last_error"].startswith("HTTPStatusError 429")
    assert "gsk-test" not in str(health)
    use_model(monkeypatch, FakeModel("   "))
    assert reply("Tòa B9 ở đâu?").startswith("B9: Dãy nhà B9")


# --- Hybrid retrieval: Jina embeddings + BM25 fused with RRF ---

# Fake embedding space: one axis per topic; texts on no topic point to the last axis, far from every item.
TOPICS = [("thư viện", "mượn sách", "đọc sách"), ("b9",), ("camera", "mũi tên", "chỉ đường")]


def fake_vector(text):
    t = text.lower()
    v = [1.0 if any(k in t for k in keys) else 0.0 for keys in TOPICS] + [0.0]
    if not any(v):
        v[-1] = 1.0
    return v


class FakeJina:
    """Stands in for httpx.post to Jina (embeddings) and to the language model; records both."""

    def __init__(self, fail=None):
        self.fail, self.embeds, self.chats = fail, [], []

    def __call__(self, url, headers, json, timeout):
        request = httpx.Request("POST", url)
        if url == bot.JINA_URL:
            self.embeds.append(json)
            if self.fail:
                raise self.fail
            data = [{"index": i, "embedding": fake_vector(t)} for i, t in enumerate(json["input"])]
            return httpx.Response(200, json={"data": list(reversed(data))}, request=request)
        self.chats.append(json)
        return httpx.Response(200, json={"choices": [{"message": {"content": "OK"}}]}, request=request)


def use_jina(monkeypatch, fake, llm=True):
    bot.JINA_KEY = "jina-test"
    bot.LLM_KEY = "gsk-test" if llm else ""
    bot._vectors.clear()
    monkeypatch.setattr(bot.httpx, "post", fake)
    return fake


def context_of(fake):
    return fake.chats[-1]["messages"][1]["content"]


def test_rrf_adds_reciprocal_ranks_from_both_lists():
    # doc 0: 1/61 + 1/62, doc 2: 1/63 + 1/61, doc 1: 1/62
    assert bot.rrf([[0, 1, 2], [2, 0]], [1.0, 1.0]) == [0, 2, 1]
    assert bot.rrf([[0, 1], []], [1.0, 1.0]) == [0, 1]
    assert bot.rrf([[0], [1]], [1.0, 2.0]) == [1, 0]  # a heavier list wins a tie of ranks


def test_semantic_search_finds_an_item_with_no_shared_words(monkeypatch):
    fake = use_jina(monkeypatch, FakeJina())
    reply("Chỗ nào mượn sách vậy?")  # no word in common with "Thư viện"
    assert "Thư viện có trong bản đồ" in context_of(fake)
    sent = fake.embeds
    assert {e["task"] for e in sent} == {"retrieval.passage", "retrieval.query"}
    assert all(e["model"] == "jina-embeddings-v3" and e["normalized"] for e in sent)


def test_items_below_the_similarity_threshold_are_not_context(monkeypatch):
    fake = use_jina(monkeypatch, FakeJina())
    assert reply("giá vé xem phim hôm nay") == bot.FALLBACK
    assert fake.chats == []  # nothing retrieved by either method, so no model call
    health = client.get("/health").json()["embedding"]
    assert health["last_matches"] == 0 and health["min_similarity"] == 0.25
    assert len(health["last_top_similarity"]) == 3 and max(health["last_top_similarity"]) < 0.25
    assert "phim" not in str(health)  # numbers only, never the question


def test_passages_are_embedded_once_and_reused(monkeypatch):
    fake = use_jina(monkeypatch, FakeJina())
    reply("Tòa B9 ở đâu?")
    reply("Phòng B9-104 ở tầng mấy?")
    passages = [e for e in fake.embeds if e["task"] == "retrieval.passage"]
    assert len(passages) == 1 and len(passages[0]["input"]) == 5  # 1 support answer, 2 buildings, 2 rooms
    assert client.get("/health").json()["embedding"]["cached"] == 5


def test_both_rankings_reach_the_context(monkeypatch):
    fake = use_jina(monkeypatch, FakeJina())
    reply("B9-104 không thấy mũi tên")  # BM25 finds the room, embeddings find the camera/arrow support answer
    context = context_of(fake)
    assert "B9-104" in context and "quyền camera" in context


def test_bm25_alone_when_jina_fails(monkeypatch):
    fake = use_jina(monkeypatch, FakeJina(fail=httpx.ConnectTimeout("slow")))
    reply("Tòa B9 ở đâu?")
    assert "Tòa B9: Dãy nhà B9" in context_of(fake)
    health = client.get("/health").json()["embedding"]
    assert health["key_set"] and health["last_error"].startswith("ConnectTimeout") and "jina-test" not in str(health)
    use_jina(monkeypatch, FakeJina(fail=httpx.ConnectError("down")), llm=False)
    assert reply("Tòa B9 ở đâu?").startswith("B9: Dãy nhà B9")  # and the BM25 reply without a language model


def test_only_edited_items_are_embedded_again(monkeypatch):
    fake = use_jina(monkeypatch, FakeJina())
    reply("Tòa B9 ở đâu?")
    edited = {**TABLES, "building": [{"id": "b9", "name": "B9", "content": "Dãy nhà B9, cơ sở 1, gần cổng Lý Thường Kiệt."},
                                     TABLES["building"][1]]}
    bot.fetch = lambda table, select: edited[table]
    bot._cache.update(at=0.0, bm25=None)  # the admin page changed: reload
    reply("Tòa B9 ở đâu?")
    passages = [e["input"] for e in fake.embeds if e["task"] == "retrieval.passage"]
    assert len(passages) == 2 and passages[1] == ["Tòa B9: Dãy nhà B9, cơ sở 1, gần cổng Lý Thường Kiệt."]
    assert len(bot._vectors) == 5  # the old B9 text was dropped


# --- Usage for the admin page (GET /stats) ---

GROQ_HEADERS = {
    "x-ratelimit-limit-requests": "1000", "x-ratelimit-remaining-requests": "987", "x-ratelimit-reset-requests": "1m26s",
    "x-ratelimit-limit-tokens": "8000", "x-ratelimit-remaining-tokens": "7400", "x-ratelimit-reset-tokens": "4.5s",
}


def groq_reply(status=200):
    def post(url, headers, json, timeout):
        body = {"choices": [{"message": {"content": "Tòa B9 nằm ở cơ sở 1."}}],
                "usage": {"prompt_tokens": 120, "completion_tokens": 30}} if status == 200 else {"error": "limit"}
        return httpx.Response(status, json=body, headers=GROQ_HEADERS, request=httpx.Request("POST", url))
    return post


def stats(key="test-key"):
    return client.get("/stats", headers={"X-API-Key": key})


def test_stats_need_the_api_key():
    assert stats(key="wrong").status_code == 401
    assert client.get("/stats").status_code == 401


def test_stats_count_who_wrote_each_reply(monkeypatch):
    reply("Tòa B9 ở đâu?")  # no model key: BM25
    reply("giá vé xem phim hôm nay")  # nothing matches: the fallback text
    use_model(monkeypatch, groq_reply())
    reply("Tòa B9 ở đâu?")
    body = stats().json()
    assert body["answers"] == {"questions": 3, "model": 1, "bm25": 1, "guide": 1, "navigation": 0, "error": 0}
    assert body["latency_ms"]["count"] == 3 and body["latency_ms"]["p95"] is not None
    day = body["daily"][-1]
    assert day["questions"] == 3 and day["model"] == 1 and day["llm_tokens"] == 150
    assert body["config"]["items"] == 5 and body["config"]["min_similarity"] == 0.25


def test_stats_report_tokens_and_groq_rate_limits(monkeypatch):
    use_model(monkeypatch, groq_reply())
    reply("Tòa B9 ở đâu?")
    llm = stats().json()["llm"]
    assert (llm["calls"], llm["failures"], llm["prompt_tokens"], llm["completion_tokens"]) == (1, 0, 120, 30)
    limit = llm["rate_limit"]
    assert limit["requests_remaining"] == 987 and limit["requests_limit"] == 1000
    assert limit["tokens_remaining"] == 7400 and limit["tokens_reset"] == "4.5s"
    assert "gsk-test" not in str(stats().json())


def test_stats_keep_the_rate_limit_of_a_refused_call(monkeypatch):
    use_model(monkeypatch, groq_reply(status=429))
    assert reply("Tòa B9 ở đâu?").startswith("B9: Dãy nhà B9")
    body = stats().json()
    assert body["llm"]["failures"] == 1 and body["llm"]["rate_limit"]["requests_remaining"] == 987
    assert body["answers"]["bm25"] == 1


def test_stats_count_embedding_tokens(monkeypatch):
    class WithUsage(FakeJina):
        def __call__(self, url, headers, json, timeout):
            response = super().__call__(url, headers, json, timeout)
            body = response.json()
            body["usage"] = {"total_tokens": 10 * len(json["input"])}
            return httpx.Response(200, json=body, request=response.request)

    use_jina(monkeypatch, WithUsage(), llm=False)
    reply("Chỗ nào mượn sách vậy?")
    embedding = stats().json()["embedding"]
    assert embedding["calls"] == 2 and embedding["tokens"] == 60  # 5 items + 1 question


def test_stats_never_hold_a_question():
    reply("câu hỏi riêng tư số 12345")
    assert "12345" not in str(stats().json())


# ---------------------------------------------------------------- directions


PLACES = {
    **TABLES,
    "building": TABLES["building"] + [
        {"id": "c1", "name": "C1 - Xưởng", "content": "Xưởng Cơ khí C1 của Khoa Cơ khí, nơi sinh viên thực tập."},
        {"id": "b3", "name": "B3", "content": "Dãy nhà B3, nơi đặt Phòng Đào tạo."},
        {"id": "bx", "name": "Bãi xe B3", "content": "Bãi xe B3 - cơ sở 1."},
        {"id": "b6", "name": "B6", "content": "Dãy nhà B6, nơi đặt Khoa Môi trường và Tài nguyên."},
    ],
}


def use_places():
    bot.fetch = lambda table, select: PLACES[table]


def chat(message):
    response = ask(message)
    assert response.status_code == 200
    return response.json()


def navigation_to(message):
    return chat(message)["navigation"]


def test_a_request_for_directions_to_a_building_opens_navigation():
    use_places()
    body = chat("Chỉ đường tới B9")
    assert body["navigation"] == {"building_id": "b9", "building": "B9", "room": None, "label": "tòa B9"}
    assert body["content"]["content"] == bot.NAVIGATION_REPLY.format(label="tòa B9")
    assert navigation_to("dẫn tôi đến thư viện")["building"] == "Thư viện"
    assert navigation_to("đi tới B3 như thế nào")["building"] == "B3"
    assert navigation_to("Làm sao để đến bãi xe B3?")["building"] == "Bãi xe B3", "the longest name wins"
    assert navigation_to("đường đến xưởng C1")["building"] == "C1 - Xưởng"
    assert navigation_to("đi tới bãi xe")["building"] == "Bãi xe B3", "a description that opens with the words"


def test_a_request_for_directions_to_a_room_names_its_building():
    use_places()
    assert navigation_to("chỉ đường tới phòng B9-104") == {
        "building_id": "b9", "building": "B9", "room": "B9-104", "label": "phòng B9-104 (tòa B9)"}
    assert navigation_to("dẫn mình đến B9-202")["room"] == "B9-202"


def test_a_unit_leads_to_the_building_whose_description_states_it():
    use_places()
    assert navigation_to("Chỉ đường tới khoa môi trường")["building"] == "B6"
    assert navigation_to("đường tới phòng đào tạo")["building"] == "B3"
    # "Xưởng Cơ khí C1 của Khoa Cơ khí" mentions the faculty; it does not say where the faculty is.
    assert navigation_to("chỉ đường tới khoa cơ khí") is None
    assert navigation_to("chỉ đường cho mình tới khoa môi trường và tài nguyên")["building"] == "B6"


def test_rooms_the_data_does_not_list_lead_to_their_building_and_shared_names_lead_nowhere():
    use_places()
    assert navigation_to("dẫn tôi đi tới B9-301") == {
        "building_id": "b9", "building": "B9", "room": "B9-301", "label": "phòng B9-301 (tòa B9)"}
    tables = {**PLACES, "room": PLACES["room"] + [
        {"floor_id": "f1", "room_code": "509", "name": "Phòng 509", "description": None},
        {"floor_id": "f9", "room_code": "509", "name": "Phòng 509", "description": None}]}
    tables["floor"] = PLACES["floor"] + [{"id": "f9", "building_id": "b3", "floor_number": 5, "name": "Tầng 5"}]
    bot.fetch = lambda table, select: tables[table]
    assert navigation_to("chỉ đường tới phòng 509") is None, "two buildings have a room 509"


def test_questions_are_not_requests_for_directions():
    use_places()
    for question in ("Tòa B9 ở đâu?", "B9 là gì", "Khoa Môi trường thuộc tòa nào?", "Thư viện"):
        body = chat(question)
        assert body["navigation"] is None, question


def test_directions_in_english():
    use_places()
    body = chat("Take me to B9 please")
    assert body["navigation"]["building"] == "B9"
    assert body["content"]["content"] == bot.NAVIGATION_REPLY_EN.format(label="building B9")


def test_directions_to_an_unknown_place_say_so_without_a_button():
    use_places()
    body = chat("chỉ đường tới hồ bơi")
    assert body["navigation"] is None
    assert body["content"]["content"] == bot.NAVIGATION_UNKNOWN


def test_directions_need_no_model_call_and_are_counted(monkeypatch):
    use_places()
    calls = []
    monkeypatch.setattr(bot, "LLM_KEY", "groq-key")
    monkeypatch.setattr(bot.httpx, "post", lambda *a, **k: calls.append(a) or (_ for _ in ()).throw(AssertionError()))
    assert navigation_to("chỉ đường tới B9")["building"] == "B9"
    assert calls == []
    assert stats().json()["answers"]["navigation"] == 1


def test_the_prompt_asks_for_explicit_locations_and_the_users_language():
    prompt = bot.SYSTEM_PROMPT
    assert "khẳng định rõ" in prompt and "Xưởng Cơ khí C1" in prompt
    assert "tiếng Anh" in prompt and "Chỉ trả lời dựa trên phần DỮ LIỆU" in prompt


def test_unknown_directions_never_reach_the_model_but_support_answers_do(monkeypatch):
    use_places()
    fake = FakeModel(reply="Khoa Cơ khí nằm ở Tòa C1.")
    use_model(monkeypatch, fake)
    body = chat("chỉ đường tới khoa cơ khí")
    assert body["navigation"] is None
    assert body["content"]["content"] == bot.NAVIGATION_UNKNOWN, "no guess from 'Xưởng C1 của Khoa Cơ khí'"
    assert fake.calls == []
    # The support question mentions "chỉ đường" and is still answered.
    assert chat("Ứng dụng AR không hiển thị mũi tên chỉ đường thì sao")["navigation"] is None
    assert len(fake.calls) == 1
