import os

os.environ["CHATBOT_API_KEY"] = "test-key"

from fastapi.testclient import TestClient  # noqa: E402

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
