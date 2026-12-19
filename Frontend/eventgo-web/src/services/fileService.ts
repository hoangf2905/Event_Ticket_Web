import { api } from "./api";
import type { UploadedFileResponse } from "../types";

export const MAX_IMAGE_SIZE_BYTES = 10 * 1024 * 1024; // 10 MB
export const MAX_DETAIL_IMAGES = 20;
export const ALLOWED_IMAGE_MIME_TYPES = new Set([
  "image/jpeg",
  "image/jpg",
  "image/png",
  "image/webp",
  "image/gif",
]);

export function validateImageFile(file: File): string | null {
  if (!ALLOWED_IMAGE_MIME_TYPES.has(file.type.toLowerCase())) {
    return `Tệp "${file.name}" không đúng định dạng ảnh (chỉ hỗ trợ JPG, PNG, WEBP, GIF).`;
  }
  if (file.size <= 0) {
    return `Tệp "${file.name}" bị trống.`;
  }
  if (file.size > MAX_IMAGE_SIZE_BYTES) {
    return `Ảnh "${file.name}" vượt quá giới hạn 10MB.`;
  }
  return null;
}

export function uploadEventImage(
  file: File,
  purpose: "covers" | "details" = "covers",
): Promise<UploadedFileResponse> {
  const formData = new FormData();
  formData.append("file", file);
  return api<UploadedFileResponse>(`/files/images?purpose=${purpose}`, {
    method: "POST",
    body: formData,
  });
}

export function uploadEventImagesBatch(
  files: File[],
  purpose: "details" = "details",
): Promise<UploadedFileResponse[]> {
  const formData = new FormData();
  for (const file of files) {
    formData.append("files", file);
  }
  return api<UploadedFileResponse[]>(`/files/images/batch?purpose=${purpose}`, {
    method: "POST",
    body: formData,
  });
}
