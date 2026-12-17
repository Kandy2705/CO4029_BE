# Chatbot service (trợ lý Agentic AR)

Trả lời câu hỏi của trợ lý trong app từ dữ liệu trên trang quản trị theo kiểu **RAG** (truy xuất rồi sinh câu trả lời):

1. **Truy xuất:** câu hỏi được so khớp bằng BM25 ([rank_bm25](https://github.com/dorianbrown/rank_bm25)) với các câu hỏi hỗ trợ đã có trả lời, các tòa nhà (tên + "Mô tả") và các phòng. `TOP_K` (mặc định 5) đoạn khớp nhất có điểm dương là ngữ cảnh.
2. **Sinh câu trả lời:** câu hỏi và ngữ cảnh được gửi tới mô hình ngôn ngữ qua API tương thích OpenAI với chỉ dẫn chỉ trả lời dựa trên ngữ cảnh. Mặc định dùng Groq (`LLM_URL=https://api.groq.com/openai/v1`, gói miễn phí) với model `LLM_MODEL=openai/gpt-oss-120b`, suy luận ở mức `low` và không trả phần suy luận về.

Không có ngữ cảnh thì trả câu hướng dẫn, không gọi mô hình. Chưa đặt `LLM_API_KEY`, hoặc mô hình lỗi, vượt giới hạn lượt gọi (gói miễn phí của Groq: 10 lượt/phút, 100 lượt/ngày) hay quá `LLM_TIMEOUT` giây (mặc định 8, vì ứng dụng chỉ chờ 15 giây), thì trả câu khớp nhất của BM25 như trước (nếu chứa ít nhất một nửa số từ có nghĩa của câu hỏi), nên trợ lý luôn có câu trả lời.

Backend gọi `POST /chat?format=tmp` (header `X-API-Key`, body `{message, history_id, user_id}`) và nhận `{"type":"text","content":{"role":"assistant","content":"..."}}`. Backend lưu câu hỏi và câu trả lời vào bảng `chatbox`.

## Chạy và kiểm thử

```bash
pip install -r requirements.txt pytest
python -m pytest -q
SUPABASE_URL=... SUPABASE_SERVICE_ROLE_KEY=... CHATBOT_API_KEY=... LLM_API_KEY=... uvicorn app:app --reload
```

## Triển khai (Azure Web App `ar-agentic-chatbot`, Linux, Python 3.12)

Workflow `.github/workflows/chatbot.yml` chạy test rồi deploy mỗi khi `ChatbotService/` thay đổi trên `master`.

Cấu hình một lần trên Azure Portal (không đưa vào Git):

- Web App `ar-agentic-chatbot`: `SUPABASE_SERVICE_ROLE_KEY`, `CHATBOT_API_KEY` (một chuỗi ngẫu nhiên dài), `LLM_API_KEY` (khóa API tạo ở console.groq.com).
- Web App `ar-agentic` (Backend): `ChatbotUrl=https://<địa chỉ ar-agentic-chatbot>`, `ChatbotApiKey` = cùng chuỗi `CHATBOT_API_KEY`.

`GET /health` cho biết model đang dùng, đã có khóa chưa (`key_set`) và lần gọi mô hình thành công hoặc lỗi gần nhất; không bao giờ trả khóa.
