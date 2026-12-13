# Contract knowledge base: SV4 làm ingestion, SV5 làm search và trả lời

- **Ngày:** 28/11/2026
- **Người đề xuất:** Đức Anh (SV4)
- **Cần xác nhận:** Chí Hoàng (SV5)
- **Trạng thái:** SV4 đã làm xong bước 1 (xem mục 8); chờ SV5 làm bước 2–3 và trả lời mục 7

## 1. Bối cảnh

Hoàng muốn SV4 đưa tài liệu vào knowledge base (KB), để chatbot UC29–UC30 lấy tài liệu từ KB làm dẫn chứng cho câu trả lời.
Phân công theo mô hình RAG:

| Khâu | Người giữ |
|---|---|
| Lưu file gốc, đọc chữ, **chunking, embedding**, trạng thái index, thu hồi nguồn | **SV4 – Đức Anh** |
| Phân tích câu hỏi, **search** (lọc tài liệu, embed câu hỏi, xếp hạng chunk), **gọi LLM**, trích dẫn trong câu trả lời | **SV5 – Chí Hoàng** |

Hiện trạng trong code (nhánh `accriditation`):

- File gốc đã thuộc SV4: `accreditation.source_documents` và MinIO, qua `IDocumentLibrary`.
- Chunking và embedding đang nằm ở SV5:
  - Python: `modules/sv5/knowledge/ai/chunking.py`, `embeddings.py`, route `/internal/knowledge/process`.
  - .NET: `IngestionWorker`, `IngestionProcessor`, `IKnowledgeRepository`.
  - Bảng: `knowledge.ingestion_jobs`, `knowledge.chunks`.
- Search của SV5 đọc index qua đúng một interface `IKnowledgeSearchRepository`, gồm `JobsAsync`, `ChunkBatchAsync`, `FindChunkAsync`, `SectionAsync`.
  Trang quản lý KB đọc và ghi qua `IKnowledgeRepository`.
- Minh chứng SV4 tải lên đã nằm trong `source_documents`, nhưng còn 4 chỗ hở:
  1. Không tự được index. Admin phải bấm "Xử lý" từng file.
  2. Vô hiệu hóa hoặc thay thế minh chứng không thu hồi chunk, nên chatbot vẫn có thể dẫn nguồn đã bị thu hồi.
  3. Trích dẫn chỉ có tên file, không có mã minh chứng hay tiêu chí AUN-QA.
  4. SAR có thể bị index như một tài liệu thường, nên trích dẫn không phân biệt được lời tự khẳng định với minh chứng.

## 2. Đề xuất: SV4 nhận toàn bộ ingestion, vẫn chỉ có một kho index

SV4 chuyển phần chunking, embedding, hàng đợi và bảng chunk về module của mình. Sau đó SV4 công bố hai interface công khai:
`IKnowledgeIndex` để đọc, `IKnowledgeIngestion` để ghi. SV5 thay cách cài đặt hai repository hiện có bằng adapter gọi hai interface
này. **Thuật toán search, prompt, agent và giao diện chat của SV5 không đổi.**

Lý do chọn:

- Đúng phân công RAG. SV4 đã giữ file gốc nên giữ luôn phần biến file thành index.
- Chỉ có **một** kho index, một cấu hình embedding. Không phải search hai nơi.
- SV4 có sẵn cấu trúc SAR đã được người xác nhận (phần theo tiêu chí, bảng, trang). Chunk theo cấu trúc này cho trích dẫn
  "SAR · Tiêu chí 4.2 · Trang 37" thay vì cắt máy móc 1.200 ký tự.
- Vòng đời minh chứng (vô hiệu hóa, thay thế, đổi tiêu chí) nằm ở SV4, nên thu hồi trong index nằm cùng chỗ và không bị lệch.

Hai hướng đã cân nhắc nhưng không chọn:

- SV4 làm một index riêng bên cạnh index của SV5: có hai kho, SV5 phải search cả hai.
- Giữ nguyên pipeline của SV5, SV4 chỉ đẩy file vào hàng đợi: chunking và embedding vẫn ở SV5, trái với phân công.

## 3. Contract

Hai interface đặt ở SV4 (`ObeAunQa.Modules.Accreditation.Application`). Module Knowledge đã tham chiếu module này, nên không phát
sinh phụ thuộc mới và SV4 không gọi ngược vào SV5.

### 3.1 Đọc index (SV5 dùng khi search)

```csharp
public interface IKnowledgeIndex
{
    // Tài liệu đã index xong (ready) và người hỏi còn được xem, trong số các id; bỏ qua nguồn đã thu hồi.
    Task<IReadOnlyList<IndexedDocument>> DocumentsAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct);

    // Chunk theo (DocumentId, Ordinal), tối đa 128 chunk mỗi lô, chỉ của tài liệu ready và còn hiệu lực.
    Task<IReadOnlyList<IndexedChunk>> ChunkBatchAsync(IReadOnlyCollection<Guid> documentIds, int offset, CancellationToken ct);

    Task<IndexedChunk?> FindChunkAsync(Guid documentId, int ordinal, CancellationToken ct);

    // Các chunk cùng vị trí (cùng trang, hoặc cùng phần SAR) để mở rộng ngữ cảnh.
    Task<IReadOnlyList<IndexedChunk>> SectionAsync(Guid documentId, string locator, CancellationToken ct);

    // Gọi ngay trước khi trả lời: nguồn nào vẫn được trích dẫn (chưa thu hồi, đúng trường, đúng đối tượng, đúng CTĐT).
    Task<IReadOnlySet<Guid>> CitableAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct);
}

public sealed record IndexedDocument(
    Guid DocumentId, string Title, string FileName,
    string SourceKind,            // "document" (tài liệu chung) | "evidence" (minh chứng) | "sar"
    string EmbeddingModel, int Dimensions, int ChunkCount, string PipelineVersion,
    SourceLabel Label);

// Nhãn hiển thị cạnh trích dẫn, do SV4 dựng từ dữ liệu hồ sơ kiểm định.
public sealed record SourceLabel(
    string Display,                         // "Minh chứng H4.04.02.01 · Quy chế đánh giá 2024", "SAR CTĐT 2026 · Tiêu chí 4.2"
    string? EvidenceCode,
    IReadOnlyList<string> RequirementCodes, // minh chứng: chỉ các tiêu chí đã được người duyệt xác nhận
    long? AccreditationId, long? ProgramId, string? ProgramCode);

public sealed record IndexedChunk(
    Guid DocumentId, int Ordinal, string Text, string Locator, int StartOffset, float[] Embedding,
    string? Section,                        // "Tiêu chí 4.2" với SAR; null với tài liệu khác
    IReadOnlyList<string> RequirementCodes);
```

Tìm tài liệu theo tên vẫn dùng `IDocumentCatalog.SearchAsync(terms)`, bổ sung bộ lọc tùy chọn:

```csharp
public sealed record KnowledgeSearchFilter(IReadOnlyList<string>? SourceKinds = null, IReadOnlyList<string>? RequirementCodes = null,
    long? AccreditationId = null);
```

Nhờ bộ lọc này, chatbot trả lời được câu "minh chứng nào cho tiêu chí 4.2" mà không cần tên file chứa đúng từ khóa.

### 3.2 Ghi index (trang quản lý KB của SV5 dùng)

```csharp
public interface IKnowledgeIngestion
{
    Task<IndexStatus?> StatusAsync(Guid documentId, CancellationToken ct);
    Task<IReadOnlyList<IndexStatus>> StatusesAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct);
    Task QueueAsync(Guid documentId, bool forceOcr, CancellationToken ct);   // "Xử lý" / "Thử lại"
    Task RevokeAsync(Guid documentId, CancellationToken ct);                 // "Vô hiệu hóa"
    Task<IReadOnlyList<IndexedChunk>> ChunksAsync(Guid documentId, int page, CancellationToken ct); // 20 chunk/trang
}

public sealed record IndexStatus(Guid DocumentId, string Status, int ChunkCount, int Dimensions, string? Model,
    string? PipelineVersion, string? Error, string? Warning);
```

`Status` giữ đúng giá trị hiện tại: `uploaded`, `queued`, `processing`, `ready`, `failed`, `disabled`. Vì vậy trang
`/admin/knowledge` không phải đổi gì.

Embedding câu hỏi vẫn do SV5 làm (`/internal/knowledge/embed-query`), vì đó là một bước của search. Hai bên dùng chung biến
`EMBEDDING_MODEL`. `IndexedDocument` mang theo model và số chiều; SV5 giữ kiểm tra hiện có là từ chối khi model hoặc số chiều không khớp.

## 4. Quy tắc SV4 cam kết

**Chunking**

| Nguồn | Cách cắt | Locator, Section | Nhãn |
|---|---|---|---|
| Tài liệu chung (admin tải vào KB) | Giữ thuật toán hiện tại: 1.200 ký tự, chồng 150, `PIPELINE_VERSION` giữ nguyên | `Trang N` / `Đoạn N` | Tên tài liệu |
| Minh chứng (`evidences.kind = document`) | Như tài liệu chung, OCR nếu là bản scan PDF | như trên | `Minh chứng <mã> · <tên>`, tiêu chí đã xác nhận |
| SAR đã cắt theo mục lục | Theo phần SAR đã được người xác nhận: gom đoạn văn tới khoảng 1.200 ký tự, **không vượt qua ranh giới tiêu chí**; bảng thành các dòng `\| ô \| ô \|`; bỏ hình | `Trang N` của khối, `Tiêu chí 4.2` | `SAR <tên> · Tiêu chí 4.2` |

Ảnh minh chứng (JPG, PNG, WebP) không có chữ nên không được index. Minh chứng `lms_data` cũng không: chatbot đã đọc dữ liệu học vụ qua tool riêng.

**Tự động index và thu hồi** (không cần ai bấm, chỉ cần đã cấu hình `LLM_API_KEY`):

| Sự kiện ở SV4 | Index |
|---|---|
| Tải minh chứng tài liệu lên | Xếp hàng index |
| Minh chứng đổi tên, mã, hoặc được xác nhận thêm tiêu chí | Cập nhật nhãn, không embedding lại |
| Minh chứng bị vô hiệu hóa, hoặc bị thay bằng bản mới cùng mã | Thu hồi: xóa chunk, trạng thái `disabled` |
| SAR cắt xong theo mục lục | Xếp hàng index các phần SAR |
| SAR được ghép lại mục lục, hoặc file SAR bị vô hiệu hóa | Thu hồi chunk của SAR cũ |
| Admin tải tài liệu chung qua trang KB | Như hiện nay: chọn "xử lý ngay" hoặc bấm "Xử lý" |

Chưa có `LLM_API_KEY` thì tài liệu ở trạng thái `uploaded` và tự được xếp hàng khi có key. Lỗi thì `failed`, kèm nút "Thử lại" như hiện nay.

**Quyền.** Mọi hàm đọc áp dụng cùng quy tắc với `source_documents` và kho minh chứng:
- Lọc theo trường (`school_id`).
- Sinh viên không thấy tài liệu `staff`. Minh chứng và SAR luôn là `staff`.
- Minh chứng và SAR còn kiểm thêm `CanReadProgramAsync`: giảng viên chỉ thấy hồ sơ của CTĐT mình được xem.

`CitableAsync` kiểm lại tất cả các điều trên ngay trước khi trả lời. Nguồn bị thu hồi trong lúc LLM đang chạy sẽ không được trích dẫn.

**Lưu trữ.**
- Bảng mới thuộc SV4: `accreditation.knowledge_jobs`, `accreditation.knowledge_chunks`. Cột giữ nguyên như hai bảng hiện tại, thêm
  `source_kind`, `section`, `requirement_codes`, `school_id`.
- Migration của SV4 chép dữ liệu đã index từ `knowledge.*` sang bảng mới nếu bảng cũ tồn tại, nên không phải embedding lại tài liệu đang có.

## 5. Chuyển đổi từng bước, không làm gãy chatbot

| Bước | Người làm | Nội dung | Trong lúc chuyển |
|---|---|---|---|
| 1 | SV4 | Bảng index mới và chép dữ liệu cũ. Chuyển `chunking.py` và `embeddings.py` sang `modules/sv4/accreditation/ai/` (giữ thuật toán). Worker index của SV4, chunking SAR theo cấu trúc, tự động index/thu hồi minh chứng và SAR. Cài đặt `IKnowledgeIndex`, `IKnowledgeIngestion`. Kèm test. | Pipeline cũ của SV5 vẫn chạy, chatbot không đổi |
| 2 | SV5 | Adapter cho `IKnowledgeSearchRepository` qua `IKnowledgeIndex`, và cho `KnowledgeEndpoints` qua `IKnowledgeIngestion`. Gọi `CitableAsync` thay `EnsureActive`. Hiện `Label.Display` cạnh trích dẫn. Dùng `KnowledgeSearchFilter` khi câu hỏi nêu tiêu chí hoặc đợt kiểm định. Tắt `IngestionWorker`, bỏ route `/internal/knowledge/process`. | Chatbot đọc index của SV4 |
| 3 | SV5 | Migration xóa `knowledge.ingestion_jobs` và `knowledge.chunks` | |
| 4 | Cả hai | E2E: tải minh chứng → hỏi chatbot → trích dẫn đúng mã và tiêu chí; vô hiệu hóa → hỏi lại → không còn trích dẫn. Giảng viên khác CTĐT và sinh viên không thấy. | |

Mốc đề xuất:
- Bước 1: 29–30/11.
- Bước 2: 01–02/12.
- Bước 3 và 4: 03/12, để còn dự phòng trước 05/12.

## 6. Kiểm thử SV4 cam kết

- **Unit:**
  - Chunking SAR không vượt ranh giới tiêu chí và giữ trang.
  - Nhãn của minh chứng chỉ có tiêu chí đã xác nhận.
  - Thu hồi khi vô hiệu hóa hoặc thay thế.
  - `CitableAsync` loại nguồn khác trường, sinh viên, giảng viên ngoài CTĐT.
- **Smoke** trên stack dùng một lần, với LLM giả:
  - Tải minh chứng thì tự `ready`.
  - Vô hiệu hóa thì `disabled` và chunk biến mất.
  - SAR cắt xong thì có chunk `Section = Tiêu chí x.y`.
- **Migration:** chạy trên bản sao DB thật; số chunk và mã băm của chunk trước và sau khi chép phải bằng nhau.

## 7. Cần Hoàng xác nhận

1. Đồng ý chuyển ingestion: route `/internal/knowledge/process`, `IngestionWorker`, hai bảng `knowledge.*`, `chunking.py`, `embeddings.py`.
2. Giữ chunk 1.200/150 cho tài liệu chung, hay muốn khác?
3. Tài liệu chung do admin tải lên có tự index luôn như minh chứng, hay giữ nút "Xử lý"?
4. Định dạng `Label.Display`, và có cần thêm trường nào cho trích dẫn không (ví dụ link mở minh chứng trong hồ sơ)?
5. Mốc thời gian ở mục 5.

Hoàng xác nhận xong thì SV4 bắt đầu bước 1. Mọi thay đổi so với contract này ghi bổ sung vào cuối tài liệu.

## 8. Ghi nhận triển khai

**28/11/2026: SV4 làm xong bước 1.** Đức Anh đồng ý hướng trên. Code SV5 không bị sửa, chatbot vẫn chạy bằng pipeline cũ cho tới bước 2.

| Hạng mục | Vị trí |
|---|---|
| Bảng `accreditation.knowledge_jobs`, `accreditation.knowledge_chunks`; migration `KnowledgeIndex` (chép dữ liệu cũ, SAR được xếp hàng lại) | `modules/sv4/accreditation/backend/infrastructure/Persistence/` |
| `IKnowledgeIndex`, `IKnowledgeIngestion` và các DTO | `backend/application/Interfaces/`, `backend/application/DTOs/Knowledge/` |
| Cài đặt hai interface (quyền, thu hồi, nhãn) | `backend/application/Services/KnowledgeIndexService.cs` |
| Xếp hàng, thu hồi, xử lý một tài liệu | `backend/application/Services/KnowledgeIndexer.cs` |
| Worker | `backend/infrastructure/Workers/KnowledgeIndexWorker.cs` |
| Chunking SAR theo phần đã xác nhận | `backend/domain/Rules/KnowledgeChunking.cs` |
| Chunking và embedding (chuyển từ SV5, giữ thuật toán và `PIPELINE_VERSION`) | `modules/sv4/accreditation/ai/indexing/` |
| Route `/internal/accreditation/index/document`, `/index/texts` | `ai/routes.py` |
| `IDocumentCatalog.SearchAsync(terms, KnowledgeSearchFilter?, ct)` | Có thân mặc định, nên fixture test của SV5 vẫn biên dịch |

**Khác với bản đề xuất:**
- **Trạng thái khi chưa có key.** Khi chưa có `LLM_API_KEY`, tài liệu nằm ở `queued` (không phải `uploaded`). Worker chờ và tự chạy khi có key.
- **Nhãn SAR.** `Label.Display` của SAR là `SAR · <tên SAR>`. Phần "Tiêu chí x.y" nằm ở `IndexedChunk.Section`. SV5 ghép hai phần khi hiển thị,
  ví dụ "SAR · SAR CTĐT 2026 · Tiêu chí 4.2 · Trang 37".

**Đã kiểm thử:**
- Python: 80 test, gồm thuật toán chunk trùng hoàn toàn với SV5.
- .NET: 82 test của module Accreditation (thêm chunking SAR, kiểm kết quả index, nhãn, tenancy); 16 test của SV5 vẫn đạt.
- Smoke trên stack dùng một lần với LLM giả:
  - Minh chứng tự `ready`; ảnh không được index.
  - SAR có chunk theo `Tiêu chí 1.1`, `1.2`, `4.2`, bảng nằm đúng chunk của tiêu chí.
  - Ghép lại mục lục thì thu hồi, cắt lại thì index lại.
  - Vô hiệu hóa minh chứng thì `disabled` và hết chunk.
  - Không có key thì nằm `queued`.
- Migration: chép dữ liệu kiểu cũ giả lập; mã băm chunk trước và sau bằng nhau.

**Việc còn lại của Hoàng: bước 2–3 ở mục 5.**
- Adapter `IKnowledgeSearchRepository` gọi qua `IKnowledgeIndex`: `JobsAsync` → `DocumentsAsync`, `ChunkBatchAsync` giữ nguyên.
- Adapter `IKnowledgeRepository` của trang KB gọi qua `IKnowledgeIngestion`.
- `CitableAsync` thay `EnsureActive`.
- Hiện `Label.Display` và `Section` trong trích dẫn.
- Tắt `IngestionWorker`, sau đó xóa hai bảng `knowledge.*`.

**05/12/2026: Đức Anh làm trước phần tìm kiếm của bước 2.**
- **Đã làm.** `IndexKnowledgeSearchRepository` (`modules/sv5/knowledge/backend/infrastructure/Repositories/`) cài `IKnowledgeSearchRepository` qua `IKnowledgeIndex`. `KnowledgeModule` đăng ký adapter này thay `EfKnowledgeSearchRepository`, nên chatbot giờ tìm trong index của SV4 (SAR HUCE: 192 chunk).
- **Kiểm thử.** Thêm 3 test (`IndexKnowledgeSearchRepositoryTests`); 38 test của SV5 đạt.
- **Chưa làm, vẫn là của Hoàng:**
  - `CitableAsync` thay `EnsureActive`.
  - Hiện `Label.Display` và `Section` trong trích dẫn.
  - Dùng `KnowledgeSearchFilter` khi câu hỏi nêu tiêu chí. Hiện catalog vẫn tìm theo tiêu đề, nên câu hỏi phải có từ khớp tên SAR.
  - Adapter `IKnowledgeRepository` cho trang KB, tắt `IngestionWorker`, xóa bảng `knowledge.*`.
- **Lưu ý.** Trong lúc trang KB chưa chuyển, tài liệu chung admin tải ở trang KB vẫn vào `knowledge.chunks` và chatbot không tìm thấy. Lúc chuyển, bảng này có 0 chunk.

**07/12/2026: Đức Anh thêm fallback SAR trong `KnowledgeChatService`.**
- **Vấn đề.** Thử thật thì câu hỏi về nội dung SAR không ra tài liệu nào. Planner sinh query theo chủ đề (ví dụ "tỷ lệ thôi học CTĐT so với toàn trường"), còn catalog đòi mọi từ đều có trong tiêu đề hoặc tên file. Tên SAR không chứa các từ đó, nên bước tìm theo ngữ nghĩa trên chunk SAR không bao giờ chạy.
- **Sửa.**
  - `AskPlannedAsync`: khi không query nào khớp tiêu đề, lấy các SAR đã index mà người hỏi được xem. Lệnh dùng là `catalog.SearchAsync([], new KnowledgeSearchFilter(SourceKinds: ["sar"]))`.
  - Các kiểm tra phía sau giữ nguyên: lọc `Readable`, lọc `ready`, giới hạn 20 tài liệu và 4.000 chunk, embedding, `EnsureActive`, trích dẫn khớp nguyên văn.
  - Phần lọc `Readable` và `ready` được tách thành helper `ReadyAsync`; `SearchAsync` công khai không đổi.
- **Test.** Thêm `TitleMissFallsBackToIndexedSarsTheCallerMayRead`. Fixture cài thêm overload `SearchAsync` có filter.
- **Còn để Hoàng cân nhắc:**
  - prompt planner (thêm query chỉ gồm tên ngành);
  - lọc minh chứng theo `RequirementCodes` khi câu hỏi nêu tiêu chí;
  - phần kiểm tra trích dẫn đòi khớp nguyên văn có thể từ chối câu trả lời trích ô bảng nếu LLM chép lệch khoảng trắng.

**07/12/2026 (tiếp): Đức Anh sửa bước trả lời trong `modules/sv5/knowledge/ai/retrieval.py` (`answer()`).**
- **Vấn đề.** Sau khi có fallback SAR, chatbot hay báo "Chưa lưu hoặc tra cứu được dữ liệu hội thoại. Bạn thử lại nhé.". Nguyên nhân: `/internal/knowledge/answer` trả 422, callback `/retrieve` hỏng theo, agent đổi thành câu báo lỗi đó. Chạy lại 4 câu hỏi về SAR HUCE với 24 đoạn ứng viên thì thấy 5 kiểu lỗi của LLM:
  1. reranker chỉ chấm vài ứng viên thay vì đủ 24;
  2. chép sai mã chunk dài (`<32 hex>:<hex>:92`);
  3. trích dẫn có hai ký tự `\n` thay cho xuống dòng, hoặc đổi dấu đầu dòng "●" thành ký tự điều khiển;
  4. bỏ mã minh chứng nội tuyến của SAR (`[16,21,13,33]`, `[C8.1_1]`, `[thiếu MC]`) hoặc rút gọn câu bằng "…";
  5. reranker tóm tắt đoạn thay vì chép.
- **Sửa** (ngày 07/12 chỉ có thay đổi này trong Python):
  - **Mã ngắn.** LLM nhận `c1…c24` thay cho mã chunk, và mã được đổi lại trước khi trả về. Câu trả lời trả cho .NET vẫn dùng mã thật nên contract không đổi. Mã lạ hoặc trùng vẫn bị từ chối.
  - **Reranker.** Ứng viên reranker bỏ qua được tính 0 điểm. Điểm ≥ 2 được giữ khi câu trích "có gốc" trong đoạn (`grounded`): nguyên văn, hoặc ≥ 80% số từ xuất hiện đúng thứ tự trong đoạn và mọi con số đều có trong đoạn. Câu trích có gốc chỉ quyết định ứng viên nào vào bước trả lời và không bao giờ được công bố.
  - **Trích dẫn công bố** (`verbatim`/`spans`). Các từ phải khớp đúng thứ tự. Khoảng trắng, dấu câu, dấu đầu dòng và mã minh chứng `[...]` (tối đa 40 ký tự) nằm giữa các từ có thể khác. Câu trích công bố luôn là đoạn cắt nguyên văn từ chunk, kể cả mã minh chứng, nên phép kiểm tra `Contains` Ordinal của .NET vẫn đạt. Câu trích bị rút gọn bằng "…" được tách thành nhiều trích dẫn cùng mã; mỗi mảnh phải có trong nguồn.
  - **Từng phần.** Phần nào có trích dẫn không kiểm chứng được thì bị bỏ. Các phần khác vẫn được công bố. Chỉ khi không còn phần nào thì mới báo lỗi như cũ. Khi LLM trả `parts=[]` thì vẫn là "chưa tìm thấy".
  - **Prompt.** Thêm: chép câu trích nguyên văn, không rút gọn bằng "...", không viết mã vào câu trả lời. Mã kiểu "(c22, Tr.93)" lọt vào văn bản cũng bị xóa.
- **Test.** `apps/ai-service/tests/test_retrieval.py` sửa các fake sang `c1/c2` và thêm 8 test. 101 test Python đạt.
- **Thử thật** (gpt-4.1-mini, 192 chunk SAR HUCE). Trước khi sửa, 2/4 câu hỏi lỗi. Với bản cuối, 9/10 lần chạy trả lời có trích dẫn (thôi học 3/3, hạn chế đánh giá 4/5, số giảng viên 1/1, định mức giờ giảng 1/1). Lần còn lại lỗi "Phản hồi rerank/chat không hợp lệ" ở lần gọi model thứ hai, nhiều khả năng do hết thời gian chờ 60 giây; chạy lại thì được.
