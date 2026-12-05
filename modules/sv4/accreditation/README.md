# Accreditation

- Owner: SV4.
- Phạm vi: AUN criteria, quản lý file minh chứng, metadata, quyền, phiên bản,
  tìm kiếm danh mục và Gap Analysis.
- Frontend: trang, thành phần, API client và kiểu dữ liệu của Accreditation.
- Backend: domain, application, infrastructure và presentation của Accreditation.
- AI (`ai/`):
  - **Phạm vi chính: AI kiểm tra SAR theo 53 yêu cầu.** Tách claim, rồi chấm từng ý của rubric, mỗi kết luận kèm câu trích nguyên văn.
  - **Trợ lý minh chứng:** tóm tắt, phân loại, gợi ý tiêu chí cho một tài liệu; gợi ý minh chứng có sẵn và tài liệu cần bổ sung cho một tiêu chí.
  - **Đánh giá có số đo:** `ai/evaluation/`.
  - Kiểm tra thiếu minh chứng (gap analysis) làm bằng quy tắc, không dùng LLM.

**Knowledge base theo mô hình RAG** (contract `docs/meeting-notes/2026-11-28-contract-knowledge-base-sv4-sv5.md`):
- **SV4 làm ingestion:** lưu file gốc, đọc chữ (dùng lại `extract()` của SV5), chunking, embedding, trạng thái index, thu hồi.
- **SV5 làm search và gọi LLM:** đọc index qua `IKnowledgeIndex`, trang quản lý KB đi qua `IKnowledgeIngestion`. Xem mục *Knowledge base (ingestion)*.

Phần "gợi ý minh chứng có sẵn" xếp hạng trong kho minh chứng của chính đợt kiểm định, dùng tên, loại và tóm tắt (xem mục
*Trợ lý minh chứng AI*). Phần này không qua search của chatbot.

Public entry points là `frontend/index.ts`, `backend/index.ts` và
`ai/__init__.py`. Module dùng public contract của Curriculum và retrieval của SV5, không truy cập
implementation nội bộ.

UC19 backend quản lý phiên bản khung AUN-QA, criteria và requirements. Module
có API xem cây, import/preview JSON, quản lý draft, publish và retire. Guide
AUN-QA v4.0 chính thức là nguồn cấu trúc chuẩn; SAR Khoa học máy tính chỉ là
nguồn tham khảo tiếng Việt và hồ sơ chương trình.

Seed AUN-QA v4.0 gồm đủ 8 criteria và 53 statement tiếng Anh chính thức, lấy từ
Appendix A (trang in 63–67) của *Guide to AUN-QA Assessment at Programme Level
Version 4.0*, tháng 10/2020. Bản dịch tiếng Việt được quản lý độc lập và không
được đánh dấu `official` nếu chưa qua xác minh.

Seed tiếng Việt gồm đủ 53 statement tham khảo từ SAR Khoa học máy tính do đơn
vị cung cấp. Các statement này có trạng thái `draft`; riêng 5.8 được lấy từ phần
thân SAR vì mục lục của tài liệu bỏ sót dòng này.

Bộ khung AUN-QA (frameworks, criteria, requirements và bản dịch) là **danh mục dùng chung
toàn hệ thống**, không gắn `school_id` và không lọc theo trường. Mọi vai trò đã đổi mật khẩu
xem được phiên bản `published`; chỉ admin tổng (`admin`) xem bản nháp/ngừng sử dụng và được
tạo, sửa, import, publish, retire. Đợt kiểm định CTĐT (`program_accreditations`) và tài liệu
(`source_documents`) vẫn thuộc từng trường. Migration `SharedAunFramework` bỏ cột trường của
5 bảng khung và từ chối chạy nếu có hai trường trùng `(code, version)`.

Persistence dùng `AccreditationDbContext`, cấu hình từng entity, EF migrations và
`EfAccreditationRepository`. `AccreditationSeeder` nạp JSON bằng EF khi khung 4.0
chưa tồn tại, giữ nguyên dữ liệu/bản dịch đã chỉnh sửa. Không còn SQL bootstrap.
Xem [hướng dẫn EF Core](../../../docs/EF_CORE_ARCHITECTURE.md).

## Đồ thị minh chứng 3 lớp

Migration `EvidenceGraph` thêm mô hình dữ liệu cho minh chứng (UC20–UC24) và AI SAR check:

- **Lớp 1 – AUN-QA:** criteria/requirements dùng chung. `aun_evidence_expectations` (dùng chung)
  lưu 72 *Sources of Evidence* nguyên văn của Guide v4.0 theo từng tiêu chí, kèm trang in.
  8 mục mà module học vụ sinh được có `lms_source`; việc gán này là lựa chọn của đồ án, không
  phải của Guide. Danh sách của tiêu chí 2 trong Guide có hai mục lặp, mỗi mục chỉ giữ một lần.
- **Lớp 2 – SAR claim:** `sar_documents` (một SAR của một đợt kiểm định), `sar_sections`
  (cắt theo heading tiêu chí), `sar_claims` (lời khẳng định, mã minh chứng SAR dẫn, chủ đề dữ liệu).
- **Lớp 3 – Minh chứng:** `evidences` với `kind` là `lms_data` (dữ liệu học vụ đóng băng + SHA-256),
  `document` (file trong `source_documents`) hoặc `sar_excerpt` (minh chứng tạm trích từ SAR,
  bản ghi riêng trỏ về claim gốc). CHECK theo `kind` bảo đảm mỗi loại chỉ dùng cột của mình;
  mỗi mã minh chứng chỉ có một bản ghi còn hiệu lực trong một đợt.
- **Cạnh:** `requirement_claim_links` (1→2), `claim_evidence_links` (2→3), `requirement_evidence_links`
  (1→3, không qua SAR) và `evidence_course_links` (UC22). Cạnh do máy tạo có `confirmed=false`
  đến khi người duyệt xác nhận.

Mọi bảng trừ `aun_evidence_expectations` gắn `school_id`. Không xóa được đợt kiểm định đã có
SAR hoặc minh chứng (trả `409 accreditation_has_dossier`).

### API kho minh chứng (UC20–UC23)

Prefix `/api/accreditation/accreditations/{accreditationId}/evidences`. Admin trường (hoặc admin
tổng) ghi; giảng viên của trường chỉ đọc; sinh viên bị từ chối (403). Phạm vi CTĐT kiểm bằng
`IAccessControlService.CanReadProgramAsync`, dữ liệu trường khác bị chặn bởi bộ lọc `school_id`.

| Method và path | Chức năng |
| --- | --- |
| GET `` | Tìm kiếm, 50 dòng/trang: `q`, `kind`, `status` (mặc định chỉ bản còn hiệu lực; `all`), `requirementId`, `programCourseId`, `code`, `page` |
| GET `/{id}`, GET `/{id}/original` | Chi tiết kèm cạnh; tải file gốc của minh chứng `document` |
| POST `/documents` | Multipart `file`, `title`, `code?`, `summary?`, `requirementIds?` (phân tách bằng dấu phẩy). File: PDF, DOCX, TXT, MD hoặc ảnh JPG, PNG, WebP (20 MB) |
| PUT `/{id}`, POST `/{id}/disable` | Sửa tên/mã/tóm tắt; vô hiệu hóa (không xóa, giữ lịch sử hồ sơ) |
| PUT, DELETE `/{id}/requirements/{requirementId}`, POST `.../confirm` | Cạnh tiêu chí → minh chứng (1→3) |
| PUT, DELETE `/{id}/claims/{claimId}`, POST `.../confirm` | Cạnh claim → minh chứng (2→3) |
| PUT `/{id}/courses/{programCourseId}?versionId=`, DELETE | UC22: học phần phải thuộc CTĐT của đợt |

GET `/api/accreditation/frameworks/{id}/evidence-expectations` trả 72 loại minh chứng mong đợi.

**Minh chứng là ảnh** (ảnh chụp phòng thí nghiệm, quyết định scan…) đi qua `IEvidenceFileLibrary`, chỉ kho minh chứng dùng.
`IDocumentLibrary` dùng chung vẫn chỉ nhận PDF/DOCX/TXT/MD, nên SAR và knowledge base của SV5 không nhận ảnh; danh sách
và tìm kiếm tài liệu của knowledge base cũng bỏ qua `image/*`. Ảnh phải mở đầu bằng chữ ký đúng định dạng (JPEG, PNG,
WebP; không nhận SVG). File gốc trả về dạng `application/octet-stream` + `nosniff`; trang web tự hiển thị ảnh hoặc PDF.
Ảnh không có chữ nên không được AI đọc; nó được tính như một minh chứng `document` trong ma trận.

### Minh chứng `lms_data` tự sinh (liên kết thẳng lớp 1 → 3)

POST `/evidences/lms` với `{ "source", "versionId", "snapshotId?" }` đóng băng dữ liệu học vụ của một
phiên bản CTĐT thuộc đợt kiểm định thành minh chứng; GET `/evidences/{id}/payload` trả JSON đã đóng băng.
Chỉ đọc qua public contract của Curriculum (`ICurriculumReportSource`, `AcademicService.SchemeAsync`,
`IOutcomeReadService.SnapshotAsync`) với quyền của người gọi.

| `source` | Nội dung | Yêu cầu AUN được gắn |
| --- | --- | --- |
| `plo_catalog` | Danh mục PLO | 1.1, 1.3, 2.1 |
| `clo_plo_matrix` | Học phần–PLO (X/Y, I/R/E), CLO–PLO, CLO chưa gắn PLO | 1.2, 2.2, 2.4 |
| `course_list` | Học phần, tín chỉ, học kỳ | 2.1, 2.5 |
| `assessment_scheme` | Cơ cấu điểm từng học phần, tỷ trọng CLO, CLO chưa được đánh giá | 4.1, 4.5 |
| `outcome_snapshot` | Tổng hợp CLO/PLO của snapshot chính thức (cần `snapshotId`) | 1.5, 4.5 |
| `gpa_summary` | Thống kê GPA theo học kỳ trong phạm vi snapshot (cần `snapshotId`) | 6.3 |

Bảng gắn yêu cầu (`LmsSourceCatalog`) là lựa chọn của đồ án dựa trên nội dung yêu cầu, không phải quy định
của Guide AUN-QA. Cạnh tạo ra có `source=lms_rule`, `confirmed=false` đến khi người duyệt xác nhận.

- Payload sắp xếp xác định và có SHA-256; sinh lại khi dữ liệu không đổi trả về bản đang có.
- Mỗi cặp (nguồn, phiên bản) chỉ có một bản `active` trong một đợt. Dữ liệu đổi thì bản cũ thành
  `superseded`, cạnh được chép sang bản mới ở trạng thái chưa xác nhận.
- Snapshot phải chính thức và không `stale` (409 `snapshot_not_official` / `snapshot_stale`).
- Minh chứng chỉ chứa số liệu tổng hợp: không có mã, tên hay điểm của từng sinh viên.

Khi tải tài liệu (hoặc đổi mã) trùng mã của một `sar_excerpt` đang `temporary`, bản trích dẫn được
đánh dấu `superseded`, trỏ `superseded_by_id` về bản mới; cạnh của nó được chép sang bản mới ở trạng
thái chưa xác nhận để người duyệt kiểm tra. Lớp 2 (claim) giữ nguyên. Mã của minh chứng thật còn hiệu
lực không bị chiếm (409 `evidence_code_exists`). Nếu ghi DB thất bại sau khi đã lưu file, file gốc
được vô hiệu hóa lại. Kiểm thử: `tests/contracts/evidence_smoke.py` (chỉ chạy trên stack dùng một lần).

## AI SAR check (lớp 1 → 2 → 3)

Prefix `/api/accreditation/accreditations/{accreditationId}/sars`; cùng quyền như kho minh chứng.

**Luồng người dùng** (admin trường; giảng viên chỉ xem):

1. **Tải SAR** (nên dùng DOCX hoặc PDF xuất từ Word; PDF/DOCX/TXT/MD, 20 MB).
2. **Đọc mục lục** (worker, vài giây, không LLM): bookmark của PDF (có vị trí XYZ nên cắt được giữa trang), kiểu
   Heading của DOCX, tiêu đề Markdown; không có thì đoán theo số mục (`detected`, kèm cảnh báo). Nguồn nào nêu được ít
   nhất nửa số tiêu chí thì dùng ngay; nguồn nghèo nàn (vài bookmark, "Page 1"…) được so với các nguồn khác và lấy nguồn
   nêu được nhiều tiêu chí nhất. Mỗi mục được gợi ý
   một chỗ trong AUN-QA kèm độ tin cậy (`ai/ingestion/mapping.py`): mã trong tiêu đề (`TIÊU CHUẨN 4`, `2.4.2.` dưới
   nó, `Tiêu chí 4.2`), rồi mức tiêu đề chép lại câu chữ của tiêu chí. Loại: `requirement`, `criterion` (phần mở đầu
   tiêu chuẩn), `merge` (thuộc mục trên, ví dụ bookmark "Bảng 8.1.2"), `none` (tổng quan, phân tích, phụ lục). SAR có
   số tiêu chuẩn mà bộ AUN-QA của đợt không có (ví dụ v3 có 11 tiêu chuẩn) được cảnh báo.
3. **Ghép với AUN-QA** (`outlined`): người duyệt xác nhận từng mục (hoặc chấp nhận hàng loạt các gợi ý tin cậy
   cao); chỉ khi mọi mục đã xác nhận mới bấm được "Xác nhận và cắt nội dung".
4. **Cắt nội dung** (`cutting`, worker, không LLM): mỗi khối thuộc mục cuối cùng bắt đầu trước nó. Khối là đoạn văn,
   **bảng** (giữ hàng và ô; bảng của PDF kèm ảnh chụp đúng vùng bảng, vì cột hẹp làm vỡ chữ trong ô; bảng kéo sang trang
   sau thành "Bảng n (tiếp)" với ô và ảnh riêng) hoặc **hình** (cắt thành ảnh từ trang PDF, ảnh gốc trong DOCX). Khung một
   cột quanh đoạn văn (hay dùng để đóng khung tiêu đề tiêu chí) là chữ, không phải bảng. Hình quá lớn, vượt hạn mức
   (20 MB hình và 20 MB ảnh bảng mỗi SAR) hoặc có định dạng trình duyệt không hiển thị (EMF/WMF) để lại một mốc "xem bản
   gốc" và được đếm trong cảnh báo. Chữ trong bảng/hình không lẫn vào đoạn văn. Số trang, đầu/chân trang lặp lại bị bỏ; dòng bị ngắt theo
   bề rộng trang được nối thành đoạn; dòng tiêu đề không thành nội dung. Nhiều mục cùng một tiêu chí gộp thành một phần.
5. **Đọc** (`sectioned`): khung đọc hiện đoạn văn, bảng, hình theo thứ tự; nút mở PDF gốc đúng trang để đối chiếu.
6. **Phân tích bằng AI theo từng tiêu chí, khi người dùng bấm** (cần `LLM_API_KEY`): phần đó chuyển `queued` →
   `running` → `done`/`failed`, SAR ở `extracting` trong lúc chạy. Một phần lỗi không làm hỏng các phần khác.

| Method và path | Chức năng |
| --- | --- |
| GET ``, POST `` (multipart `file`, `title?`) | Danh sách SAR của đợt; tải SAR lên, trả 202 |
| GET `/{sarId}`, POST `/{sarId}/process` | Trạng thái; xử lý lại một SAR lỗi từ chỗ dừng (cắt → ghép → đọc mục lục) |
| GET `/{sarId}/outline` | Mục lục kèm gợi ý và chỗ đã xác nhận |
| PUT `/{sarId}/outline/{nodeId}` `{kind, requirementId?, criterionId?}` | Xác nhận chỗ của một mục (chỉ khi `outlined`) |
| POST `/{sarId}/outline/accept` `{minConfidence?}` | Chấp nhận gợi ý của các mục chưa duyệt (mặc định chỉ tin cậy ≥ 0,8) |
| POST `/{sarId}/outline/confirm`, POST `/{sarId}/outline/reopen` | Chuyển sang cắt; ghép lại sau khi cắt (chỉ khi chưa có claim) |
| GET `/{sarId}/sections`, GET `/{sarId}/sections/{id}` | Các phần theo tiêu chí (số bảng, hình, trạng thái AI); một phần kèm các khối |
| GET `/{sarId}/blocks/{blockId}/image` | Một hình đã cắt, hoặc ảnh gốc của một bảng (`application/octet-stream`, `nosniff`) |
| POST `/{sarId}/sections/{id}/analyze` | Xếp hàng AI phân tích phần đó; 503 khi chưa có `LLM_API_KEY` |
| GET `/{sarId}/original` | File SAR gốc (`application/octet-stream`, `nosniff`, `no-store`) |
| GET `/{sarId}/claims?requirementId=&status=` | Claim kèm câu trích nguyên văn, tiêu chí, mã minh chứng, cạnh tới lớp 3 |
| POST `/{sarId}/claims/{claimId}/review` `{status}` | `accepted`, `rejected` hoặc trả về `proposed` |

Worker `SarProcessingWorker` (lease 20 phút, tối đa 3 lần) chạy `uploaded`, `cutting`, `extracting`; lỗi → `failed`.
Mọi kết quả của Python được kiểm lại trước khi lưu (`SarResults`): mã phải thuộc bộ AUN-QA của đợt, kích thước vừa
DB, hình phải mở đầu bằng chữ ký đúng định dạng (PNG, JPEG, GIF, WebP).

- **Tên file gửi sang Python** là tên ASCII thay thế (`sar.pdf`): tên có dấu bị .NET mã hóa RFC 2047 nên Python không
  thấy đuôi file. Tên thật vẫn lưu ở tài liệu.
- **Văn bản cho AI:** chữ của phần, một mốc `⟦Bảng n⟧`/`⟦Hình n⟧` tại chỗ của bảng/hình, và các hàng của bảng dạng
  `| ô | ô |` để AI vẫn đọc được số liệu. Hình không được AI đọc.
- **Tách claim (LLM):** prompt `sar-claims/1` trong `ai/prompts/claims.py`. Mỗi claim phải kèm câu trích
  nguyên văn có trong đoạn SAR; mã tiêu chí phải thuộc tiêu chuẩn của phần đó; mã minh chứng phải xuất hiện
  trong văn bản. Claim không thỏa bị loại trước khi lưu. Nội dung SAR được coi là dữ liệu, không phải chỉ dẫn.
- **Lớp 2 → 3:** mã SAR dẫn mà đã có tài liệu thật thì gắn `cited`; chưa có thì tạo một `sar_excerpt`
  `temporary` riêng trỏ về claim (mỗi mã một bản). Chủ đề dữ liệu (`lmsTopics`) gắn `matched` tới minh chứng
  `lms_data` cùng nguồn, kể cả khi `lms_data` được sinh sau. Mọi cạnh do máy tạo đều chưa xác nhận.
- **Phân tích lại một phần:** claim `proposed` của phần đó được sinh lại; claim đã duyệt giữ nguyên, không bị nhân đôi;
  `sar_excerpt` của claim cũ được claim mới nhận lại.
- Đã thử trên SAR thật của một CTĐT (PDF 111 trang, 84 bookmark): mục lục đọc trong 0,3 giây, đủ 8 tiêu chuẩn và
  53 tiêu chí ở mức tin cậy cao; cắt trong khoảng 1 phút, bảng và hình được tách riêng.

Biến môi trường của AI service: `LLM_API_KEY`, `SAR_CLAIM_MODEL` (model cho mọi việc AI của SV4: claim, rubric, minh chứng,
gợi ý; mặc định theo `CHAT_MODEL`), `LLM_BASE_URL` (mặc định `https://api.openai.com/v1`). Kiểm thử: `apps/ai-service/tests/test_sar.py`,
`apps/ai-service/tests/test_sv4_ai.py` (rubric, minh chứng, gợi ý có sẵn, đếm token); end-to-end trong
`tests/contracts/evidence_smoke.py` với `tests/contracts/fake_llm.py` (LLM giả, không gọi dịch vụ trả phí);
đặt `SMOKE_NO_LLM=1` khi AI service chạy không có khóa.

## Theo dõi hồ sơ và trợ lý minh chứng (UC24)

GET `/api/accreditation/accreditations/{id}/gap` phân loại 53 tiêu chí của đợt theo đồ thị 3 lớp, dựa trên SAR
mới nhất đã cắt theo mục lục (claim bị bác bỏ, minh chứng đã thay thế hoặc vô hiệu hóa không được tính):

| Trạng thái | Ý nghĩa |
| --- | --- |
| `covered` | SAR có claim và có tài liệu hoặc `lms_data` được người duyệt xác nhận (cạnh trực tiếp hoặc qua claim) |
| `sar_only` | SAR có claim nhưng chưa có minh chứng thật được xác nhận (chỉ trích dẫn tạm hoặc liên kết chưa duyệt) |
| `data_only` | SAR không nói tới nhưng đã có minh chứng thật: điều SAR có thể bổ sung |
| `empty` | Cả SAR lẫn dữ liệu đều trống |

Báo cáo kèm mức hoàn thiện (`covered`/53), số liên kết chờ duyệt và trạng thái các *Sources of Evidence* của
từng tiêu chuẩn: `present`/`missing` cho dữ liệu học vụ hệ thống kiểm tra được, `manual` cho tài liệu người duyệt
phải tự đối chiếu. Phân loại hoàn toàn bằng quy tắc (`EvidenceGapRules`, `GapAnalysis`), không cần LLM.

POST `/accreditations/{id}/requirements/{requirementId}/suggestions` (chỉ admin trường; có giới hạn tần suất), prompt
`evidence-suggestions/2`. Trả hai danh sách:

- **`matches`** (minh chứng có sẵn): tối đa 5 minh chứng đã có trong kho của đợt nhưng chưa nối tới tiêu chí, cả trực tiếp lẫn qua claim.
  - Ứng viên được xếp trước bằng quy tắc (`EvidenceMatchRules`): đếm từ chung (bỏ dấu tiếng Việt) giữa tên, loại, tóm tắt
    của minh chứng với câu yêu cầu, các ý rubric và danh sách của Guide. Chỉ 40 ứng viên đầu được gửi cho LLM.
  - Mã minh chứng LLM trả về phải là một ứng viên đã gửi. Bấm "Gắn" là người duyệt tạo liên kết.
- **`suggestions`** (tài liệu cần bổ sung): tối đa 6 tài liệu, dựa trên nội dung yêu cầu, claim, minh chứng hiện có và danh sách của Guide.
  - Đề xuất trùng minh chứng đã có bị bỏ.
  - Mục Guide được nêu phải chép đúng một mục có thật.

Kết quả không được lưu. Không có `LLM_API_KEY` thì trả 503.

## Chấm SAR theo rubric (AI kiểm tra SAR theo 53 yêu cầu)

**Rubric (Lớp 1, dùng chung).** Bảng `aun_requirement_checkpoints` không có `school_id`, nạp từ
`Seeding/Data/AunQaProgramme4Rubric.json`, phiên bản `aun4-rubric/1`.
- 115 ý kiểm tra cho 53 yêu cầu, tách từ câu chữ chính thức của Guide AUN-QA v4.0. `text_en` trích phần câu mà ý đó bao phủ.
- Mỗi ý kèm *Diagnostic Questions* nguyên văn của cùng tiêu chuẩn, cùng trang in của chúng.
- Cách tách ý và việc chọn câu hỏi cho từng yêu cầu là của đồ án, **không phải tài liệu của AUN**.
- Seed chỉ nạp khi khung chưa có ý nào; đã sửa thì không bị ghi đè.
- GET `/api/accreditation/frameworks/{id}/checkpoints` trả rubric cho mọi vai trò xem được khung.

**Chạy.** "Phân tích tiêu chí này (AI)", hoặc POST `.../sections/{id}/analyze`, giờ làm hai việc nối tiếp cho phần SAR đó:
tách claim như trước, rồi chấm rubric của yêu cầu (prompt `sar-rubric/1`, route Python `/internal/accreditation/sar/rubric`).
- Hai việc lỗi riêng: chấm lỗi thì `sar_requirement_checks.status = failed` kèm lý do, claim vẫn được lưu, và ngược lại.
- POST `.../sars/{sarId}/analyze-all` xếp hàng mọi phần chưa phân tích, bị lỗi hoặc chưa có kết quả chấm. Yêu cầu không có phần
  nào trong SAR được ghi `no_section`: mọi ý là thiếu, không gọi LLM.
- **Không chạy lại khi đầu vào không đổi.** `input_sha256` băm văn bản phần, các ý, phiên bản rubric, model và prompt. Phân tích lại
  một phần không đổi thì không tốn token và giữ nguyên kết quả.

**Kết luận từng ý** (`sar_checkpoint_findings`):

| AI | Ý nghĩa |
| --- | --- |
| `addressed` | SAR mô tả cụ thể; có ít nhất một câu trích nguyên văn |
| `partial` | Có nhắc tới nhưng chung chung hoặc chỉ một phần; có câu trích |
| `missing` | SAR không nói tới (không lưu câu trích) |
| `unclear` | AI nói "có" mà không còn câu trích hợp lệ nào, hoặc không trả kết quả cho ý đó: người duyệt quyết định |

**Kiểm trích dẫn hai lần.**
- Python bỏ mọi câu trích không có nguyên văn trong cửa sổ văn bản đã gửi (không phân biệt khoảng trắng, hoa thường, ký hiệu
  gạch đầu dòng), và đếm số câu bị bỏ vào `dropped_quotes`.
- .NET (`SarResults.CheckRubric`) kiểm lại trên văn bản phần trước khi lưu, rồi định vị mỗi câu tới khối (đoạn/bảng) chứa nó để
  mở SAR đúng chỗ.
- Phần dài được chia cửa sổ 12.000 ký tự. Mỗi ý lấy kết luận tốt nhất (`missing < unclear < partial < addressed`) cùng câu trích
  của cửa sổ đó.

**Người duyệt.**
- PUT `.../sars/{sarId}/findings/{id}/review` với `{status: addressed|partial|missing|null, note}`. Kết luận của người duyệt lưu riêng.
- Lần chạy AI sau chỉ thay các cột của AI, nên vẫn so được AI nói gì và người đổi gì.
- Ma trận và báo cáo gap tính theo kết luận của người duyệt, không có thì theo AI.
- 4 trạng thái gap **không đổi**: rubric được báo cạnh chúng, gồm `rubric` của từng tiêu chí và `rubricChecked`/`checkpoints*` trong summary.

| Method và path | Chức năng |
| --- | --- |
| POST `/{sarId}/analyze-all` | Xếp hàng toàn bộ SAR; trả số phần đã xếp và số tiêu chí `no_section` |
| GET `/{sarId}/checks?requirementId=` | Kết quả chấm kèm từng ý, câu trích (khối, trang), kết luận AI/người |
| PUT `/{sarId}/findings/{id}/review` | Kết luận của người duyệt |
| GET `/{sarId}/checks/export?format=json\|csv` | JSON có văn bản phần (để kiểm lại trích dẫn, dùng cho đánh giá) hoặc CSV mỗi ý một dòng |
| GET `/{sarId}/ai-usage`, GET `/accreditations/{id}/ai-usage` | Token, số lời gọi và thời gian theo việc và model |

## Trợ lý minh chứng AI (tóm tắt, phân loại, gợi ý tiêu chí)

POST `/evidences/{id}/analyze` (admin trường, giới hạn tần suất, prompt `evidence-analysis/1`). AI service đọc chữ của tài liệu
bằng `extract()` của SV5 (PDF, DOCX, TXT, MD, có OCR) và chỉ đọc khoảng 30.000 ký tự đầu.
- Model trả về:
  - Tóm tắt.
  - Một loại tài liệu trong 10 loại `EvidenceCodes.DocTypes`.
  - Tối đa 5 tiêu chí, mỗi tiêu chí kèm lý do và câu trích nguyên văn. Tiêu chí không có trong bộ AUN-QA của đợt hoặc câu trích
    không có trong tài liệu thì bị bỏ.
- Kết quả **lưu tách khỏi phần người nhập**: `ai_summary`, `ai_doc_type`, `ai_status`, `ai_model`. `summary` và `doc_type` chỉ đổi
  khi người duyệt bấm "Dùng tóm tắt và loại tài liệu của AI" rồi lưu (PUT `/evidences/{id}` với `docType`; `""` để xóa).
- Tiêu chí AI đề xuất thành cạnh `requirement_evidence_links` với `source = llm`, `confirmed = false` và `reason`, chờ xác nhận.
  Lần chạy sau thay các đề xuất chưa xác nhận; cạnh đã xác nhận hoặc nhập tay giữ nguyên.
- Ảnh (JPG, PNG, WebP) không có chữ: `ai_status = skipped`, không gọi LLM. Minh chứng `lms_data` hoặc trích dẫn SAR trả 409.
- Tìm kiếm UC23 lọc được theo `docType` (loại người chọn, chưa chọn thì theo AI) và tìm cả trong tóm tắt của AI.

## Chi phí AI (`ai_usage`)

Mỗi lời gọi thành công tới AI service ghi một dòng `ai_usage`: việc (`claims`, `rubric`, `evidence`, `suggestions`), model, prompt,
token vào/ra, số lời gọi LLM và thời gian.
- Python đếm token theo `usage` của nhà cung cấp, cộng qua mọi cửa sổ của một phần (`llm.tracking()`).
- Lượt bị lỗi không được ghi.
- Tab SAR hiện bảng "Chi phí AI của đợt kiểm định". `ai/evaluation/run_eval.py` đổi số token ra USD theo giá truyền vào.

## Knowledge base (ingestion)

SV4 đưa tài liệu vào knowledge base để chatbot UC29–UC30 của SV5 dùng làm dẫn chứng. Khâu ingestion được chuyển từ SV5 sang SV4
ngày 28/11/2026, giữ nguyên thuật toán chunk 1.200/150 cho tài liệu thường.

**Bảng.** `accreditation.knowledge_jobs` và `accreditation.knowledge_chunks`, theo trường.
- Trạng thái job giữ như cũ: `uploaded`, `queued`, `processing`, `ready`, `failed`, `disabled`.
- Mỗi chunk có `embedding` (`real[]`), `section` và `requirement_codes` (dùng cho SAR).
- Migration `KnowledgeIndex` chép dữ liệu đã index ở `knowledge.*` (nếu bảng cũ tồn tại). SAR được xếp hàng index lại theo cấu trúc.

**Nguồn và cách cắt:**

| Nguồn | Khi nào vào KB | Cắt | Nhãn trích dẫn |
|---|---|---|---|
| Minh chứng tài liệu (PDF, DOCX, TXT, MD) | Tự động khi tải lên | 1.200 ký tự, chồng 150, OCR bản scan (`/index/document`) | `Minh chứng <mã> · <tên>`, kèm tiêu chí đã xác nhận |
| SAR | Tự động khi cắt xong theo mục lục đã xác nhận | Từ các phần và khối đã cắt (`KnowledgeChunking.ForSar`), không vượt qua ranh giới tiêu chí; bảng thành dòng `\| ô \|`; bỏ hình. Python chỉ embed (`/index/texts`) | `SAR · <tên>`, chunk có `Section = Tiêu chí x.y` |
| Tài liệu chung | Trang KB (SV5) gọi `IKnowledgeIngestion.QueueAsync` | Như minh chứng | Tên tài liệu |

Ảnh không được index.

**Thu hồi.**
- Vô hiệu hóa minh chứng, hoặc ghép lại mục lục SAR, thì job thành `disabled` và chunk bị xóa.
- `IKnowledgeIndex` còn kiểm tra ngay khi đọc:
  - Nguồn chưa bị vô hiệu hóa.
  - Minh chứng còn `active`, SAR còn ở trạng thái đã cắt.
  - Lọc theo trường và đối tượng (sinh viên không thấy tài liệu `staff`).
  - Với minh chứng và SAR, kiểm thêm `CanReadProgramAsync` của CTĐT.
- `CitableAsync` để SV5 kiểm lại ngay trước khi trả lời.

**Chạy.**
- Worker `KnowledgeIndexWorker`: lease 15 phút, tối đa 3 lần, 10 phút mỗi tài liệu.
- Model lấy từ `EMBEDDING_MODEL` của AI service, cùng model mà SV5 dùng để embed câu hỏi. Chưa có `LLM_API_KEY` thì hàng đợi chờ, không báo lỗi.
- Kết quả từ Python được kiểm như dữ liệu ngoài: đúng model, đúng thứ tự, một số chiều duy nhất, số hữu hạn.
- Kho minh chứng và danh sách SAR hiện trạng thái "KB: …".

## Đánh giá AI

Quy trình và script nằm ở [`ai/evaluation/`](ai/evaluation/README.md). Kết quả đo nằm ở [`docs/SV4_AI_EVALUATION.md`](../../../docs/SV4_AI_EVALUATION.md).
- Đo tự động, không cần nhãn: trích dẫn, câu dẫn sai bị loại, độ phủ, ghép mục lục, chi phí.
- Thử chèn lệnh và độ ổn định khi chạy lại với model thật.
- Độ chính xác so với nhãn chuẩn do người gán trước khi xem kết quả AI.

## Giao diện hồ sơ kiểm định

`/accreditation/rounds/{id}` (cán bộ; mở từ nút **Hồ sơ** ở bảng kết quả kiểm định của CTĐT), mã ở
`frontend/pages/`:

- **Ma trận tiêu chí:**
  - Mức hoàn thiện; 53 tiêu chí theo 8 tiêu chuẩn với trạng thái gap, lọc theo trạng thái.
  - Cột "SAR đáp ứng" (số ý rubric đáp ứng / tổng) và ô tổng "SAR đáp ứng rubric".
  - Minh chứng Guide gợi ý cho từng tiêu chuẩn.
- **Chi tiết tiêu chí:**
  - Danh sách "Chấm SAR theo rubric": mỗi ý có kết luận AI và của người, lý do, câu trích. Bấm câu trích thì mở SAR đúng khối,
    tô sáng; bản gốc mở đúng trang.
  - Người duyệt chọn kết luận, ghi chú.
  - Claim kèm câu trích nguyên văn; duyệt/bác bỏ/hoàn tác claim; xác nhận cạnh tới minh chứng.
  - Minh chứng gắn trực tiếp, kèm lý do nếu do AI đề xuất; tải tài liệu cho tiêu chí.
  - "Gợi ý minh chứng (AI)" gồm minh chứng có sẵn (nút Gắn) và tài liệu cần bổ sung.
- **SAR & claim:**
  - Tải SAR, trạng thái xử lý tự cập nhật, xử lý lại; các phần SAR theo tiêu chí kèm nội dung và kết quả chấm.
  - "Phân tích tất cả (AI)", "Tải kết quả chấm (CSV)", bảng chi phí AI.
- **Kho minh chứng:**
  - Tìm theo từ khóa/mã/loại/trạng thái/loại tài liệu; tải tài liệu, sinh `lms_data`, tải file gốc, xem dữ liệu đóng băng, vô hiệu hóa.
  - Nút "AI": tóm tắt, phân loại, tiêu chí đề xuất chờ xác nhận, sửa tóm tắt chính thức và loại tài liệu.

Admin trường thao tác; giảng viên chỉ xem; sinh viên không có route này. Kiểm thử giao diện:
`tests/contracts/dossier_ui_smoke.py` (Playwright, dùng fixture `SMOKE_FIXTURE_OUT` của `evidence_smoke.py`).

## Kiểm định theo ngành

`accreditation.program_accreditations` lưu từng đợt kiểm định của một CTĐT: bộ tiêu chí,
kết quả (`self_assessed`, `accredited`, `not_met`), ngày đánh giá, ngày hết hiệu lực, mức
kết luận 1–7 theo Guide AUN-QA v4.0 và ghi chú nguồn. Trạng thái `expired` không lưu mà
tính từ `valid_until`. Một kiểm định còn hiệu lực được ưu tiên hơn đợt tự đánh giá mới hơn.

`in_progress` (Đang tự đánh giá) là đợt mở để làm hồ sơ, chưa có kết quả: `assessed_on` là ngày
bắt đầu, không có `valid_until` hay `verdict_rating` (CHECK `program_accreditations_in_progress_check`).
Nút "Bắt đầu tự đánh giá" tạo đợt ở trạng thái này. Khi có kết quả, admin trường sửa đợt sang kết
quả thật. Đợt đang làm không thay thế kết quả đã ghi nhận khi tính tình trạng kiểm định của CTĐT.

- `GET /api/accreditation/directory/universities`: danh sách trường kèm số ngành đã kiểm định.
- `GET /api/accreditation/directory/universities/{id}/programs?status=accredited|all`:
  mặc định chỉ trả ngành đang còn hiệu lực kiểm định.
- `GET /api/accreditation/directory/programs/{programId}/accreditations`: lịch sử theo CTĐT.
- `POST /api/accreditation/programs/{programId}/accreditations`, `PUT|DELETE
  /api/accreditation/program-accreditations/{id}`: chỉ admin.

Nhóm `directory` mở cho mọi vai trò đã đổi mật khẩu nhưng vẫn giới hạn theo CTĐT được phân
công. Kết quả kiểm định do admin nhập theo căn cứ; hệ thống không tự suy ra từ SAR.
Kiểm thử luồng này: `tests/contracts/university_directory_smoke.py`.
