import os

os.environ["CHATBOT_API_KEY"] = "test-key"
os.environ.pop("DEEPSEEK_API_KEY", None)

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
    bot.DEEPSEEK_KEY = ""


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


class FakeDeepSeek:
    """Stands in for httpx.post to the DeepSeek API and records what was sent."""

    def __init__(self, reply="Tòa B9 nằm ở cơ sở 1.", fail=None):
        self.reply, self.fail, self.calls = reply, fail, []

    def __call__(self, url, headers, json, timeout):
        self.calls.append({"url": url, "headers": headers, "json": json, "timeout": timeout})
        if self.fail:
            raise self.fail
        request = httpx.Request("POST", url)
        return httpx.Response(200, json={"choices": [{"message": {"content": self.reply}}]}, request=request)


def use_deepseek(monkeypatch, fake):
    bot.DEEPSEEK_KEY = "sk-test"
    monkeypatch.setattr(bot.httpx, "post", fake)
    return fake


def test_deepseek_answers_from_the_retrieved_context(monkeypatch):
    fake = use_deepseek(monkeypatch, FakeDeepSeek())
    assert reply("Tòa B9 ở đâu?") == "Tòa B9 nằm ở cơ sở 1."
    sent = fake.calls[0]
    assert sent["url"] == "https://api.deepseek.com/chat/completions"
    assert sent["headers"]["Authorization"] == "Bearer sk-test"
    assert sent["json"]["model"] == "deepseek-flash"
    assert sent["json"]["thinking"] == {"type": "disabled"}
    system, user = sent["json"]["messages"]
    assert system["role"] == "system" and "Chỉ trả lời dựa trên phần DỮ LIỆU" in system["content"]
    assert "Tòa B9: Dãy nhà B9, cơ sở 1." in user["content"] and user["content"].endswith("CÂU HỎI: Tòa B9 ở đâu?")


def test_support_answers_reach_deepseek_with_their_question(monkeypatch):
    fake = use_deepseek(monkeypatch, FakeDeepSeek("Bạn hãy kiểm tra quyền camera."))
    reply("ung dung khong hien mui ten")
    assert "Hỏi: Ứng dụng AR không hiển thị mũi tên" in fake.calls[0]["json"]["messages"][1]["content"]


def test_context_is_limited_to_the_best_matches(monkeypatch):
    fake = use_deepseek(monkeypatch, FakeDeepSeek())
    monkeypatch.setattr(bot, "TOP_K", 1)
    reply("B9-104")
    lines = [l for l in fake.calls[0]["json"]["messages"][1]["content"].splitlines() if l.startswith("- ")]
    assert len(lines) == 1 and "B9-104" in lines[0]


def test_no_deepseek_call_when_nothing_is_retrieved(monkeypatch):
    fake = use_deepseek(monkeypatch, FakeDeepSeek())
    assert reply("giá vé xem phim hôm nay") == bot.FALLBACK
    assert fake.calls == []


def test_falls_back_to_bm25_when_deepseek_fails(monkeypatch):
    for error in (httpx.ConnectTimeout("slow"), httpx.ConnectError("down")):
        use_deepseek(monkeypatch, FakeDeepSeek(fail=error))
        assert reply("Tòa B9 ở đâu?").startswith("B9: Dãy nhà B9")


def test_falls_back_to_bm25_on_an_error_status_or_empty_reply(monkeypatch):
    def out_of_credit(url, headers, json, timeout):
        return httpx.Response(402, json={"error": "Insufficient Balance"}, request=httpx.Request("POST", url))

    use_deepseek(monkeypatch, out_of_credit)
    assert reply("Tòa B9 ở đâu?").startswith("B9: Dãy nhà B9")
    health = client.get("/health").json()["llm"]
    assert health["key_set"] and health["last_error"].startswith("HTTPStatusError 402")
    assert "sk-test" not in str(health)
    use_deepseek(monkeypatch, FakeDeepSeek("   "))
    assert reply("Tòa B9 ở đâu?").startswith("B9: Dãy nhà B9")
