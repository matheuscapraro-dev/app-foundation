import {
  FileArchiveIcon,
  FileAudioIcon,
  FileVideoIcon,
  FileIcon,
  FileSpreadsheetIcon,
  FileTextIcon,
  ImageIcon,
  PresentationIcon,
} from "lucide-react";
import type { ReactNode } from "react";
import { fileKind, type FileKind } from "@foundation/app-shell/files/model";

const KIND_ICONS: Record<FileKind, ReactNode> = {
  pdf: <FileTextIcon />,
  image: <ImageIcon />,
  video: <FileVideoIcon />,
  audio: <FileAudioIcon />,
  sheet: <FileSpreadsheetIcon />,
  slides: <PresentationIcon />,
  text: <FileTextIcon />,
  archive: <FileArchiveIcon />,
  other: <FileIcon />,
};

/** O ícone do tipo de um arquivo (PDF, imagem, planilha...), pelo tipo e pelo nome. */
export function fileKindIcon(contentType: string, fileName: string): ReactNode {
  return KIND_ICONS[fileKind(contentType, fileName)];
}
