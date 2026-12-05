import { useCallback, useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { Alert, EmptyState, errorInfo, LoadingState } from "../../../../../apps/web/src/curriculum/ui";
import { dossierApi } from "../api";
import type { Evidence, SarClaim } from "../types";
import { useDossier } from "./dossier-ui";
import { UploadEvidenceDialog } from "./EvidenceDialogs";

const MAX_PAGES = 40;

type Row = { evidence: Evidence; requirements: { id: number; code: string }[] };

// The to-do list of a dossier: evidence codes the SAR cites while the store holds no file for them (temporary excerpts),
// grouped by AUN-QA criterion. Uploading a file under such a code replaces the excerpt and moves its claim links over.
export function MissingEvidenceView() {
  const { id, report, canWrite, reload } = useDossier();
  const [excerpts, setExcerpts] = useState<Evidence[] | null>(null);
  const [claims, setClaims] = useState<SarClaim[]>([]);
  const [error, setError] = useState("");
  const [q, setQ] = useState("");
  const [upload, setUpload] = useState<Row | null>(null);

  const load = useCallback(async () => {
    setError("");
    try {
      const found: Evidence[] = [];
      for (let page = 1; page <= MAX_PAGES; page += 1) {
        const result = await dossierApi.evidences(id, { kind: "sar_excerpt", page });
        found.push(...result.items);
        if (page >= result.totalPages) break;
      }
      setClaims(report.sar ? await dossierApi.sarClaims(id, report.sar.id) : []);
      setExcerpts(found);
    } catch (caught) { setError(errorInfo(caught).message); }
  }, [id, report.sar]);

  useEffect(() => { void load(); }, [load]);

  const groups = useMemo(() => {
    const requirements = new Map(report.criteria.flatMap((c) => c.requirements.map((r, i) => [r.code, { id: r.id, code: r.code, criterion: c.code, order: i }] as const)));
    const claimCodes = new Map(claims.map((c) => [c.id, c.requirementCodes]));
    const term = q.trim().toLocaleLowerCase("vi");
    const rows = (excerpts ?? [])
      .filter((e) => !term || `${e.code ?? ""} ${e.excerptText ?? ""}`.toLocaleLowerCase("vi").includes(term))
      .map((e): Row => {
        const codes = new Set([...e.requirements.map((l) => l.requirementCode), ...e.claims.flatMap((l) => claimCodes.get(l.claimId) ?? [])]);
        return { evidence: e, requirements: [...codes].map((c) => requirements.get(c)).filter((r): r is NonNullable<typeof r> => !!r)
          .sort((a, b) => a.criterion.localeCompare(b.criterion, "vi", { numeric: true }) || a.order - b.order).map((r) => ({ id: r.id, code: r.code })) };
      });
    const criterionOf = (row: Row) => row.requirements[0] ? requirements.get(row.requirements[0].code)!.criterion : null;
    const byCode = (a: Row, b: Row) => (a.evidence.code ?? "").localeCompare(b.evidence.code ?? "", "vi", { numeric: true });
    const grouped = report.criteria.map((c) => ({ key: c.code, title: `Tiêu chuẩn ${c.code}. ${c.title}`, rows: rows.filter((r) => criterionOf(r) === c.code).sort(byCode) }));
    const loose = rows.filter((r) => criterionOf(r) === null).sort(byCode);
    return [...grouped, { key: "none", title: "Chưa xác định tiêu chí", rows: loose }].filter((g) => g.rows.length > 0);
  }, [excerpts, claims, q, report.criteria]);

  const total = excerpts?.length ?? 0;

  return <>
    <p className="dossier-note">
      Các mã minh chứng mà SAR có dẫn nhưng kho chưa có file. Tải file lên với đúng mã đó: trích dẫn tạm được thay,
      các claim dẫn mã này tự nối với file mới và tiêu chí được tính lại.
    </p>
    {error && <Alert message={error} onRetry={() => void load()} />}
    {excerpts === null ? !error && <LoadingState /> : total === 0
      ? <EmptyState>Không còn mã nào thiếu file. {report.sar ? "" : "Trích dẫn tạm xuất hiện sau khi AI phân tích SAR."}</EmptyState>
      : <>
        <div className="dossier-filters">
          <label>Tìm mã hoặc nội dung<input value={q} onChange={(e) => setQ(e.target.value)} maxLength={100} placeholder="Ví dụ: C7.1 hoặc thư viện" /></label>
          <span className="muted-text">{groups.reduce((n, g) => n + g.rows.length, 0)} / {total} mã</span>
        </div>
        {groups.length === 0 ? <EmptyState>Không có mã phù hợp.</EmptyState> : groups.map((g) => <section key={g.key} className="dossier-criterion">
          <h2>{g.title} <span className="dossier-count">{g.rows.length}</span></h2>
          <div className="data-table-wrap"><table className="data-table dossier-missing-table">
            <thead><tr><th>Mã</th><th>SAR viết</th><th>Tiêu chí</th>{canWrite && <th className="align-right"><span className="sr-only">Thao tác</span></th>}</tr></thead>
            <tbody>{g.rows.map((row) => <tr key={row.evidence.id}>
              <td className="dossier-missing-table__code">{row.evidence.code ?? "—"}</td>
              <td className="dossier-missing-table__text">{row.evidence.excerptText
                ? `“${row.evidence.excerptText.length > 220 ? `${row.evidence.excerptText.slice(0, 219)}…` : row.evidence.excerptText}”` : "—"}
                {row.evidence.locator && <small className="muted-text"> · {row.evidence.locator}</small>}</td>
              <td>{row.requirements.length === 0 ? "—" : row.requirements.map((r, i) => <span key={r.id}>{i > 0 && ", "}
                <Link className="dossier-code" to={`/accreditation/rounds/${id}/requirements/${r.id}`}>{r.code}</Link></span>)}</td>
              {canWrite && <td className="align-right"><button className="button button--small button--secondary" onClick={() => setUpload(row)}>Tải file cho mã này</button></td>}
            </tr>)}</tbody>
          </table></div>
        </section>)}
      </>}
    {upload && <UploadEvidenceDialog initialCode={upload.evidence.code ?? ""} requirementIds={upload.requirements.map((r) => r.id)}
      onClose={() => setUpload(null)} onSaved={() => { setUpload(null); void Promise.all([load(), reload()]); }} />}
  </>;
}
