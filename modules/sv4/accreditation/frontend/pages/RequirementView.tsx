import { useCallback, useEffect, useMemo, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { Alert, EmptyState, errorInfo, LoadingState } from "../../../../../apps/web/src/curriculum/ui";
import { dossierApi } from "../api";
import type { ClaimStatus, EvidenceKind, Evidence, GapCriterion, SarClaim, SarClaimEvidence, SuggestionResult } from "../types";
import { Chip, claimLabels, evidenceStatusLabels, GapChip, gapHints, kindLabels, lmsLabels, requirementsOf, roundPath, useDossier } from "./dossier-ui";
import { isImageEvidence, UploadEvidenceDialog } from "./EvidenceDialogs";
import { RequirementSarPart } from "./SarReader";

type Show = ClaimStatus | "all";
// The upload dialog, empty or for a code the SAR cites.
type Dialog = { upload: string } | null;

const showLabels: Record<Show, string> = { proposed: "Chờ duyệt", accepted: "Đã chấp nhận", rejected: "Đã bác bỏ", all: "Tất cả" };
const isLive = (status: string) => status === "active" || status === "temporary";

function words(value: string) {
  return value.toLocaleLowerCase("vi").split(/[^\p{L}\p{N}]+/u).filter(Boolean);
}

// Most claims restate their quote almost word for word; the quote is shown only when the claim says it otherwise.
function quoteAddsSomething(claim: SarClaim) {
  const quote = new Set(words(claim.quote));
  const text = words(claim.text);
  return text.length === 0 || text.filter((w) => quote.has(w)).length / text.length < 0.85;
}

function shorten(value: string, max = 48) {
  return value.length > max ? `${value.slice(0, max - 1)}…` : value;
}

// One AUN-QA requirement of the dossier: SAR claims (layer 2) on the left, its evidence (layer 3) on the right.
export function RequirementView() {
  const { id, report, canWrite, reload } = useDossier();
  const requirementId = Number(useParams().requirementId);
  const criterion = report.criteria.find((c) => c.requirements.some((r) => r.id === requirementId));
  const requirement = criterion?.requirements.find((r) => r.id === requirementId);
  const [claims, setClaims] = useState<SarClaim[] | null>(null);
  const [evidence, setEvidence] = useState<Evidence[] | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [dialog, setDialog] = useState<Dialog>(null);
  const [advice, setAdvice] = useState<SuggestionResult | null>(null);
  const [adviceError, setAdviceError] = useState("");
  const [asking, setAsking] = useState(false);
  const [linked, setLinked] = useState<Set<number>>(new Set());

  const load = useCallback(async () => {
    setError("");
    try {
      const [direct, found] = await Promise.all([
        dossierApi.evidences(id, { requirementId, status: "all" }),
        report.sar ? dossierApi.sarClaims(id, report.sar.id, requirementId) : Promise.resolve([] as SarClaim[]),
      ]);
      setEvidence(direct.items);
      setClaims(found);
    } catch (caught) { setError(errorInfo(caught).message); }
  }, [id, requirementId, report.sar]);

  useEffect(() => { void load(); }, [load]);
  const analyzed = useCallback(() => { void Promise.all([load(), reload()]); }, [load, reload]);

  async function act(action: () => Promise<unknown>) {
    setBusy(true); setError("");
    try { await action(); }
    catch (caught) { setError(errorInfo(caught).message); }
    finally { await Promise.all([load(), reload()]); setBusy(false); }
  }

  async function ask() {
    setAsking(true); setAdviceError("");
    try { setAdvice(await dossierApi.suggestions(id, requirementId)); setLinked(new Set()); }
    catch (caught) { setAdviceError(errorInfo(caught).message); }
    finally { setAsking(false); }
  }

  // A piece of evidence opens on its own page (file, frozen data or download); Back returns here.
  const navigate = useNavigate();
  const open = useCallback((evidenceId: number) => navigate(`${roundPath(id)}/evidence/${evidenceId}`), [id, navigate]);
  const all = useMemo(() => requirementsOf(report), [report]);

  if (!criterion || !requirement) return <Alert message="Tiêu chí không thuộc bộ AUN-QA của đợt kiểm định này." />;
  const sarId = report.sar?.id;
  const review = (ids: number[], status: ClaimStatus) => act(async () => {
    for (const claimId of ids) await dossierApi.reviewClaim(id, sarId!, claimId, status);
  });
  const at = all.findIndex((r) => r.id === requirement.id);
  const previous = at > 0 ? all[at - 1] : null;
  const next = at >= 0 && at < all.length - 1 ? all[at + 1] : null;

  return <>
    <div className="dossier-crumbs-row">
      <div className="breadcrumbs"><Link to={`${roundPath(id)}/overview`}>Tổng quan tiêu chí</Link><span>/</span><span>Tiêu chí {requirement.code}</span></div>
      <nav className="dossier-actions dossier-actions--tight" aria-label="Tiêu chí trước và sau">
        {previous && <Link className="button button--small button--ghost" to={`${roundPath(id)}/requirements/${previous.id}`}>← {previous.code}</Link>}
        {next && <Link className="button button--small button--ghost" to={`${roundPath(id)}/requirements/${next.id}`}>{next.code} →</Link>}
      </nav>
    </div>
    <section className="dossier-criterion dossier-requirement-head">
      <p className="dossier-reading__eyebrow">Tiêu chuẩn {criterion.code}. {criterion.title}</p>
      <h2>Tiêu chí {requirement.code} <GapChip status={requirement.status} /></h2>
      <p className="dossier-requirement-head__statement">{requirement.statement}</p>
      <p className="muted-text">{gapHints[requirement.status]}</p>
    </section>
    {error && <Alert message={error} onRetry={() => void load()} />}
    {canWrite && <div className="dossier-actions">
      <button className="button button--primary" onClick={() => setDialog({ upload: "" })} disabled={busy}>Tải minh chứng cho tiêu chí này</button>
      <button className="button button--secondary" onClick={() => void ask()} disabled={asking}>{asking ? "AI đang phân tích…" : "Gợi ý minh chứng (AI)"}</button>
    </div>}

    {(advice || adviceError) && <section className="dossier-criterion" aria-live="polite">
      <h2>Gợi ý của trợ lý minh chứng</h2>
      {adviceError && <Alert message={adviceError} />}
      {advice && <>
        <h3>Có sẵn trong kho, chưa gắn với tiêu chí này</h3>
        {!advice.matches?.length ? <p className="muted-text">AI không thấy minh chứng nào trong kho phù hợp mà chưa gắn.</p>
          : <ul className="dossier-matches">{advice.matches.map((m) => <li key={m.evidenceId}>
            <strong>{m.title}</strong><span>– {m.reason}</span>
            {linked.has(m.evidenceId) ? <span className="dossier-tag">✓ Đã gắn</span>
              : canWrite && <button type="button" className="button button--small button--secondary" disabled={busy}
                onClick={() => void act(async () => {
                  await dossierApi.linkRequirement(id, m.evidenceId, requirementId);
                  setLinked((s) => new Set(s).add(m.evidenceId));
                })}>Gắn vào {requirement.code}</button>}
          </li>)}</ul>}
        <h3>Cần bổ sung</h3>
        {advice.suggestions.length === 0 ? <p className="muted-text">AI không có đề xuất mới.</p> : <ul className="dossier-suggestions">
          {advice.suggestions.map((s) => <li key={s.title}><strong>{s.title}</strong> – {s.reason}
            {s.expectation && <span className="dossier-tag"> Guide: {s.expectation}</span>}</li>)}
        </ul>}
        <p className="muted-text">Gợi ý do {advice.model} sinh ({advice.promptVersion}); chỉ để tham khảo. Bấm “Gắn” là người duyệt xác nhận liên kết.</p>
      </>}
    </section>}

    <RequirementSarPart requirementId={requirement.id} requirementCode={requirement.code} onAnalyzed={analyzed} />

    <div className="dossier-split">
      <ClaimList claims={claims} requirementCode={requirement.code} hasSar={!!report.sar} roundId={id} canWrite={canWrite} busy={busy}
        onReview={review} onConfirm={(evidenceId, claimId) => void act(() => dossierApi.confirmClaim(id, evidenceId, claimId))} />
      <EvidencePanel criterion={criterion} requirementId={requirementId} requirementCode={requirement.code} claims={claims} evidence={evidence}
        canWrite={canWrite} busy={busy} onOpen={open} onUpload={(code) => setDialog({ upload: code })}
        onConfirm={(e) => void act(() => dossierApi.confirmRequirement(id, e.id, requirementId))}
        onUnlink={(e) => void act(() => dossierApi.unlinkRequirement(id, e.id, requirementId))} />
    </div>

    {dialog && <UploadEvidenceDialog requirementIds={[requirementId]} initialCode={dialog.upload} onClose={() => setDialog(null)}
      onSaved={() => { setDialog(null); void Promise.all([load(), reload()]); }} />}
  </>;
}

function ClaimList({ claims, requirementCode, hasSar, roundId, canWrite, busy, onReview, onConfirm }: {
  claims: SarClaim[] | null; requirementCode: string; hasSar: boolean; roundId: number; canWrite: boolean; busy: boolean;
  onReview: (ids: number[], status: ClaimStatus) => Promise<void>; onConfirm: (evidenceId: number, claimId: number) => void;
}) {
  // A reader (no review rights) sees what the SAR states, without the review queue: rejected claims are left out.
  const reader = !canWrite;
  const [show, setShow] = useState<Show>(reader ? "all" : "proposed");
  const [selected, setSelected] = useState<Set<number>>(new Set());
  const counts = useMemo(() => {
    const c = { proposed: 0, accepted: 0, rejected: 0, all: claims?.length ?? 0 };
    for (const claim of claims ?? []) c[claim.status] += 1;
    return c;
  }, [claims]);
  // Nothing left to review: show everything, e.g. right after the last pending claim was decided.
  useEffect(() => { if (claims && counts.proposed === 0) setShow((s) => s === "proposed" ? "all" : s); }, [claims, counts.proposed]);

  const visible = (claims ?? []).filter((c) => reader ? c.status !== "rejected" : show === "all" || c.status === show);
  const chosen = visible.filter((c) => selected.has(c.id)).map((c) => c.id);
  const allChosen = visible.length > 0 && chosen.length === visible.length;
  const toggle = (claimId: number) => setSelected((s) => { const n = new Set(s); if (!n.delete(claimId)) n.add(claimId); return n; });
  const decide = async (ids: number[], status: ClaimStatus) => { await onReview(ids, status); setSelected(new Set()); };

  return <section className="dossier-panel" aria-label={reader ? "Nhận định trong SAR" : "Claim trong SAR"}>
    <div className="dossier-panel__head">
      <h2 title="Claim: khẳng định SAR đưa ra cho tiêu chí, kèm câu trích nguyên văn">
        {reader ? "Nhận định trong SAR" : "Claim trong SAR"} <span className="dossier-count">{reader ? visible.length : counts.all}</span></h2>
      {!reader && counts.all > 0 && <div className="dossier-segments" role="group" aria-label="Lọc claim theo trạng thái">
        {(["proposed", "accepted", "rejected", "all"] as Show[]).map((s) => <button key={s} type="button" aria-pressed={show === s}
          onClick={() => { setShow(s); setSelected(new Set()); }}>{showLabels[s]} <span className="dossier-count">{counts[s]}</span></button>)}
      </div>}
    </div>
    {canWrite && visible.length > 0 && <div className="dossier-bulk">
      <label className="dossier-check"><input type="checkbox" checked={allChosen} disabled={busy}
        onChange={() => setSelected(allChosen ? new Set() : new Set(visible.map((c) => c.id)))} />
        {chosen.length > 0 ? `Đã chọn ${chosen.length}` : "Chọn tất cả"}</label>
      <div className="dossier-bulk__actions">
        <button className="button button--small button--secondary" disabled={busy || chosen.length === 0} onClick={() => void decide(chosen, "accepted")}>✓ Chấp nhận</button>
        <button className="button button--small" disabled={busy || chosen.length === 0} onClick={() => void decide(chosen, "rejected")}>✗ Bác bỏ</button>
      </div>
    </div>}
    {!hasSar ? <EmptyState>Chưa có SAR được cắt theo mục lục.{!reader && <> <Link to={`/accreditation/rounds/${roundId}/sar`}>Tải SAR lên</Link>.</>}</EmptyState>
      : claims === null ? <LoadingState />
      : claims.length === 0 ? <EmptyState>{reader ? "Chưa có nhận định nào được tách cho tiêu chí này." : "Chưa có claim cho tiêu chí này. Bấm “Phân tích tiêu chí này (AI)” ở phần trên."}</EmptyState>
      : visible.length === 0 ? <p className="dossier-panel__empty">{reader ? "Không có nhận định nào." : `Không có claim “${showLabels[show].toLowerCase()}”.`}</p>
      : <ol className="dossier-claims">{visible.map((claim) => <li key={claim.id} className={`dossier-claim-row dossier-claim-row--${claim.status}`}>
        {canWrite ? <input type="checkbox" checked={selected.has(claim.id)} disabled={busy} onChange={() => toggle(claim.id)}
          aria-label={`Chọn claim ${claim.ordinal}`} /> : <span />}
        <div className="dossier-claim-row__body">
          <p className="dossier-claim-row__text">{claim.text}</p>
          <ClaimMeta claim={claim} requirementCode={requirementCode} canWrite={canWrite} busy={busy} onConfirm={onConfirm} />
          {quoteAddsSomething(claim) && <details className="dossier-claim-row__quote"><summary>Câu gốc trong SAR</summary><blockquote>{claim.quote}</blockquote></details>}
        </div>
        <div className="dossier-claim-row__side">
          {claim.status !== "proposed" ? <Chip kind="claim" value={claim.status} label={claimLabels[claim.status]} />
            : reader && <span className="dossier-tag" title="AI tách ra, người duyệt chưa xem">chưa duyệt</span>}
          {canWrite && (claim.status === "proposed" ? <>
            <button type="button" className="dossier-icon-button dossier-icon-button--accept" disabled={busy} title="Chấp nhận" aria-label={`Chấp nhận claim ${claim.ordinal}`}
              onClick={() => void decide([claim.id], "accepted")}>✓</button>
            <button type="button" className="dossier-icon-button dossier-icon-button--reject" disabled={busy} title="Bác bỏ" aria-label={`Bác bỏ claim ${claim.ordinal}`}
              onClick={() => void decide([claim.id], "rejected")}>✗</button>
          </> : <button type="button" className="dossier-icon-button" disabled={busy} title="Hoàn tác về Chờ duyệt" aria-label={`Hoàn tác claim ${claim.ordinal}`}
            onClick={() => void decide([claim.id], "proposed")}>↺</button>)}
        </div>
      </li>)}</ol>}
  </section>;
}

// What a claim rests on, as small chips: codes the SAR cites without a file, real evidence, data it mentions, other requirements.
function ClaimMeta({ claim, requirementCode, canWrite, busy, onConfirm }: {
  claim: SarClaim; requirementCode: string; canWrite: boolean; busy: boolean; onConfirm: (evidenceId: number, claimId: number) => void;
}) {
  const live = claim.evidence.filter((e) => isLive(e.status));
  const missing = live.filter((e) => e.kind === "sar_excerpt");
  const real = live.filter((e) => e.kind !== "sar_excerpt");
  const topics = real.some((e) => e.kind === "lms_data") ? [] : claim.lmsTopics;
  const others = claim.requirementCodes.filter((c) => c !== requirementCode);
  if (missing.length + real.length + topics.length + others.length === 0) return null;
  return <div className="dossier-claim-row__meta">
    {missing.map((e) => <span key={e.evidenceId} className="dossier-ev-chip dossier-ev-chip--missing" title={`SAR dẫn ${e.code ?? ""} nhưng kho chưa có file`}>
      ⚠ {e.code ?? shorten(e.title)} · chưa có file</span>)}
    {real.map((e) => e.confirmed
      ? <span key={e.evidenceId} className="dossier-ev-chip dossier-ev-chip--ok" title={e.title}>✓ {shorten(e.code ?? e.title)}</span>
      : <span key={e.evidenceId} className="dossier-ev-chip dossier-ev-chip--pending" title={`${e.title} – liên kết chưa được xác nhận`}>
        {shorten(e.code ?? e.title)} · chưa xác nhận
        {canWrite && e.status === "active" && <button type="button" className="link-button" disabled={busy} onClick={() => onConfirm(e.evidenceId, claim.id)}>Xác nhận</button>}
      </span>)}
    {topics.map((t) => <span key={t} className="dossier-ev-chip dossier-ev-chip--other" title="Claim nói tới dữ liệu này nhưng chưa có minh chứng sinh từ dữ liệu học vụ">
      ○ {lmsLabels[t]} · chưa sinh</span>)}
    {others.map((c) => <span key={c} className="dossier-tag">Cũng cho {c}</span>)}
  </div>;
}

type Held = { evidenceId: number; title: string; code: string | null; kind: EvidenceKind; confirmed: boolean; direct: Evidence | null; claims: number };
type Missing = { evidenceId: number; code: string; claims: number };

function EvidencePanel({ criterion, requirementId, requirementCode, claims, evidence, canWrite, busy, onOpen, onUpload, onConfirm, onUnlink }: {
  criterion: GapCriterion; requirementId: number; requirementCode: string; claims: SarClaim[] | null; evidence: Evidence[] | null;
  canWrite: boolean; busy: boolean; onOpen: (evidenceId: number) => void; onUpload: (code: string) => void;
  onConfirm: (e: Evidence) => void; onUnlink: (e: Evidence) => void;
}) {
  const { held, missing, history } = useMemo(() => {
    const held = new Map<number, Held>();
    const missing = new Map<number, Missing>();
    for (const e of evidence ?? []) {
      if (!isLive(e.status)) continue;
      if (e.kind === "sar_excerpt") { missing.set(e.id, { evidenceId: e.id, code: e.code ?? e.title, claims: 0 }); continue; }
      const link = e.requirements.find((l) => l.requirementId === requirementId);
      held.set(e.id, { evidenceId: e.id, title: e.title, code: e.code, kind: e.kind, confirmed: !!link?.confirmed, direct: e, claims: 0 });
    }
    // Evidence reaching the requirement through a claim; rejected claims do not count, as in the gap report.
    for (const claim of claims ?? []) {
      if (claim.status === "rejected") continue;
      for (const e of claim.evidence.filter((x: SarClaimEvidence) => isLive(x.status))) {
        if (e.kind === "sar_excerpt") {
          const m = missing.get(e.evidenceId) ?? { evidenceId: e.evidenceId, code: e.code ?? e.title, claims: 0 };
          missing.set(e.evidenceId, { ...m, claims: m.claims + 1 });
        } else {
          const h = held.get(e.evidenceId) ?? { evidenceId: e.evidenceId, title: e.title, code: e.code, kind: e.kind, confirmed: false, direct: null, claims: 0 };
          held.set(e.evidenceId, { ...h, confirmed: h.confirmed || e.confirmed, claims: h.claims + 1 });
        }
      }
    }
    // Codes in natural order (C1.2 before C1.10); evidence without a code last.
    const byCode = (a: { code: string | null }, b: { code: string | null }) => (a.code ?? "￿").localeCompare(b.code ?? "￿", "vi", { numeric: true });
    return { held: [...held.values()].sort(byCode), missing: [...missing.values()].sort(byCode),
      history: (evidence ?? []).filter((e) => !isLive(e.status)) };
  }, [evidence, claims, requirementId]);

  const expectationLabels = { present: "Đã có", missing: "Chưa có", manual: "Cần kiểm tra" } as const;

  return <aside className="dossier-panel dossier-evidence" aria-label={`Minh chứng cho tiêu chí ${requirementCode}`}>
    <div className="dossier-panel__head"><h2>Minh chứng cho {requirementCode}</h2></div>
    {evidence === null || claims === null ? <LoadingState /> : <>
      <div className="dossier-ev-group">
        <h3>Đã có <span className="dossier-count">{held.length}</span></h3>
        {held.length === 0 ? <p className="dossier-panel__empty">Chưa có tài liệu hay dữ liệu học vụ nào.</p> : <ul className="dossier-ev-list">
          {held.map((h) => <li key={h.evidenceId} className="dossier-ev-item">
            <span className={`dossier-ev-mark ${h.confirmed ? "dossier-ev-mark--ok" : ""}`} aria-hidden="true">{h.confirmed ? "✓" : "○"}</span>
            <div>
              <strong>{h.code ? `${h.code} · ` : ""}{h.title}</strong>
              {h.direct && isImageEvidence(h.direct) && <span className="dossier-tag dossier-figures">Ảnh</span>}
              <div className="dossier-ev-item__meta">
                {kindLabels[h.kind]} · {h.confirmed ? "đã xác nhận" : "chưa xác nhận"}{h.claims > 0 ? ` · qua ${h.claims} claim` : ""}
              </div>
              {(() => {
                const link = h.direct?.requirements.find((l) => l.requirementId === requirementId);
                return link?.source === "llm" && link.reason
                  ? <div className="dossier-ev-item__meta" title="Liên kết do AI đề xuất khi đọc tài liệu">AI: {link.reason}</div> : null;
              })()}
              <div className="dossier-ev-item__actions">
                <button type="button" className="link-button" onClick={() => onOpen(h.evidenceId)}>
                  {h.kind === "lms_data" ? "Xem dữ liệu" : "Xem"}</button>
                {canWrite && h.direct && !h.confirmed && <button type="button" className="link-button" disabled={busy} onClick={() => onConfirm(h.direct!)}>Xác nhận</button>}
                {canWrite && h.direct && <button type="button" className="link-button" disabled={busy} onClick={() => onUnlink(h.direct!)}>Gỡ</button>}
              </div>
            </div>
          </li>)}
        </ul>}
      </div>

      <div className="dossier-ev-group">
        <h3>SAR dẫn, chưa có file <span className="dossier-count">{missing.length}</span></h3>
        {missing.length === 0 ? <p className="dossier-panel__empty">Không có mã nào đang thiếu file.</p> : <>
          <ul className="dossier-ev-list">{missing.map((m) => <li key={m.evidenceId} className="dossier-ev-item">
            <span className="dossier-ev-mark dossier-ev-mark--missing" aria-hidden="true">⚠</span>
            <div><strong>{m.code}</strong>{m.claims > 0 && <div className="dossier-ev-item__meta">{m.claims} claim dẫn mã này</div>}</div>
            {canWrite && <button type="button" className="button button--small button--secondary" disabled={busy} onClick={() => onUpload(m.code)}>Tải lên</button>}
          </li>)}</ul>
          <p className="dossier-panel__hint">Tải file với đúng mã: trích dẫn tạm được thay và các claim dẫn mã đó tự nối với file mới.</p>
        </>}
      </div>

      <div className="dossier-ev-group">
        <h3>Guide AUN-QA v4.0 gợi ý cho tiêu chuẩn {criterion.code} <span className="dossier-count">{criterion.expectations.length}</span></h3>
        <ul className="dossier-ev-list">{criterion.expectations.map((e) => <li key={e.id} className="dossier-ev-item dossier-ev-item--expectation">
          <Chip kind="exp" value={e.status} label={expectationLabels[e.status]} />
          <span>{e.title}{e.lmsSource ? ` – ${lmsLabels[e.lmsSource]}` : ""}</span>
        </li>)}</ul>
      </div>

      {history.length > 0 && <details className="dossier-ev-group dossier-ev-history"><summary>Lịch sử ({history.length} bản đã thay thế hoặc vô hiệu hóa)</summary>
        <ul>{history.map((e) => <li key={e.id}>{e.code ? `${e.code} · ` : ""}{e.title} – {evidenceStatusLabels[e.status]}</li>)}</ul></details>}
    </>}
  </aside>;
}
