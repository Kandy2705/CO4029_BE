# Chatbot service (trợ lý Agentic AR)

Trả lời câu hỏi của trợ lý trong app từ dữ liệu trên trang quản trị, **không dùng mô hình ngôn ngữ**: câu hỏi được so khớp bằng BM25 ([rank_bm25](https://github.com/dorianbrown/rank_bm25)) với các câu hỏi hỗ trợ đã có trả lời, các tòa nhà (tên + "Mô tả") và các phòng. Câu khớp nhất được dùng nếu chứa ít nhất một nửa số từ có nghĩa của câu hỏi; nếu không, dịch vụ trả một câu hướng dẫn.

Backend gọi `POST /chat?format=tmp` (header `X-API-Key`, body `{message, history_id, user_id}`) và nhận `{"type":"text","content":{"role":"assistant","content":"..."}}`. Backend lưu câu hỏi và câu trả lời vào bảng `chatbox`.

## Chạy và kiểm thử

```bash
pip install -r requirements.txt pytest
python -m pytest -q
SUPABASE_URL=... SUPABASE_SERVICE_ROLE_KEY=... CHATBOT_API_KEY=... uvicorn app:app --reload
```

## Triển khai (Azure Web App `ar-agentic-chatbot`, Linux, Python 3.12)

Workflow `.github/workflows/chatbot.yml` chạy test rồi deploy mỗi khi `ChatbotService/` thay đổi trên `master`.

Cấu hình một lần trên Azure Portal (không đưa vào Git):

- Web App `ar-agentic-chatbot`: `SUPABASE_SERVICE_ROLE_KEY`, `CHATBOT_API_KEY` (một chuỗi ngẫu nhiên dài).
- Web App `ar-agentic` (Backend): `ChatbotUrl=https://<địa chỉ ar-agentic-chatbot>`, `ChatbotApiKey` = cùng chuỗi `CHATBOT_API_KEY`.
