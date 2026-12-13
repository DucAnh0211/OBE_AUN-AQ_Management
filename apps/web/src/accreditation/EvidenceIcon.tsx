import { File, FileDoc, FileImage, FilePdf, FileText, Quotes, Table } from "@phosphor-icons/react";

export type EvidenceIconType = "pdf" | "docx" | "image" | "text" | "data" | "excerpt" | "file";

const icons = { pdf: FilePdf, docx: FileDoc, image: FileImage, text: FileText, data: Table, excerpt: Quotes, file: File } as const;

// The kind of a piece of evidence at a glance in the evidence store (lives here: module pages resolve only React).
export function EvidenceIcon({ type, size = 22 }: { type: EvidenceIconType; size?: number }) {
  const Icon = icons[type];
  return <Icon className={`dossier-evicon dossier-evicon--${type}`} size={size} weight="duotone" aria-hidden="true" />;
}
