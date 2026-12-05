# Dữ liệu học vụ giả lập – ngành CS, TRUONG-01

`cs_academics.py` sinh dữ liệu **giả lập** (không phải sinh viên, lớp hay điểm thật) cho khóa K67–K71: mỗi khóa 3–4
lớp, mỗi lớp 40–50 sinh viên. Kết quả cố định theo seed và theo ngày chạy, tuân theo quy tắc tính điểm của hệ thống.
Mã sinh viên bắt đầu bằng `DEMO`, tên lớp có "(dữ liệu giả lập)". Không dùng làm minh chứng trong hồ sơ nộp thật.

## Giả định

- K67 nhập học 2022, …, K71 nhập học 2026; mọi khóa học theo phiên bản CTĐT hiện hành.
- Hai kỳ chính mỗi năm, kỳ 7 học trong hè năm 3, nên K67 học đủ 9 kỳ và xét tốt nghiệp hè 2026. Các khóa sau đang học:
  học kỳ hiện tại có danh sách lớp nhưng chưa có điểm.
- Học phần "Công nghệ chuyển đổi số" không ghi học kỳ trong nguồn: xếp vào kỳ 6.
- Trượt thì học lại ở kỳ kế tiếp (tối đa 3 lần); có học cải thiện, thôi học, bảo lưu và miễn học tiếng Anh (điểm R).
- Điểm do "hệ thống" nhập (actor 0, nguồn `import`, lý do "Dữ liệu giả lập K67–K71"), không gán cho tài khoản nào.

## Thay đổi ngoài sinh viên và điểm

- Học phần chưa có cơ cấu điểm được thêm cơ cấu điểm kèm liên kết CLO (mỗi đầu điểm cộng đủ 100 %).
- Liên kết đánh giá–CLO cộng khác 100 % được chia đều lại. Không có bước này thì không tạo được snapshot CLO/PLO.

## Lệnh

`load`, `check`, `export` (Excel), `remove`. Cần `--dsn` (hoặc biến `DEMO_DSN`) và `--manifest`: tệp ghi đúng những gì đã
nạp. `load` và `remove` chạy trong một giao dịch; `load` từ chối nạp lần hai. `remove` chỉ xóa những gì trong manifest và
trả cơ cấu điểm về như cũ; nếu dữ liệu giả lập đã được dùng tiếp (ví dụ ghi danh thêm vào lớp khác) thì lệnh dừng, không
xóa dở dang. Snapshot và minh chứng học vụ đã sinh từ dữ liệu này không bị xóa theo: hãy vô hiệu hóa chúng trong hồ sơ.

Tính CLO/PLO cho cả chương trình với khoảng 830 sinh viên mất hơn 2 phút; hãy chọn Khóa (dưới 15 giây).

Chạy bằng Docker từ thư mục gốc của repo (Git Bash, stack đang chạy); mật khẩu lấy từ `.env`:

```sh
export MSYS_NO_PATHCONV=1
export PGPASSWORD=$(grep '^POSTGRES_PASSWORD=' .env | cut -d= -f2- | tr -d '\r')
docker run --rm --network obe-aun-qa_default -e PGPASSWORD -e PYTHONUTF8=1 \
  -e DEMO_DSN="host=db port=5432 dbname=obe_management user=postgres" \
  -v "$(pwd -W)/tools/demo-data:/tool:ro" -v "$(pwd -W)/tmp/demo-data:/out" python:3.12-slim \
  sh -c 'pip install -q --root-user-action=ignore "psycopg[binary]" openpyxl && python -I /tool/cs_academics.py "$@"' sh \
  check --manifest /out/cs-k67-k71.manifest.json
```

Thay `check` bằng `remove` để gỡ, hoặc `export … --out /out/ten-tep.xlsx` để xuất Excel. Sao lưu DB trước khi `load` hoặc `remove`.
