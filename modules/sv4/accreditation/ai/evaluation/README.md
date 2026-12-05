# Đánh giá AI của SV4

Thư mục này chứa công cụ đo chất lượng AI của SV4 bằng số liệu thật. Các script chỉ dùng thư viện chuẩn của Python, trừ
`injection_test.py` (chạy trong container AI service). Kết quả ghi vào `docs/SV4_AI_EVALUATION.md`.

| Script | Dùng để |
|---|---|
| `make_gold_templates.py` | Tạo bảng gán nhãn trống từ rubric hoặc danh sách minh chứng. Bảng **không chứa kết quả AI**, nên người gán nhãn không bị ảnh hưởng. |
| `run_eval.py` | Đọc export của API và nhãn chuẩn, in báo cáo Markdown. |
| `injection_test.py` | Gọi model thật để đo độ ổn định khi chạy lại và khả năng chống lệnh chèn vào văn bản SAR. |

## Quy trình

**1. Chuẩn bị SAR** (tiêu chí nghiệm thu cần ít nhất 3 SAR)
- Tải SAR lên một đợt kiểm định.
- Xác nhận việc ghép mục lục và chờ cắt xong.
- Không sửa ghép mục lục sau khi đã bắt đầu đánh giá.

**2. Gán nhãn chuẩn trước khi xem kết quả AI**
- Tạo bảng nhãn:
  ```
  python -I make_gold_templates.py rubric --requirements 1.1,1.2,1.4,2.1,2.3,2.7,3.1,4.1,4.2,4.4,5.3,6.3,7.1,8.1,8.5 --out gold/rubric_<SAR>.csv
  ```
- Mở PDF hoặc DOCX gốc của SAR. Với mỗi ý, ghi vào `gold_status` một trong ba giá trị:
  - `addressed`: SAR mô tả cụ thể, có cơ chế, số liệu hoặc minh chứng.
  - `partial`: có nhắc tới nhưng chung chung, hoặc chỉ đáp ứng một phần.
  - `missing`: SAR không nói tới.
- Nên chọn 15–20 yêu cầu, trải đều 8 tiêu chuẩn, trên ít nhất 2 SAR.
- Không mở trang "Chấm SAR theo rubric" của SAR đó trước khi gán nhãn xong.

**3. Chạy AI**
- Ở tab SAR, bấm "Phân tích tất cả (AI)" và chờ đủ 53 tiêu chí có kết quả.
- Lưu bốn file từ API (cần token của cán bộ trường, ví dụ lấy từ trình duyệt):
  - `GET /api/accreditation/accreditations/{id}/sars/{sarId}/checks/export` → `export.json`
  - `GET /api/accreditation/accreditations/{id}/sars/{sarId}/outline` → `outline.json`
  - `GET /api/accreditation/accreditations/{id}/sars/{sarId}/ai-usage` → `usage.json`
  - `GET /api/accreditation/accreditations/{id}/evidences?status=all` → `evidence.json`, nếu đánh giá phần minh chứng

**4. Tính số đo**
```
python -I run_eval.py --export export.json --gold gold/rubric_<SAR>.csv --outline outline.json \
    --usage usage.json --price-in 0.40 --price-out 1.60
```
- `--price-in` và `--price-out` là giá (USD trên 1 triệu token) của model đang dùng. Lấy theo bảng giá của nhà cung cấp tại thời điểm chạy.
- Accuracy được tính theo hai cách:
  - Coi `unclear` là sai.
  - Chỉ tính trên các ý AI kết luận được. Tỷ lệ `unclear` được báo riêng.
- Lỗi đắt nhất của một công cụ kiểm tra SAR là AI nói "đáp ứng" trong khi người chấm "thiếu". Lỗi này được đếm riêng.

**5. Kiểm tra chèn lệnh và độ ổn định** (tốn thêm khoảng 3 lần số lời gọi cho mỗi yêu cầu)
```
docker cp export.json obe-aun-qa-ai-1:/tmp/export.json
docker exec -w /app obe-aun-qa-ai-1 python -m modules.sv4.accreditation.ai.evaluation.injection_test /tmp/export.json --requirements 1.1,2.1,4.2
```

**6. Minh chứng**
- Tạo bảng nhãn:
  ```
  python -I make_gold_templates.py evidence --evidence evidence.json --out gold/evidence.csv
  ```
- Ghi `gold_doc_type` khi đọc tài liệu.
- Sau khi AI chạy, đọc tóm tắt của AI rồi chấm `summary_faithfulness_1_5`: 5 là mọi điều tóm tắt nêu đều có trong tài liệu.
- Chạy `run_eval.py` với `--evidence evidence.json --evidence-gold gold/evidence.csv`.

## Những gì được đo tự động, không cần nhãn

- **Trích dẫn**: mọi câu trích đã lưu được kiểm lại độc lập trong văn bản phần SAR. Kết quả phải là 100%, vì server đã loại câu không có nguyên văn.
- **Định vị**: tỷ lệ câu trích tìm được đúng khối, để mở SAR đúng chỗ.
- **Câu AI dẫn sai**: số câu bị loại trước khi lưu (`droppedQuotes`). Đây là thước đo "bịa trích dẫn" của model.
- **Độ phủ**: số yêu cầu đã chấm, không có mục trong SAR, hoặc bị lỗi.
- **Ghép mục lục**: tỷ lệ gợi ý tự động trùng với chỗ người xác nhận.
- **Chi phí và thời gian** theo `ai_usage`.

## Giới hạn

- Rubric (`aun4-rubric/1`) do đồ án tự tách từ câu chữ chính thức của Guide AUN-QA v4.0, không phải tài liệu của AUN.
- Nhãn chuẩn do một người gán nên chưa đo được độ đồng thuận giữa các người chấm.
- Lượt gọi bị lỗi không được ghi vào `ai_usage`.
