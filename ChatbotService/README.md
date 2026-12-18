# Chatbot service (trợ lý Agentic AR)

Trả lời câu hỏi của trợ lý trong app từ dữ liệu trên trang quản trị theo kiểu **RAG** (truy xuất rồi sinh câu trả lời):

1. **Truy xuất lai (hybrid):** câu hỏi được so với các câu hỏi hỗ trợ đã có trả lời, các tòa nhà (tên + "Mô tả") và các phòng theo hai cách:
   - BM25 ([rank_bm25](https://github.com/dorianbrown/rank_bm25)) theo từ, đã bỏ dấu: các mục có điểm dương;
   - tìm theo nghĩa bằng vector của Jina (`JINA_MODEL`, mặc định `jina-embeddings-v3`, 1024 chiều): các mục có độ tương đồng cosine với câu hỏi từ `MIN_SIMILARITY` (mặc định 0,25) trở lên. Ngưỡng này chọn từ câu hỏi thật ngày 18/12/2026: câu không liên quan có điểm cao nhất 0,14, câu liên quan từ 0,30 đến 0,50; `/health` hiện 3 điểm cao nhất của câu hỏi gần nhất (chỉ con số) để chỉnh tiếp.

   Hai danh sách được gộp bằng Reciprocal Rank Fusion: điểm = Σ trọng số / (`RRF_K` + thứ hạng), `RRF_K` = 60, trọng số `BM25_WEIGHT` = `VECTOR_WEIGHT` = 1. `TOP_K` (mặc định 5) mục đứng đầu là ngữ cảnh. Vector của dữ liệu được giữ trong bộ nhớ, chỉ mục mới hoặc vừa sửa mới được gửi lại cho Jina. Chưa đặt `JINA_API_KEY` hoặc Jina lỗi thì chỉ dùng BM25.
2. **Sinh câu trả lời:** câu hỏi và ngữ cảnh được gửi tới mô hình ngôn ngữ qua API tương thích OpenAI với chỉ dẫn chỉ trả lời dựa trên ngữ cảnh. Mặc định dùng Groq (`LLM_URL=https://api.groq.com/openai/v1`, gói miễn phí) với model `LLM_MODEL=openai/gpt-oss-120b`, suy luận ở mức `low` và không trả phần suy luận về.

Không có ngữ cảnh thì trả câu hướng dẫn, không gọi mô hình. Chưa đặt `LLM_API_KEY`, hoặc mô hình lỗi, vượt giới hạn lượt gọi (gói miễn phí của Groq: 10 lượt/phút, 100 lượt/ngày) hay quá `LLM_TIMEOUT` giây (mặc định 8, vì ứng dụng chỉ chờ 15 giây), thì trả câu khớp nhất của BM25 như trước (nếu chứa ít nhất một nửa số từ có nghĩa của câu hỏi), nên trợ lý luôn có câu trả lời.

Backend gọi `POST /chat?format=tmp` (header `X-API-Key`, body `{message, history_id, user_id}`) và nhận `{"type":"text","content":{"role":"assistant","content":"..."},"navigation":null}`. Backend lưu câu hỏi và câu trả lời vào bảng `chatbox`.

**Chỉ đường từ chat.** Câu xin chỉ đường ("chỉ đường tới B9", "dẫn tôi đến thư viện", "đường tới khoa môi trường", "take me to C6") được nhận ra bằng luật, không gọi mô hình. Điểm đến là phòng hoặc tòa được nêu tên (tên dài nhất thắng, phòng trước tòa; một tên có ở nhiều nơi thì không chọn), rồi đến một phòng chưa có trong dữ liệu của một tòa đã biết ("B10-101"), cuối cùng là tòa duy nhất mà mô tả khẳng định rõ đơn vị đó ("Dãy nhà B9, nơi đặt Khoa X", "Nhà A4 có Y", "... và Z"; "Xưởng C1 *của* Khoa Cơ khí" không tính). Khi tìm được, phản hồi có `navigation: {building_id, building, room, label}` và app hiện nút "Chỉ đường" mở dẫn đường AR; không tìm được thì trả lời "chưa biết địa điểm này ở tòa nào" mà không gọi mô hình (để mô hình không đoán tòa từ một chỗ chỉ nhắc tên), trừ khi câu khớp một câu hỏi hỗ trợ có sẵn ("không hiện mũi tên chỉ đường"). Thống kê tính các câu này vào `navigation`.

## Chạy và kiểm thử

```bash
pip install -r requirements.txt pytest
python -m pytest -q
SUPABASE_URL=... SUPABASE_SERVICE_ROLE_KEY=... CHATBOT_API_KEY=... LLM_API_KEY=... JINA_API_KEY=... uvicorn app:app --reload
```

## Triển khai (Azure Web App `ar-agentic-chatbot`, Linux, Python 3.12)

Workflow `.github/workflows/chatbot.yml` chạy test rồi deploy mỗi khi `ChatbotService/` thay đổi trên `master`.

Cấu hình một lần trên Azure Portal (không đưa vào Git):

- Web App `ar-agentic-chatbot`: `SUPABASE_SERVICE_ROLE_KEY`, `CHATBOT_API_KEY` (một chuỗi ngẫu nhiên dài), `LLM_API_KEY` (khóa API tạo ở console.groq.com), `JINA_API_KEY` (khóa API tạo ở jina.ai).
- Web App `ar-agentic` (Backend): `ChatbotUrl=https://<địa chỉ ar-agentic-chatbot>`, `ChatbotApiKey` = cùng chuỗi `CHATBOT_API_KEY`.

`GET /health` cho biết model ngôn ngữ và model vector đang dùng, đã có khóa chưa (`key_set`), số vector đang giữ và lần gọi thành công hoặc lỗi gần nhất của từng dịch vụ; không bao giờ trả khóa.

`GET /stats` (cần header `X-API-Key` như `/chat`) trả số liệu từ lần khởi động gần nhất cho trang quản trị: số câu hỏi theo người viết câu trả lời (mô hình, BM25, câu hướng dẫn, chỉ đường, lỗi), số lượt gọi và token của Groq và Jina, hạn mức Groq đọc từ header `x-ratelimit-*` (lượt gọi còn lại trong ngày, token còn lại trong phút), thời gian xử lý và tổng theo ngày (giờ Việt Nam, 14 ngày). Số liệu nằm trong bộ nhớ nên về 0 khi dịch vụ khởi động lại, và không chứa câu hỏi hay câu trả lời. Backend đọc nó qua `GET /api/v1/admin/chatbot/status` (chỉ Admin).
