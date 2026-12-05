import { useCallback, useEffect, useMemo, useState } from "react";
import { Alert, errorInfo, LoadingState } from "../../../../../apps/web/src/curriculum/ui";
import { dossierApi } from "../api";
import type { OutlineKind, SarDocument, SarOutlineNode } from "../types";
import { Chip, useDossier } from "./dossier-ui";

const HIGH = 0.8;
const sourceLabels = {
  bookmark: "Mục lục lấy từ bookmark của PDF (do Word tạo từ các tiêu đề).",
  heading: "Mục lục lấy từ các tiêu đề (Heading) trong file.",
  detected: "File không có mục lục điện tử: mục lục được đoán theo số mục, hãy kiểm tra kỹ từng dòng.",
} as const;
const kindLabels: Record<OutlineKind, string> = {
  requirement: "Tiêu chí", criterion: "Phần mở đầu tiêu chuẩn", merge: "Gộp vào mục phía trên", none: "Không thuộc tiêu chí",
};

const valueOf = (kind: OutlineKind | null, criterionId: number | null, requirementId: number | null) =>
  kind === "requirement" ? `requirement:${requirementId}` : kind === "criterion" ? `criterion:${criterionId}` : kind ?? "";

function placeOf(value: string): { kind: OutlineKind; criterionId?: number; requirementId?: number } {
  const [kind, id] = value.split(":");
  if (kind === "requirement") return { kind, requirementId: Number(id) };
  if (kind === "criterion") return { kind, criterionId: Number(id) };
  return { kind: kind as OutlineKind };
}

const suggestionText = (n: SarOutlineNode) =>
  n.suggestedKind === "requirement" ? `Tiêu chí ${n.suggestedCode}` : n.suggestedKind === "criterion" ? `Tiêu chuẩn ${n.suggestedCode} (mở đầu)` : kindLabels[n.suggestedKind];

// Step 3: a person confirms where every outline node of the SAR belongs before the content is cut.
export function OutlineMapping({ sar, onChanged }: { sar: SarDocument; onChanged: () => Promise<void> }) {
  const { id, report, canWrite } = useDossier();
  const [nodes, setNodes] = useState<SarOutlineNode[] | null>(null);
  const [onlyToReview, setOnlyToReview] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    try { setNodes(await dossierApi.outline(id, sar.id)); setError(""); }
    catch (caught) { setError(errorInfo(caught).message); }
  }, [id, sar.id]);
  useEffect(() => { void load(); }, [load]);

  const requirements = useMemo(() => report.criteria.flatMap((c) => c.requirements.map((r) => ({ ...r, criterion: c }))), [report]);
  const mapped = new Set((nodes ?? []).filter((n) => (n.kind ?? n.suggestedKind) === "requirement").map((n) => n.requirementId ?? n.suggestedRequirementId));
  const missing = requirements.filter((r) => !mapped.has(r.id));
  const open = (nodes ?? []).filter((n) => !n.kind).length;
  const shown = (nodes ?? []).filter((n) => !onlyToReview || !n.kind || n.confidence < HIGH);

  async function act(action: () => Promise<unknown>, after?: () => Promise<void>) {
    setBusy(true); setError("");
    try { await action(); await (after ?? load)(); }
    catch (caught) { setError(errorInfo(caught).message); }
    finally { setBusy(false); }
  }

  async function map(node: SarOutlineNode, value: string) {
    if (!value) return;
    setBusy(true); setError("");
    try {
      const saved = await dossierApi.mapNode(id, sar.id, node.id, placeOf(value));
      setNodes((items) => items?.map((n) => n.id === saved.id ? saved : n) ?? null);
    } catch (caught) { setError(errorInfo(caught).message); }
    finally { setBusy(false); }
  }

  if (nodes === null) return error ? <Alert message={error} onRetry={() => void load()} /> : <LoadingState />;
  return <section className="dossier-criterion" aria-labelledby="outline-heading">
    <h2 id="outline-heading">Ghép mục lục SAR với AUN-QA</h2>
    <p className={sar.outlineSource === "detected" ? "dossier-note" : "muted-text"}>{sar.outlineSource ? sourceLabels[sar.outlineSource] : null}
      {" "}Nội dung chỉ được cắt sau khi mọi mục đã được xác nhận.</p>
    {error && <Alert message={error} />}
    <div className="dossier-actions">
      {canWrite && <>
        <button className="button button--secondary" disabled={busy || open === 0} onClick={() => void act(() => dossierApi.acceptSuggestions(id, sar.id, HIGH))}>
          Chấp nhận các gợi ý tin cậy cao</button>
        <button className="button button--ghost" disabled={busy || open === 0} onClick={() => void act(() => dossierApi.acceptSuggestions(id, sar.id, 0))}>
          Chấp nhận mọi gợi ý còn lại</button>
        <button className="button button--primary" disabled={busy || open > 0} title={open > 0 ? `Còn ${open} mục chưa xác nhận` : undefined}
          onClick={() => void act(() => dossierApi.confirmOutline(id, sar.id), onChanged)}>Xác nhận và cắt nội dung</button>
      </>}
      <label className="dossier-check"><input type="checkbox" checked={onlyToReview} onChange={(e) => setOnlyToReview(e.target.checked)} />
        Chỉ hiện mục cần xem ({(nodes ?? []).filter((n) => !n.kind || n.confidence < HIGH).length})</label>
    </div>
    <p className="muted-text">{nodes.length - open}/{nodes.length} mục đã xác nhận.
      {missing.length > 0 ? ` Chưa có mục nào ghép với ${missing.length} tiêu chí: ${missing.map((r) => r.code).join(", ")}.` : ` Cả ${requirements.length} tiêu chí đều có mục được ghép.`}</p>
    <div className="data-table-wrap"><table className="data-table dossier-table dossier-outline">
      <thead><tr><th>Mục trong SAR</th><th>Gợi ý</th><th>Ghép với</th></tr></thead>
      <tbody>{shown.map((n) => {
        const value = valueOf(n.kind, n.criterionId, n.requirementId);
        return <tr key={n.id} className={n.kind ? undefined : "dossier-outline__open"}>
          <td><div style={{ paddingLeft: `${(Math.min(n.level, 4) - 1) * 16}px` }}>
            <span className="dossier-statement">{n.title}</span><br /><small className="muted-text">{n.locator}</small></div></td>
          <td><span>{suggestionText(n)}</span>{" "}
            <Chip kind="conf" value={n.confidence >= HIGH ? "high" : "low"} label={`${Math.round(n.confidence * 100)}%`} title={n.suggestionReason ?? undefined} /></td>
          <td>{canWrite
            ? <select aria-label={`Ghép mục ${n.title}`} value={value} disabled={busy} onChange={(e) => void map(n, e.target.value)}>
              {!n.kind && <option value="">— Chưa xác nhận —</option>}
              <option value="none">{kindLabels.none}</option>
              <option value="merge">{kindLabels.merge}</option>
              {report.criteria.map((c) => <optgroup key={c.id} label={`Tiêu chuẩn ${c.code}. ${c.title}`}>
                <option value={`criterion:${c.id}`}>Tiêu chuẩn {c.code} – phần mở đầu</option>
                {c.requirements.map((r) => <option key={r.id} value={`requirement:${r.id}`}>{r.code} · {r.statement.slice(0, 70)}</option>)}
              </optgroup>)}
            </select>
            : <span>{n.kind ? (n.code ? `${kindLabels[n.kind]} ${n.code}` : kindLabels[n.kind]) : "Chưa xác nhận"}</span>}</td>
        </tr>;
      })}</tbody>
    </table></div>
  </section>;
}
